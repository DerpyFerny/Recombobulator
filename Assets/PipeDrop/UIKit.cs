using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Small toolkit that builds uGUI elements in the Figma style. Sizes are canvas units:
// the canvas is 1080 wide (portrait, width-matched), i.e. Figma px x 3.
public static class UIKit
{
    public static UISkin Skin => UISkin.Current;
    public static readonly Color Purple = new Color(0.56f, 0.36f, 0.92f);

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static RectTransform Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
        return r;
    }

    public static RectTransform Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = anchor; r.pivot = pivot;
        r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    // Figma-style placement inside a frame: x, y = top-left corner measured from the frame's top-left.
    public static RectTransform TopLeft(RectTransform r, float x, float y, float w, float h)
        => Place(r, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), new Vector2(w, h));

    public static RectTransform TopCenter(RectTransform r, float y, float w, float h)
        => Place(r, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -y), new Vector2(w, h));

    // Rounded rectangle (any radius) from the 9-sliced skin shape.
    public static Image Shape(Transform parent, string name, Color color, float radius)
    {
        var r = Rect(name, parent);
        var img = r.gameObject.AddComponent<Image>();
        img.sprite = Skin.rounded; img.type = Image.Type.Sliced; img.color = color;
        img.pixelsPerUnitMultiplier = 48f / Mathf.Max(1f, radius);
        img.raycastTarget = false;
        return img;
    }

    // Exported Figma sprite. The sheet sprites have 1/8 transparent padding on each side, so 'visible' is the drawn size.
    public static Image Picture(Transform parent, string name, Sprite s, float visible)
    {
        var r = Rect(name, parent);
        r.sizeDelta = Vector2.one * visible * 4f / 3f;
        var img = r.gameObject.AddComponent<Image>();
        img.sprite = s; img.preserveAspect = true; img.raycastTarget = false;
        return img;
    }

    public static TextMeshProUGUI Text(Transform parent, string text, TMP_FontAsset font, float size, Color color,
                                       TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var r = Rect("Text", parent);
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font; t.fontSize = size; t.color = color; t.alignment = align;
        t.enableWordWrapping = true; t.raycastTarget = false; t.richText = true;
        t.text = text;
        return t;
    }

    static void IgnoreLayout(Component c) => c.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

    // Chunky Figma button: a face over a darker edge 'depth' units below it. The face sinks while pressed.
    public static Button Chunky(Transform parent, string name, string label, Color face, Color edge, Color textColor,
                                float radius = 54f, float depth = 15f, float fontSize = 60f)
    {
        var root = Rect(name, parent);
        var edgeImg = Shape(root, "edge", edge, radius);
        Stretch(edgeImg.rectTransform);
        edgeImg.rectTransform.offsetMin = edgeImg.rectTransform.offsetMax = new Vector2(0, -depth);
        IgnoreLayout(edgeImg);
        var faceImg = Shape(root, "face", face, radius);
        Stretch(faceImg.rectTransform);
        faceImg.raycastTarget = true;
        IgnoreLayout(faceImg);
        var t = Text(faceImg.transform, label, Skin.display, fontSize, textColor);
        Stretch(t.rectTransform);
        t.rectTransform.offsetMin = new Vector2(12, 0); t.rectTransform.offsetMax = new Vector2(-12, -6);
        t.enableWordWrapping = false;
        var btn = root.gameObject.AddComponent<Button>();
        btn.targetGraphic = faceImg;
        var cb = btn.colors; cb.pressedColor = new Color(0.9f, 0.9f, 0.9f); cb.highlightedColor = Color.white; cb.selectedColor = Color.white; btn.colors = cb;
        root.gameObject.AddComponent<PressSink>().target = faceImg.rectTransform;
        root.GetComponent<PressSink>().distance = depth * 0.6f;
        return btn;
    }

    public static TextMeshProUGUI LabelOf(Button b) => b.GetComponentInChildren<TextMeshProUGUI>(true);

    // Exported Figma icon button (the sprite already has the white face and tan edge).
    public static Button IconButton(Transform parent, string name, Sprite icon)
    {
        var img = Picture(parent, name, icon, 144f);
        img.raycastTarget = true;
        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var cb = btn.colors; cb.pressedColor = new Color(0.9f, 0.9f, 0.9f); btn.colors = cb;
        var sink = img.gameObject.AddComponent<PressSink>(); sink.target = img.rectTransform; sink.distance = 9f;
        return btn;
    }

    // Horizontal pill: rounded face over a tan edge, children laid out left to right and the width fits them.
    public static RectTransform Pill(Transform parent, string name, Color face, Color edge, float height, float depth = 9f, int padL = 36, int padR = 42, float spacing = 18f)
    {
        var root = Rect(name, parent);
        root.sizeDelta = new Vector2(200, height);
        if (depth > 0f)
        {
            var e = Shape(root, "edge", edge, height / 2f);
            Stretch(e.rectTransform); e.rectTransform.offsetMin = e.rectTransform.offsetMax = new Vector2(0, -depth);
            IgnoreLayout(e);
        }
        var f = Shape(root, "face", face, height / 2f);
        Stretch(f.rectTransform); IgnoreLayout(f);
        var h = root.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.childAlignment = TextAnchor.MiddleCenter; h.spacing = spacing; h.padding = new RectOffset(padL, padR, 0, 0);
        h.childControlWidth = true; h.childControlHeight = false;
        h.childForceExpandWidth = false; h.childForceExpandHeight = false;
        var fit = root.gameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        return root;
    }

    // Child sized for a layout group.
    public static T Sized<T>(T c, float w, float h) where T : Component
    {
        var le = c.gameObject.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = w; le.minWidth = w; le.preferredHeight = h; le.minHeight = h;
        ((RectTransform)c.transform).sizeDelta = new Vector2(w, h);
        return c;
    }

    // Round status mark: green circle with a check, or a grey one with a cross.
    public static RectTransform Mark(Transform parent, bool ok, float size)
    {
        var root = Rect(ok ? "check" : "cross", parent);
        root.sizeDelta = Vector2.one * size;
        var c = Shape(root, "circle", ok ? Theme.Green : Theme.Divider, size / 2f);
        Stretch(c.rectTransform);
        Color ink = ok ? Color.white : Theme.Muted;
        float t = size * 0.13f;
        if (ok)
        {
            Bar(root, ink, new Vector2(-size * 0.12f, -size * 0.04f), size * 0.28f, t, -45f);
            Bar(root, ink, new Vector2(size * 0.08f, size * 0.03f), size * 0.5f, t, 50f);
        }
        else
        {
            Bar(root, ink, Vector2.zero, size * 0.5f, t, 45f);
            Bar(root, ink, Vector2.zero, size * 0.5f, t, -45f);
        }
        return root;
    }

    static void Bar(Transform parent, Color color, Vector2 pos, float len, float thick, float angle)
    {
        var b = Shape(parent, "bar", color, thick / 2f);
        Place(b.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(len, thick));
        b.rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
    }

    // The safe-area container under a canvas (created once). Everything that must avoid notches goes in here.
    public static RectTransform SafeRoot(Canvas canvas)
    {
        var existing = canvas.transform.Find("SafeArea");
        if (existing != null) return (RectTransform)existing;
        var r = Stretch(Rect("SafeArea", canvas.transform));
        r.gameObject.AddComponent<SafeArea>().Apply();
        return r;
    }

    public static void SetVisible(GameObject go, bool on) { if (go != null && go.activeSelf != on) go.SetActive(on); }
}

