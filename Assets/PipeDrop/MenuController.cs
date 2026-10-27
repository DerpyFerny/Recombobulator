using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Main menu, level selector and settings, built in code to match the Figma screens 01-02.
// Put this on the GameManager object. Everything sits inside the safe area of the scene's canvas.
public class MenuController : MonoBehaviour
{
    [Tooltip("Testing mode: every level is open so you can walk the whole difficulty curve. Turn off to unlock levels one at a time.")]
    public bool unlockAllLevels = true;

    GameManager game;
    Canvas canvas;
    RectTransform safe;
    GameObject mainPanel, levelPanel, settingsPanel;
    RectTransform listContent;
    ScrollRect scroll;
    TextMeshProUGUI mainStars, levelStars, continueText, unlockLabel;
    RectTransform hero, settingsCard;
    Vector2 heroRest;

    // Level select chapters: (first, last, title)
    static readonly (int a, int b, string title)[] Chapters =
    {
        (1, 3, "3×3 board"), (4, 8, "4×4 board"), (9, 14, "5×5 board"), (15, 19, "6×6 board"),
        (20, 24, "Short on pipe"), (25, 29, "Plates & gates"), (30, 35, "Gaps & boosters"),
        (36, 39, "7×7 board"), (40, 45, "Lifts"), (46, 50, "Final stretch")
    };

    void Start()
    {
        game = GetComponent<GameManager>();
        game.menu = this;
        canvas = FindObjectOfType<Canvas>();
        safe = UIKit.SafeRoot(canvas);
        BuildMain();
        BuildLevelSelect();
        BuildSettings();
        levelPanel.SetActive(false);                            // the main menu fades in on launch
        ShowMain();
    }

    void Update()
    {
        if (hero != null && mainPanel.activeSelf)               // the hero board floats gently on the main menu
        {
            float t = Time.unscaledTime;
            hero.anchoredPosition = heroRest + Vector2.up * Mathf.Sin(t * Mathf.PI * 2f / 3.2f) * 14f;
            hero.localRotation = Quaternion.Euler(0, 0, 6f + Mathf.Sin(t * Mathf.PI * 2f / 4.4f) * 1.2f);
        }
        if (!Input.GetKeyDown(KeyCode.Escape)) return;          // Android back button
        if (settingsPanel.activeSelf) settingsPanel.SetActive(false);
        else if (levelPanel.activeSelf) ShowMain();
        else if (!mainPanel.activeSelf) ShowLevelSelect();
    }

    // ---------- navigation ----------
    public void ShowMain()
    {
        game.EnterMenu();
        settingsPanel.SetActive(false);
        Show(mainPanel);
        mainStars.text = $"{PipeProgress.TotalStars()} / {LevelCurve.LevelCount * 3}";
        continueText.text = $"Continue from level {PipeProgress.LastLevel}";
    }

    public void ShowLevelSelect()
    {
        game.EnterMenu();
        settingsPanel.SetActive(false);
        bool fromMain = mainPanel.activeSelf;
        Show(levelPanel);
        RebuildList();
        int gi = 0;                                                 // chapter groups settle in one after another
        foreach (Transform g in listContent)
        {
            if (!g.gameObject.activeSelf) continue;
            var cg = g.GetComponent<CanvasGroup>(); if (cg == null) cg = g.gameObject.AddComponent<CanvasGroup>();
            float at = (fromMain ? 0.18f : 0.08f) + Mathf.Min(gi++, 6) * 0.06f;
            Tween.Fade(cg, 0f, 1f, 0.3f, Ease.OutCubic, at);
            Tween.Scale(g, Vector3.one * 0.96f, Vector3.one, 0.4f, Ease.OutBack, at);
        }
        Canvas.ForceUpdateCanvases();
        float total = listContent.rect.height, view = scroll.viewport.rect.height;
        var target = listContent.Find("Level " + CurrentLevel()) as RectTransform;
        if (target != null && total > view)
        {
            float y = -target.parent.localPosition.y - target.localPosition.y - view * 0.4f;   // put the current level a little above the middle
            scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(y / (total - view));
        }
    }

    void PlayLevel(int level)
    {
        if (!PipeProgress.Unlocked(level, unlockAllLevels)) return;
        settingsPanel.SetActive(false);
        Show(null);                                                 // the menu zooms away and the level intro plays underneath
        PipeProgress.LastLevel = level;
        game.StartLevelNumber(level);
    }

