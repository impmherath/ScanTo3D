using UnityEngine;

// Moves the 3D model to the top left corner of the screen, and back to its place.
public class CornerView : MonoBehaviour
{
    const float Seconds = 0.5f;       // how long the move takes
    const float Distance = 0.5f;      // metres in front of the camera
    const float ScreenPart = 0.2f;    // the model is this part of the screen height

    Camera cam;
    bool inCorner;
    float t;                          // 0 = in its place, 1 = in the corner
    Vector3 homePosition, homeScale;
    float homeHeight;

    public void Setup(Camera arCamera) => cam = arCamera;

    public void Show(bool corner)
    {
        if (corner && t == 0f)        // remember the place, to come back later
        {
            homePosition = transform.position;
            homeScale = transform.localScale;
            homeHeight = MeasureHeight();
        }
        inCorner = corner;
    }

    void LateUpdate()
    {
        if (!inCorner && t == 0f) return;
        t = Mathf.MoveTowards(t, inCorner ? 1f : 0f, Mathf.Min(Time.deltaTime, 0.03f) / Seconds);
        float smooth = Mathf.SmoothStep(0f, 1f, t);

        // How tall is the screen, in metres, at this distance?
        Vector3 bottom = cam.ViewportToWorldPoint(new Vector3(0.5f, 0f, Distance));
        Vector3 top = cam.ViewportToWorldPoint(new Vector3(0.5f, 1f, Distance));
        float height = Vector3.Distance(bottom, top) * ScreenPart;

        Vector3 middle = cam.ViewportToWorldPoint(new Vector3(0.25f, 0.82f, Distance));   // left, near the top
        Vector3 feet = middle - Vector3.up * (height * 0.5f);

        transform.position = Vector3.Lerp(homePosition, feet, smooth);
        transform.localScale = Vector3.Lerp(homeScale, homeScale * (height / homeHeight), smooth);
    }

    float MeasureHeight()
    {
        Renderer[] parts = GetComponentsInChildren<Renderer>();
        if (parts.Length == 0) return 0.2f;
        Bounds bounds = parts[0].bounds;
        foreach (Renderer part in parts) bounds.Encapsulate(part.bounds);
        return Mathf.Max(bounds.size.y, 0.01f);
    }
}