// Keeps its RectTransform inside Screen.safeArea (notches, punch-hole cameras, gesture bars).
public class SafeArea : MonoBehaviour
{
    // Tests can force a safe area (the editor sometimes reports a stale one from the last Device Simulator phone).
    public static Rect? Override;
    public static Rect Current => Override ?? Screen.safeArea;

    Rect last = Rect.zero;
    Vector2Int lastScreen;

    void Update() => Apply();

    public void Apply()
    {
        var s = Current;
        var screen = new Vector2Int(Screen.width, Screen.height);
        if (s == last && screen == lastScreen) return;
        last = s; lastScreen = screen;
        var r = (RectTransform)transform;
        r.anchorMin = new Vector2(s.xMin / Screen.width, s.yMin / Screen.height);
        r.anchorMax = new Vector2(s.xMax / Screen.width, s.yMax / Screen.height);
        r.offsetMin = r.offsetMax = Vector2.zero;
    }
}

// Pushes a button's face down while pressed, like the Figma chunky buttons (M3): a quick sink, then a springy release.
public class PressSink : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public RectTransform target;
    public float distance = 9f;
    bool down, hasRest;
    Vector2 rest;

    public void OnPointerDown(PointerEventData e)
    {
        if (down || target == null) return;
        if (!hasRest || !Tween.IsRunning(target, "anchored")) { rest = target.anchoredPosition; hasRest = true; }
        down = true;
        var sel = GetComponent<Selectable>();
        if (sel == null || sel.IsInteractable()) PipeAudio.Play(Sfx.Tap);   // every chunky / icon button clicks
        Tween.Anchored(target, target.anchoredPosition, rest + Vector2.down * distance, 0.07f, Ease.OutCubic);
    }
    public void OnPointerUp(PointerEventData e) => Release(true);
    public void OnPointerExit(PointerEventData e) => Release(true);
    void OnDisable() => Release(false);

    void Release(bool animate)
    {
        if (!down || target == null) return;
        down = false;
        if (animate && isActiveAndEnabled) Tween.Anchored(target, target.anchoredPosition, rest, 0.35f, Ease.Bouncy);
        else { Tween.Kill(target, "anchored"); target.anchoredPosition = rest; }
    }
}

// Calls an action when the background of a popup is tapped (used to skip the win animation).
public class TapHandler : MonoBehaviour, IPointerClickHandler
{
    public System.Action onTap;
    public void OnPointerClick(PointerEventData e) => onTap?.Invoke();
}

// Shrinks a fixed-size design frame so it always fits its parent (e.g. a short tablet screen).
public class FitToParent : MonoBehaviour
{
    public Vector2 designSize = new Vector2(1080, 1836);
    void LateUpdate()
    {
        var parent = transform.parent as RectTransform;
        if (parent == null) return;
        var size = parent.rect.size;
        float s = Mathf.Min(1f, Mathf.Min(size.x / designSize.x, size.y / designSize.y));
        var scale = new Vector3(s, s, 1f);
        if (transform.localScale != scale) transform.localScale = scale;
    }
}
