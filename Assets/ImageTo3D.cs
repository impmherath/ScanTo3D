using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

// Scan any 2D picture with the camera. The person, animal or object in it is cut out,
// becomes a rounded 3D figure, and stands up on the picture.
public class ImageTo3D : MonoBehaviour
{
    [Header("AR (drag from the Hierarchy)")]
    public ARRaycastManager raycastManager;   // on XR Origin
    public Camera arCamera;                   // XR Origin > Camera Offset > Main Camera

    [Header("UI (hidden while taking the photo)")]
    public GameObject uiRoot;                 // your Canvas

    [Header("3D settings")]
    [Range(0.3f, 1f)] public float cropSize = 0.7f;      // part of the screen that is scanned (centre square)
    [Range(0.02f, 0.4f)] public float popOut = 0.08f;    // how thick the figure is, compared to the picture width
    [Range(0.02f, 0.2f)] public float roundness = 0.07f; // how wide the rounded edge of the figure is
    [Range(64, 255)] public int detail = 240;            // more = more detailed shape, slower
    [Range(0.5f, 4f)] public float figureScale = 1.5f;   // 1 = same size as in the picture
    [Range(0f, 4f)] public float standUpSeconds = 1.2f;  // how long it takes to stand up

    GameObject current;
    bool busy;
    static readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();

    // Connect this to the Scan button's On Click ()
    // First tap: scan. Next tap: remove the figure, ready for a new scan.
    public void OnScanButton()
    {
        if (busy) return;
        if (current)
        {
            RemoveCurrent();
            ShowScanSquare(true);
        }
        else StartCoroutine(CaptureAndBuild());
    }

    IEnumerator CaptureAndBuild()
    {
        busy = true;

        // 1. Hide the buttons so they are not in the photo
        if (uiRoot) uiRoot.SetActive(false);
        yield return new WaitForEndOfFrame();

        // 2. Take the photo, and remember where the picture is right now
        Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
        FindPicture(out Vector3 position, out Vector3 normal, out Vector3 top, out float width);
        if (uiRoot) uiRoot.SetActive(true);
        ShowScanSquare(false);

        // 3. Keep only the centre square
        Texture2D picture = CropCenterSquare(screen, cropSize);
        Destroy(screen);
        yield return null;

        // 4. Build the figure and let it stand up
        current = Build(picture, width, out Vector3 feet);
        yield return StandUp(current.transform, position, normal, top, feet, width);
        busy = false;
    }

    // The square is only shown while aiming, so it does not cover the figure
    void ShowScanSquare(bool aiming)
    {
        if (!uiRoot) return;
        foreach (Image image in uiRoot.GetComponentsInChildren<Image>(true))
            if (!image.GetComponentInParent<Button>(true)) image.enabled = aiming;
        foreach (TMP_Text text in uiRoot.GetComponentsInChildren<TMP_Text>(true))
            if (text.GetComponentInParent<Button>(true)) text.text = aiming ? "SCAN" : "NEW SCAN";
    }

