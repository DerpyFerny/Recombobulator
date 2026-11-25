using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Portrait mobile layout. Board top-left is world (0,0); cell (col,row) has its centre at (col+0.5, -(row+0.5)).
// The tray sits below the board. Pieces can be moved at any time EXCEPT the piece a ball is inside.
// Levels 1-10 are fixed demo layouts (see LevelCurve). Level 5 has two colour-matched balls and goals.
// Levels 20-35 add mechanics: short on pipe (empty cells hold the ball), plates & gates (grey weight ball), gaps (boosters).
// Stars: 1 for reaching the goal(s), +1 for few enough moves, +1 if the ball never had to wait for a pipe
// (short-on-pipe levels allow one wait per missing piece). Rock cells can't hold pieces.
public class GameManager : MonoBehaviour
{
    [Header("Scene references")]
    public Camera cam;
    public PieceLibrary library;         // maps each shape to its prefab
    public BallController ball;          // ball #1; extra balls are cloned from it
    public TMP_Text titleText;
    public TMP_Text statusText;
    public Button dropButton;            // label switches between "Drop ball" and "Drop again"
    public GameObject nextButton;        // shown only after a win

    [Header("Portrait layout (fraction of screen height kept free for UI)")]
    [Range(0f, 0.3f)] public float topUiFraction = 0.16f;
    [Range(0f, 0.4f)] public float bottomUiFraction = 0.2f;
    [Tooltip("On phones the dragged piece floats this far above the finger so it stays visible.")]
    public float touchDragLift = 1.1f;

    [Header("Mechanics tuning")]
    [Tooltip("Horizontal launch speed of a booster (cells per second). The upward kick is computed so the ball lands centred in the pipe across a one-cell gap.")]
    public float boostSpeed = 10f;
    [Tooltip("Seconds every ball may sit still before the attempt counts as stuck.")]
    public float stuckSeconds = 1.8f;
    public float stuckSpeed = 0.25f;
    [Tooltip("Push given to a ball waiting at the end of a horizontal pipe when the missing piece is placed.")]
    public float resumeSpeed = 2.5f;
    [Tooltip("Speed (cells per second) at which lift pipes carry the ball along their flow, including upward.")]
    public float liftSpeed = 4f;
    [Tooltip("A ball that keeps moving but reaches no new cell for this long (e.g. rocking in a dip without a lift) fails the attempt.")]
    public float loopSeconds = 6f;

    // set by the menu / found at start
    [HideInInspector] public MenuController menu;
    [HideInInspector] public GameObject menuButton;
    Button resetButton;
    GameHud hud;                                          // Figma-styled HUD + win screen, built in code
    GameObject trayCard, trayEdge;
    TextMeshPro trayCaption;
    public const float TileArtScale = 0.93f;               // Figma tiles leave a small gap between cells
    static UISkin Art => UISkin.Current != null && UISkin.Current.HasTileArt ? UISkin.Current : null;

    int level = 1, size, moves, drops, waits, trayColumns, trayRows, lastW, lastH, ballCount;
    float trayScale, simTime, idleTime;
    bool hasDropped, waitingForPipe;
    string failMessage;
    LevelData data;
    PipePiece[,] grid;
    readonly List<PipePiece> tray = new List<PipePiece>();
    readonly List<GameObject> scenery = new List<GameObject>();
    readonly HashSet<Vector2Int> rocks = new HashSet<Vector2Int>();
    readonly HashSet<Vector2Int> gaps = new HashSet<Vector2Int>();
    readonly List<BallController> balls = new List<BallController>();
    readonly List<PipePiece> gatePieces = new List<PipePiece>();
    readonly Dictionary<Vector2Int, PipePiece> platePieces = new Dictionary<Vector2Int, PipePiece>();
    readonly Dictionary<Vector3Int, BoxCollider2D> caps = new Dictionary<Vector3Int, BoxCollider2D>();   // (col, row, 0 = east edge / 1 = south edge)
    GameObject capRoot;
    readonly List<Vector2> lastPos = new List<Vector2>();
    readonly HashSet<Vector3Int> visited = new HashSet<Vector3Int>();   // (col, row, ball) reached during this drop
    float lastProgress;
    Vector2 trayOrigin;
    enum State { Menu, Ready, Run, Stuck, Win }
    State state = State.Menu;

    PipePiece dragged, ghost;
    // motion (Figma M1/M4/M5)
    GameObject ghostShadow, targetMark, waitMark;
    float ghostBaseZ, ghostTilt;
    Vector2 lastPointer;
    bool trayAnimate, introFull;
    Vector3 ballScale = Vector3.one;
    readonly List<GameObject> flyers = new List<GameObject>();     // rejected ghosts flying back
    static Sprite outlineSprite, ringSprite;
    GameObject starRow;
    Image[] stars;
    static Sprite slotSprite, starSprite;

