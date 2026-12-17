using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Main menu, level selector, theme shop and settings, built in code to match the Figma screens 01-02 and the Shop flow.
// Put this on the GameManager object. Everything sits inside the safe area of the scene's canvas.
public class MenuController : MonoBehaviour
{
    [Tooltip("Testing mode: every level is open so you can walk the whole difficulty curve. Turn off to unlock levels one at a time.")]
    public bool unlockAllLevels = true;

    GameManager game;
    Canvas canvas;
    RectTransform safe;
    GameObject mainPanel, levelPanel, settingsPanel, shopPanel;
    RectTransform shopContent;
    ScrollRect shopScroll;
    TextMeshProUGUI mainBalance, shopBalance, shopHint;
    Button endlessButton;
    RectTransform levelsButtonRt;
    RectTransform listContent;
    ScrollRect scroll;
    TextMeshProUGUI mainStars, levelStars, continueText, unlockLabel;
    RectTransform hero, settingsCard;
    Button restartButton, unlockButton, resetProgressButton;
    System.Action refreshToggles;
    Vector2 heroRest;

    // Level select chapters: (first, last, title)
    static readonly (int a, int b, string title)[] Chapters =
    {
        (1, 2, "First turns"), (3, 4, "Two balls"), (5, 5, "Short on pipe"),
        (6, 6, "Plates & gates"), (7, 8, "Gaps & boosters"), (9, 10, "Lifts")
    };

    void Start()
    {
        game = GetComponent<GameManager>();
        game.menu = this;
        canvas = FindObjectOfType<Canvas>();
        safe = UIKit.SafeRoot(canvas);
        BuildMain();
        BuildLevelSelect();
        BuildShop();
        BuildSettings();
        levelPanel.SetActive(false);                            // the main menu fades in on launch
        shopPanel.SetActive(false);
        // The scene is rebuilt when a theme is equipped or tried; carry on where the shop left off.
        var next = ThemeShop.TakePending();
        if (next == ThemeShop.After.StartPreview && ThemeShop.Previewing) { mainPanel.SetActive(false); StartCoroutine(StartPreviewSoon()); }
        else if (next == ThemeShop.After.OpenShop) { mainPanel.SetActive(false); ShowShop(); }
        else ShowMain();
    }

    System.Collections.IEnumerator StartPreviewSoon()
    {
        yield return null;                                      // let the GameManager build its HUD first
        game.StartPreview();
    }

    void Update()
    {
        if (hero != null && mainPanel.activeSelf)               // the hero board floats gently on the main menu
        {
            float t = Time.unscaledTime;
            hero.anchoredPosition = heroRest + Vector2.up * Mathf.Sin(t * Mathf.PI * 2f / 3.2f) * 14f;
            hero.localRotation = Quaternion.Euler(0, 0, 6f + Mathf.Sin(t * Mathf.PI * 2f / 4.4f) * 1.2f);
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Input.GetKeyDown(KeyCode.F12)) DebugUnlockAllStars();   // debug: 3 stars on every level
#endif
        if (!Input.GetKeyDown(KeyCode.Escape)) return;          // Android back button
        if (settingsPanel.activeSelf) CloseSettings();
        else if (game.InPreview) ThemeShop.EndPreview();
        else if (levelPanel.activeSelf || shopPanel.activeSelf) ShowMain();
        else if (!mainPanel.activeSelf) ShowLevelSelect();
    }

