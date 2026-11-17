using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// In-game HUD and win screen, built in code to match the Figma screens 03-05 and the motion frames M2, M3 and M5.
// GameManager drives it; the board itself is world-space and is framed between TopPixels and BottomPixels.
public class GameHud : MonoBehaviour
{
    const float TopBlock = 470f;      // canvas units used by the top HUD (buttons, title, tags, counters, message)
    const float BottomBlock = 260f;   // canvas units used by the drop button
    const float ReplayWidth = 288f;   // Figma win buttons: Replay 96 px wide, Next fills the rest (x3 canvas units)

    GameManager game;
    Canvas canvas;
    RectTransform safe;
    GameObject root;
    CanvasGroup rootGroup;
    TextMeshProUGUI title, subtitle, message, movesValue, waitsValue;
    RectTransform tagRow, counters, dropRt, hintRt;
    readonly List<GameObject> tags = new List<GameObject>();
    Button drop, hint;
    int lastMoves = -1, lastWaits = -1;
    string lastMessage = "";

    GameObject win;
    Image winDim;
    RectTransform winCard, confetti;
    CanvasGroup cardGroup, actionsGroup;
    readonly List<CanvasGroup> winRows = new List<CanvasGroup>();
    TextMeshProUGUI winLevel, winTitle, winMovesValue, winWaitsValue;
    Image[] winStars;
    Transform winMovesMarkSlot, winWaitsMarkSlot;
    Button nextButton;
    bool winShown;
    int winStarCount;

    static readonly Vector2 CardRest = new Vector2(0, 40);
    // Bottom row, 984 wide: a square Hint button (168) on the left, 24 gap, Drop fills the rest (792).
    static readonly Vector2 DropRest = new Vector2(96, 63), HintRest = new Vector2(-408, 63);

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
        rootGroup = root.AddComponent<CanvasGroup>();