    public int Level => level;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        Time.timeScale = 1f;                        // in case the scene was reloaded while the in-game settings had paused it
        PipeAudio.Init();                           // sound, music and vibration (synthesized in code)
        Ads.Init();                                 // LevelPlay: rewarded hint + interstitial between levels
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Theme.Canvas;
        if (ball != null) ballScale = ball.transform.localScale;
        // The old scene HUD is replaced by the Figma-styled one built in code (GameHud).
        var r = dropButton != null ? dropButton.transform.parent.Find("Reset") : null;
        if (r != null) resetButton = r.GetComponent<Button>();
        foreach (var go in new[] { titleText ? titleText.gameObject : null, statusText ? statusText.gameObject : null,
                                   dropButton ? dropButton.gameObject : null, nextButton, resetButton ? resetButton.gameObject : null })
            if (go != null) go.SetActive(false);
        var canvas = FindObjectOfType<Canvas>();
        if (canvas != null && UISkin.Current != null)
        {
            hud = gameObject.AddComponent<GameHud>();
            hud.Build(canvas, this);
        }
        if (menu == null) menu = GetComponent<MenuController>();
        if (state == State.Menu) EnterMenu();       // the menu decides which level to start
    }

    // ---------- menu / level flow ----------
    EndlessRun endless;        // the endless session being played, or null in the normal levels
    EndlessRun endlessReady;   // a run whose first stage is already building in the background
    public bool InEndless => endless != null;
    public EndlessRun Endless => endless;
    bool previewing;           // trying a shop theme: a fixed level that records nothing
    public bool InPreview => previewing;
    bool gatesHeld;            // a plate is held (gates open): used to play the gate sound once when they open

    public void EnterMenu()
    {
        endless = null;                            // the endless number stays saved for next time
        previewing = false;
        if (stageWait != null) { StopCoroutine(stageWait); stageWait = null; }
        StopHand();
        CancelDrag();
        ClearBoard();
        if (ball != null) ball.gameObject.SetActive(false);
        foreach (var b in balls) if (b != null) b.gameObject.SetActive(false);
        state = State.Menu;
        Refresh();
    }

    // Starts level 1-10. The same level number always gives the same layout.
    public void StartLevelNumber(int lvl) => StartLevelNumber(lvl, false);

    // Theme preview from the shop: the scene was rebuilt in the theme being tried; play a fixed level in it.
    public void StartPreview() => StartLevelNumber(ThemeShop.PreviewLevel, true);

    // The HUD's top-left button: back to the level list, or back to the shop when trying a theme.
    public void HudMenuButton()
    {
        if (previewing) { ThemeShop.EndPreview(); return; }
        if (menu != null) menu.ShowLevelSelect();
    }

    void StartLevelNumber(int lvl, bool preview)
    {
        endless = null;
        previewing = preview;
        level = Mathf.Clamp(lvl, 1, LevelCurve.LevelCount);
        data = LevelGenerator.Generate(level);
        introFull = true;                          // full intro (HUD + board) when a level starts; Reset only re-pops the board
        Build();
        introFull = false;
    }

    bool adShowing;
    public void NextLevel()
    {
        if (stageWait != null || adShowing) return;                 // already waiting for the next endless stage / an ad
        if (previewing) { ThemeShop.EndPreview(); return; }         // preview win: back to the shop
        adShowing = true;
        Ads.LevelFinished(() => { adShowing = false; GoNext(); });  // interstitial every 5 levels or 3+ minutes
    }

    void GoNext()
    {
        if (endless != null) { if (endless.NextReady) NextEndlessStage(); else WaitForStage(() => endless != null && endless.NextReady, NextEndlessStage); }
        else if (level < LevelCurve.LevelCount) StartLevelNumber(level + 1);
        else if (PipeProgress.EndlessUnlocked)                      // beating the last level opens endless mode
        {
            PrepareEndless();
            if (EndlessReadyToStart) StartEndless(); else WaitForStage(() => EndlessReadyToStart, StartEndless);
        }
        else if (menu != null) menu.ShowLevelSelect();
    }

    // A hard endless stage can take a few seconds to build. Instead of freezing, the win screen's button reads
    // "Loading..." until the background build is done, then the stage starts.
    Coroutine stageWait;
    void WaitForStage(System.Func<bool> ready, System.Action then)
    {
        if (hud != null) hud.SetNextLabel("Loading...");
        stageWait = StartCoroutine(WaitRoutine(ready, then));
    }
    System.Collections.IEnumerator WaitRoutine(System.Func<bool> ready, System.Action then)
    {
        while (!ready()) yield return null;
        stageWait = null;
        then();
    }

    // True when the endless stage you're on has finished building and can start without a pause.
    public bool EndlessReadyToStart => endlessReady != null && endlessReady.FirstStage == PipeProgress.EndlessLevel && endlessReady.WorldSeed == PipeProgress.EndlessSeed && endlessReady.NextReady;

    // Starts building the endless stage you're on in the background (called when endless becomes reachable).
    public void PrepareEndless()
    {
        int seed = PipeProgress.EndlessSeed, stage = PipeProgress.EndlessLevel;
        if (endlessReady == null || endlessReady.FirstStage != stage || endlessReady.WorldSeed != seed) endlessReady = new EndlessRun(seed, stage);
    }

    // Endless mode continues from the saved endless number. Each player has their own saved endless seed, so a stage
    // is the same layout every time the game is reopened, and a progress reset rolls a new seed (new layouts).
    public void StartEndless()
    {
        PrepareEndless();
        endless = endlessReady;
        endlessReady = null;
        NextEndlessStage();
    }

    void NextEndlessStage()
    {
        data = endless.NextStage();
        level = endless.RuleLevel;                 // the rule set this stage uses (40-50)
        introFull = true;
        Build();
        introFull = false;
    }

    // ---------- UI button hooks ----------
    // First press drops every ball; afterwards the same button reads "Drop again" and re-drops immediately.
    public void DropBall()
    {
        if (state == State.Menu || state == State.Win) return;
        RestoreBallVisuals();
        for (int i = 0; i < ballCount; i++) balls[i].Drop();
        PipeAudio.Play(Sfx.Drop);
        gatesHeld = false;
        foreach (var g in gatePieces) g.SetGateOpen(false);
        foreach (var p in platePieces.Values) p.SetPlatePressed(false);
        hasDropped = true;
        drops++;
        simTime = 0f; idleTime = 0f; waitingForPipe = false; failMessage = null;
        waits = 0;                                                      // the wait star is judged on the winning drop
        visited.Clear(); lastPos.Clear(); lastProgress = 0f;
        for (int i = 0; i < ballCount; i++) lastPos.Add(balls[i].Position);
        state = State.Run;
        Refresh();
    }

    // Puts THIS level back to its starting state (same pieces, rocks and layout; counters restart).
    public void ResetLevel()
    {
        if (stageWait != null) { StopCoroutine(stageWait); stageWait = null; }   // Replay pressed while the next stage was loading
        if (data != null && state != State.Menu) Build();
    }
    public void NewLayout() => ResetLevel();       // old button hookup still points here

    // ---------- tutorial & hint hand ----------
    // The hand shows one drag (tray or misplaced piece -> its cell in the intended solution). Level 1 tutorial: it
    // repeats for every piece until the path is built, then taps Drop. A hint (paid with a rewarded ad) shows one drag twice.
    Coroutine handRoutine;

    public void RequestHint()
    {
        if (data == null || state == State.Menu || state == State.Win || handRoutine != null) return;
        if (!FindHint(out _, out _)) { hud.SetMessage("Nothing left to move: drop the ball!", false); return; }
        Ads.ShowRewarded(() => { if (state != State.Menu && state != State.Win) StartHand(false); },
                         () => hud.SetMessage("No ad available right now. Try again in a moment.", true));
    }

    // Next step of the intended solution: the first solution cell without the right piece, and a piece that can go there
    // (from the tray, or from a board cell where it isn't part of the solution).
    bool FindHint(out PipePiece piece, out Vector2Int cell)
    {
        piece = null; cell = default;
        var correct = new HashSet<PipePiece>();
        foreach (var sp in data.solutionPieces)
        {
            var at = grid[sp.cell.y, sp.cell.x];
            if (at != null && at.Data.SameShape(sp.data)) correct.Add(at);
        }
        foreach (var sp in data.solutionPieces)
        {
            var at = grid[sp.cell.y, sp.cell.x];
            if (at != null && (correct.Contains(at) || at.Data.IsFixed)) continue;
            foreach (var t in tray) if (t != null && t.Data.SameShape(sp.data)) { piece = t; break; }
            if (piece == null)
                foreach (var p in grid) if (p != null && !p.Data.IsFixed && !correct.Contains(p) && p.Data.SameShape(sp.data)) { piece = p; break; }
            if (piece != null) { cell = sp.cell; return true; }
        }
        return false;
    }

    void StartHand(bool tutorial)
    {
        if (hud == null) return;
        StopHand();
        handRoutine = StartCoroutine(HandLoop(tutorial));
    }

    void StopHand()
    {
        if (handRoutine != null) { StopCoroutine(handRoutine); handRoutine = null; }
        if (hud != null) hud.Hand.gameObject.SetActive(false);
    }

    bool HandInterrupted => dragged != null || state == State.Run || state == State.Win || state == State.Menu;

    System.Collections.IEnumerator HandLoop(bool tutorial)
    {
        if (tutorial) yield return new WaitForSeconds(1.2f);          // let the level intro finish
        for (int shown = 0; tutorial || shown < 2;)
        {
            if (state == State.Win || state == State.Menu) break;
            if (HandInterrupted) { yield return null; continue; }   // wait while the player drags or the ball rolls
            if (FindHint(out var piece, out var cell))
                yield return HandShow(cam.WorldToScreenPoint(piece.transform.position), cam.WorldToScreenPoint(CellCenter(cell)), true);
            else if (tutorial) yield return HandShow(hud.DropScreen(), hud.DropScreen(), false);
            else break;
            shown++;
            yield return new WaitForSeconds(0.6f);
        }
        hud.Hand.gameObject.SetActive(false);
        handRoutine = null;
    }

    // Fade in, press, (drag), release, fade out. A tap presses twice. Any player drag or a drop hides the hand.
    System.Collections.IEnumerator HandShow(Vector2 from, Vector2 to, bool drag)
    {
        var hand = hud.Hand; var tr = hand.rectTransform;
        tr.SetAsLastSibling();
        hand.gameObject.SetActive(true);
        hud.HandAt(from);
        System.Action<float> alpha = a => { var c = hand.color; c.a = a; hand.color = c; };
        System.Action<float> scale = s => tr.localScale = Vector3.one * s;
        yield return HandPhase(0.25f, k => { alpha(k); scale(Mathf.Lerp(1.2f, 1f, k)); });
        for (int i = 0; i < (drag ? 1 : 2); i++)
        {
            yield return HandPhase(0.15f, k => scale(Mathf.Lerp(1f, 0.82f, k)));
            if (drag) yield return HandPhase(0.8f, k => hud.HandAt(Vector2.Lerp(from, to, Mathf.SmoothStep(0f, 1f, k))));
            yield return HandPhase(0.15f, k => scale(Mathf.Lerp(0.82f, 1f, k)));
            if (!drag) yield return HandPhase(0.2f, k => { });
        }
        yield return HandPhase(0.25f, k => alpha(1f - k));
        hand.gameObject.SetActive(false);
    }

    System.Collections.IEnumerator HandPhase(float duration, System.Action<float> step)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            if (HandInterrupted) { hud.Hand.gameObject.SetActive(false); yield break; }
            step(t / duration);
            yield return null;
        }
        if (!HandInterrupted) step(1f);
    }

    // ---------- level setup ----------
    static void Kill(GameObject go)
    {
        if (go == null) return;
        go.SetActive(false);                       // leaves physics immediately, even before Destroy runs
        Destroy(go);
    }

    void ClearBoard()
    {
        foreach (var go in scenery) Kill(go);
        scenery.Clear();
        foreach (var p in tray) if (p) Kill(p.gameObject);
        tray.Clear();
        if (grid != null) foreach (var p in grid) if (p) Kill(p.gameObject);
        grid = null;
        rocks.Clear(); gaps.Clear(); gatePieces.Clear(); platePieces.Clear(); caps.Clear();
        capRoot = null; trayCard = null; trayEdge = null; trayCaption = null;
        foreach (var f in flyers) Kill(f);
        flyers.Clear();
        targetMark = null; waitMark = null;
    }

    void Build()
    {
        CancelDrag();
        ClearBoard();
        RestoreBallVisuals();                        // before EnsureBalls: clones copy ball #1's scale
        trayAnimate = false;

        size = data.size; moves = 0; drops = 0; waits = 0; hasDropped = false; waitingForPipe = false; idleTime = 0f; failMessage = null;
        state = State.Ready;
        StopHand();
        if (level == 1 && endless == null && !previewing && PipeProgress.Stars(1) == 0) StartHand(true);   // tutorial until level 1 is beaten
        grid = new PipePiece[size, size];
        foreach (var r in data.rocks) rocks.Add(r);
        foreach (var g in data.gaps) gaps.Add(g);

        int total = data.tray.Count + data.prefilled.Count;
        trayColumns = Mathf.Max(4, size);
        trayScale = Mathf.Min(1f, 0.92f * size / trayColumns);
        trayRows = Mathf.Max(1, Mathf.CeilToInt(total / (float)trayColumns));

        for (int r = 0; r < size; r++)               // empty slot backgrounds
            for (int c = 0; c < size; c++)
            {
                if (gaps.Contains(new Vector2Int(c, r))) continue;
                var go = new GameObject("slot");
                go.transform.position = CellCenter(new Vector2Int(c, r));
                var sr = go.AddComponent<SpriteRenderer>();
                if (Art != null) { sr.sprite = Art.slot; go.transform.localScale = Vector3.one * TileArtScale; }
                else { sr.sprite = SlotSprite(); sr.color = new Color(0.8f, 0.86f, 0.89f); go.transform.localScale = Vector3.one * 0.92f; }
                sr.sortingOrder = -2;
                scenery.Add(go);
            }

        if (Art != null)                                              // Figma board panel and tray card
        {
            scenery.Add(Panel("board-panel", new Vector2(size * 0.5f, -size * 0.5f), new Vector2(size + 0.3f, size + 0.3f), Theme.Board, -5));
            trayEdge = Panel("tray-edge", Vector2.zero, Vector2.one, Theme.EdgeTan, -6); scenery.Add(trayEdge);
            trayCard = Panel("tray-card", Vector2.zero, Vector2.one, Theme.Card, -5); scenery.Add(trayCard);
            var cap = new GameObject("tray-caption");
            trayCaption = cap.AddComponent<TextMeshPro>();
            trayCaption.font = Art.bodyBold; trayCaption.fontSize = 2.1f; trayCaption.color = Theme.Muted; trayCaption.characterSpacing = 4;
            trayCaption.text = "PIECES"; trayCaption.alignment = TextAlignmentOptions.TopLeft; trayCaption.enableWordWrapping = false;
            trayCaption.rectTransform.pivot = new Vector2(0f, 1f); trayCaption.rectTransform.sizeDelta = new Vector2(4f, 0.4f);
            trayCaption.sortingOrder = -4;
            scenery.Add(cap);
            targetMark = MakeMark("drop-target", 45, 1.18f);      // just below the ghost, wide enough to show around it
            waitMark = MakeMark("wait-mark", 20, TileArtScale + 0.03f);
        }
        foreach (var rock in rocks) scenery.Add(MakeRock(rock));
        foreach (var g in gaps) scenery.Add(MakePit(g));

        int weights = data.weightCols.Length;
        EnsureBalls(data.Pairs, weights);
        float bottomY = -size;
        for (int i = 0; i < data.Pairs; i++)         // ball and goal tiles share a colour per pair
        {
            var ballCell = data.ballCells[i];          // start tile: anywhere on lift levels, top row otherwise
            var goalCell = data.goalCells[i];          // goal tile: anywhere, open on any side (data.goalOpen)
            Place(MakePiece(new PieceData { open = Sides.S, isBall = true, colorIndex = i }), ballCell);
            Place(MakePiece(new PieceData { open = data.goalOpen[i], isGoal = true, colorIndex = i }), goalCell);
            balls[i].IsWeight = false;
            balls[i].Setup(CellCenter(ballCell), CellCenter(goalCell), bottomY);
        }
        for (int w = 0; w < weights; w++)            // grey weight ball rolls into its plate
        {
            var spawnCell = new Vector2Int(data.weightCols[w], 0);
            Place(MakePiece(new PieceData { open = Sides.S, isBall = true, colorIndex = PairColors.Weight }), spawnCell);
            var bw = balls[data.Pairs + w];
            bw.IsWeight = true;
            bw.Setup(CellCenter(spawnCell), CellCenter(data.plates[w]), bottomY);
        }
        foreach (var cell in data.plates)
        {
            var p = MakePiece(new PieceData { open = Sides.N, isPlate = true });
            Place(p, cell); platePieces[cell] = p;
        }
        foreach (var cell in data.gates)
        {
            var g = MakePiece(new PieceData { open = Sides.N | Sides.S, isGate = true });
            Place(g, cell); gatePieces.Add(g);
        }

        foreach (var d in data.tray) tray.Add(MakePiece(d));
        foreach (var pf in data.prefilled) Place(MakePiece(pf.data), pf.cell);   // big levels: some pieces start on the board, in random cells

        RefreshCaps();
        LayoutTray();
        FrameCamera();
        Refresh();
        RestoreBallVisuals();
        PlayIntro();
        trayAnimate = true;
    }

    // Ball #1 is in the scene; the others are clones of it, created the first time a level needs them.
    void EnsureBalls(int pairs, int weights)
    {
        ballCount = pairs + weights;
        ball.gameObject.SetActive(true);
        if (balls.Count == 0) { balls.Add(ball); Hook(ball); }
        while (balls.Count < ballCount)
        {
            var clone = Instantiate(ball.gameObject, ball.transform.parent);
            clone.name = "Ball" + (balls.Count + 1);
            var b = clone.GetComponent<BallController>();
            foreach (var other in balls) other.IgnoreCollisionWith(b);
            balls.Add(b);
            Hook(b);
        }
        for (int i = 0; i < balls.Count; i++)
        {
            balls[i].gameObject.SetActive(i < ballCount);
            var sr = balls[i].GetComponent<SpriteRenderer>();
            int colorIndex = i < pairs ? i : PairColors.Weight;
            if (sr != null && Art != null) { sr.sprite = Art.Ball(colorIndex); sr.color = Color.white; }
            else if (sr != null) sr.color = PairColors.Get(colorIndex);
        }
    }

    void Hook(BallController b) { b.Finished += r => OnBallFinished(b, r); }

    // A blocked cell: dark rock tile with a lighter face. Nothing can be dropped here and it is solid.
    // A blocked cell. Nothing can be dropped here and it is solid.
    GameObject MakeRock(Vector2Int cell)
    {
        var go = new GameObject("rock");
        go.transform.position = CellCenter(cell);
        var sr = go.AddComponent<SpriteRenderer>();
        if (Art != null)
        {
            go.transform.localScale = Vector3.one * TileArtScale;
            sr.sprite = Art.rock; sr.sortingOrder = -1;
            go.AddComponent<BoxCollider2D>().size = Vector2.one / TileArtScale;
            return go;
        }
        go.transform.localScale = Vector3.one * 0.92f;
        sr.sprite = SlotSprite(); sr.color = new Color(0.25f, 0.31f, 0.37f); sr.sortingOrder = -1;
        go.AddComponent<BoxCollider2D>().size = Vector2.one / 0.92f;
        var face = new GameObject("face");
        face.transform.SetParent(go.transform, false);
        face.transform.localScale = Vector3.one * 0.62f;
        var fr = face.AddComponent<SpriteRenderer>();
        fr.sprite = SlotSprite(); fr.color = new Color(0.36f, 0.43f, 0.5f); fr.sortingOrder = 0;
        return go;
    }

    // A gap: an open pit. Nothing can be placed here and a ball that enters it without a booster launch falls in.
    // A gap: an open pit. Nothing can be placed here and a ball that enters it without a booster launch falls in.
    GameObject MakePit(Vector2Int cell)
    {
        var go = new GameObject("gap");
        go.transform.position = CellCenter(cell);
        var sr = go.AddComponent<SpriteRenderer>();
        if (Art != null)
        {
            go.transform.localScale = Vector3.one * TileArtScale;
            sr.sprite = Art.pit; sr.sortingOrder = -1;
            return go;
        }
        go.transform.localScale = Vector3.one * 0.96f;
        var c = PairColors.Pit;
        sr.sprite = SlotSprite(); sr.color = new Color(c.r + 0.1f, c.g + 0.1f, c.b + 0.12f); sr.sortingOrder = -1;
        var hole = new GameObject("hole");
        hole.transform.SetParent(go.transform, false);
        hole.transform.localScale = new Vector3(0.84f, 0.84f, 1f);
        var hr = hole.AddComponent<SpriteRenderer>();
        hr.sprite = SlotSprite(); hr.color = c; hr.sortingOrder = 0;
        return go;
    }

    // Rounded world-space panel (board background, tray card) from the skin's 9-sliced shape.
    GameObject Panel(string name, Vector2 center, Vector2 panelSize, Color color, int order)
    {
        var go = new GameObject(name);
        go.transform.position = center;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = UISkin.Current.roundedWorld; sr.drawMode = SpriteDrawMode.Sliced; sr.size = panelSize;
        sr.color = color; sr.sortingOrder = order;
        return go;
    }


    PipePiece MakePiece(PieceData d)
    {
        int steps = 0;
        PieceShape shape = d.isBall ? PieceShape.Ball : (d.isGoal || d.isPlate) ? PieceShape.Goal : PieceShapes.Classify(d.open, out steps);
        if (d.isBall || d.isGoal || d.isPlate)           // fixed tiles can face any side (e.g. a goal entered from below)
            for (int k = 0; k < 4; k++) if (SideUtil.Rotate(PieceShapes.BaseOpen(shape), k) == d.open) { steps = k; break; }
        var p = Instantiate(library.Get(shape));
        p.transform.rotation = Quaternion.Euler(0, 0, -90f * steps);   // clockwise quarter turns
        p.Init(d);
        return p;
    }

    void Place(PipePiece p, Vector2Int cell)
    {
        Tween.Kill(p.transform, "tray");
        p.ResetArt();
        grid[cell.y, cell.x] = p;
        p.Cell = cell;
        p.transform.position = CellCenter(cell);
        p.SetScale(1f);
        p.SetPhysical(true);
        p.SetSorting(0);
        p.SetAlpha(1f);
    }

    void LayoutTray()
    {
        // with the Figma art the tray sits on a white card a little below the board panel
        float trayTop = Art != null ? -(size + 0.85f) : -(size + 0.5f);
        trayOrigin = new Vector2((size - trayColumns * trayScale) * 0.5f, trayTop);
        for (int i = 0; i < tray.Count; i++)
        {
            var p = tray[i];
            Vector3 oldPos = p.transform.position; float oldScale = p.transform.localScale.x;
            Tween.Kill(p.transform, "tray");
            p.Cell = PipePiece.NoCell;
            p.transform.position = TraySlot(i);
            p.SetScale(trayScale * 0.72f);   // smaller than the slot so pipe ends don't overlap neighbours
            if (trayAnimate && ((Vector2)(oldPos - p.transform.position)).sqrMagnitude > 1e-4f)
                TrayTween(p, oldPos, oldScale, 0.28f, Ease.OutCubic);         // tray reflow (M4)
            p.SetPhysical(false);
            p.SetSorting(0);
            p.SetAlpha(1f);
        }
        if (trayCard != null)
        {
            float w = trayColumns * trayScale + 0.3f, h = trayRows * trayScale + 0.5f;
            var center = new Vector2(size * 0.5f, trayOrigin.y + 0.32f - h * 0.5f);
            var sr = trayCard.GetComponent<SpriteRenderer>(); sr.size = new Vector2(w, h); trayCard.transform.position = center;
            var er = trayEdge.GetComponent<SpriteRenderer>(); er.size = new Vector2(w, h); trayEdge.transform.position = center + Vector2.down * 0.06f;
            trayCaption.transform.position = new Vector3(size * 0.5f - w * 0.5f + 0.2f, trayOrigin.y + 0.24f, 0f);
        }
    }

    Vector2 TraySlot(int i) => trayOrigin + new Vector2((i % trayColumns + 0.5f) * trayScale,
                                                         -(i / trayColumns + 0.5f) * trayScale);

    // Short on pipe: every empty board cell is solid, so a ball waits at the end of the pipe instead of falling out.
    // Same rule on every level: the edge between two cells is solid unless both pieces have an opening there.
    // So a ball always stops at the end of its pipe when the next cell doesn't connect, and carries on
    // the moment the player places or swaps in a pipe that does. Edges next to a gap stay open (see the gap rule).
    void RefreshCaps()
    {
        if (data == null || grid == null) return;
        if (capRoot == null) { capRoot = new GameObject("edges"); scenery.Add(capRoot); }
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
                for (int k = 0; k < 2; k++)
                {
                    var cell = new Vector2Int(c, r);
                    var side = k == 0 ? Sides.E : Sides.S;
                    if (!InBoard(cell + SideUtil.GridDelta(side))) continue;
                    bool need = !Connects(cell, side);
                    var key = new Vector3Int(c, r, k);
                    if (!caps.TryGetValue(key, out var box))
                    {
                        if (!need) continue;
                        var go = new GameObject("edge " + c + "," + r + (k == 0 ? " E" : " S"));
                        go.transform.SetParent(capRoot.transform, false);
                        go.transform.position = k == 0 ? new Vector3(c + 1f, -(r + 0.5f), 0f) : new Vector3(c + 0.5f, -(r + 1f), 0f);
                        box = go.AddComponent<BoxCollider2D>();
                        box.size = k == 0 ? new Vector2(0.02f, 1f) : new Vector2(1f, 0.02f);
                        caps[key] = box;
                    }
                    box.enabled = need;
                }
    }

    // True when a ball can roll from 'cell' through 'side' into the neighbouring cell.
    bool Connects(Vector2Int cell, Sides side)
    {
        var n = cell + SideUtil.GridDelta(side);
        if (!InBoard(cell) || !InBoard(n)) return false;
        if (gaps.Contains(cell) || gaps.Contains(n)) return true;      // a pit never blocks: the gap rule decides
        var a = grid[cell.y, cell.x];
        var b = grid[n.y, n.x];
        return a != null && b != null && (a.Data.open & side) != 0 && (b.Data.open & SideUtil.Opposite(side)) != 0;
    }


    // Fits board + tray into the part of the portrait screen that is not covered by the UI.
    void FrameCamera()
    {
        cam.orthographic = true;
        var safe = Screen.safeArea;
        float top = topUiFraction + (Screen.height - safe.yMax) / Screen.height;
        float bottom = bottomUiFraction + safe.y / Screen.height;
        if (hud != null) { top = hud.TopPixels / Screen.height; bottom = hud.BottomPixels / Screen.height; }
        float usable = Mathf.Max(0.3f, 1f - top - bottom);

        float contentTop = 0.15f;
        float contentBottom = trayOrigin.y - trayRows * trayScale - (Art != null ? 0.3f : 0.15f);
        float contentH = contentTop - contentBottom;
        float contentW = Mathf.Max(size, trayColumns * trayScale) + (Art != null ? 1.0f : 0.4f);   // side margin around the board panel

        float s = Mathf.Max(contentW / (2f * cam.aspect), contentH / (2f * usable));
        cam.orthographicSize = s;
        float centerY = (contentTop + contentBottom) * 0.5f;
        cam.transform.position = new Vector3(size * 0.5f, centerY - s * (bottom - top), -10f);
        lastW = Screen.width; lastH = Screen.height;
    }

    // ---------- coordinates ----------
    static Vector2 CellCenter(Vector2Int c) => new Vector2(c.x + 0.5f, -(c.y + 0.5f));
    Vector2Int WorldToCell(Vector2 w) => new Vector2Int(Mathf.FloorToInt(w.x), Mathf.FloorToInt(-w.y));
    bool InBoard(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < size && c.y < size;

    // A piece is locked if it is fixed or a ball is inside it while rolling.
    bool IsLocked(Vector2Int cell)
    {
        var p = grid[cell.y, cell.x];
        if (p != null && p.Data.IsFixed) return true;
        for (int i = 0; i < ballCount; i++)
            if (balls[i].Running && WorldToCell(balls[i].Position) == cell) return true;
        return false;
    }

    // ---------- simulation ----------
    void FixedUpdate()
    {
        if (Physics2D.simulationMode == SimulationMode2D.FixedUpdate) SimStep(Time.fixedDeltaTime);
    }

    // One step of game rules after physics has moved the balls. Public so tests can step the game by hand.
    // One step of game rules after physics has moved the balls. Public so tests can step the game by hand.
    public void SimStep(float dt)
    {
        if (state != State.Run) return;
        simTime += dt;
        for (int i = 0; i < ballCount; i++)
        {
            balls[i].Tick(dt);
            if (state != State.Run) return;
        }

        bool moving = false;
        for (int i = 0; i < ballCount; i++)
        {
            var b = balls[i];
            if (!b.Running) continue;
            var pos = b.Position;
            if (i < lastPos.Count)
            {
                if ((pos - lastPos[i]).magnitude > stuckSpeed * dt) moving = true;   // measured movement, not velocity: a lift pushing into a wall doesn't count
                lastPos[i] = pos;
            }
            var cell = WorldToCell(pos);
            if (visited.Add(new Vector3Int(cell.x, cell.y, i))) lastProgress = simTime;
            if (gaps.Contains(cell))
            {
                if (simTime - b.boostTime > 0.4f) { FailAttempt("A ball fell into the gap. A booster pipe launches it across."); return; }
                continue;
            }
            if (!InBoard(cell)) continue;
            var p = grid[cell.y, cell.x];
            if (p == null && !rocks.Contains(cell))                                // left the pipes into an empty cell
            {
                FailAttempt("A ball fell out of the pipe. Adjust the pieces and drop again.");
                return;
            }
            if (p == null || p.Data.oneWay == Sides.None) continue;
            if (p.Data.lift) { b.Velocity = LiftVelocity(p, cell, pos); continue; } // powered: carried along the flow, even upward
            Vector2 dir = SideUtil.World(p.Data.oneWay);
            Vector2 v = b.Velocity;
            float dot = Vector2.Dot(v, dir);
            if (dot < 0f) b.Velocity = v - 1.6f * dot * dir;                     // one-way: bounce back
            if (p.Data.booster && !ReferenceEquals(b.lastBoost, p) && Vector2.Dot(pos - CellCenter(cell), dir) > -0.05f)
            {
                float t = 1.5f / boostSpeed;                                    // centre of booster -> far edge of the gap
                float lift = (0.08f + 0.5f * b.gravity * t * t) / t;            // lands centred in the next pipe
                b.Velocity = dir * boostSpeed + Vector2.up * lift;
                b.lastBoost = p; b.boostTime = simTime;
                PipeAudio.Play(Sfx.Boost);
            }
        }

        UpdateGates();

        if (moving)
        {
            idleTime = 0f;
            if (waitingForPipe) { waitingForPipe = false; UpdateText(); }
        }
        else
        {
            idleTime += dt;
            if (idleTime > 0.5f && AnyWaitingAtCap())
            {
                if (!waitingForPipe) { waitingForPipe = true; waits++; UpdateText(); }
                idleTime = 0.5f;                                                // wait as long as the player needs
                lastProgress = simTime;
                return;
            }
            if (idleTime > stuckSeconds) { FailAttempt("The ball got stuck. Adjust the pieces and drop again."); return; }
        }
        if (simTime - lastProgress > loopSeconds)
            FailAttempt("A ball can't get anywhere. Lift pipes carry it upward.");
    }

    // Velocity a lift gives a ball: along a straight lift, or around the arc of a lift corner, toward the flow side.
    Vector2 LiftVelocity(PipePiece p, Vector2Int cell, Vector2 pos)
    {
        Vector2 outDir = SideUtil.World(p.Data.oneWay);
        if (SideUtil.IsStraight(p.Data.open)) return outDir * liftSpeed;
        Vector2 inDir = SideUtil.World(p.Data.open & ~p.Data.oneWay);
        Vector2 r = pos - (CellCenter(cell) + (inDir + outDir) * 0.5f);      // from the arc centre (a corner of the cell)
        var t = new Vector2(-r.y, r.x);
        if (t.sqrMagnitude < 1e-6f) return outDir * liftSpeed;
        t.Normalize();
        if (Vector2.Dot(t, outDir) - Vector2.Dot(t, inDir) < 0f) t = -t;
        return t * liftSpeed;
    }


    // Gates are open only while a ball sits on a plate.
    void UpdateGates()
    {
        bool held = false;
        foreach (var kv in platePieces)
        {
            bool pressed = false;
            for (int i = 0; i < ballCount; i++)
                if ((balls[i].Running || balls[i].HasArrived) && WorldToCell(balls[i].Position) == kv.Key) pressed = true;
            kv.Value.SetPlatePressed(pressed);
            held |= pressed;
        }
        if (held && !gatesHeld && gatePieces.Count > 0) { PipeAudio.Play(Sfx.Gate); PipeAudio.Vibrate(15); }
        gatesHeld = held;
        foreach (var g in gatePieces) g.SetGateOpen(held);
    }

    // A rolling ball has stopped at an open pipe end that faces an empty cell (short-on-pipe levels).
    // A stopped ball is waiting (not stuck) when its pipe opens onto a cell the player can still fix:
    // an empty cell, or a movable piece that doesn't connect. Rocks, fixed tiles and the board edge can't be fixed.
    bool AnyWaitingAtCap() => TryWaitingCell(out _);

    // The cell the player has to fix for a waiting ball (empty, or a movable piece that doesn't connect).
    bool TryWaitingCell(out Vector2Int fix)
    {
        fix = default;
        for (int i = 0; i < ballCount; i++)
        {
            var b = balls[i];
            if (!b.Running) continue;
            var cell = WorldToCell(b.Position);
            if (!InBoard(cell)) continue;
            var p = grid[cell.y, cell.x];
            if (p == null) continue;
            foreach (var side in SideUtil.All)
            {
                if ((p.Data.open & side) == 0) continue;
                var n = cell + SideUtil.GridDelta(side);
                if (!InBoard(n) || gaps.Contains(n) || rocks.Contains(n) || Connects(cell, side)) continue;
                var q = grid[n.y, n.x];
                if (q == null || !q.Data.IsFixed) { fix = n; return true; }
            }
        }
        return false;
    }

    // A piece was placed next to a waiting ball: on a flat pipe nothing pulls the ball, so give it a push.
    // A pipe was placed next to a waiting ball: on a flat pipe nothing pulls the ball, so give it a push.
    void ResumeInto(Vector2Int placed)
    {
        for (int i = 0; i < ballCount; i++)
        {
            var b = balls[i];
            if (!b.Running || b.Velocity.magnitude > 0.6f) continue;
            var cell = WorldToCell(b.Position);
            var d = placed - cell;
            if (Mathf.Abs(d.x) + Mathf.Abs(d.y) != 1 || !InBoard(cell)) continue;
            var side = SideUtil.FromDelta(d.x, d.y);
            if ((side == Sides.E || side == Sides.W) && Connects(cell, side))
                b.Velocity = SideUtil.World(side) * resumeSpeed;
        }
        idleTime = 0f;
    }

    // ---------- input (mouse in the editor, touch on phones via mouse emulation) ----------
    Vector2 Lift => Application.isMobilePlatform ? Vector2.up * touchDragLift : Vector2.zero;

    bool OverUI()
    {
        if (EventSystem.current == null) return false;
        if (Input.touchCount > 0) return EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId);
        return EventSystem.current.IsPointerOverGameObject();
    }

    void Update()
    {
        if (state == State.Menu) return;
        if (Screen.width != lastW || Screen.height != lastH) FrameCamera();   // rotation / window resize
        UpdateWaitMark();
        if (state == State.Win) return;

        Vector2 w = cam.ScreenToWorldPoint(Input.mousePosition);
        if (Input.GetMouseButtonDown(0)) { if (!OverUI()) BeginDrag(w); }
        else if (dragged != null && Input.GetMouseButton(0)) DragTo(w + Lift);
        else if (dragged != null && Input.GetMouseButtonUp(0)) EndDrag(w + Lift);
    }

    void BeginDrag(Vector2 w)
    {
        PipePiece pick = null;
        var cell = WorldToCell(w);
        if (InBoard(cell))
        {
            var p = grid[cell.y, cell.x];
            if (p != null && !IsLocked(cell)) pick = p;
        }
        else
        {
            for (int i = 0; i < tray.Count; i++)
                if (Vector2.Distance(w, TraySlot(i)) < trayScale * 0.6f) { pick = tray[i]; break; }
        }
        if (pick == null) return;

        dragged = pick;
        ghost = MakePiece(pick.Data);                 // ghost follows the pointer; the original stays solid
        ghost.SetPhysical(false);
        ghost.SetSorting(50);
        ghost.transform.position = w + Lift;
        pick.SetAlpha(0.35f);
        PipeAudio.Play(Sfx.Pickup);

        // pickup (M4): the ghost grows to 1.12 with a soft shadow and tilts while it moves
        lastPointer = w + Lift;
        ghostBaseZ = ghost.transform.eulerAngles.z; ghostTilt = 0f;
        float from = pick.InBoard ? 1f : pick.transform.localScale.x;
        Tween.Scale(ghost.transform, Vector3.one * from, Vector3.one * 1.12f, 0.22f, Ease.OutBack);
        if (Art != null)
        {
            ghostShadow = new GameObject("shadow");
            ghostShadow.transform.SetParent(ghost.transform, false);
            var sr = ghostShadow.AddComponent<SpriteRenderer>();
            sr.sprite = Art.roundedWorld; sr.drawMode = SpriteDrawMode.Sliced; sr.size = Vector2.one * TileArtScale;
            sr.color = new Color(0.12f, 0.15f, 0.22f, 0.3f); sr.sortingOrder = 49;
            ghostShadow.transform.position = ghost.transform.position + ShadowOffset;
        }
        ShowTarget(w + Lift);
    }

    void EndDrag(Vector2 w)
    {
        var p = dragged; var g = ghost;
        dragged = null; ghost = null;
        if (targetMark != null) targetMark.SetActive(false);
        if (ghostShadow != null) { Kill(ghostShadow); ghostShadow = null; }
        if (g == null) { p.SetAlpha(1f); TryDrop(p, w); return; }

        g.transform.rotation = Quaternion.Euler(0, 0, ghostBaseZ);
        Vector3 origin = p.transform.position; float originScale = p.transform.localScale.x;
        Vector3 gPos = g.transform.position; float gScale = g.transform.localScale.x;
        var cell = WorldToCell(w);
        bool attempted = InBoard(cell) && !(p.InBoard && p.Cell == cell);
        if (TryDrop(p, w))
        {
            p.SetAlpha(1f);
            if (p.InBoard) { PipeAudio.Play(Sfx.Place); PipeAudio.Vibrate(12); }
            else PipeAudio.Play(Sfx.Pickup, 0.8f);
            Kill(g.gameObject);
            if (p.InBoard) p.Snap(gPos, gScale);                    // snap (M4)
            else                                                   // back into the tray
            {
                // LayoutTray's reflow tween has already pulled the piece back to its old board cell,
                // so put it in its slot first: TrayTween animates toward the piece's current position.
                Tween.Kill(p.transform, "tray");
                p.transform.position = TraySlot(tray.IndexOf(p));
                p.SetScale(trayScale * 0.72f);
                TrayTween(p, gPos, gScale, 0.3f, Ease.OutCubic);
            }
            return;
        }
        FlyBack(g, p, origin, originScale, attempted);              // reject (M4)
    }

    void CancelDrag()
    {
        if (dragged != null) dragged.SetAlpha(1f);
        dragged = null;
        ghostShadow = null;                         // child of the ghost
        if (targetMark != null) targetMark.SetActive(false);
        if (ghost != null) Kill(ghost.gameObject);
        ghost = null;
    }

    // Returns true when the drop changed something (counts as a move).
    bool TryDrop(PipePiece p, Vector2 w)
    {
        var cell = WorldToCell(w);
        bool placedOnBoard = false;
        if (InBoard(cell))
        {
            if (!CanDropAt(p, cell)) return false;    // rock, gap, same cell, or a locked piece

            var other = grid[cell.y, cell.x];
            if (p.InBoard)
            {
                grid[p.Cell.y, p.Cell.x] = null;
                if (other != null) { Place(other, p.Cell); other.SlideFrom(CellCenter(cell)); }   // swap
            }
            else
            {
                int i = tray.IndexOf(p);
                if (other != null) { grid[cell.y, cell.x] = null; tray[i] = other; }
                else tray.RemoveAt(i);
            }
            Place(p, cell);
            placedOnBoard = true;
        }
        else if (p.InBoard && !IsLocked(p.Cell))
        {
            grid[p.Cell.y, p.Cell.x] = null;
            tray.Add(p);                                  // back to the tray
        }
        else return false;

        moves++;
        RefreshCaps();
        if (placedOnBoard && state == State.Run) ResumeInto(cell);
        LayoutTray();
        UpdateText();
        return true;
    }

    // ---------- results, stars & UI ----------
    // Every coloured ball must reach the goal of its own colour. Grey weight balls only need to sit on their plate.
    void OnBallFinished(BallController b, BallResult r)
    {
        if (state != State.Run) return;
        if (r == BallResult.FellOut) { FailAttempt("A ball fell off the board. Adjust the pieces and drop again."); return; }
        if (r != BallResult.Won || b.IsWeight) return;
        ArriveFx(b);

        for (int i = 0; i < data.Pairs; i++) if (!balls[i].HasArrived) return;
        state = State.Win;
        PipeAudio.Vibrate(40);                                       // the win jingle plays with the win screen
        if (previewing) { }                                          // trying a theme records nothing
        else if (endless != null) endless.RecordWin(StarCount());   // first clear of a stage adds its stars to the shop balance
        else
        {
            PipeProgress.Record(level, StarCount());                // stars beyond your best add to the shop balance
            if (level >= LevelCurve.LevelCount) PrepareEndless();   // so the first endless stage is ready behind the win screen
        }
        Refresh();
    }

    void FailAttempt(string message)
    {
        PipeAudio.Play(Sfx.Fail);
        PipeAudio.Vibrate(30);
        for (int i = 0; i < ballCount; i++) balls[i].ResetToSpawn();
        RestoreBallVisuals();
        foreach (var g in gatePieces) g.SetGateOpen(false);
        foreach (var p in platePieces.Values) p.SetPlatePressed(false);
        failMessage = message;
        waitingForPipe = false;
        state = State.Stuck;
        Refresh();
    }

    // 1 star for reaching the goal, +1 for few enough moves, +1 if the ball didn't wait more than the level needs.
    int StarCount() => 1 + (moves <= data.starMoves ? 1 : 0) + (waits <= data.starWaits ? 1 : 0);

    string WaitGoal() => data.starWaits == 0 ? "no waiting" : data.starWaits == 1 ? "1 wait" : $"{data.starWaits} waits";

    void ShowStars()
    {
        EnsureStarRow();
        int n = StarCount();
        for (int i = 0; i < 3; i++)
            stars[i].color = i < n ? new Color(1f, 0.78f, 0.1f) : new Color(0.68f, 0.76f, 0.8f, 0.9f);
    }

    void EnsureStarRow()
    {
        if (starRow != null) return;
        var parent = (RectTransform)dropButton.transform.parent;      // the canvas
        starRow = new GameObject("StarRow", typeof(RectTransform));
        var rt = (RectTransform)starRow.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 230f);                   // just above the buttons
        rt.sizeDelta = new Vector2(520f, 130f);

        stars = new Image[3];
        for (int i = 0; i < 3; i++)
        {
            var go = new GameObject("Star" + i, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(rt, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(130f, 130f);
            ((RectTransform)go.transform).anchoredPosition = new Vector2((i - 1) * 170f, 0f);
            var img = go.GetComponent<Image>();
            img.sprite = StarSprite();
            img.raycastTarget = false;
            stars[i] = img;
        }
        starRow.SetActive(false);
    }

    void Refresh()
    {
        bool inLevel = state != State.Menu;
        if (hud != null)
        {
            hud.SetVisible(inLevel);
            hud.SetDrop(hasDropped ? "Drop again" : "Drop ball", inLevel && state != State.Win);
            if (state == State.Win && data != null && previewing)
                hud.ShowWin("PREVIEW", ThemeShop.Current.name, StarCount(), moves, data.starMoves, waits, data.starWaits, "Back to shop");
            else if (state == State.Win && data != null && endless != null)
                hud.ShowWin("ENDLESS " + endless.Stage, "Stage cleared!",
                            StarCount(), moves, data.starMoves, waits, data.starWaits, "Next stage");
            else if (state == State.Win && data != null)
                hud.ShowWin("LEVEL " + level, "Level complete!", StarCount(), moves, data.starMoves, waits, data.starWaits,
                            level < LevelCurve.LevelCount ? "Next level" : PipeProgress.EndlessUnlocked ? "Endless mode" : "All levels");
            else hud.HideWin();
        }
        if (inLevel) UpdateText();
    }

    static void SetLabel(GameObject go, string text)
    {
        var t = go.GetComponentInChildren<TMP_Text>(true);
        if (t != null) { t.text = text; return; }
        var u = go.GetComponentInChildren<Text>(true);
        if (u != null) u.text = text;
    }

    // value/limit, turning red once the limit for that star is passed
    static string Counter(int value, int limit) =>
        value <= limit ? $"{value}/{limit}" : $"<color=#C0392B>{value}/{limit}</color>";

    string Intro()
    {
        var hints = new List<string>();
        bool combo = data.shortOnPipe || data.HasGates || data.HasGaps;
        if (data.freeLayout && !combo) return data.Pairs > 1 ? "Lift pipes carry the balls up. Starts and goals can be anywhere." : "Lift pipes carry the ball up. The goal can be anywhere.";
        if (data.shortOnPipe) hints.Add("Short on pipe: reuse pieces the ball has passed");
        if (data.HasGates) hints.Add("The grey ball holds the plate to open the gate");
        if (data.HasGaps) hints.Add("Boosters launch the ball over gaps");
        if (hints.Count == 1 && !data.freeLayout) return hints[0] + ".";
        if (hints.Count > 0)
        {
            var shortHints = new List<string>();                                  // combined levels: keep it to one line
            if (data.freeLayout) shortHints.Add("Lifts carry the ball up");
            if (data.shortOnPipe) shortHints.Add("Reuse pipes");
            if (data.HasGates) shortHints.Add("Grey ball opens the gate");
            if (data.HasGaps) shortHints.Add("Boost over gaps");
            return string.Join(" · ", shortHints);
        }
        if (data.Pairs > 1) return data.crossing ? "Two balls: their paths must cross." : "Two balls: match each to its colour.";
        return "Place the pieces, then drop the ball.";
    }

    void UpdateText()
    {
        if (data == null || state == State.Menu || hud == null) return;
        var tags = new List<string>();
        if (previewing) tags.Add("PREVIEW");
        if (data.freeLayout) tags.Add("LIFTS");
        if (data.Pairs > 1) tags.Add(data.crossing ? "2 BALLS · CROSS" : "2 BALLS");
        if (data.shortOnPipe) tags.Add("REUSE PIPES");
        if (data.HasGates) tags.Add("GATE");
        if (data.HasGaps) tags.Add("GAP");
        hud.SetTitle(previewing ? ThemeShop.Current.name : endless != null ? $"Endless {endless.Stage}" : $"Level {level}", $"{size}×{size} BOARD", tags);
        hud.SetCounters(moves, data.starMoves, waits, data.starWaits);
        string msg = ""; bool warn = false;
        if (state == State.Ready) msg = Intro();
        else if (state == State.Run && waitingForPipe)
            msg = data.shortOnPipe ? "Waiting for pipe: move a piece the ball has passed." : "Waiting: connect the next pipe to keep it rolling.";
        else if (state == State.Stuck) { msg = failMessage; warn = true; }
        hud.SetMessage(msg, warn);
    }

    static Sprite SlotSprite()
    {
        if (slotSprite == null)
        {
            var t = new Texture2D(1, 1); t.SetPixel(0, 0, Color.white); t.Apply();
            slotSprite = Sprite.Create(t, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        }
        return slotSprite;
    }

    // Five-pointed star drawn once into a texture (the default UI font has no star glyph). Also used by the level menu.
    public static Sprite StarSprite()
    {
        if (starSprite != null) return starSprite;
        const int S = 128;
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float ang = Mathf.PI / 2f + i * Mathf.PI / 5f;
            float rad = (i % 2 == 0) ? 0.47f : 0.2f;
            pts[i] = new Vector2(0.5f + Mathf.Cos(ang) * rad, 0.5f + Mathf.Sin(ang) * rad);
        }
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int hit = 0;
                for (int sy = 0; sy < 3; sy++)
                    for (int sx = 0; sx < 3; sx++)
                        if (InsidePolygon(pts, new Vector2((x + (sx + 0.5f) / 3f) / S, (y + (sy + 0.5f) / 3f) / S))) hit++;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, hit / 9f));
            }
        tex.Apply();
        starSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
        return starSprite;
    }

    static bool InsidePolygon(Vector2[] poly, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        return inside;
    }

    // ---------- motion (Figma M1, M4, M5) ----------
    static readonly Vector3 ShadowOffset = new Vector3(0.06f, -0.18f, 0f);

    bool CanDropAt(PipePiece p, Vector2Int cell)
    {
        if (p == null || !InBoard(cell) || rocks.Contains(cell) || gaps.Contains(cell)) return false;
        if (p.InBoard && p.Cell == cell) return false;
        if (p.InBoard && IsLocked(p.Cell)) return false;   // a ball rolled into it while dragging
        return !IsLocked(cell);                            // target is fixed or holds a ball
    }

    void DragTo(Vector2 pos)
    {
        if (ghost == null) return;
        float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-3f);
        float vx = (pos.x - lastPointer.x) / dt;
        lastPointer = pos;
        ghostTilt = Mathf.Lerp(ghostTilt, Mathf.Clamp(-vx * 2.5f, -10f, 10f), 1f - Mathf.Exp(-14f * dt));
        ghost.transform.position = pos;
        ghost.transform.rotation = Quaternion.Euler(0, 0, ghostBaseZ + ghostTilt);
        if (ghostShadow != null) ghostShadow.transform.position = (Vector3)pos + ShadowOffset;
        ShowTarget(pos);
    }

    // Pulsing orange outline on the cell the dragged piece would land in.
    void ShowTarget(Vector2 pos)
    {
        if (targetMark == null) return;
        var cell = WorldToCell(pos);
        bool ok = CanDropAt(dragged, cell);
        if (targetMark.activeSelf != ok) targetMark.SetActive(ok);
        if (!ok) return;
        float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 0.8f);
        targetMark.transform.position = CellCenter(cell);
        targetMark.transform.localScale = Vector3.one * (1f + 0.03f * k);
        var c = Theme.Orange; c.a = 0.55f + 0.45f * k;
        targetMark.GetComponent<SpriteRenderer>().color = c;
    }

    // Waiting pulse (M5): the cell to fix breathes (scale 1 to 1.08, opacity 0.35 to 1, 1 s period).
    void UpdateWaitMark()
    {
        if (waitMark == null) return;
        Vector2Int cell = default;
        bool on = state == State.Run && waitingForPipe && TryWaitingCell(out cell);
        if (waitMark.activeSelf != on) waitMark.SetActive(on);
        if (!on) return;
        float k = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f);
        waitMark.transform.position = CellCenter(cell);
        waitMark.transform.localScale = Vector3.one * Mathf.Lerp(1f, 1.08f, k);
        var c = Theme.Orange; c.a = Mathf.Lerp(0.35f, 1f, k);
        waitMark.GetComponent<SpriteRenderer>().color = c;
    }

    GameObject MakeMark(string name, int order, float markSize)
    {
        var go = new GameObject(name);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = OutlineSprite(); sr.drawMode = SpriteDrawMode.Sliced; sr.size = Vector2.one * markSize;
        sr.color = Theme.Orange; sr.sortingOrder = order;
        go.SetActive(false);
        scenery.Add(go);
        return go;
    }

    // Rejected drop: shake with a red flash, then fly back to where the piece came from.
    void FlyBack(PipePiece g, PipePiece p, Vector3 origin, float originScale, bool shake)
    {
        flyers.Add(g.gameObject);
        if (shake) { PipeAudio.Play(Sfx.Reject); PipeAudio.Vibrate(35); }   // dropped on a cell it can't go
        else PipeAudio.Play(Sfx.Pickup, 0.7f, 0.6f);                        // let go off the board: just slides back
        var t = g.transform;
        Tween.Kill(t, "scale");
        Vector3 start = t.position; float s0 = t.localScale.x;
        float delay = 0f;
        if (shake)
        {
            g.Flash(Theme.Red, 0.55f);
            Tween.Run(t, "shake", 0.28f, Ease.Linear, k => t.position = start + Vector3.right * Mathf.Sin(k * Mathf.PI * 6f) * 0.09f * (1f - k));
            delay = 0.28f;
        }
        Tween.Run(g, "fly", 0.3f, Ease.OutCubic, k =>
        {
            t.position = Vector3.LerpUnclamped(start, origin, k);
            t.localScale = Vector3.one * Mathf.LerpUnclamped(s0, originScale, k);
            if (shake) g.Flash(Theme.Red, 0.55f * (1f - k));
        }, delay, () =>
        {
            flyers.Remove(g.gameObject);
            Kill(g.gameObject);
            if (p != null && dragged != p) p.SetAlpha(1f);
        });
    }

    // Moves a (non-physical) tray piece from where it was to its current slot.
    void TrayTween(PipePiece p, Vector3 fromPos, float fromScale, float duration, Ease ease, float delay = 0f)
    {
        var t = p.transform;
        Vector3 toPos = t.position; float toScale = t.localScale.x;
        Tween.Run(t, "tray", duration, ease, k =>
        {
            t.position = Vector3.LerpUnclamped(fromPos, toPos, k);
            t.localScale = Vector3.one * Mathf.LerpUnclamped(fromScale, toScale, k);
        }, delay);
    }

    void RestoreBallVisuals()
    {
        foreach (var b in balls)
        {
            if (b == null) continue;
            Tween.Kill(b.transform);
            b.transform.localScale = ballScale;
            var sr = b.GetComponent<SpriteRenderer>();
            if (sr != null) { Tween.Kill(sr); var c = sr.color; c.a = 1f; sr.color = c; }
        }
    }

    // Ball arrival (M1): the ball sinks into its goal, the goal tile pops and a ring bursts out.
    void ArriveFx(BallController b)
    {
        int i = balls.IndexOf(b);
        if (i < 0 || data == null || i >= data.Pairs) return;
        PipeAudio.Play(Sfx.Goal);
        PipeAudio.Vibrate(25);
        var cell = data.goalCells[i];
        var goal = InBoard(cell) ? grid[cell.y, cell.x] : null;
        var t = b.transform; var s0 = ballScale;
        var sr = b.GetComponent<SpriteRenderer>();
        Tween.Run(t, "arrive", 0.32f, Ease.InCubic, k =>
        {
            t.localScale = s0 * Mathf.Lerp(1f, 0.4f, k);
            if (sr != null) { var c = sr.color; c.a = 1f - k; sr.color = c; }
        });
        if (goal != null) goal.Pop(1.18f, 0.5f, 0.12f);
        Burst(CellCenter(cell), PairColors.Get(i), 0.12f);
    }

    void Burst(Vector2 at, Color color, float delay)
    {
        var go = new GameObject("burst");
        go.transform.position = at;
        scenery.Add(go);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = RingSprite(); sr.sortingOrder = 30; sr.color = new Color(color.r, color.g, color.b, 0f);
        Tween.Run(go, "burst", 0.55f, Ease.OutCubic, k =>
        {
            go.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.7f, k);
            sr.color = new Color(color.r, color.g, color.b, 0.9f * (1f - k));
        }, delay, () => go.SetActive(false));
    }

    // Level intro (M5): the board settles, cells pop in row by row, pieces follow, the tray slides up.
    float IntroBase => introFull ? 0.15f : 0f;
    float IntroDelay(Vector2Int c) => IntroBase + c.y * 0.08f + c.x * 0.03f;

    void PlayIntro()
    {
        if (hud != null) hud.PlayIntro(introFull);
        if (Art == null) return;
        float b = IntroBase;
        foreach (var go in scenery)
        {
            if (go == null) continue;
            var t = go.transform;
            switch (go.name)
            {
                case "slot":
                    Tween.Scale(t, Vector3.zero, t.localScale, 0.38f, Ease.OutBack, IntroDelay(WorldToCell(t.position)));
                    break;
                case "rock":
                case "gap":
                    Tween.Fade(go.GetComponent<SpriteRenderer>(), 0f, 1f, 0.3f, Ease.OutCubic, IntroDelay(WorldToCell(t.position)));
                    break;
                case "board-panel":
                    Tween.Scale(t, Vector3.one * 0.94f, Vector3.one, 0.5f, Ease.Gentle, b);
                    Tween.Fade(go.GetComponent<SpriteRenderer>(), 0f, 1f, 0.25f, Ease.OutCubic, b);
                    break;
                case "tray-card":
                case "tray-edge":
                case "tray-caption":
                    Tween.Move(t, t.position + Vector3.down * 2f, t.position, 0.5f, Ease.OutBack, b + 0.35f);
                    break;
            }
        }
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
                if (grid[r, c] != null) grid[r, c].PopIn(IntroDelay(new Vector2Int(c, r)) + 0.05f);
        for (int i = 0; i < tray.Count; i++)
        {
            var t = tray[i].transform;
            TrayTween(tray[i], t.position + Vector3.down * 2f, t.localScale.x, 0.5f, Ease.OutBack, b + 0.4f + i * 0.03f);
        }
        for (int i = 0; i < ballCount; i++)
        {
            var sr = balls[i].GetComponent<SpriteRenderer>();
            if (sr != null) Tween.Fade(sr, 0f, 1f, 0.25f, Ease.OutCubic, b + 0.35f);
        }
    }

    // 9-sliced rounded outline (drop target, waiting pulse).
    static Sprite OutlineSprite()
    {
        if (outlineSprite != null) return outlineSprite;
        const int S = 96; const float half = S / 2f - 1.5f, rad = 26f, thick = 8f;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                var q = new Vector2(Mathf.Abs(x + 0.5f - S / 2f), Mathf.Abs(y + 0.5f - S / 2f)) - Vector2.one * (half - rad);
                float d = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - rad;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + thick + 0.5f)));
            }
        tex.Apply();
        outlineSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 192f, 0, SpriteMeshType.FullRect, new Vector4(32, 32, 32, 32));
        return outlineSprite;
    }

    // Thin ring, 1 world unit across (goal burst).
    static Sprite RingSprite()
    {
        if (ringSprite != null) return ringSprite;
        const int S = 128; const float rad = 61f, thick = 7f;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = new Vector2(x + 0.5f - S / 2f, y + 0.5f - S / 2f).magnitude - rad;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + thick + 0.5f)));
            }
        tex.Apply();
        ringSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
        return ringSprite;
    }