    // ---------- navigation ----------
    public void ShowMain()
    {
        game.EnterMenu();
        settingsPanel.SetActive(false);
        Show(mainPanel);
        mainStars.text = $"{PipeProgress.TotalStars()} / {LevelCurve.LevelCount * 3}";
        mainBalance.text = ThemeShop.Balance.ToString();
        continueText.text = $"Continue from level {PipeProgress.FurthestUnbeaten()}";
        bool endlessOpen = PipeProgress.EndlessUnlocked || unlockAllLevels;     // beat the last level (or testing mode)
        endlessButton.gameObject.SetActive(endlessOpen);
        UIKit.LabelOf(endlessButton).text = PipeProgress.EndlessLevel > 1 ? $"Endless {PipeProgress.EndlessLevel}" : "Endless";   // where you'll continue
        UIKit.TopLeft(levelsButtonRt, 120, 1494, endlessOpen ? 408 : 840, 168);  // Levels shares the row with Endless once it opens
        if (endlessOpen) game.PrepareEndless();                                   // build the first stage while the menu is up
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

    // Continues endless mode from the saved number. If that stage is still building, the button reads "Loading..."
    // and the menu stays up until it's ready, instead of freezing the game.
    void PlayEndless()
    {
        game.PrepareEndless();
        if (!game.EndlessReadyToStart) { if (!endlessWaiting) StartCoroutine(PlayEndlessWhenReady()); return; }
        settingsPanel.SetActive(false);
        Show(null);
        game.StartEndless();
    }

    bool endlessWaiting;
    System.Collections.IEnumerator PlayEndlessWhenReady()
    {
        endlessWaiting = true;
        var label = UIKit.LabelOf(endlessButton);
        string old = label.text;
        label.text = "Loading...";
        while (!game.EndlessReadyToStart) yield return null;
        label.text = old;
        endlessWaiting = false;
        if (mainPanel.activeSelf) PlayEndless();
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
        foreach (var p in new[] { mainPanel, levelPanel, shopPanel })
            if (p != target && p.activeSelf) prev = p;
        Tween.Kill(this, "panel");
        foreach (var p in new[] { mainPanel, levelPanel, shopPanel })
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
        float dir = target == mainPanel ? -1f : 1f;               // levels and the shop come in from the right, main from the left
        float w = safe.rect.width;
        var from = (RectTransform)prev.transform; var fg = Group(prev);
        fg.blocksRaycasts = false;
        Tween.Run(this, "panel", 0.45f, Ease.InOutCubic, k =>
        {
            tr.anchoredPosition = new Vector2(Mathf.Lerp(dir * w, 0f, k), 0f);
            from.anchoredPosition = new Vector2(Mathf.Lerp(0f, -dir * w * 0.35f, k), 0f);
        }, 0f, () => { prev.SetActive(false); from.anchoredPosition = Vector2.zero; fg.blocksRaycasts = true; });
    }

    // Settings card. From the main menu: Sound / Music / Vibration, the level-unlock switch and Reset progress.
    // During a level (the HUD's gear): Sound / Music / Vibration and Restart level; the game pauses while it's open.
    public void ShowSettings(bool inGame)
    {
        UIKit.SetVisible(restartButton.gameObject, inGame);
        UIKit.SetVisible(unlockButton.gameObject, !inGame);
        UIKit.SetVisible(resetProgressButton.gameObject, !inGame);
        refreshToggles?.Invoke();
        if (inGame) Time.timeScale = 0f;
        settingsPanel.SetActive(true); settingsPanel.transform.SetAsLastSibling();
        Tween.Fade(Group(settingsPanel), 0f, 1f, 0.2f, Ease.OutCubic);
        Tween.Scale(settingsCard, Vector3.one * 0.9f, Vector3.one, 0.35f, Ease.OutBack);
    }

    public void CloseSettings()
    {
        settingsPanel.SetActive(false);
        Time.timeScale = 1f;
    }


#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // F12 (editor and development builds only): gives 3 stars on every level, then refreshes whichever menu is open.
    void DebugUnlockAllStars()
    {
        for (int i = 1; i <= LevelCurve.LevelCount; i++) PipeProgress.Record(i, 3);
        Debug.Log($"Pipe Drop debug: all {LevelCurve.LevelCount * 3} stars unlocked (shop balance {ThemeShop.Balance})");
        if (settingsPanel.activeSelf) return;
        if (shopPanel.activeSelf) RebuildShop();
        else if (levelPanel.activeSelf) RebuildList();
        else if (mainPanel.activeSelf) ShowMain();
    }
#endif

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
        settings.onClick.AddListener(() => ShowSettings(false));

        var shop = UIKit.IconButton(panel, "Shop", skin.iconShop != null ? skin.iconShop : skin.iconMenu);   // theme shop, top-left
        UIKit.TopLeft(shop.GetComponent<RectTransform>(), 24, 12, 192, 192);
        shop.onClick.AddListener(ShowShop);
        var balance = StarPill(panel, out mainBalance);
        UIKit.Place(balance, new Vector2(0, 1), new Vector2(0, 1), new Vector2(228, -60), new Vector2(200, 96));

        BuildHero(frame);

        var logo = UIKit.Text(frame, $"PIPE <color=#{ColorUtility.ToHtmlStringRGB(Theme.Orange)}>DROP</color>", skin.display, 162, Theme.Ink);
        UIKit.TopLeft(logo.rectTransform, 0, 860, 1080, 200); logo.enableWordWrapping = false;
        var tag = UIKit.Text(frame, "Build the pipes. Drop the ball.", skin.body, 42, Theme.Muted);
        UIKit.TopLeft(tag.rectTransform, 0, 1062, 1080, 60);

        var play = UIKit.Chunky(frame, "Play", "Play", Theme.Orange, Theme.OrangeEdge, Theme.OnAccent, 54, 15, 66);
        UIKit.TopLeft(play.GetComponent<RectTransform>(), 120, 1200, 840, 180);
        play.onClick.AddListener(() => PlayLevel(PipeProgress.FurthestUnbeaten()));
        continueText = UIKit.Text(frame, "", skin.bodyBold, 33, Theme.Muted);
        UIKit.TopLeft(continueText.rectTransform, 0, 1416, 1080, 50);

        var levels = UIKit.Chunky(frame, "Levels", "Levels", Theme.Navy, Theme.NavyEdge, Theme.OnAccent, 54, 15, 60);
        UIKit.TopLeft(levels.GetComponent<RectTransform>(), 120, 1494, 840, 168);
        levels.onClick.AddListener(ShowLevelSelect);
        levelsButtonRt = levels.GetComponent<RectTransform>();
        endlessButton = UIKit.Chunky(frame, "Endless", "Endless", UIKit.Purple, new Color(0.38f, 0.22f, 0.68f), Theme.OnAccent, 54, 15, 60);
        UIKit.TopLeft(endlessButton.GetComponent<RectTransform>(), 552, 1494, 408, 168);
        endlessButton.onClick.AddListener(PlayEndless);

        var pill = StarPill(frame, out mainStars);
        UIKit.Place(pill, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -1716), new Vector2(300, 96));
    }

    // The tilted mini board from the Figma main menu: a solved 3x3 level with the ball rolling through it.
    void BuildHero(RectTransform frame)
    {
        var skin = UIKit.Skin;
        hero = UIKit.Place(UIKit.Rect("Hero", frame), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -504), new Vector2(648, 648));
        // Isolate the floating board so its motion does not rebatch the static menu UI.
        hero.gameObject.AddComponent<Canvas>();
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

    // ---------- theme shop (Figma Shop flow 2) ----------
    public void ShowShop()
    {
        game.EnterMenu();
        settingsPanel.SetActive(false);
        Show(shopPanel);
        RebuildShop();
        shopScroll.verticalNormalizedPosition = 1f;
        int gi = 0;
        foreach (Transform c in shopContent)
        {
            if (!c.gameObject.activeSelf) continue;
            var cg = c.GetComponent<CanvasGroup>(); if (cg == null) cg = c.gameObject.AddComponent<CanvasGroup>();
            float at = 0.12f + Mathf.Min(gi++, 6) * 0.05f;
            Tween.Fade(cg, 0f, 1f, 0.3f, Ease.OutCubic, at);
            Tween.Scale(c, Vector3.one * 0.95f, Vector3.one, 0.4f, Ease.OutBack, at);
        }
    }

    void BuildShop()
    {
        var skin = UIKit.Skin;
        var panel = UIKit.Stretch(UIKit.Rect("Shop", safe));
        shopPanel = panel.gameObject;
        panel.gameObject.AddComponent<Image>().color = Theme.Canvas;

        var back = UIKit.IconButton(panel, "Back", skin.iconBack);
        UIKit.TopLeft(back.GetComponent<RectTransform>(), 24, 12, 192, 192);
        back.onClick.AddListener(ShowMain);
        var title = UIKit.Text(panel, "Themes", skin.display, 78, Theme.Ink);
        UIKit.TopCenter(title.rectTransform, 36, 600, 110);
        var pill = StarPill(panel, out shopBalance);
        UIKit.Place(pill, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -54), new Vector2(200, 90));
        shopHint = UIKit.Text(panel, "", skin.body, 36, Theme.Muted);
        UIKit.TopCenter(shopHint.rectTransform, 204, 1000, 60);

        var scrollRt = UIKit.Rect("Scroll", panel);
        scrollRt.anchorMin = Vector2.zero; scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(48, 0); scrollRt.offsetMax = new Vector2(-48, -288);
        shopScroll = scrollRt.gameObject.AddComponent<ScrollRect>();
        var viewport = UIKit.Stretch(UIKit.Rect("Viewport", scrollRt));
        viewport.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
        viewport.gameObject.AddComponent<RectMask2D>();
        shopContent = UIKit.Rect("Content", viewport);
        shopContent.anchorMin = new Vector2(0, 1); shopContent.anchorMax = new Vector2(1, 1); shopContent.pivot = new Vector2(0.5f, 1);
        shopContent.anchoredPosition = Vector2.zero; shopContent.sizeDelta = Vector2.zero;
        var grid = shopContent.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(474, 570); grid.spacing = new Vector2(36, 36);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 2;
        grid.childAlignment = TextAnchor.UpperCenter; grid.padding = new RectOffset(0, 0, 12, 200);
        shopContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        shopScroll.viewport = viewport; shopScroll.content = shopContent;
        shopScroll.horizontal = false; shopScroll.vertical = true; shopScroll.movementType = ScrollRect.MovementType.Elastic; shopScroll.scrollSensitivity = 40;
    }

    void RebuildShop()
    {
        foreach (Transform t in shopContent) { t.gameObject.SetActive(false); Destroy(t.gameObject); }
        foreach (var t in ThemeShop.All) ThemeCard(shopContent, t);
        shopBalance.text = ThemeShop.Balance.ToString();
        ShopHint($"Earn stars on levels and Endless. Each theme costs {ThemeShop.Price}.", false);
    }

    void ShopHint(string text, bool warn)
    {
        shopHint.text = text;
        shopHint.color = warn ? Theme.Red : Theme.Muted;
        if (warn) Tween.Shake(shopHint.transform, 18f, 0.35f);
    }

    // One theme: a mini board in that theme's colours and pieces, its name, and Equipped / Use / Unlock (15 stars).
    void ThemeCard(Transform parent, ShopTheme t)
    {
        var skin = UIKit.Skin;
        bool owned = ThemeShop.IsUnlocked(t.id);
        bool equipped = owned && ThemeShop.EquippedId == t.id;
        bool afford = ThemeShop.Balance >= ThemeShop.Price;

        var card = UIKit.Rect(t.name, parent);
        var edge = UIKit.Shape(card, "edge", Theme.EdgeTan, 60);
        UIKit.Stretch(edge.rectTransform); edge.rectTransform.offsetMin = edge.rectTransform.offsetMax = new Vector2(0, -9);
        var face = UIKit.Shape(card, "face", equipped ? Theme.Green : Theme.Card, 60); UIKit.Stretch(face.rectTransform);
        if (equipped)
        {
            var inner = UIKit.Shape(card, "inner", Theme.Card, 54); UIKit.Stretch(inner.rectTransform);
            inner.rectTransform.offsetMin = new Vector2(8, 8); inner.rectTransform.offsetMax = new Vector2(-8, -8);
        }

        var prev = UIKit.Shape(card, "preview", t.palette.canvas, 42);
        UIKit.TopLeft(prev.rectTransform, 24, 24, 426, 312);
        MiniBoard(prev.rectTransform, UISkin.For(t.id), t.palette);
        if (!owned)
        {
            prev.raycastTarget = true;
            var tap = prev.gameObject.AddComponent<Button>(); tap.targetGraphic = prev;
            tap.onClick.AddListener(() => ThemeShop.BeginPreview(t.id));            // try it before unlocking
            var tryPill = UIKit.Pill(prev.transform, "Try", Theme.Navy, Color.clear, 60, 0, 27, 27, 0);
            UIKit.Place(tryPill, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-15, -15), new Vector2(120, 60));
            var tt = UIKit.Text(tryPill, "TRY", skin.bodyBlack, 30, Theme.OnAccent);
            tt.enableWordWrapping = false; tt.characterSpacing = 3; tt.rectTransform.sizeDelta = new Vector2(0, 60);
        }

        var nm = UIKit.Text(card, t.name, skin.bodyBlack, 42, Theme.Ink, TextAlignmentOptions.MidlineLeft);
        UIKit.TopLeft(nm.rectTransform, 33, 348, 414, 60);
        nm.enableWordWrapping = false;

        Button btn;
        if (equipped)
            btn = UIKit.Chunky(card, "Equipped", "Equipped", Theme.Green, Theme.GreenEdge, Theme.OnAccent, 36, 9, 39);
        else if (owned)
        {
            btn = UIKit.Chunky(card, "Use", "Use", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 36, 9, 39);
            btn.onClick.AddListener(() => { ThemeShop.Equip(t.id); ThemeShop.Reload(ThemeShop.After.OpenShop); });
        }
        else
        {
            btn = UIKit.Chunky(card, "Unlock", ThemeShop.Price.ToString(), afford ? Theme.Orange : Theme.StarOff,
                               afford ? Theme.OrangeEdge : Theme.EdgeTan, afford ? Theme.OnAccent : Theme.Muted, 36, 9, 42);
            var label = UIKit.LabelOf(btn);
            label.rectTransform.offsetMin = new Vector2(66, 0);                       // room for the star on the left
            var star = UIKit.Picture(label.transform.parent, "star", skin.starOn, 48);
            UIKit.Place(star.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-30, 3), star.rectTransform.sizeDelta);
            btn.onClick.AddListener(() =>
            {
                if (ThemeShop.Unlock(t.id)) { PipeAudio.Play(Sfx.Unlock); ThemeShop.Equip(t.id); ThemeShop.Reload(ThemeShop.After.OpenShop); }
                else ShopHint($"You need {ThemeShop.Price - ThemeShop.Balance} more stars. Clear levels to earn them.", true);
            });
        }
        UIKit.TopLeft(btn.GetComponent<RectTransform>(), 24, 438, 426, 96);
    }

    // The 3x3 board from the menu hero, drawn with a theme's own sprites and colours.
    static void MiniBoard(RectTransform parent, UISkin s, ThemePalette p)
    {
        const float size = 264f, pitch = 80f, pad = 12f, tile = 74f;
        var board = UIKit.Shape(parent, "board", p.board, 27);
        UIKit.Place(board.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
        var cells = new (Sprite s, int k)[,]
        {
            { (s.ballTileOrange, 0), (s.rock, 0), (s.slot, 0) },
            { (s.corner, 0), (s.straight, 1), (s.corner, 2) },
            { (s.slot, 0), (s.rock, 0), (s.goalOrange, 0) },
        };
        Vector2 Center(int c, int r) => new Vector2(pad + (c + 0.5f) * pitch - size / 2f, size / 2f - pad - (r + 0.5f) * pitch);
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
            {
                var img = UIKit.Picture(board.transform, "cell", cells[r, c].s, tile);
                img.rectTransform.anchoredPosition = Center(c, r);
                img.rectTransform.localRotation = Quaternion.Euler(0, 0, -90 * cells[r, c].k);
            }
        var ball = UIKit.Picture(board.transform, "ball", s.ballOrange, 21);
        ball.rectTransform.anchoredPosition = Center(1, 1);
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
            var h2 = UIKit.Text(head, ch.a == ch.b ? $"LEVEL {ch.a}" : $"LEVELS {ch.a}–{ch.b}", skin.bodyBold, 33, Theme.Muted, TextAlignmentOptions.BottomRight);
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
        bg.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var v = card.gameObject.AddComponent<VerticalLayoutGroup>();                // the card grows to fit what's shown
        v.padding = new RectOffset(72, 72, 60, 84); v.spacing = 30; v.childAlignment = TextAnchor.UpperCenter;
        v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        UIKit.Sized(UIKit.Text(card, "Settings", skin.display, 78, Theme.Ink), 756, 110);
        var toggles = UIKit.Rect("Toggles", card);                                // three big icon buttons in a row
        UIKit.Sized(toggles, 756, 300);
        var tl = toggles.gameObject.AddComponent<HorizontalLayoutGroup>();
        tl.childAlignment = TextAnchor.UpperCenter; tl.spacing = 36;
        tl.childControlWidth = false; tl.childControlHeight = false; tl.childForceExpandWidth = false; tl.childForceExpandHeight = false;
        var sound = IconToggle(toggles, "Sound", skin.glyphSound, () => PipeAudio.SoundOn, on => PipeAudio.SoundOn = on);
        var music = IconToggle(toggles, "Music", skin.glyphMusic, () => PipeAudio.MusicOn, on => PipeAudio.MusicOn = on);
        var vibration = IconToggle(toggles, "Vibration", skin.glyphVibration, () => PipeAudio.VibrationOn, on => { PipeAudio.VibrationOn = on; if (on) PipeAudio.Vibrate(40); });
        refreshToggles = () => { sound(); music(); vibration(); };

        restartButton = UIKit.Chunky(card, "Restart", "Restart level", Theme.Orange, Theme.OrangeEdge, Theme.OnAccent, 54, 15, 54);
        UIKit.Sized(restartButton, 756, 144);
        restartButton.onClick.AddListener(() => { CloseSettings(); game.ResetLevel(); });

        unlockButton = UIKit.Chunky(card, "Unlock", "", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 54, 15, 48);
        UIKit.Sized(unlockButton, 756, 144);
        unlockLabel = UIKit.LabelOf(unlockButton);
        unlockButton.onClick.AddListener(() => { unlockAllLevels = !unlockAllLevels; UpdateSettingsText(); });

        resetProgressButton = UIKit.Chunky(card, "ResetProgress", "Reset progress", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 54, 15, 48);
        UIKit.Sized(resetProgressButton, 756, 144);
        resetProgressButton.onClick.AddListener(() =>
        {
            bool themed = ThemeShop.Current.id != ThemeShop.DefaultId;
            PipeProgress.ResetAll();                                    // also locks the themes again
            if (themed) ThemeShop.Reload(ThemeShop.After.None);         // back to Classic
            else ShowMain();
        });

        if (Ads.TestSuiteAvailable)                                     // development builds on a phone only
        {
            var adTest = UIKit.Chunky(card, "AdTest", "Ad test suite", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 54, 15, 48);
            UIKit.Sized(adTest, 756, 144);
            adTest.onClick.AddListener(() => { if (!Ads.LaunchTestSuite()) UIKit.LabelOf(adTest).text = Ads.Status; });   // not ready: say why
        }

        var close = UIKit.Chunky(card, "Close", "Close", Theme.Navy, Theme.NavyEdge, Theme.OnAccent, 54, 15, 54);
        UIKit.Sized(close, 756, 144);
        close.onClick.AddListener(CloseSettings);
        UpdateSettingsText();
        settingsPanel.SetActive(false);
    }

    // One settings toggle in the mobile-game style: a chunky square button with a glyph and its name underneath.
    // Off = greyed glyph with a red slash across it. Returns a function that redraws it from the saved value.
    System.Action IconToggle(Transform parent, string label, Sprite glyph, System.Func<bool> get, System.Action<bool> set)
    {
        var skin = UIKit.Skin;
        var col = UIKit.Rect(label, parent);
        col.sizeDelta = new Vector2(228, 300);
        var btn = UIKit.Chunky(col, "Button", "", Theme.Canvas, Theme.EdgeTan, Theme.Ink, 60, 15, 10);
        var brt = btn.GetComponent<RectTransform>();
        UIKit.Place(brt, new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(216, 216));
        var face = brt.Find("face");
        var icon = UIKit.Picture(face, "glyph", glyph, 120);
        icon.rectTransform.anchoredPosition = new Vector2(0, 4);
        var slash = UIKit.Rect("slash", face);                                      // red bar from top-left to bottom-right
        slash.sizeDelta = new Vector2(178, 26);
        slash.anchoredPosition = new Vector2(0, 4);
        slash.localRotation = Quaternion.Euler(0, 0, -45);
        var rim = UIKit.Shape(slash, "rim", Theme.Canvas, 20);
        UIKit.Stretch(rim.rectTransform); rim.rectTransform.offsetMin = new Vector2(-8, -8); rim.rectTransform.offsetMax = new Vector2(8, 8);
        var bar = UIKit.Shape(slash, "bar", Theme.Red, 13);
        UIKit.Stretch(bar.rectTransform);
        var text = UIKit.Text(col, label, skin.bodyBlack, 39, Theme.Ink);
        UIKit.Place(text.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -246), new Vector2(240, 54));
        text.enableWordWrapping = false;
        System.Action draw = () =>
        {
            bool on = get();
            Tween.Kill(slash, "scale");
            icon.color = on ? Theme.Ink : new Color(Theme.Muted.r, Theme.Muted.g, Theme.Muted.b, 0.6f);
            text.color = on ? Theme.Ink : Theme.Muted;
            slash.gameObject.SetActive(!on);
            slash.localScale = Vector3.one;
        };
        btn.onClick.AddListener(() =>
        {
            bool on = !get();
            set(on);
            draw();
            if (!on) Tween.Scale(slash, new Vector3(0f, 1f, 1f), Vector3.one, 0.3f, Ease.OutBack);   // the slash swipes across
            else Tween.Bump(icon.transform, 1.15f, 0.35f);
        });
        draw();
        return draw;
    }

    void UpdateSettingsText() => unlockLabel.text = unlockAllLevels ? "All levels unlocked" : "Levels unlock in order";
}
