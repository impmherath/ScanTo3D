
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One page of the card: a tab name and its text
[Serializable]
public class InfoPage
{
    public string tab;
    [TextArea(4, 12)] public string text;
}

// A big card with tabs. Tap a tab to change the page, drag the text to scroll.
public class InfoCard : MonoBehaviour
{
    static readonly Color DarkBlue = new Color(0.06f, 0.12f, 0.32f, 0.93f);
    static readonly Color MiddleBlue = new Color(0.16f, 0.27f, 0.55f);
    static readonly Color LightBlue = new Color(0.3f, 0.85f, 1f);

    GameObject panel;
    RectTransform tabRow;
    TMP_Text titleText, bodyText;
    ScrollRect scroll;
    readonly List<NiceBox> tabs = new List<NiceBox>();
    List<InfoPage> pages;

    public bool IsOpen => panel && panel.activeSelf;

    public void Open(string title, List<InfoPage> newPages)
    {
        if (!panel) Build();
        titleText.text = title;
        pages = newPages;

        foreach (NiceBox tab in tabs) Destroy(tab.gameObject);
        tabs.Clear();
        for (int i = 0; i < pages.Count; i++) MakeTab(i);

        panel.SetActive(true);
        ShowPage(0);
    }

    public void Close()
    {
        if (panel) panel.SetActive(false);
    }

    void ShowPage(int index)
    {
        if (index >= pages.Count) return;
        bodyText.text = pages[index].text;
        scroll.verticalNormalizedPosition = 1f;   // back to the first line
        for (int i = 0; i < tabs.Count; i++)
        {
            tabs[i].Set(i == index ? LightBlue : MiddleBlue, 40f, 0f);
            tabs[i].GetComponentInChildren<TMP_Text>().color = i == index ? DarkBlue : Color.white;
        }
    }

    void MakeTab(int index)
    {
        RectTransform rect = MakeRect("Tab", tabRow);
        rect.gameObject.AddComponent<Image>();
        tabs.Add(rect.gameObject.AddComponent<NiceBox>());
        rect.gameObject.AddComponent<Button>().onClick.AddListener(() => ShowPage(index));

        TMP_Text label = MakeText("Label", rect, 40f);
        label.text = pages[index].tab;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        Stretch(label.rectTransform, Vector2.zero, Vector2.zero);
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1;                 // the INFO and X buttons stay on top
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0f;
        gameObject.AddComponent<GraphicRaycaster>();   // so the tabs can be tapped

        // The card: from above the INFO button to 66% of the screen
        RectTransform card = MakeRect("Panel", transform);
        card.anchorMin = new Vector2(0.05f, 0f);
        card.anchorMax = new Vector2(0.95f, 0.66f);
        card.offsetMin = new Vector2(0f, 330f);
        card.offsetMax = Vector2.zero;
        panel = card.gameObject;
        panel.AddComponent<Image>();
        panel.AddComponent<NiceBox>().Set(DarkBlue, 50f, -1700f);

        titleText = MakeText("Title", card, 64f);
        titleText.fontStyle = FontStyles.Bold;
        titleText.color = LightBlue;
        PutAtTop(titleText.rectTransform, 40f, 80f);

        tabRow = MakeRect("Tabs", card);
        PutAtTop(tabRow, 145f, 95f);
        var row = tabRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 20f;
        row.childControlWidth = row.childControlHeight = true;

        // The text area that scrolls
        RectTransform view = MakeRect("View", card);
        Stretch(view, new Vector2(50f, 40f), new Vector2(-50f, -275f));
        view.gameObject.AddComponent<Image>().color = Color.clear;   // catches the finger
        view.gameObject.AddComponent<RectMask2D>();

        bodyText = MakeText("Text", view, 44f);
        bodyText.lineSpacing = 12f;
        RectTransform body = bodyText.rectTransform;
        body.anchorMin = new Vector2(0f, 1f);
        body.anchorMax = Vector2.one;
        body.pivot = new Vector2(0.5f, 1f);
        body.sizeDelta = Vector2.zero;
        body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = body;
        scroll.horizontal = false;

        panel.SetActive(false);   // hidden until Open, so it slides in the first time too
    }

    // ---------- Small helpers ----------

    static RectTransform MakeRect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    static TMP_Text MakeText(string name, Transform parent, float size)
    {
        var text = MakeRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    static void Stretch(RectTransform rect, Vector2 leftBottom, Vector2 rightTop)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = leftBottom;
        rect.offsetMax = rightTop;
    }

    static void PutAtTop(RectTransform rect, float fromTop, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(50f, -fromTop - height);
        rect.offsetMax = new Vector2(-50f, -fromTop);
    }
}
