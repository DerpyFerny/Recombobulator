using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// In-game HUD and win screen, built in code to match the Figma screens 03-05.
// GameManager drives it; the board itself is world-space and is framed between TopPixels and BottomPixels.
public class GameHud : MonoBehaviour
{
    const float TopBlock = 470f;      // canvas units used by the top HUD (buttons, title, tags, counters, message)
    const float BottomBlock = 260f;   // canvas units used by the drop button

    GameManager game;
    Canvas canvas;
    RectTransform safe;
    GameObject root;
    TextMeshProUGUI title, subtitle, message, movesValue, waitsValue;
    RectTransform tagRow;
    readonly List<GameObject> tags = new List<GameObject>();
    Button drop;

    GameObject win;
    TextMeshProUGUI winLevel, winMovesValue, winWaitsValue;
    Image[] winStars;
    Transform winMovesMarkSlot, winWaitsMarkSlot;
    Button nextButton;

    public void Build(Canvas c, GameManager gm)
    {
        game = gm; canvas = c;
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            // Portrait phone game: keep the full 1080-unit width on every phone; tall phones just get more height.
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
        }
        safe = UIKit.SafeRoot(canvas);
        var skin = UIKit.Skin;

        root = UIKit.Stretch(UIKit.Rect("GameHud", safe)).gameObject;
        root.transform.SetAsFirstSibling();                     // menus draw on top of the HUD

