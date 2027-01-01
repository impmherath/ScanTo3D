using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

// Takes a photo, asks the trained model which character it is,
// then shows that character's 3D model and description.
public class CharacterScanner : MonoBehaviour
{
    [Serializable]
    public class Character
    {
        public string label;                       // same as the training folder name, e.g. stitch
        public GameObject model;                   // the 3D model
        public string title;
        [TextArea(3, 8)] public string description;
        public List<InfoPage> pages = new List<InfoPage>();   // the tabs on the big card
        [Range(0.03f, 1f)] public float height = 0.15f;   // height in metres
        public Vector3 rotation;                   // only if the model faces the wrong way
    }

    public ARRaycastManager raycastManager;
    public Camera arCamera;
    public GameObject uiRoot;
    public GameObject scanButton;
    public GameObject closeButton;
    public ScanFrame scanFrame;
    public GameObject infoButton;
    // the Canvas with the SCAN button
    [Range(0.5f, 1f)] public float minConfidence = 0.8f;
    public List<Character> characters = new List<Character>();

    Transform current;
    bool busy;
    InfoCard infoCard;
    Character shown;
    GameObject card;
    TMP_Text titleText, descriptionText;

        void Awake()
    {
        MakeCard();
        card.transform.parent.GetComponent<Canvas>().sortingOrder = -1;   // keep the buttons on top of the card
        ShowButtons(false);
    }

    // Connect this to the X button
    public void OnCloseButton()
    {
        if (busy) return;
        if (infoCard && infoCard.IsOpen) { OnInfoButton(); return; }   // X closes the card first
        if (current) Destroy(current.gameObject);
        card.SetActive(false);
        ShowButtons(false);
    }

    // Before a scan: SCAN. After a scan: X.
    void ShowButtons(bool resultShown)
    {
        if (scanButton) scanButton.SetActive(!resultShown);
        if (closeButton) closeButton.SetActive(resultShown);
        if (infoButton) infoButton.SetActive(resultShown && current);
        if (scanFrame && resultShown) scanFrame.Hide();
        if (scanFrame && !resultShown) scanFrame.ShowReady();
    }
    void OnEnable() => EnhancedTouchSupport.Enable();
    void OnDisable() => EnhancedTouchSupport.Disable();
    
    // Connect this to the INFO button: open the card, or close it again
    public void OnInfoButton()
    {
                CornerView view = current ? current.GetComponent<CornerView>() : null;
        if (!view) return;   // the model is still jumping
        if (!infoCard) infoCard = new GameObject("InfoCard").AddComponent<InfoCard>();

        bool open = !infoCard.IsOpen;
        if (open) infoCard.Open(shown.title, shown.pages);
        else infoCard.Close();
        view.Show(open);
        infoButton.GetComponentInChildren<TMP_Text>().text = open ? "CLOSE" : "INFO";
    }

    // Connect this to the SCAN button
    public void OnScanButton()
    {
        if (!busy) StartCoroutine(Scan());
    }

    IEnumerator Scan()
    {
        busy = true;
        if (current) Destroy(current.gameObject);
        card.SetActive(false);

        // 1. Take a photo without the button in it
        if (uiRoot) uiRoot.SetActive(false);
        yield return null;
        yield return new WaitForEndOfFrame();
        Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
        FindPlace(out Vector3 position, out Quaternion facing);
        if (uiRoot) uiRoot.SetActive(true);
        if (scanButton) scanButton.SetActive(false);
        if (scanFrame) scanFrame.ShowScanning();
        yield return new WaitForSeconds(0.8f);   // time to see the scanning line

        // 2. Ask the model who it is
        bool ok = Classify(screen, out string label, out float confidence);
        Destroy(screen);
        Debug.Log($"CharacterScanner: {label} {confidence:P0}");

        // 3. Show the result
        Character found = ok && confidence >= minConfidence ? characters.Find(c => c.label == label) : null;
        if (!ok) ShowCard("Scan did not work", "The character model could not be used on this device.");
        else if (found == null || !found.model) ShowCard("Not found", "I do not know this picture. Move closer and try again.");
        else
        {
            current = PlaceModel(found, position, facing);
            StartCoroutine(PopUp(current));
            shown = found;
            ShowCard(found.title, found.description);
        }
        busy = false;
    }

    // ---------- Asking the trained model ----------

#if UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")]
    static extern int ScanTo3D_Classify(string modelPath, byte[] rgba, int width, int height,
                                        [Out] byte[] outLabel, int labelSize, out float outConfidence);
#endif