    // ---------- screen transitions (Figma M5) ----------
    static CanvasGroup Group(GameObject go)
    {
        var g = go.GetComponent<CanvasGroup>();
        return g != null ? g : go.AddComponent<CanvasGroup>();
    }

    // main -> levels slides left, levels -> main slides right, game -> menu fades in, menu -> game zooms out (1.12) and fades.
    void Show(GameObject target)
    {
        GameObject prev = null;
        foreach (var p in new[] { mainPanel, levelPanel })
            if (p != target && p.activeSelf) prev = p;
        Tween.Kill(this, "panel");
        foreach (var p in new[] { mainPanel, levelPanel })
        {
            var r = (RectTransform)p.transform;
            r.anchoredPosition = Vector2.zero; r.localScale = Vector3.one;
            var g = Group(p); g.alpha = 1f; g.blocksRaycasts = true;
            if (p != target && p != prev) p.SetActive(false);
        }
        if (target != null) { target.SetActive(true); target.transform.SetAsLastSibling(); }

        if (target == null)
        {
            if (prev == null) return;
            var pr = (RectTransform)prev.transform; var pg = Group(prev);
            pg.blocksRaycasts = false;
            Tween.Run(this, "panel", 0.4f, Ease.OutCubic, k => { pr.localScale = Vector3.one * Mathf.Lerp(1f, 1.12f, k); pg.alpha = 1f - k; },
                      0f, () => { prev.SetActive(false); pr.localScale = Vector3.one; pg.alpha = 1f; pg.blocksRaycasts = true; });
            return;
        }
        var tr = (RectTransform)target.transform; var tg = Group(target);
        if (prev == null)
        {
            Tween.Run(this, "panel", 0.3f, Ease.OutCubic, k => { tg.alpha = k; tr.localScale = Vector3.one * Mathf.Lerp(1.04f, 1f, k); });
            return;
        }
        float dir = target == levelPanel ? 1f : -1f;              // levels come in from the right, main from the left
        float w = safe.rect.width;
        var from = (RectTransform)prev.transform; var fg = Group(prev);
        fg.blocksRaycasts = false;
        Tween.Run(this, "panel", 0.45f, Ease.InOutCubic, k =>
        {
            tr.anchoredPosition = new Vector2(Mathf.Lerp(dir * w, 0f, k), 0f);
            from.anchoredPosition = new Vector2(Mathf.Lerp(0f, -dir * w * 0.35f, k), 0f);
        }, 0f, () => { prev.SetActive(false); from.anchoredPosition = Vector2.zero; fg.blocksRaycasts = true; });
    }

    void ShowSettings()
    {
        settingsPanel.SetActive(true); settingsPanel.transform.SetAsLastSibling();
        Tween.Fade(Group(settingsPanel), 0f, 1f, 0.2f, Ease.OutCubic);
        Tween.Scale(settingsCard, Vector3.one * 0.9f, Vector3.one, 0.35f, Ease.OutBack);
    }

    // The level the player should do next: the first one without stars.
    static int CurrentLevel()
    {
        for (int i = 1; i <= LevelCurve.LevelCount; i++) if (PipeProgress.Stars(i) == 0) return i;
        return LevelCurve.LevelCount;
    }

    // ---------- main menu (Figma 01) ----------
    void BuildMain()
    {
        var skin = UIKit.Skin;
        var panel = UIKit.Stretch(UIKit.Rect("MainMenu", safe));
        mainPanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>(); bg.color = Theme.Canvas;

        // the design frame (Figma 360x612 below the status bar, x3), centred and shrunk if the screen is short
        var frame = UIKit.Place(UIKit.Rect("Frame", panel), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1080, 1836));
        frame.gameObject.AddComponent<FitToParent>();

