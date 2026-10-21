using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Board top-left is world (0,0); cell (col,row) has its centre at (col+0.5, -(row+0.5)).
// The tray sits below the board. Pieces can be moved at any time EXCEPT the piece the ball is inside.
public class GameManager : MonoBehaviour
{
    [Header("Scene references")]
    public Camera cam;
    public PieceLibrary library;         // maps each shape to its prefab (see PipeDropSetup menu)
    public BallController ball;          // a GameObject with Rigidbody2D + CircleCollider2D + BallController
    public TMP_Text titleText;
    public TMP_Text statusText;
    public GameObject nextButton;        // hidden until the level is won

    [Header("Tray")]
    public int trayColumns = 8;
    public float trayScale = 0.8f;

    int level = 1, size, moves;
    LevelData data;
    PipePiece[,] grid;
    readonly List<PipePiece> tray = new List<PipePiece>();
    readonly List<GameObject> scenery = new List<GameObject>();
    Vector2 trayOrigin;
    enum State { Ready, Run, Stuck, Win }
    State state;

    // drag
    PipePiece dragged, ghost;

    static Sprite slotSprite;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        ball.Finished += OnBallFinished;
        StartLevel();
    }

    // ---------- UI button hooks ----------
    public void DropBall() { if (state == State.Win) return; ball.Drop(); state = State.Run; UpdateText(); }
    public void NewLayout() => StartLevel();
    public void NextLevel() { level++; StartLevel(); }

    // ---------- level setup ----------
    void StartLevel()
    {
        foreach (var go in scenery) Destroy(go);
        scenery.Clear();
        foreach (var p in tray) if (p) Destroy(p.gameObject);
        tray.Clear();
        if (grid != null) foreach (var p in grid) if (p) Destroy(p.gameObject);

        data = LevelGenerator.Generate(level);
        size = data.size; moves = 0; state = State.Ready;
        grid = new PipePiece[size, size];
        if (nextButton) nextButton.SetActive(false);

        for (int r = 0; r < size; r++)               // empty slot backgrounds
            for (int c = 0; c < size; c++)
            {
                var go = new GameObject("slot");
                go.transform.position = CellCenter(new Vector2Int(c, r));
                go.transform.localScale = Vector3.one * 0.92f;
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = SlotSprite(); sr.color = new Color(0.8f, 0.86f, 0.89f); sr.sortingOrder = -2;
                scenery.Add(go);
            }

        var ballTile = MakePiece(new PieceData { open = Sides.S, isBall = true });
        var goalTile = MakePiece(new PieceData { open = Sides.N, isGoal = true });
        Place(ballTile, new Vector2Int(data.ballCol, 0));
        Place(goalTile, new Vector2Int(data.goalCol, size - 1));

        foreach (var d in data.tray) tray.Add(MakePiece(d));
        LayoutTray();

        ball.Setup(CellCenter(new Vector2Int(data.ballCol, 0)), CellCenter(new Vector2Int(data.goalCol, size - 1)));
        FrameCamera();
        UpdateText();
    }

    PipePiece MakePiece(PieceData d)
    {
        int steps = 0;
        PieceShape shape = d.isBall ? PieceShape.Ball : d.isGoal ? PieceShape.Goal : PieceShapes.Classify(d.open, out steps);
        var p = Instantiate(library.Get(shape));
        p.transform.rotation = Quaternion.Euler(0, 0, -90f * steps);   // clockwise quarter turns
        p.Init(d);
        return p;
    }

    void Place(PipePiece p, Vector2Int cell)
    {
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
        int rowsNeeded = Mathf.Max(1, Mathf.CeilToInt(tray.Count / (float)trayColumns));
        float width = trayColumns * trayScale;
        trayOrigin = new Vector2((size - width) * 0.5f, -(size + 0.6f));
        for (int i = 0; i < tray.Count; i++)
        {
            var p = tray[i];
            p.Cell = PipePiece.NoCell;
            p.transform.position = TraySlot(i);
            p.SetScale(trayScale);
            p.SetPhysical(false);
            p.SetSorting(0);
            p.SetAlpha(1f);
        }
        FrameCamera();
    }

    Vector2 TraySlot(int i) => trayOrigin + new Vector2((i % trayColumns + 0.5f) * trayScale,
                                                         -(i / trayColumns + 0.5f) * trayScale);

    void FrameCamera()
    {
        int rows = Mathf.Max(1, Mathf.CeilToInt(tray.Count / (float)trayColumns));
        float h = size + 0.6f + rows * trayScale + 1.2f;
        float w = Mathf.Max(size, trayColumns * trayScale) + 1f;
        cam.orthographic = true;
        cam.orthographicSize = Mathf.Max(h * 0.5f, w * 0.5f / cam.aspect);
        cam.transform.position = new Vector3(size * 0.5f, -h * 0.5f + 0.5f, -10f);
    }

    // ---------- coordinates ----------
    static Vector2 CellCenter(Vector2Int c) => new Vector2(c.x + 0.5f, -(c.y + 0.5f));
    Vector2Int WorldToCell(Vector2 w) => new Vector2Int(Mathf.FloorToInt(w.x), Mathf.FloorToInt(-w.y));
    bool InBoard(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < size && c.y < size;

    // A piece is locked if it is fixed or the ball is inside it while rolling.
    bool IsLocked(Vector2Int cell)
    {
        var p = grid[cell.y, cell.x];
        if (p != null && p.Data.IsFixed) return true;
        return ball.Running && WorldToCell(ball.transform.position) == cell;
    }

    // ---------- input (legacy Input Manager; touches are mapped to the mouse) ----------
    void Update()
    {
        if (state == State.Win) return;
        Vector2 w = cam.ScreenToWorldPoint(Input.mousePosition);

        if (Input.GetMouseButtonDown(0)) BeginDrag(w);
        else if (dragged != null && Input.GetMouseButton(0)) ghost.transform.position = w;
        else if (dragged != null && Input.GetMouseButtonUp(0)) EndDrag(w);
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
                if (Vector2.Distance(w, TraySlot(i)) < trayScale * 0.5f) { pick = tray[i]; break; }
        }
        if (pick == null) return;

        dragged = pick;
        ghost = MakePiece(pick.Data);                 // ghost follows the pointer; the original stays solid
        ghost.SetPhysical(false);
        ghost.SetSorting(50);
        ghost.transform.position = w;
        pick.SetAlpha(0.35f);
    }

    void EndDrag(Vector2 w)
    {
        var p = dragged; dragged = null;
        Destroy(ghost.gameObject); ghost = null;
        p.SetAlpha(1f);
        TryDrop(p, w);
    }

    void TryDrop(PipePiece p, Vector2 w)
    {
        var cell = WorldToCell(w);
        if (InBoard(cell))
        {
            if (p.InBoard && p.Cell == cell) return;
            if (p.InBoard && IsLocked(p.Cell)) return;   // ball rolled into it while dragging
            if (IsLocked(cell)) return;                  // target is fixed or holds the ball

            var other = grid[cell.y, cell.x];
            if (p.InBoard)
            {
                grid[p.Cell.y, p.Cell.x] = null;
                if (other != null) Place(other, p.Cell);        // swap
            }
            else
            {
                int i = tray.IndexOf(p);
                if (other != null) { grid[cell.y, cell.x] = null; tray[i] = other; }
                else tray.RemoveAt(i);
            }
            Place(p, cell);
        }
        else if (p.InBoard && !IsLocked(p.Cell))
        {
            grid[p.Cell.y, p.Cell.x] = null;
            tray.Add(p);                                  // back to the tray
        }
        else return;

        moves++;
        LayoutTray();
        UpdateText();
    }

    // ---------- results ----------
    void OnBallFinished(BallResult r)
    {
        state = r == BallResult.Won ? State.Win : State.Stuck;
        if (state == State.Win && nextButton) nextButton.SetActive(true);
        UpdateText();
    }

    void UpdateText()
    {
        if (titleText) titleText.text = $"Level {level} · {size}×{size}";
        if (!statusText) return;
        statusText.text = state switch
        {
            State.Ready => "Fill the board from the tray, then drop the ball.",
            State.Run => $"Rolling · {moves} moves",
            State.Stuck => "The ball got stuck. Adjust pieces and drop again.",
            _ => $"Goal reached in {moves} moves."
        };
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
}