    // Starts lying on the picture, then rises around its feet
    IEnumerator StandUp(Transform figure, Vector3 position, Vector3 normal, Vector3 top, Vector3 feet, float width)
    {
        Quaternion lying = Quaternion.LookRotation(top, normal);
        Quaternion standing = lying;
        Vector3 start = position + lying * feet;
        Vector3 end = start;

        if (normal.y > 0.5f)
        {
            // On a table or book: stand straight up, facing the bottom of the picture
            Vector3 face = Vector3.ProjectOnPlane(-top, Vector3.up).normalized;
            standing = Quaternion.LookRotation(Vector3.up, face);
        }
        else
        {
            // On a wall it is upright already: move it out so its back is not in the wall
            end += normal * (width * popOut * figureScale + 0.005f);
        }

        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, standUpSeconds))
        {
            float k = Mathf.SmoothStep(0f, 1f, t);
            figure.SetPositionAndRotation(Vector3.Lerp(start, end, k), Quaternion.Slerp(lying, standing, k));
            figure.localScale = Vector3.one * Mathf.Lerp(1f, figureScale, k);
            yield return null;
        }
        figure.SetPositionAndRotation(end, standing);
        figure.localScale = Vector3.one * figureScale;
    }

    // ---------- Where the picture is ----------

    void FindPicture(out Vector3 position, out Vector3 normal, out Vector3 top, out float width)
    {
        Transform cam = arCamera.transform;

        // If no wall or table is found: 50 cm in front, facing the user
        position = cam.position + cam.forward * 0.5f;
        normal = -cam.forward;

        var screenCenter = new Vector2(Screen.width / 2f, Screen.height / 2f);
        if (raycastManager && raycastManager.Raycast(screenCenter, hits,
                TrackableType.PlaneWithinPolygon | TrackableType.PlaneEstimated))
        {
            foreach (ARRaycastHit hit in hits)
            {
                Vector3 up = hit.pose.up;
                if (Vector3.Dot(up, cam.forward) > 0f) up = -up;
                float away = Vector3.Dot(hit.pose.position - cam.position, cam.forward);

                // Use it only if it faces the camera and is close enough to be the picture
                if (Vector3.Dot(up, -cam.forward) > 0.5f && away > 0.1f && away < 1.5f)
                {
                    position = hit.pose.position;
                    normal = up;
                    break;
                }
            }
        }

        // Top of the picture = top of the phone screen
        top = Vector3.ProjectOnPlane(cam.up, normal).normalized;

        // Same size as the real picture seen in the square
        float distance = Vector3.Dot(position - cam.position, cam.forward);
        float screenHeight = 2f * distance / arCamera.projectionMatrix.m11;
        width = screenHeight * CropSide(Screen.width, Screen.height, cropSize) / Screen.height;
    }

    static int CropSide(int w, int h, float fraction)
    {
        return Mathf.RoundToInt(Mathf.Min(w, h) * fraction);
    }

    static Texture2D CropCenterSquare(Texture2D src, float fraction)
    {
        int side = CropSide(src.width, src.height, fraction);
        var dst = new Texture2D(side, side, TextureFormat.RGBA32, true);
        Color[] pixels = src.GetPixels((src.width - side) / 2, (src.height - side) / 2, side, side);
        for (int k = 0; k < pixels.Length; k++) pixels[k].a = 1f;   // a = 1: visible
        dst.SetPixels(pixels);
        dst.Apply(true);
        dst.wrapMode = TextureWrapMode.Clamp;
        dst.filterMode = FilterMode.Trilinear;
        dst.anisoLevel = 8;   // stays sharp when seen from the side
        return dst;
    }

    // ---------- Building the figure ----------

    // feet = where the figure touches the ground, measured from the middle of the picture
    GameObject Build(Texture2D picture, float width, out Vector3 feet)
    {
        int n = detail;
        float[] height = SubjectHeights(picture, n) ?? BoardHeights(n);

        // The feet are at the lowest point, in the middle of the figure
        int left = n, right = 0, bottom = n;
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            if (height[j * n + i] <= 0f) continue;
            left = Mathf.Min(left, i);
            right = Mathf.Max(right, i);
            bottom = Mathf.Min(bottom, j);
        }
        feet = new Vector3(((left + right) * 0.5f / (n - 1) - 0.5f) * width, 0f, (bottom / (n - 1f) - 0.5f) * width);

        var figure = new GameObject("Figure3D");
        figure.AddComponent<MeshFilter>().sharedMesh = MakeMesh(height, n, width, width * popOut, feet);
        figure.AddComponent<MeshRenderer>().sharedMaterial =
            new Material(Resources.Load<Shader>("ScanTo3DPicture")) { mainTexture = picture };
        return figure;
    }

    void RemoveCurrent()
    {
        if (!current) return;
        Destroy(current.GetComponent<MeshFilter>().sharedMesh);
        Material material = current.GetComponent<MeshRenderer>().sharedMaterial;
        Destroy(material.mainTexture);
        Destroy(material);
        Destroy(current);
        current = null;
    }

    // Rounded heights from the subjects found by Apple Vision. Null if there are none.
    // Also makes everything around the subjects see-through in the picture.
    float[] SubjectHeights(Texture2D picture, int n)
    {
        int w = picture.width, h = picture.height;
        byte[] mask = FindSubjects(picture);
        if (mask == null) return null;

        // Mark the grid points that are inside a subject
        var distance = new float[n * n];
        int inside = 0;
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            int x = i * (w - 1) / (n - 1);
            int y = (h - 1) - j * (h - 1) / (n - 1);   // the mask starts at the top row
            bool edge = i == 0 || j == 0 || i == n - 1 || j == n - 1;
            bool subject = !edge && mask[y * w + x] > 127;
            distance[j * n + i] = subject ? 1e6f : 0f;
            if (subject) inside++;
        }
        float share = inside / (float)(n * n);
        if (share < 0.01f || share > 0.95f) return null;

        Color32[] pixels = picture.GetPixels32();   // bottom row first
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            pixels[y * w + x].a = mask[(h - 1 - y) * w + x];
        picture.SetPixels32(pixels);
        picture.Apply(true);

        DistanceToEdge(distance, n);

        // Round shape: rises quickly at the outline, then becomes flat, so faces are not distorted
        float radius = Mathf.Max(2f, roundness * n);
        var height = new float[n * n];
        for (int k = 0; k < height.Length; k++)
        {
            float d = 1f - Mathf.Clamp01(distance[k] / radius);
            height[k] = Mathf.Sqrt(1f - d * d);
        }
        height = Blur(Blur(height, n, 2), n, 2);

        // Front and back must meet at the outline
        for (int k = 0; k < height.Length; k++) height[k] *= Mathf.Clamp01(distance[k] / 2.5f);
        return height;
    }

    // If no subject is found: the whole picture becomes a thin standing board
    static float[] BoardHeights(int n)
    {
        var height = new float[n * n];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            int edge = Mathf.Min(Mathf.Min(i, j), Mathf.Min(n - 1 - i, n - 1 - j));
            height[j * n + i] = 0.01f + 0.14f * Mathf.Clamp01(edge / 3f);
        }
        return height;
    }

    // How far each inside point is from the outline, in grid steps
    static void DistanceToEdge(float[] d, int n)
    {
        const float Diagonal = 1.4142f;
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            float v = d[j * n + i];
            if (i > 0) v = Mathf.Min(v, d[j * n + i - 1] + 1f);
            if (j > 0) v = Mathf.Min(v, d[(j - 1) * n + i] + 1f);
            if (i > 0 && j > 0) v = Mathf.Min(v, d[(j - 1) * n + i - 1] + Diagonal);
            if (i < n - 1 && j > 0) v = Mathf.Min(v, d[(j - 1) * n + i + 1] + Diagonal);
            d[j * n + i] = v;
        }
        for (int j = n - 1; j >= 0; j--)
        for (int i = n - 1; i >= 0; i--)
        {
            float v = d[j * n + i];
            if (i < n - 1) v = Mathf.Min(v, d[j * n + i + 1] + 1f);
            if (j < n - 1) v = Mathf.Min(v, d[(j + 1) * n + i] + 1f);
            if (i < n - 1 && j < n - 1) v = Mathf.Min(v, d[(j + 1) * n + i + 1] + Diagonal);
            if (i > 0 && j < n - 1) v = Mathf.Min(v, d[(j + 1) * n + i - 1] + Diagonal);
            d[j * n + i] = v;
        }
    }

    // Average of the neighbours: first along rows, then along columns
    static float[] Blur(float[] src, int n, int radius)
    {
        var rows = new float[n * n];
        var result = new float[n * n];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            float sum = 0f;
            for (int k = -radius; k <= radius; k++) sum += src[j * n + Mathf.Clamp(i + k, 0, n - 1)];
            rows[j * n + i] = sum / (2 * radius + 1);
        }
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            float sum = 0f;
            for (int k = -radius; k <= radius; k++) sum += rows[Mathf.Clamp(j + k, 0, n - 1) * n + i];
            result[j * n + i] = sum / (2 * radius + 1);
        }
        return result;
    }

    // Front and back of the figure. x = right, z = up along the figure, y = front.
    static Mesh MakeMesh(float[] height, int n, float width, float maxHeight, Vector3 feet)
    {
        int count = n * n;
        var verts = new Vector3[count * 2];
        var uvs = new Vector2[count * 2];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            int k = j * n + i;
            float u = i / (float)(n - 1), v = j / (float)(n - 1);
            var p = new Vector3((u - 0.5f) * width, height[k] * maxHeight, (v - 0.5f) * width) - feet;
            verts[k] = p;
            verts[count + k] = new Vector3(p.x, -p.y, p.z);
            uvs[k] = uvs[count + k] = new Vector2(u, v);
        }

        // Only the squares that touch the figure
        var tris = new List<int>();
        for (int j = 0; j < n - 1; j++)
        for (int i = 0; i < n - 1; i++)
        {
            int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
            if (height[a] <= 0f && height[b] <= 0f && height[c] <= 0f && height[d] <= 0f) continue;
            tris.Add(a); tris.Add(c); tris.Add(b);
            tris.Add(b); tris.Add(c); tris.Add(d);
            tris.Add(count + a); tris.Add(count + b); tris.Add(count + c);
            tris.Add(count + b); tris.Add(count + d); tris.Add(count + c);
        }

        var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // ---------- Apple Vision (iPhone only) ----------

#if UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")]
    static extern int ScanTo3D_SubjectMask(byte[] rgba, int width, int height, [Out] byte[] outMask);
#endif

    // One byte per pixel, top row first. More than 127 = part of a subject. Null if none were found.
    static byte[] FindSubjects(Texture2D picture)
    {
#if UNITY_IOS && !UNITY_EDITOR
        int w = picture.width, h = picture.height;
        Color32[] pixels = picture.GetPixels32();   // bottom row first
        var rgba = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            Color32 c = pixels[(h - 1 - y) * w + x];
            int k = (y * w + x) * 4;
            rgba[k] = c.r; rgba[k + 1] = c.g; rgba[k + 2] = c.b; rgba[k + 3] = 255;
        }
        var mask = new byte[w * h];
        int result = ScanTo3D_SubjectMask(rgba, w, h, mask);
        Debug.Log("ScanTo3D: subject search result " + result);
        return result == 1 ? mask : null;
#else
        return null;
#endif
    }
}