#if UNITY_EDITOR
    // ---------- test hooks (editor only) ----------
    public LevelData DebugData => data;
    public string DebugState => state.ToString();
    public bool DebugWaiting => waitingForPipe;
    public string DebugFail => failMessage;
    public List<BallController> DebugBalls => balls;
    public int DebugBallCount => ballCount;
    public int DebugStars => StarCount();
    public int DebugWaits => waits;
    public bool DebugGateOpen => gatePieces.Count > 0 && gatePieces[0].GateOpen;

    // Puts the intended solution on the board (minus the cells in 'omit'), with an empty tray.
    public void DebugBuildSolution(IEnumerable<Vector2Int> omit)
    {
        var skip = new HashSet<Vector2Int>(omit);
        foreach (var p in tray) if (p) DestroyImmediate(p.gameObject);
        tray.Clear();
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
                if (grid[r, c] != null && !grid[r, c].Data.IsFixed) { DestroyImmediate(grid[r, c].gameObject); grid[r, c] = null; }
        foreach (var sp in data.solutionPieces)
            if (!skip.Contains(sp.cell)) Place(MakePiece(sp.data), sp.cell);
        RefreshCaps();
    }

    public void DebugReplace(Vector2Int cell, PieceData d)
    {
        if (grid[cell.y, cell.x] != null) DestroyImmediate(grid[cell.y, cell.x].gameObject);
        grid[cell.y, cell.x] = null;
        if (d != null) Place(MakePiece(d), cell);
        RefreshCaps();
    }

    // Drags a brand-new piece from the tray onto a cell, exactly like a player would. Returns true if it was placed.
    public bool DebugPlaceNew(PieceData d, Vector2Int cell)
    {
        var p = MakePiece(d);
        tray.Add(p);
        LayoutTray();
        int before = moves;
        TryDrop(p, CellCenter(cell));
        return moves > before;
    }

    // Moves a board piece exactly like a player drag would (same locking rules). Returns true if it moved.
    public bool DebugMove(Vector2Int from, Vector2Int to)
    {
        var p = grid[from.y, from.x];
        if (p == null) return false;
        int before = moves;
        TryDrop(p, CellCenter(to));
        return moves > before;
    }
#endif
}