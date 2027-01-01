using UnityEngine;
using UnityEngine.UI;

// Gives a button or a card round corners and a colour. It can also slide in.
[RequireComponent(typeof(Image))]
public class NiceBox : MonoBehaviour
{
    public Color color = new Color(0.3f, 0.85f, 1f);   // light blue, like the scan frame
    [Range(1f, 75f)] public float corner = 75f;        // bigger = rounder
    public float slideFrom = 0f;                       // -700 = from below, 700 = from above, 0 = no slide

    const int Radius = 64;
    const float SlideSeconds = 0.4f;
    static Sprite roundSprite;

    RectTransform rect;
    Vector2 home;      // where the box stays after the slide
    float t = 1f;

    void Awake()
    {
        rect = (RectTransform)transform;
        home = rect.anchoredPosition;
        Paint();
    }

    // For boxes that are made in code
    public void Set(Color newColor, float newCorner, float newSlideFrom)
    {
        color = newColor;
        corner = newCorner;
        slideFrom = newSlideFrom;
        Paint();
    }

    void Paint()
    {
        if (!roundSprite) roundSprite = MakeRoundSprite();
        var image = GetComponent<Image>();
        image.sprite = roundSprite;
        image.type = Image.Type.Sliced;                // the corners do not stretch
        image.pixelsPerUnitMultiplier = Radius / corner;
        image.color = color;
    }

    // Runs every time the box is shown
    void OnEnable()
    {
        t = slideFrom == 0f ? 1f : 0f;
        Move();
    }

    void Update()
    {
        if (t >= 1f) return;
        t = Mathf.Min(1f, t + Mathf.Min(Time.deltaTime, 0.03f) / SlideSeconds);
        Move();
    }

    void Move()
    {
        float left = 1f - t;
        rect.anchoredPosition = home + Vector2.up * (slideFrom * left * left * left);   // fast, then slow
    }

    // Draws a white square with round corners
    static Sprite MakeRoundSprite()
    {
        const int size = Radius * 2 + 2;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var point = new Vector2(x + 0.5f, y + 0.5f);
            var centre = new Vector2(Mathf.Clamp(point.x, Radius, Radius + 2), Mathf.Clamp(point.y, Radius, Radius + 2));
            float alpha = Mathf.Clamp01(Radius - Vector2.Distance(point, centre) + 0.5f);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, Vector4.one * Radius);
    }
}
