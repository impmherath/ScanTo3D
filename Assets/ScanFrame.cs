
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Four corners in the middle of the screen, a moving line and a short message.
public class ScanFrame : MonoBehaviour
{
    public Color color = new Color(0.3f, 0.85f, 1f);
    public string readyMessage = "Point at a character";
    public string scanningMessage = "Scanning...";

    RectTransform line;
    TMP_Text message;
    float size;
    bool built, scanning;

    public void ShowReady() => Show(readyMessage, false);
    public void ShowScanning() => Show(scanningMessage, true);
    public void Hide() => gameObject.SetActive(false);

    void Show(string text, bool isScanning)
    {
        Build();
        gameObject.SetActive(true);
        scanning = isScanning;
        message.text = text;
        line.gameObject.SetActive(isScanning);
        transform.localScale = Vector3.one;
    }

    void Update()
    {
        if (!built) return;
        if (scanning)   // the line moves up and down
            line.anchoredPosition = new Vector2(0f, Mathf.Sin(Time.time * 6f) * size * 0.45f);
        else            // the frame slowly grows and shrinks
            transform.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 2.5f) * 0.015f);
    }

    void Build()
    {
        if (built) return;
        built = true;

        size = Mathf.Min(Screen.width, Screen.height) * 0.8f;
        var frame = (RectTransform)transform;
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
        frame.anchoredPosition = Vector2.zero;
        frame.sizeDelta = new Vector2(size, size);

        // Two short bars in each corner
        float length = size * 0.15f, thick = size * 0.012f;
        for (int x = 0; x <= 1; x++)
        for (int y = 0; y <= 1; y++)
        {
            MakeBar("Corner", new Vector2(x, y), new Vector2(length, thick), color);
            MakeBar("Corner", new Vector2(x, y), new Vector2(thick, length), color);
        }

        line = MakeBar("Line", new Vector2(0.5f, 0.5f), new Vector2(size * 0.92f, thick * 0.7f), color);

        // The message, under the frame
        RectTransform box = MakeBar("Message", new Vector2(0.5f, 0f), new Vector2(size * 0.75f, size * 0.12f), new Color(0f, 0f, 0f, 0.6f));
        box.anchoredPosition = new Vector2(0f, -size * 0.18f);
        message = new GameObject("Text").AddComponent<TextMeshProUGUI>();
        message.transform.SetParent(box, false);
        message.rectTransform.anchorMin = Vector2.zero;
        message.rectTransform.anchorMax = Vector2.one;
        message.rectTransform.sizeDelta = Vector2.zero;
        message.alignment = TextAlignmentOptions.Center;
        message.fontSize = size * 0.055f;
        message.color = Color.white;
        message.raycastTarget = false;
    }

    RectTransform MakeBar(string name, Vector2 corner, Vector2 barSize, Color barColor)
    {
        var image = new GameObject(name).AddComponent<Image>();
        image.transform.SetParent(transform, false);
        image.color = barColor;
        image.raycastTarget = false;   // do not block the buttons
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = corner;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = barSize;
        return rect;
    }
}