        // --- top bar ---
        var menuBtn = UIKit.IconButton(root.transform, "Menu", skin.iconMenu);
        UIKit.TopLeft(menuBtn.GetComponent<RectTransform>(), 24, 12, 192, 192);
        menuBtn.onClick.AddListener(() => game.HudMenuButton());
        var settingsBtn = UIKit.IconButton(root.transform, "Settings", skin.iconSettings);   // sound / music / vibration + Restart level
        UIKit.Place(settingsBtn.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -12), new Vector2(192, 192));
        settingsBtn.onClick.AddListener(() => { if (game.menu != null) game.menu.ShowSettings(true); });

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

        counters = UIKit.TopCenter(UIKit.Rect("Counters", root.transform), 228, 1000, 96);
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
        dropRt = drop.GetComponent<RectTransform>();
        UIKit.Place(dropRt, new Vector2(0.5f, 0), new Vector2(0.5f, 0), DropRest, new Vector2(792, 168));
        drop.onClick.AddListener(() => game.DropBall());

        // --- hint button (square, left): watch a rewarded ad to see where one piece goes ---
        hint = UIKit.Chunky(root.transform, "Hint", "", Theme.Navy, Theme.NavyEdge, Theme.OnAccent, 54, 15, 10);
        hintRt = hint.GetComponent<RectTransform>();
        UIKit.Place(hintRt, new Vector2(0.5f, 0), new Vector2(0.5f, 0), HintRest, new Vector2(168, 168));
        hint.onClick.AddListener(() => game.RequestHint());
        var bulb = UIKit.Picture(hintRt.Find("face"), "glyph", skin.glyphHint, 96);
        bulb.color = Theme.OnAccent;
        var badge = UIKit.Shape(hintRt, "AdBadge", Theme.Gold, 21f);
        UIKit.Place(badge.rectTransform, new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-12, -2), new Vector2(72, 42));
        UIKit.Stretch(UIKit.Text(badge.transform, "AD", skin.display, 27, Theme.Ink).rectTransform);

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
        winDim = win.AddComponent<Image>(); winDim.color = Theme.Dim;                    // also blocks taps on the board
        win.AddComponent<TapHandler>().onTap = FinishWinAnimation;                       // tap the background to skip the animation

        winCard = UIKit.Place(UIKit.Rect("Card", win.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), CardRest, new Vector2(936, 1100));
        var cardRoot = winCard;
        cardGroup = cardRoot.gameObject.AddComponent<CanvasGroup>();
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
        winTitle = UIKit.Sized(UIKit.Text(cardRoot, "Level complete!", skin.display, 78, Theme.Ink), 792, 100);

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
        actionsGroup = actions.gameObject.AddComponent<CanvasGroup>();
        var al = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
        al.spacing = 30; al.childControlWidth = true; al.childControlHeight = true; al.childForceExpandWidth = false; al.childForceExpandHeight = true;
        var replay = UIKit.Chunky(actions, "Replay", "Replay", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 54, 15, 60);
        var rle = replay.gameObject.AddComponent<LayoutElement>(); rle.preferredWidth = ReplayWidth; rle.minWidth = ReplayWidth; rle.flexibleWidth = 0;
        replay.onClick.AddListener(() => game.ResetLevel());
        nextButton = UIKit.Chunky(actions, "Next", "Next level", Theme.Orange, Theme.OrangeEdge, Theme.OnAccent, 54, 15, 60);
        var nle = nextButton.gameObject.AddComponent<LayoutElement>(); nle.flexibleWidth = 1;
        nextButton.onClick.AddListener(() => game.NextLevel());

        confetti = UIKit.Stretch(UIKit.Rect("Confetti", win.transform));                // above the card

        win.SetActive(false);
    }

    void StatRow(Transform parent, string label, out TextMeshProUGUI value, out Transform markSlot)
    {
        var skin = UIKit.Skin;
        var row = UIKit.Rect("Stat " + label, parent);
        row.sizeDelta = new Vector2(792, 120);
        winRows.Add(row.gameObject.AddComponent<CanvasGroup>());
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
        UIKit.SetVisible(hint.gameObject, visible);
        UIKit.LabelOf(drop).text = label;
    }

    // Tutorial / hint hand: a UI image on top of the HUD, its pivot on the fingertip, moved in screen coordinates.
    Image hand;
    Camera UiCam => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

    public Image Hand
    {
        get
        {
            if (hand != null) return hand;
            hand = UIKit.Picture(root.transform, "Hand", UIKit.Skin.hand, 150f);
            hand.rectTransform.pivot = new Vector2(116f / 256f, 1f - 48f / 256f);   // fingertip in Glyphs.png cell 4
            hand.gameObject.SetActive(false);
            return hand;
        }
    }

    public void HandAt(Vector2 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.transform, screen, UiCam, out var p);
        Hand.rectTransform.localPosition = p;
    }

    public Vector2 DropScreen() => RectTransformUtility.WorldToScreenPoint(UiCam, dropRt.TransformPoint(dropRt.rect.center));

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

    // Counter values; a counter bumps (M3) when its value goes up.
    public void SetCounters(int moves, int movesLimit, int waits, int waitsLimit)
    {
        movesValue.text = moves <= movesLimit ? $"{moves}/{movesLimit}" : $"<color=#{ColorUtility.ToHtmlStringRGB(Theme.Orange)}>{moves}/{movesLimit}</color>";
        waitsValue.text = waits <= waitsLimit ? $"{waits}/{waitsLimit}" : $"<color=#{ColorUtility.ToHtmlStringRGB(Theme.Orange)}>{waits}/{waitsLimit}</color>";
        if (lastMoves >= 0 && moves > lastMoves) Tween.Bump(movesValue.transform.parent, 1.15f, 0.4f);
        if (lastWaits >= 0 && waits > lastWaits) Tween.Bump(waitsValue.transform.parent, 1.15f, 0.4f);
        lastMoves = moves; lastWaits = waits;
    }

    // Status line; a new warning shakes it.
    public void SetMessage(string text, bool warn)
    {
        text ??= "";
        bool changed = text != lastMessage;
        lastMessage = text;
        message.text = text;
        message.color = warn ? Theme.Red : Theme.Muted;
        if (!changed) return;
        if (warn) Shake(message.rectTransform, 18f);
        else if (text.Length > 0) Tween.Fade(message, 0f, 1f, 0.25f, Ease.OutCubic);
    }

    static void Shake(RectTransform r, float amount)
    {
        var rest = new Vector2(0, r.anchoredPosition.y);              // centred horizontally at rest
        Tween.Run(r, "shake", 0.35f, Ease.Linear, k => r.anchoredPosition = rest + Vector2.right * Mathf.Sin(k * Mathf.PI * 6f) * amount * (1f - k),
                  0f, () => r.anchoredPosition = rest);
    }

    // Level intro (M5): the header drops in, the counters pop and the Drop button slides up.
    public void PlayIntro(bool full)
    {
        lastMoves = lastWaits = -1;
        if (!full) return;
        Tween.Fade(rootGroup, 0f, 1f, 0.25f, Ease.OutCubic);
        var tr = title.rectTransform;
        Tween.Anchored(tr, new Vector2(0, -30 + 90), new Vector2(0, -30), 0.5f, Ease.OutBack, 0.05f);
        Tween.Fade(title, 0f, 1f, 0.3f, Ease.OutCubic, 0.05f);
        Tween.Scale(counters, Vector3.one * 0.8f, Vector3.one, 0.4f, Ease.OutBack, 0.2f);
        Tween.Anchored(dropRt, new Vector2(DropRest.x, -260), DropRest, 0.5f, Ease.OutBack, 0.45f);
        Tween.Anchored(hintRt, new Vector2(HintRest.x, -260), HintRest, 0.5f, Ease.OutBack, 0.4f);
    }

    // caption: small line above the title ("LEVEL 12" or the endless run); nextLabel: text on the Next button.
    public void ShowWin(string caption, string heading, int stars, int moves, int movesLimit, int waits, int waitsLimit, string nextLabel)
    {
        var skin = UIKit.Skin;
        winLevel.text = caption;
        winTitle.text = heading;
        for (int i = 0; i < 3; i++) winStars[i].sprite = i < stars ? skin.starOn : skin.starOff;
        bool movesOk = moves <= movesLimit, waitsOk = waits <= waitsLimit;
        winMovesValue.text = $"{moves} / {movesLimit}";
        winMovesValue.color = movesOk ? Theme.Ink : Theme.Orange;
        winWaitsValue.text = $"{waits} / {waitsLimit}";
        winWaitsValue.color = waitsOk ? Theme.Ink : Theme.Orange;
        SetMark(winMovesMarkSlot, movesOk);
        SetMark(winWaitsMarkSlot, waitsOk);
        UIKit.LabelOf(nextButton).text = nextLabel;
        win.transform.SetAsLastSibling();
        if (winShown) return;
        winShown = true;
        winStarCount = stars;
        UIKit.SetVisible(win, true);
        AnimateWin(stars);
    }

    // Changes the win screen's Next button text (e.g. "Loading..." while the next endless stage is still building).
    public void SetNextLabel(string text) => UIKit.LabelOf(nextButton).text = text;

    public void HideWin()
    {
        if (!winShown && !win.activeSelf) return;
        winShown = false;
        KillWinTweens();
        foreach (Transform t in confetti) Destroy(t.gameObject);
        UIKit.SetVisible(win, false);
    }

    // ---------- win screen motion (Figma M2) ----------
    // Times follow the Figma timeline, shifted by 'Lead' so the goal pop (M1) plays first.
    const float Lead = 0.25f;

    void AnimateWin(int stars)
    {
        KillWinTweens();
        Tween.Fade(winDim, 0f, Theme.Dim.a, 0.3f, Ease.OutCubic, Lead + 0.2f);
        Tween.Fade(cardGroup, 0f, 1f, 0.2f, Ease.OutCubic, Lead + 0.3f);
        Tween.Anchored(winCard, CardRest + Vector2.down * 520f, CardRest, 0.6f, Ease.Gentle, Lead + 0.3f);
        for (int i = 0; i < 3; i++)
        {
            var s = winStars[i].transform;
            float at = Lead + 0.9f + i * 0.22f;
            Tween.Scale(s, Vector3.zero, Vector3.one, 0.55f, Ease.Bouncy, at);
            if (i < stars) Tween.Rotate(s, -35f, 0f, 0.5f, Ease.OutBack, at);
            else s.localRotation = Quaternion.identity;
        }
        for (int i = 0; i < winRows.Count; i++)
        {
            float at = Lead + 1.55f + i * 0.12f;
            Tween.Fade(winRows[i], 0f, 1f, 0.3f, Ease.OutCubic, at);
            Tween.Scale(winRows[i].transform, Vector3.one * 0.94f, Vector3.one, 0.35f, Ease.OutCubic, at);
        }
        actionsGroup.blocksRaycasts = false;                                   // taps before the buttons appear skip the animation
        Tween.After(actionsGroup, "enable", Lead + 2.0f, () => actionsGroup.blocksRaycasts = true);
        Tween.Fade(actionsGroup, 0f, 1f, 0.25f, Ease.OutCubic, Lead + 2.0f);
        Tween.Scale(actionsGroup.transform, Vector3.one * 0.9f, Vector3.one, 0.45f, Ease.OutBack, Lead + 2.0f);
        Tween.Bump(nextButton.transform, 1.06f, 0.5f, Lead + 2.6f);
        Tween.After(confetti, "burst", Lead + 0.95f, () => Confetti(stars >= 3 ? 36 : 22));
        Tween.After(this, "sfx-win", Lead + 0.25f, () => PipeAudio.Play(Sfx.Win));
        for (int i = 0; i < stars; i++)                                       // a rising ding as each earned star pops in
        {
            float pitch = 1f + i * 0.12f;
            Tween.After(this, "sfx-star" + i, Lead + 0.95f + i * 0.22f, () => PipeAudio.Play(Sfx.Star, pitch));
        }
    }

    void KillWinTweens()
    {
        Tween.Kill(winDim); Tween.Kill(cardGroup); Tween.Kill(winCard); Tween.Kill(actionsGroup); Tween.Kill(actionsGroup.transform);
        Tween.Kill(nextButton.transform); Tween.Kill(confetti);
        foreach (var s in winStars) Tween.Kill(s.transform);
        foreach (var r in winRows) { Tween.Kill(r); Tween.Kill(r.transform); }
    }

    // Tap on the dim background: jump straight to the end state.
    void FinishWinAnimation()
    {
        if (!winShown) return;
        bool confettiPending = Tween.IsRunning(confetti, "burst");
        KillWinTweens();
        winDim.color = Theme.Dim;
        cardGroup.alpha = 1f; winCard.anchoredPosition = CardRest;
        foreach (var s in winStars) { s.transform.localScale = Vector3.one; s.transform.localRotation = Quaternion.identity; }
        foreach (var r in winRows) { r.alpha = 1f; r.transform.localScale = Vector3.one; }
        actionsGroup.alpha = 1f; actionsGroup.blocksRaycasts = true; actionsGroup.transform.localScale = Vector3.one; nextButton.transform.localScale = Vector3.one;
        if (confettiPending) Confetti(winStarCount >= 3 ? 36 : 22);
    }

    static Color[] ConfettiColors => new[] { Theme.Orange, Theme.Blue, Theme.Green, Theme.Gold, UIKit.Purple };

    void Confetti(int count)
    {
        var colors = ConfettiColors;
        for (int i = 0; i < count; i++)
        {
            var img = UIKit.Shape(confetti, "bit", colors[i % colors.Length], 6);
            var r = img.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = Random.value < 0.5f ? new Vector2(21, 36) : new Vector2(27, 27);
            Vector2 p0 = new Vector2(Random.Range(-150f, 150f), CardRest.y + winCard.rect.height * 0.5f - 40f);   // from the top edge of the card
            Vector2 v = new Vector2(Random.Range(-900f, 900f), Random.Range(700f, 1500f));
            float spin = Random.Range(-720f, 720f), life = Random.Range(1.3f, 1.8f);
            var go = img.gameObject;
            Tween.Run(img, "fly", life, Ease.Linear, k =>
            {
                float t = k * life;
                r.anchoredPosition = p0 + v * t + 0.5f * new Vector2(0f, -2600f) * t * t;
                r.localRotation = Quaternion.Euler(0, 0, spin * t);
                var c = img.color; c.a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f; img.color = c;
            }, 0f, () => Destroy(go));
        }
    }

    // Screen pixels covered by the HUD at the top and bottom (including notches), so the board is framed between them.
    float UnitsToPixels => canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : Screen.width / 1080f;
    public float TopPixels => (Screen.height - SafeArea.Current.yMax) + TopBlock * UnitsToPixels;
    public float BottomPixels => SafeArea.Current.yMin + BottomBlock * UnitsToPixels;
}