    static bool Classify(Texture2D screen, out string label, out float confidence)
    {
        label = "";
        confidence = 0f;
#if UNITY_IOS && !UNITY_EDITOR
        // The centre square of the screen, top row first
        int side = Mathf.Min(screen.width, screen.height);
        int left = (screen.width - side) / 2, bottom = (screen.height - side) / 2;
        Color32[] pixels = screen.GetPixels32();
        var rgba = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            Color32 c = pixels[(bottom + side - 1 - y) * screen.width + left + x];
            int k = (y * side + x) * 4;
            rgba[k] = c.r; rgba[k + 1] = c.g; rgba[k + 2] = c.b; rgba[k + 3] = 255;
        }

        var name = new byte[64];
        string path = Path.Combine(Application.streamingAssetsPath, "CharacterClassifier.mlmodel");
        if (ScanTo3D_Classify(path, rgba, side, side, name, name.Length, out confidence) != 1) return false;
        label = Encoding.UTF8.GetString(name, 0, Mathf.Max(0, Array.IndexOf(name, (byte)0)));
        return true;
#else
        return false;   // works only on the iPhone
#endif
    }

    // ---------- Placing the 3D model ----------

    // On the table or wall in the middle of the screen. If none is found: half a metre in front.
    void FindPlace(out Vector3 position, out Quaternion facing)
    {
        Transform cam = arCamera.transform;
        position = cam.position + cam.forward * 0.5f;
        var hits = new List<ARRaycastHit>();
        var centre = new Vector2(Screen.width / 2f, Screen.height / 2f);
        if (raycastManager.Raycast(centre, hits, TrackableType.PlaneWithinPolygon) && hits[0].distance < 2f)
            position = hits[0].pose.position;

        Vector3 toUser = Vector3.ProjectOnPlane(cam.position - position, Vector3.up);
        if (toUser.magnitude < 0.05f) toUser = Vector3.ProjectOnPlane(-cam.up, Vector3.up);   // looking straight down
        facing = Quaternion.LookRotation(toUser.normalized, Vector3.up);
    }

    static Transform PlaceModel(Character character, Vector3 position, Quaternion facing)
    {
        Transform holder = new GameObject(character.label + " 3D").transform;
        GameObject model = Instantiate(character.model, holder);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(character.rotation) * model.transform.localRotation;

        // Make it the right height, with its feet on the ground
        Renderer[] parts = model.GetComponentsInChildren<Renderer>();
        if (parts.Length > 0)
        {
            Bounds bounds = parts[0].bounds;
            foreach (Renderer part in parts) bounds.Encapsulate(part.bounds);
            float scale = character.height / Mathf.Max(bounds.size.y, 0.0001f);
            model.transform.localScale *= scale;
            model.transform.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
        }

        holder.SetPositionAndRotation(position, facing);
        return holder;
    }
    
    // The model jumps up from the ground, the phone vibrates and the animation starts.
    IEnumerator PopUp(Transform model)
    {
#if UNITY_IOS && !UNITY_EDITOR
        Handheld.Vibrate();
#endif
        Animation animation = model.GetComponentInChildren<Animation>();
        if (animation)
        {
            foreach (AnimationState state in animation)
            {
                state.wrapMode = WrapMode.Loop;   // play again and again
                animation.Play(state.name);
                break;
            }
        }

        Vector3 ground = model.position;
        float t = 0f;
        while (t < 1f && model)
        {
            float b = t - 1f;
            float size = 1f + 2.7f * b * b * b + 1.7f * b * b;   // grows a little too big, then settles
            model.localScale = Vector3.one * Mathf.Max(size, 0.001f);
            model.position = ground + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.06f);
            yield return null;
            t += Mathf.Min(Time.deltaTime, 0.03f) / 0.9f;        // takes 0.9 seconds
        }
        if (model)
        {
            model.localScale = Vector3.one;
            model.position = ground;
            model.gameObject.AddComponent<CornerView>().Setup(arCamera);
        }
    }

    // One finger turns the model. Two fingers make it bigger or smaller.
    void Update()
    {
        if (!current) return;
        var touches = Touch.activeTouches;
        if (infoCard && infoCard.IsOpen && (touches.Count > 1 || touches.Count == 1 && touches[0].startScreenPosition.y < Screen.height * 0.66f)) return;   // this finger is on the card
        if (touches.Count == 1)
        {
            current.Rotate(Vector3.up, -touches[0].delta.x * 0.3f, Space.World);
        }
        else if (touches.Count >= 2)
        {
            Vector2 a = touches[0].screenPosition, b = touches[1].screenPosition;
            float before = Vector2.Distance(a - touches[0].delta, b - touches[1].delta);
            if (before > 1f)
                current.localScale = Vector3.one * Mathf.Clamp(current.localScale.x * Vector2.Distance(a, b) / before, 0.2f, 5f);
        }
    }

    // ---------- Description card at the top of the screen ----------

    void ShowCard(string title, string description)
    {
        titleText.text = title;
        descriptionText.text = description;
        card.SetActive(!current);// 3D model shown: wait for the INFObutton
        ShowButtons(true);
    }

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
        rect.anchoredPosition = new Vector2(0f, 330f);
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
