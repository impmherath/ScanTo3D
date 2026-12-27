using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

// Scan any 2D picture with the camera and turn it into a clear 3D pop-out in AR.
// The picture stays flat and sharp. People, animals and objects in it rise towards you.
public class ImageTo3D : MonoBehaviour
{
    [Header("AR (drag from the Hierarchy)")]
    public ARRaycastManager raycastManager;   // on XR Origin
    public Camera arCamera;                   // XR Origin > Camera Offset > Main Camera

    [Header("UI (hidden while taking the photo)")]
    public GameObject uiRoot;                 // your Canvas

    [Header("3D settings")]
    [Range(0.3f, 1f)] public float cropSize = 0.7f;      // part of the screen that is scanned (centre square)
    [Range(0.02f, 0.4f)] public float popOut = 0.08f;    // how far subjects rise, compared to the picture width
    [Range(0.02f, 0.2f)] public float roundness = 0.07f; // how wide the rounded edge of a subject is
    [Range(64, 255)] public int detail = 240;            // more = smoother outlines, slower

    GameObject current;
    bool busy;
    static readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();

    // Connect this to the Scan button's On Click ()
    public void OnScanButton()
    {
        if (!busy) StartCoroutine(CaptureAndBuild());
    }

    IEnumerator CaptureAndBuild()
    {
        busy = true;

        // 1. Hide the buttons and the old 3D picture so they are not in the photo
        if (uiRoot) uiRoot.SetActive(false);
        if (current) current.SetActive(false);
        yield return new WaitForEndOfFrame();

        // 2. Take the photo, and remember where the picture is right now
        Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
        FindPicture(out Vector3 position, out Quaternion rotation, out float width);
        if (uiRoot) uiRoot.SetActive(true);

        // 3. Keep only the centre square
        Texture2D picture = CropCenterSquare(screen, cropSize);
        Destroy(screen);
        yield return null;

        // 4. Build the 3D picture on top of the real one
        RemoveCurrent();
        current = Build(picture, width);
        current.transform.SetPositionAndRotation(position, rotation);
        busy = false;
    }

    // ---------- Where the picture is ----------

    void FindPicture(out Vector3 position, out Quaternion rotation, out float width)
    {
        Transform cam = arCamera.transform;

        // If no wall or table is found: 50 cm in front, facing the user
        position = cam.position + cam.forward * 0.5f;
        Vector3 normal = -cam.forward;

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
        Vector3 top = Vector3.ProjectOnPlane(cam.up, normal);
        rotation = Quaternion.LookRotation(top.normalized, normal);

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
        dst.SetPixels(src.GetPixels((src.width - side) / 2, (src.height - side) / 2, side, side));
        dst.Apply(true);
        dst.wrapMode = TextureWrapMode.Clamp;
        dst.filterMode = FilterMode.Trilinear;
        dst.anisoLevel = 8;   // stays sharp when seen from the side
        return dst;
    }

    // ---------- Building the 3D picture ----------

    GameObject Build(Texture2D picture, float width)
    {
        int n = detail;
        float[] height = SubjectHeights(picture, n) ?? SoftHeights(picture, n);
        Mesh mesh = MakeMesh(height, n, width, width * popOut);

        Shader shader = Resources.Load<Shader>("ScanTo3DPicture");
        var root = new GameObject("Picture3D");
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        root.AddComponent<MeshRenderer>().sharedMaterial = new Material(shader) { mainTexture = picture };

        // A thin white frame behind it
        float thickness = width * 0.02f;
        GameObject back = GameObject.CreatePrimitive(PrimitiveType.Cube);
        back.name = "Frame";
        Destroy(back.GetComponent<Collider>());
        back.transform.SetParent(root.transform, false);
        back.transform.localScale = new Vector3(width * 1.03f, thickness, width * 1.03f);
        back.transform.localPosition = new Vector3(0f, -thickness * 0.55f, 0f);
        back.GetComponent<MeshRenderer>().sharedMaterial =
            new Material(shader) { color = new Color(0.95f, 0.95f, 0.95f) };
        return root;
    }

    void RemoveCurrent()
    {
        if (!current) return;
        Destroy(current.GetComponent<MeshFilter>().sharedMesh);
        foreach (MeshRenderer r in current.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.sharedMaterial.mainTexture) Destroy(r.sharedMaterial.mainTexture);
            Destroy(r.sharedMaterial);
        }
        Destroy(current);
        current = null;
    }

    // Rounded heights from the subjects found by Apple Vision. Null if there are none.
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
            bool subject = mask[y * w + x] > 127;
            distance[j * n + i] = subject ? 1e6f : 0f;
            if (subject) inside++;
        }
        float share = inside / (float)(n * n);
        if (share < 0.01f || share > 0.95f) return null;

        DistanceToEdge(distance, n);

        // Round shape: rises quickly at the outline, then becomes flat, so faces are not distorted
        float radius = Mathf.Max(2f, roundness * n);
        for (int k = 0; k < distance.Length; k++)
        {
            float d = 1f - Mathf.Clamp01(distance[k] / radius);
            distance[k] = Mathf.Sqrt(1f - d * d);
        }
        return Blur(Blur(distance, n, 2), n, 2);
    }

    // If no subject is found: a low, very smooth relief from the brightness
    static float[] SoftHeights(Texture2D picture, int n)
    {
        var height = new float[n * n];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
            height[j * n + i] = 0.35f * picture.GetPixelBilinear((i + 0.5f) / n, (j + 0.5f) / n).grayscale;

        int radius = Mathf.Max(2, n / 40);
        for (int pass = 0; pass < 3; pass++) height = Blur(height, n, radius);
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

    // x = right, z = top of the picture, y = out of the picture
    static Mesh MakeMesh(float[] height, int n, float width, float maxHeight)
    {
        var verts = new Vector3[n * n];
        var uvs = new Vector2[n * n];
        var tris = new int[(n - 1) * (n - 1) * 6];

        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            int k = j * n + i;
            float u = i / (float)(n - 1), v = j / (float)(n - 1);
            bool edge = i == 0 || j == 0 || i == n - 1 || j == n - 1;
            verts[k] = new Vector3((u - 0.5f) * width, edge ? 0f : height[k] * maxHeight, (v - 0.5f) * width);
            uvs[k] = new Vector2(u, v);
        }

        int t = 0;
        for (int j = 0; j < n - 1; j++)
        for (int i = 0; i < n - 1; i++)
        {
            int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
            tris[t++] = a; tris[t++] = c; tris[t++] = b;
            tris[t++] = b; tris[t++] = c; tris[t++] = d;
        }

        var mesh = new Mesh { indexFormat = IndexFormat.UInt32, vertices = verts, uv = uvs, triangles = tris };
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
