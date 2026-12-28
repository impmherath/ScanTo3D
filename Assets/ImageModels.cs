using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

// Recognises the pictures in the Reference Image Library. Shows a real 3D model and a description for each one.
// One finger turns the model. Two fingers make it bigger or smaller.
public class ImageModels : MonoBehaviour
{
    [Serializable]
    public class Item
    {
        public string imageName;                    // same name as in the Reference Image Library
        public GameObject model;                    // the 3D model (.fbx or prefab)
        public string title;
        [TextArea(3, 8)] public string description;
        [Range(0.2f, 3f)] public float size = 1f;   // 1 = as wide as the picture
        public Vector3 rotation;                    // X or Z: if the model is lying down. Y: if it faces the wrong way
    }

    public ARTrackedImageManager imageManager;
    public List<Item> items = new List<Item>();

    readonly Dictionary<string, Transform> models = new Dictionary<string, Transform>();
    readonly Dictionary<string, TrackingState> lastState = new Dictionary<string, TrackingState>();
    Transform current;
    GameObject card;
    TMP_Text titleText, descriptionText;

    void Awake() => MakeCard();

    void OnEnable()
    {
        EnhancedTouchSupport.Enable();
        imageManager.requestedMaxNumberOfMovingImages = 1;
        imageManager.trackablesChanged.AddListener(OnImagesChanged);
    }

    void OnDisable()
    {
        imageManager.trackablesChanged.RemoveListener(OnImagesChanged);
        EnhancedTouchSupport.Disable();
    }

    // ---------- Finding the pictures ----------

    void OnImagesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> changes)
    {
        foreach (ARTrackedImage image in changes.added) Check(image);
        foreach (ARTrackedImage image in changes.updated) Check(image);
    }

    void Check(ARTrackedImage image)
    {
        string name = image.referenceImage.name;
        lastState.TryGetValue(name, out TrackingState before);
        lastState[name] = image.trackingState;

        // Only when the camera has just found this picture
        if (image.trackingState == TrackingState.Tracking && before != TrackingState.Tracking) Show(image, name);
    }

    void Show(ARTrackedImage image, string name)
    {
        Item item = items.Find(i => i.imageName == name);
        if (item == null || !item.model)
        {
            Debug.LogWarning($"ImageModels: no model is set for the picture '{name}'.");
            return;
        }

        if (!models.TryGetValue(name, out Transform model) || !model)
        {
            model = MakeModel(item, image);
            models[name] = model;
        }

        foreach (Transform other in models.Values)
            if (other) other.gameObject.SetActive(other == model);

        current = model;
        titleText.text = item.title;
        descriptionText.text = item.description;
        card.SetActive(true);
    }

    // ---------- Placing the model ----------

    static Transform MakeModel(Item item, ARTrackedImage image)
    {
        // The holder is what the fingers turn and resize. Its origin is at the bottom of the model.
        Transform holder = new GameObject(item.imageName + " model").transform;
        GameObject model = Instantiate(item.model, holder);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(item.rotation) * model.transform.localRotation;

        Bounds bounds = MeasureBounds(model);
        float widest = Mathf.Max(bounds.size.x, bounds.size.z, bounds.size.y * 0.5f, 0.0001f);
        float scale = image.size.x * item.size / widest;
        model.transform.localScale *= scale;
        model.transform.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;

        // Always stand straight up, facing the person who looks at the picture
        Transform picture = image.transform;
        bool onTable = Mathf.Abs(picture.up.y) > 0.5f;
        Vector3 face = Vector3.ProjectOnPlane(onTable ? -picture.forward : picture.up, Vector3.up).normalized;
        Vector3 position = picture.position;
        if (!onTable)
            position += picture.up * (bounds.size.z * scale * 0.5f + 0.01f) - picture.forward * (image.size.y * 0.5f);

        holder.SetPositionAndRotation(position, Quaternion.LookRotation(face, Vector3.up));
        holder.SetParent(picture, true);
        return holder;
    }

    static Bounds MeasureBounds(GameObject model)
    {
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
        return bounds;
    }

    // ---------- Fingers ----------

    void Update()
    {
        if (!current) return;
        var touches = Touch.activeTouches;

        if (touches.Count == 1)
        {
            current.Rotate(Vector3.up, -touches[0].delta.x * 0.3f, Space.World);
        }
        else if (touches.Count >= 2)
        {
            Vector2 a = touches[0].screenPosition, b = touches[1].screenPosition;
            float now = Vector2.Distance(a, b);
            float before = Vector2.Distance(a - touches[0].delta, b - touches[1].delta);
            if (before > 1f)
                current.localScale = Vector3.one * Mathf.Clamp(current.localScale.x * now / before, 0.2f, 5f);
        }
    }

    // ---------- Description card ----------

    void MakeCard()
    {
        var canvas = new GameObject("DescriptionCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);

        card = new GameObject("Card", typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        card.transform.SetParent(canvas.transform, false);
        card.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.75f);

        var rect = (RectTransform)card.transform;
        rect.anchorMin = new Vector2(0.05f, 0f);
        rect.anchorMax = new Vector2(0.95f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 110f);
        rect.sizeDelta = Vector2.zero;

        var layout = card.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(45, 45, 35, 35);
        layout.spacing = 15f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        card.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        titleText = MakeText("Title", 58f, FontStyles.Bold);
        descriptionText = MakeText("Description", 42f, FontStyles.Normal);
        card.SetActive(false);
    }

    TMP_Text MakeText(string name, float size, FontStyles style)
    {
        var text = new GameObject(name).AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(card.transform, false);
        text.fontSize = size;
        text.fontStyle = style;
        text.color = Color.white;
        return text;
    }
}