        var settings = UIKit.IconButton(panel, "Settings", skin.iconSettings);          // pinned to the safe-area corner
        UIKit.Place(settings.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -12), new Vector2(192, 192));
        settings.onClick.AddListener(ShowSettings);

        BuildHero(frame);

        var logo = UIKit.Text(frame, $"PIPE <color=#{ColorUtility.ToHtmlStringRGB(Theme.Orange)}>DROP</color>", skin.display, 162, Theme.Ink);
        UIKit.TopLeft(logo.rectTransform, 0, 860, 1080, 200); logo.enableWordWrapping = false;
        var tag = UIKit.Text(frame, "Build the pipes. Drop the ball.", skin.body, 42, Theme.Muted);
        UIKit.TopLeft(tag.rectTransform, 0, 1062, 1080, 60);

        var play = UIKit.Chunky(frame, "Play", "Play", Theme.Orange, Theme.OrangeEdge, Theme.OnAccent, 54, 15, 66);
        UIKit.TopLeft(play.GetComponent<RectTransform>(), 120, 1200, 840, 180);
        play.onClick.AddListener(() => PlayLevel(PipeProgress.LastLevel));
        continueText = UIKit.Text(frame, "", skin.bodyBold, 33, Theme.Muted);
        UIKit.TopLeft(continueText.rectTransform, 0, 1416, 1080, 50);

        var levels = UIKit.Chunky(frame, "Levels", "Levels", Theme.Navy, Theme.NavyEdge, Theme.OnAccent, 54, 15, 60);
        UIKit.TopLeft(levels.GetComponent<RectTransform>(), 120, 1494, 840, 168);
        levels.onClick.AddListener(ShowLevelSelect);

        var pill = StarPill(frame, out mainStars);
        UIKit.Place(pill, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -1716), new Vector2(300, 96));
    }

    // The tilted mini board from the Figma main menu: a solved 3x3 level with the ball rolling through it.
    void BuildHero(RectTransform frame)
    {
        var skin = UIKit.Skin;
        hero = UIKit.Place(UIKit.Rect("Hero", frame), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -504), new Vector2(648, 648));
        heroRest = hero.anchoredPosition;
        hero.localRotation = Quaternion.Euler(0, 0, 6);
        var board = UIKit.Shape(hero, "board", Theme.Board, 66); UIKit.Stretch(board.rectTransform);
        const float pitch = 196f, pad = 30f, tile = 182f;
        var cells = new System.Collections.Generic.Dictionary<Vector2Int, (Sprite s, int k)>
        {
            { new Vector2Int(0, 0), (skin.ballTileOrange, 0) }, { new Vector2Int(1, 0), (skin.rock, 0) }, { new Vector2Int(2, 0), (skin.slot, 0) },
            { new Vector2Int(0, 1), (skin.corner, 0) }, { new Vector2Int(1, 1), (skin.straight, 1) }, { new Vector2Int(2, 1), (skin.corner, 2) },
            { new Vector2Int(0, 2), (skin.slot, 0) }, { new Vector2Int(1, 2), (skin.rock, 0) }, { new Vector2Int(2, 2), (skin.goalOrange, 0) },
        };
        Vector2 Center(int c, int r) => new Vector2(pad + (c + 0.5f) * pitch - 324f, 324f - pad - (r + 0.5f) * pitch);
        foreach (var kv in cells)
        {
            var img = UIKit.Picture(hero, "cell", kv.Value.s, tile);
            img.rectTransform.anchoredPosition = Center(kv.Key.x, kv.Key.y);
            img.rectTransform.localRotation = Quaternion.Euler(0, 0, -90 * kv.Value.k);
        }
        var mid = Center(1, 1);
        float[] alphas = { 0.2f, 0.35f, 0.55f };
        for (int i = 0; i < 3; i++)
        {
            var t = UIKit.Shape(hero, "trail", new Color(Theme.Orange.r, Theme.Orange.g, Theme.Orange.b, alphas[i]), 21);
            t.rectTransform.sizeDelta = new Vector2(42, 42);
            t.rectTransform.anchoredPosition = mid + new Vector2((-0.62f + i * 0.2f) * pitch, 0);
        }
        var ball = UIKit.Picture(hero, "ball", skin.ballOrange, 51);
        ball.rectTransform.anchoredPosition = mid;
    }

    RectTransform StarPill(Transform parent, out TextMeshProUGUI value)
    {
        var pill = UIKit.Pill(parent, "Stars", Theme.Card, Theme.EdgeTan, 96, 9, 30, 42, 18);
        UIKit.Sized(UIKit.Picture(pill, "star", UIKit.Skin.starOn, 54), 72, 72);
        value = UIKit.Text(pill, "0", UIKit.Skin.bodyBlack, 39, Theme.Ink);
        value.enableWordWrapping = false; value.rectTransform.sizeDelta = new Vector2(0, 96);
        return pill;
    }

    // ---------- level select (Figma 02) ----------
    void BuildLevelSelect()
    {
        var skin = UIKit.Skin;
        var panel = UIKit.Stretch(UIKit.Rect("LevelSelect", safe));
        levelPanel = panel.gameObject;
        var bg = panel.gameObject.AddComponent<Image>(); bg.color = Theme.Canvas;

        var back = UIKit.IconButton(panel, "Back", skin.iconBack);
        UIKit.TopLeft(back.GetComponent<RectTransform>(), 24, 12, 192, 192);
        back.onClick.AddListener(ShowMain);
        var title = UIKit.Text(panel, "Levels", skin.display, 78, Theme.Ink);
        UIKit.TopCenter(title.rectTransform, 36, 600, 110);
        var pill = StarPill(panel, out levelStars);
        UIKit.Place(pill, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -54), new Vector2(240, 90));

        var scrollRt = UIKit.Rect("Scroll", panel);
        scrollRt.anchorMin = Vector2.zero; scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(48, 0); scrollRt.offsetMax = new Vector2(-48, -228);
        scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
        var viewport = UIKit.Stretch(UIKit.Rect("Viewport", scrollRt));
        viewport.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);     // catches swipes
        viewport.gameObject.AddComponent<RectMask2D>();
        listContent = UIKit.Rect("Content", viewport);
        listContent.anchorMin = new Vector2(0, 1); listContent.anchorMax = new Vector2(1, 1); listContent.pivot = new Vector2(0.5f, 1);
        listContent.anchoredPosition = Vector2.zero; listContent.sizeDelta = Vector2.zero;
        var v = listContent.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 54; v.padding = new RectOffset(0, 0, 12, 160);
        v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        listContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport; scroll.content = listContent;
        scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Elastic; scroll.scrollSensitivity = 40;

        // fade at the bottom to hint that the list scrolls
        var fade = UIKit.Rect("Fade", panel);
        UIKit.Place(fade, new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(1080, 220));
        fade.anchorMin = new Vector2(0, 0); fade.anchorMax = new Vector2(1, 0); fade.sizeDelta = new Vector2(0, 220);
        var fimg = fade.gameObject.AddComponent<RawImage>();
        var tex = new Texture2D(1, 8) { wrapMode = TextureWrapMode.Clamp };
        for (int i = 0; i < 8; i++) tex.SetPixel(0, i, new Color(Theme.Canvas.r, Theme.Canvas.g, Theme.Canvas.b, 1f - i / 7f));
        tex.Apply();
        fimg.texture = tex; fimg.raycastTarget = false;
    }

    void RebuildList()
    {
        foreach (Transform t in listContent) { t.gameObject.SetActive(false); Destroy(t.gameObject); }
        var skin = UIKit.Skin;
        int current = CurrentLevel();
        foreach (var ch in Chapters)
        {
            var group = UIKit.Rect(ch.title, listContent);
            var gv = group.gameObject.AddComponent<VerticalLayoutGroup>();
            gv.spacing = 30; gv.childControlWidth = true; gv.childControlHeight = true; gv.childForceExpandWidth = true; gv.childForceExpandHeight = false;

            var head = UIKit.Rect("Header", group);
            var hl = head.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = false; hl.childAlignment = TextAnchor.LowerLeft;
            head.gameObject.AddComponent<LayoutElement>().preferredHeight = 66;
            var h1 = UIKit.Text(head, ch.title, skin.heading, 54, Theme.Ink, TextAlignmentOptions.BottomLeft);
            h1.enableWordWrapping = false;
            h1.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            var h2 = UIKit.Text(head, $"LEVELS {ch.a}–{ch.b}", skin.bodyBold, 33, Theme.Muted, TextAlignmentOptions.BottomRight);
            h2.enableWordWrapping = false; h2.characterSpacing = 4;
            var h2le = h2.gameObject.AddComponent<LayoutElement>(); h2le.preferredWidth = 360; h2le.minWidth = 360;

            var grid = UIKit.Rect("Grid", group);
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(174, 198); gl.spacing = new Vector2(28.5f, 48);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 5;
            gl.childAlignment = TextAnchor.UpperLeft; gl.padding = new RectOffset(0, 0, 12, 12);
            for (int lvl = ch.a; lvl <= ch.b; lvl++) LevelCell(grid, lvl, current);
        }
        levelStars.text = PipeProgress.TotalStars().ToString();
    }

    // One cell in the Figma LevelCell style: Done (white + stars), Current (orange, white ring), Locked (beige + lock).
    void LevelCell(Transform parent, int level, int current)
    {
        var skin = UIKit.Skin;
        bool open = PipeProgress.Unlocked(level, unlockAllLevels);
        bool isCurrent = open && level == current;
        bool two = LevelCurve.TwoBalls(level);
        int stars = PipeProgress.Stars(level);

        var cell = UIKit.Rect("Level " + level, parent);
        if (open)
        {
            var edge = UIKit.Shape(cell, "edge", isCurrent ? Theme.OrangeEdge : Theme.EdgeTan, 48);
            UIKit.Stretch(edge.rectTransform); edge.rectTransform.offsetMin = edge.rectTransform.offsetMax = new Vector2(0, -12);
        }
        Image face;
        if (isCurrent)
        {
            var ring = UIKit.Shape(cell, "ring", Color.white, 48); UIKit.Stretch(ring.rectTransform);
            face = UIKit.Shape(cell, "face", Theme.Orange, 40); UIKit.Stretch(face.rectTransform);
            face.rectTransform.offsetMin = new Vector2(9, 9); face.rectTransform.offsetMax = new Vector2(-9, -9);
        }
        else
        {
            face = UIKit.Shape(cell, "face", open ? Theme.Card : Theme.Slot, 48); UIKit.Stretch(face.rectTransform);
        }
        face.raycastTarget = true;

        if (open)
        {
            var num = UIKit.Text(cell, level.ToString(), skin.display, 66, isCurrent ? Theme.OnAccent : Theme.Ink);
            UIKit.Place(num.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(174, 100));
            num.enableWordWrapping = false;
            for (int i = 0; i < 3; i++)
            {
                var st = UIKit.Picture(cell, "star", i < stars ? skin.starOn : skin.starOff, 39);
                UIKit.Place(st.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 42, 42), st.rectTransform.sizeDelta);
                if (isCurrent) st.color = new Color(1, 1, 1, 0.55f);
            }
        }
        else
        {
            var lockImg = UIKit.Picture(cell, "lock", skin.iconLock, 60);
            UIKit.Place(lockImg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, lockImg.rectTransform.sizeDelta);
        }
        if (two)
        {
            for (int i = 0; i < 2; i++)
            {
                var ringDot = UIKit.Shape(cell, "dot-ring", Theme.Card, 18);
                UIKit.Place(ringDot.rectTransform, new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-36 + i * 21, 3), new Vector2(36, 36));
                var dot = UIKit.Shape(cell, "dot", i == 0 ? Theme.Orange : Theme.Blue, 15);
                UIKit.Place(dot.rectTransform, new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-36 + i * 21, 3), new Vector2(30, 30));
            }
        }
        var btn = cell.gameObject.AddComponent<Button>();
        btn.targetGraphic = face;
        btn.interactable = open;
        btn.onClick.AddListener(() => PlayLevel(level));
        var sink = cell.gameObject.AddComponent<PressSink>(); sink.target = face.rectTransform; sink.distance = 6f;
    }

    // ---------- settings ----------
    void BuildSettings()
    {
        var skin = UIKit.Skin;
        settingsPanel = UIKit.Stretch(UIKit.Rect("Settings", canvas.transform)).gameObject;
        settingsPanel.AddComponent<Image>().color = Theme.Dim;
        var card = UIKit.Place(UIKit.Rect("Card", settingsPanel.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 900));
        settingsCard = card;
        var bg = UIKit.Shape(card, "bg", Theme.Card, 84); UIKit.Stretch(bg.rectTransform); bg.raycastTarget = true;
        var title = UIKit.Text(card, "Settings", skin.display, 78, Theme.Ink);
        UIKit.TopCenter(title.rectTransform, 72, 760, 110);

        var unlock = UIKit.Chunky(card, "Unlock", "", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 54, 15, 48);
        UIKit.TopCenter(unlock.GetComponent<RectTransform>(), 240, 756, 150);
        unlockLabel = UIKit.LabelOf(unlock);
        unlock.onClick.AddListener(() => { unlockAllLevels = !unlockAllLevels; UpdateSettingsText(); });

        var reset = UIKit.Chunky(card, "ResetProgress", "Reset progress", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 54, 15, 48);
        UIKit.TopCenter(reset.GetComponent<RectTransform>(), 432, 756, 150);
        reset.onClick.AddListener(() => { PipeProgress.ResetAll(); ShowMain(); });

        var close = UIKit.Chunky(card, "Close", "Close", Theme.Navy, Theme.NavyEdge, Theme.OnAccent, 54, 15, 54);
        UIKit.TopCenter(close.GetComponent<RectTransform>(), 666, 756, 150);
        close.onClick.AddListener(() => settingsPanel.SetActive(false));
        UpdateSettingsText();
        settingsPanel.SetActive(false);
    }

    void UpdateSettingsText() => unlockLabel.text = unlockAllLevels ? "All levels unlocked" : "Levels unlock in order";
}
