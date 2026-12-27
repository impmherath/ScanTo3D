using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

// Scan any 2D picture with the camera and turn it into a 3D relief in AR.
// Bright parts of the picture rise up, dark parts stay low.
public class ImageTo3D : MonoBehaviour
{
    [Header("AR (drag from the Hierarchy)")]
    public ARRaycastManager raycastManager;   // on XR Origin
    public Camera arCamera;                   // XR Origin > Camera Offset > Main Camera

    [Header("UI (hidden while taking the photo)")]
    public GameObject uiRoot;                 // your Canvas

    [Header("3D settings")]
    public Material reliefMaterial;           // a URP Lit material
    [Range(32, 255)] public int resolution = 128;   // more = more detail, slower
    public float size = 0.3f;                 // width of the 3D picture in metres (0.3 = 30 cm)
    public float maxHeight = 0.05f;           // tallest point in metres (0.05 = 5 cm)
    [Range(0.3f, 1f)] public float cropSize = 0.7f; // part of the screen that is scanned (centre square)
    public bool invertHeight = false;         // tick to make dark parts rise instead
    [Range(0, 5)] public int smoothing = 2;   // makes the surface smoother

    GameObject current;
    static readonly List<ARRaycastHit> hits = new List<ARRaycastHit>();

    // Connect this to the Scan button's On Click ()
    public void OnScanButton()
    {
        StartCoroutine(CaptureAndBuild());
    }

    IEnumerator CaptureAndBuild()
    {
        // 1. Hide the buttons so they are not in the photo
        if (uiRoot) uiRoot.SetActive(false);
        yield return new WaitForEndOfFrame();

        // 2. Take a photo of the screen (camera view)
        Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
        if (uiRoot) uiRoot.SetActive(true);

        // 3. Keep only the centre square, where the picture is
        Texture2D picture = CropCenterSquare(screen, cropSize);
        Destroy(screen);

        // 4. Build the 3D model and place it in the room
        BuildRelief(picture);
    }

    Texture2D CropCenterSquare(Texture2D src, float fraction)
    {
        int side = Mathf.RoundToInt(Mathf.Min(src.width, src.height) * fraction);
        int x = (src.width - side) / 2;
        int y = (src.height - side) / 2;

        var dst = new Texture2D(side, side, TextureFormat.RGBA32, false);
        dst.SetPixels(src.GetPixels(x, y, side, side));
        dst.Apply();
        dst.wrapMode = TextureWrapMode.Clamp;
        return dst;
    }

    void BuildRelief(Texture2D tex)
    {
        if (current) Destroy(current);

        int n = resolution;

        // Height of each point = brightness of the picture there
        float[,] h = new float[n, n];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            float b = tex.GetPixelBilinear((i + 0.5f) / n, (j + 0.5f) / n).grayscale;
            h[i, j] = invertHeight ? 1f - b : b;
        }
        if (smoothing > 0) h = Blur(h, n, smoothing);

        // Make a grid of points (vertices) and join them into triangles
        var verts = new Vector3[n * n];
        var uvs = new Vector2[n * n];
        var tris = new int[(n - 1) * (n - 1) * 6];

        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            int k = j * n + i;
            float u = i / (float)(n - 1);
            float v = j / (float)(n - 1);
            bool edge = i == 0 || j == 0 || i == n - 1 || j == n - 1;
            float y = edge ? 0f : h[i, j] * maxHeight;   // edges go down to the base
            verts[k] = new Vector3((u - 0.5f) * size, y, (v - 0.5f) * size);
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

        var mesh = new Mesh();
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        // Create the 3D object with the picture painted on it
        current = new GameObject("Relief3D");
        current.AddComponent<MeshFilter>().mesh = mesh;
        var mat = new Material(reliefMaterial);
        mat.mainTexture = tex;
        current.AddComponent<MeshRenderer>().material = mat;

        // A thin dark base under it
        var baseCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(baseCube.GetComponent<Collider>());
        baseCube.name = "Base";
        baseCube.transform.SetParent(current.transform, false);
        baseCube.transform.localScale = new Vector3(size, 0.01f, size);
        baseCube.transform.localPosition = new Vector3(0f, -0.005f, 0f);
        baseCube.GetComponent<Renderer>().material.color = new Color(0.15f, 0.15f, 0.15f);

        PlaceInFrontOfUser();
    }

    void PlaceInFrontOfUser()
    {
        Vector2 screenCenter = new Vector2(Screen.width / 2f, Screen.height / 2f);
        Vector3 pos;

        // On a table/floor if one was found, otherwise 50 cm in front of the phone
        if (raycastManager && raycastManager.Raycast(screenCenter, hits, TrackableType.PlaneWithinPolygon))
            pos = hits[0].pose.position;
        else
            pos = arCamera.transform.position + arCamera.transform.forward * 0.5f + Vector3.down * 0.2f;

        current.transform.position = pos;

        // Turn it so the bottom of the picture is nearest to the user
        Vector3 away = pos - arCamera.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude > 0.0001f)
            current.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
    }

    float[,] Blur(float[,] src, int n, int radius)
    {
        var dst = new float[n, n];
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            float sum = 0f;
            int count = 0;
            for (int dj = -radius; dj <= radius; dj++)
            for (int di = -radius; di <= radius; di++)
            {
                int x = i + di, y = j + dj;
                if (x < 0 || y < 0 || x >= n || y >= n) continue;
                sum += src[x, y];
                count++;
            }
            dst[i, j] = sum / count;
        }
        return dst;
    }
}