        // --- top bar ---
        var menuBtn = UIKit.IconButton(root.transform, "Menu", skin.iconMenu);
        UIKit.TopLeft(menuBtn.GetComponent<RectTransform>(), 24, 12, 192, 192);
        menuBtn.onClick.AddListener(() => { if (game.menu != null) game.menu.ShowLevelSelect(); });
        var resetBtn = UIKit.IconButton(root.transform, "Reset", skin.iconReset);
        UIKit.Place(resetBtn.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -12), new Vector2(192, 192));
        resetBtn.onClick.AddListener(() => game.ResetLevel());

        title = UIKit.Text(root.transform, "Level 1", skin.display, 78, Theme.Ink);
        UIKit.TopCenter(title.rectTransform, 30, 600, 110);
        title.enableWordWrapping = false;

        subtitle = UIKit.Text(root.transform, "", skin.bodyBold, 33, Theme.Muted);
        UIKit.TopCenter(subtitle.rectTransform, 146, 800, 56);
        subtitle.characterSpacing = 4;

        tagRow = UIKit.TopCenter(UIKit.Rect("Tags", root.transform), 146, 1000, 60);
        var tagLayout = tagRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        tagLayout.childAlignment = TextAnchor.MiddleCenter; tagLayout.spacing = 15;
        tagLayout.childControlWidth = true; tagLayout.childControlHeight = false;      // use each pill's measured width
        tagLayout.childForceExpandWidth = false; tagLayout.childForceExpandHeight = false;

        var counters = UIKit.TopCenter(UIKit.Rect("Counters", root.transform), 228, 1000, 96);
        var cl = counters.gameObject.AddComponent<HorizontalLayoutGroup>();
        cl.childAlignment = TextAnchor.UpperCenter; cl.spacing = 24;
        cl.childControlWidth = true; cl.childControlHeight = false;                    // use each pill's measured width
        cl.childForceExpandWidth = false; cl.childForceExpandHeight = false;
        movesValue = Counter(counters, "MOVES", skin.iconMoves);
        waitsValue = Counter(counters, "WAITS", skin.iconWaits);

        message = UIKit.Text(root.transform, "", skin.body, 40, Theme.Muted);
        UIKit.TopCenter(message.rectTransform, 350, 960, 110);
        message.alignment = TextAlignmentOptions.Top;

        // --- drop button ---
        drop = UIKit.Chunky(root.transform, "Drop", "Drop ball", Theme.Orange, Theme.OrangeEdge, Theme.OnAccent, 54, 15, 66);
        UIKit.Place(drop.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 63), new Vector2(984, 168));
        drop.onClick.AddListener(() => game.DropBall());

        BuildWin(skin);
        root.SetActive(false);
    }

    TextMeshProUGUI Counter(Transform parent, string label, Sprite icon)
    {
        var skin = UIKit.Skin;
        var pill = UIKit.Pill(parent, label, Theme.Card, Theme.EdgeTan, 96, 9, 30, 42, 15);
        UIKit.Sized(UIKit.Picture(pill, "icon", icon, 42), 56, 56);
        var cap = UIKit.Text(pill, label, skin.bodyBold, 33, Theme.Muted);
        cap.enableWordWrapping = false; cap.characterSpacing = 4;
        cap.rectTransform.sizeDelta = new Vector2(0, 96);
        var val = UIKit.Text(pill, "0/0", skin.bodyBlack, 39, Theme.Ink);
        val.enableWordWrapping = false;
        val.rectTransform.sizeDelta = new Vector2(0, 96);
        return val;
    }

    void BuildWin(UISkin skin)
    {
        win = UIKit.Stretch(UIKit.Rect("WinScreen", canvas.transform)).gameObject;
        var dim = win.AddComponent<Image>(); dim.color = Theme.Dim;                       // also blocks taps on the board

        var cardRoot = UIKit.Place(UIKit.Rect("Card", win.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(936, 1100));
        var shadow = UIKit.Shape(cardRoot, "shadow", new Color(0.05f, 0.05f, 0.1f, 0.25f), 84);
        UIKit.Stretch(shadow.rectTransform); shadow.rectTransform.offsetMin = shadow.rectTransform.offsetMax = new Vector2(0, -36);
        shadow.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var bg = UIKit.Shape(cardRoot, "bg", Theme.Card, 84); UIKit.Stretch(bg.rectTransform);
        bg.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var v = cardRoot.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(72, 72, 78, 84); v.spacing = 42; v.childAlignment = TextAnchor.UpperCenter;
        v.childControlWidth = true; v.childControlHeight = false; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        cardRoot.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        winLevel = UIKit.Sized(UIKit.Text(cardRoot, "LEVEL 1", skin.bodyBold, 33, Theme.Muted), 792, 40);
        winLevel.characterSpacing = 4;
        UIKit.Sized(UIKit.Text(cardRoot, "Level complete!", skin.display, 78, Theme.Ink), 792, 100);

        var starRow = UIKit.Rect("Stars", cardRoot);
        UIKit.Sized(starRow, 792, 270);
        var sl = starRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        sl.childAlignment = TextAnchor.LowerCenter; sl.spacing = 0;
        sl.childControlWidth = false; sl.childControlHeight = false; sl.childForceExpandWidth = false; sl.childForceExpandHeight = false;
        winStars = new Image[3];
        float[] sizes = { 156, 198, 156 };
        for (int i = 0; i < 3; i++) winStars[i] = UIKit.Picture(starRow, "Star" + i, skin.starOn, sizes[i]);

        var stats = UIKit.Rect("Stats", cardRoot);
        UIKit.Sized(stats, 792, 3 * 120 + 2 * 24);
        var vl = stats.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 24; vl.childControlWidth = true; vl.childControlHeight = false; vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        StatRow(stats, "Reached the goal", out _, out _);
        StatRow(stats, "Moves", out winMovesValue, out winMovesMarkSlot);
        StatRow(stats, "No waiting", out winWaitsValue, out winWaitsMarkSlot);

        var actions = UIKit.Rect("Actions", cardRoot);
        UIKit.Sized(actions, 792, 168);
        var al = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
        al.spacing = 30; al.childControlWidth = true; al.childControlHeight = true; al.childForceExpandWidth = false; al.childForceExpandHeight = true;
        var replay = UIKit.Chunky(actions, "Replay", "Replay", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 54, 15, 60);
        replay.gameObject.AddComponent<LayoutElement>().preferredWidth = 300;
        replay.onClick.AddListener(() => game.ResetLevel());
        nextButton = UIKit.Chunky(actions, "Next", "Next level", Theme.Orange, Theme.OrangeEdge, Theme.OnAccent, 54, 15, 60);
        var nle = nextButton.gameObject.AddComponent<LayoutElement>(); nle.flexibleWidth = 1;
        nextButton.onClick.AddListener(() => game.NextLevel());

        win.SetActive(false);
    }

    void StatRow(Transform parent, string label, out TextMeshProUGUI value, out Transform markSlot)
    {
        var skin = UIKit.Skin;
        var row = UIKit.Rect("Stat " + label, parent);
        row.sizeDelta = new Vector2(792, 120);
        var bg = UIKit.Shape(row, "bg", Theme.Canvas, 36); UIKit.Stretch(bg.rectTransform);
        bg.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(36, 30, 0, 0); h.spacing = 24; h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true; h.childControlHeight = false; h.childForceExpandWidth = false; h.childForceExpandHeight = false;
        var l = UIKit.Text(row, label, skin.body, 42, Theme.Ink, TextAlignmentOptions.MidlineLeft);
        l.rectTransform.sizeDelta = new Vector2(0, 120);
        l.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
        value = UIKit.Text(row, "", skin.bodyBlack, 39, Theme.Ink, TextAlignmentOptions.MidlineRight);
        value.enableWordWrapping = false; value.rectTransform.sizeDelta = new Vector2(0, 120);
        var slot = UIKit.Rect("mark", row);
        UIKit.Sized(slot, 66, 66);
        markSlot = slot;
        UIKit.Mark(slot, true, 66);
    }

    static void SetMark(Transform slot, bool ok)
    {
        foreach (Transform t in slot) Destroy(t.gameObject);
        UIKit.Mark(slot, ok, 66);
    }

    // ---------- API used by GameManager ----------
    public void SetVisible(bool on) => UIKit.SetVisible(root, on);

    public void SetDrop(string label, bool visible)
    {
        UIKit.SetVisible(drop.gameObject, visible);
        UIKit.LabelOf(drop).text = label;
    }

    public void SetTitle(string text, string sub, List<string> tagTexts)
    {
        title.text = text;
        foreach (var t in tags) Destroy(t);
        tags.Clear();
        bool hasTags = tagTexts != null && tagTexts.Count > 0;
        subtitle.gameObject.SetActive(!hasTags);
        subtitle.text = sub;
        if (!hasTags) return;
        foreach (var label in tagTexts)
        {
            var pill = UIKit.Pill(tagRow, label, TagColor(label), Color.clear, 60, 0, 27, 27, 0);
            var t = UIKit.Text(pill, label, UIKit.Skin.bodyBlack, 30, Theme.OnAccent);
            t.enableWordWrapping = false; t.characterSpacing = 3; t.rectTransform.sizeDelta = new Vector2(0, 60);
            tags.Add(pill.gameObject);
        }
    }

    static Color TagColor(string label)
    {
        if (label.Contains("REUSE")) return Theme.Orange;
        if (label.Contains("GAP")) return Theme.Green;
        if (label.Contains("LIFT")) return UIKit.Purple;
        return Theme.Navy;
    }

    public void SetCounters(int moves, int movesLimit, int waits, int waitsLimit)
    {
        movesValue.text = moves <= movesLimit ? $"{moves}/{movesLimit}" : $"<color=#{ColorUtility.ToHtmlStringRGB(Theme.Orange)}>{moves}/{movesLimit}</color>";
        waitsValue.text = waits <= waitsLimit ? $"{waits}/{waitsLimit}" : $"<color=#{ColorUtility.ToHtmlStringRGB(Theme.Orange)}>{waits}/{waitsLimit}</color>";
    }

    public void SetMessage(string text, bool warn)
    {
        message.text = text ?? "";
        message.color = warn ? Theme.Red : Theme.Muted;
    }

    public void ShowWin(int level, int stars, int moves, int movesLimit, int waits, int waitsLimit, bool lastLevel)
    {
        var skin = UIKit.Skin;
        winLevel.text = "LEVEL " + level;
        for (int i = 0; i < 3; i++) winStars[i].sprite = i < stars ? skin.starOn : skin.starOff;
        bool movesOk = moves <= movesLimit, waitsOk = waits <= waitsLimit;
        winMovesValue.text = $"{moves} / {movesLimit}";
        winMovesValue.color = movesOk ? Theme.Ink : Theme.Orange;
        winWaitsValue.text = $"{waits} / {waitsLimit}";
        winWaitsValue.color = waitsOk ? Theme.Ink : Theme.Orange;
        SetMark(winMovesMarkSlot, movesOk);
        SetMark(winWaitsMarkSlot, waitsOk);
        UIKit.LabelOf(nextButton).text = lastLevel ? "All levels" : "Next level";
        win.transform.SetAsLastSibling();
        UIKit.SetVisible(win, true);
    }

    public void HideWin() => UIKit.SetVisible(win, false);

    // Screen pixels covered by the HUD at the top and bottom (including notches), so the board is framed between them.
    float UnitsToPixels => canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : Screen.width / 1080f;
    public float TopPixels => (Screen.height - SafeArea.Current.yMax) + TopBlock * UnitsToPixels;
    public float BottomPixels => SafeArea.Current.yMin + BottomBlock * UnitsToPixels;
}
