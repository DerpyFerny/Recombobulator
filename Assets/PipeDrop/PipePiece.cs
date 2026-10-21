using System.Collections.Generic;
using UnityEngine;

// Put this on a piece PREFAB. The prefab is drawn in its base orientation (see PieceShapes.BaseOpen);
// GameManager rotates the root in 90-degree steps to get the other orientations.
// A cell is 1x1 Unity unit. The hollow channel is 2*R wide and the ball radius is 0.1.
public class PipePiece : MonoBehaviour
{
    public const float R = 0.18f;
    public static readonly Vector2Int NoCell = new Vector2Int(-1, -1);

    [Header("Prefab setup")]
    public PieceShape shape = PieceShape.Straight;
    [Tooltip("Generate the hollow-channel wall colliders from the shape. Turn off if you hand-made colliders on the prefab.")]
    public bool generateColliders = true;
    [Tooltip("Draw a simple placeholder look. Turn off once you add your own sprites/art as children of the prefab.")]
    public bool useDefaultVisual = true;
    [Tooltip("Optional child object (sprite pointing UP) shown only on one-way pieces. It is rotated to the allowed direction.")]
    public GameObject oneWayArrow;

    public PieceData Data { get; private set; }
    public Vector2Int Cell = NoCell;             // (col,row) on the board, or NoCell when in the tray
    public bool InBoard => Cell.x >= 0;

    struct SpriteInfo { public SpriteRenderer sr; public int order; public Color col; }
    readonly List<SpriteInfo> sprites = new List<SpriteInfo>();
    Collider2D[] cols;
    Sides BaseOpen => PieceShapes.BaseOpen(shape);

    static Sprite square, circle, triangle;
    static readonly Color TileColor = new Color(0.98f, 0.99f, 1f);
    static readonly Color PipeColor = new Color(0.15f, 0.31f, 0.42f);
    static readonly Color AccentColor = new Color(0.91f, 0.54f, 0.05f);
    static readonly Color GoalColor = new Color(0.12f, 0.62f, 0.42f);

    // Call after instantiating and rotating the prefab root.
    public void Init(PieceData data)
    {
        Data = data;
        if (useDefaultVisual) BuildDefaultVisual();
        if (generateColliders) BuildColliders();
        if (Data.oneWay != Sides.None) AddOneWayTrigger();
        SetupArrow();

        foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true))
            sprites.Add(new SpriteInfo { sr = sr, order = sr.sortingOrder, col = sr.color });
        cols = GetComponentsInChildren<Collider2D>(true);
    }

    // ---- state helpers used by GameManager ----
    public void SetPhysical(bool on) { foreach (var c in cols) c.enabled = on; }
    public void SetScale(float s) => transform.localScale = Vector3.one * s;
    public void SetSorting(int baseOrder) { foreach (var i in sprites) i.sr.sortingOrder = i.order + baseOrder; }
    public void SetAlpha(float a) { foreach (var i in sprites) i.sr.color = new Color(i.col.r, i.col.g, i.col.b, i.col.a * a); }

    void SetupArrow()
    {
        if (oneWayArrow == null) return;
        bool on = Data.oneWay != Sides.None;
        oneWayArrow.SetActive(on);
        if (!on) return;
        Vector2 d = SideUtil.World(Data.oneWay);   // world direction, independent of the piece rotation
        oneWayArrow.transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
    }

    // ---- skeleton (centre line of the channel), local space, y up ----
    List<Vector2[]> Skeleton()
    {
        var list = new List<Vector2[]>();
        var sides = new List<Sides>();
        foreach (var k in SideUtil.All) if ((BaseOpen & k) != 0) sides.Add(k);

        if (sides.Count == 2 && !SideUtil.IsStraight(BaseOpen))
        {
            Vector2 a = SideUtil.World(sides[0]), b = SideUtil.World(sides[1]);
            list.Add(Arc((a + b) * 0.5f, a, b, 0.5f));
        }
        else
        {
            foreach (var s in sides)
            {
                Vector2 d = SideUtil.World(s) * 0.5f;
                int k = Mathf.CeilToInt(d.magnitude / 0.07f);
                var pts = new Vector2[k + 1];
                for (int i = 0; i <= k; i++) pts[i] = d * (i / (float)k);
                list.Add(pts);
            }
        }
        return list;
    }

    static Vector2[] Arc(Vector2 C, Vector2 a, Vector2 b, float radius, int steps = 12)
    {
        var pts = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float f = i / (float)steps * Mathf.PI * 0.5f;
            pts[i] = C - (b * Mathf.Cos(f) + a * Mathf.Sin(f)) * radius;
        }
        return pts;
    }

    // ---- placeholder visuals ----
    void BuildDefaultVisual()
    {
        EnsureSprites();
        Add(square, Vector2.zero, 0.92f, TileColor, 0);
        foreach (var line in Skeleton())
            foreach (var p in line) Add(circle, p, 2 * R, PipeColor, 1);

        if (shape == PieceShape.Goal) Add(circle, Vector2.zero, 0.4f, GoalColor, 2);
        if (shape == PieceShape.Ball)
        {
            Add(circle, Vector2.zero, 0.42f, AccentColor, 2);
            Add(circle, Vector2.zero, 0.3f, PipeColor, 3);
        }
        if (oneWayArrow == null)                                   // build a placeholder arrow
        {
            oneWayArrow = Add(triangle, Vector2.zero, 0.28f, AccentColor, 3).gameObject;
        }
    }

    SpriteRenderer Add(Sprite s, Vector2 pos, float size, Color col, int order)
    {
        var go = new GameObject("v");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = pos;
        go.transform.localScale = Vector3.one * size;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s; sr.color = col; sr.sortingOrder = order;
        return sr;
    }

    // ---- hollow-channel walls (built in local space, so root rotation turns them too) ----
    void BuildColliders()
    {
        if (SideUtil.Count(BaseOpen) == 2 && !SideUtil.IsStraight(BaseOpen))
        {
            var s = new List<Sides>();
            foreach (var k in SideUtil.All) if ((BaseOpen & k) != 0) s.Add(k);
            Vector2 a = SideUtil.World(s[0]), b = SideUtil.World(s[1]), C = (a + b) * 0.5f;
            Edge(Arc(C, a, b, 0.5f - R));
            Edge(Arc(C, a, b, 0.5f + R));
        }
        else
        {
            foreach (var side in SideUtil.All)
            {
                Vector2 d = SideUtil.World(side), p = new Vector2(-d.y, d.x);
                if ((BaseOpen & side) != 0)
                {
                    Edge(new[] { d * R + p * R, d * 0.5f + p * R });
                    Edge(new[] { d * R - p * R, d * 0.5f - p * R });
                }
                else Edge(new[] { d * R - p * R, d * R + p * R });
            }
        }
    }

    void Edge(Vector2[] pts) { gameObject.AddComponent<EdgeCollider2D>().points = pts; }

    void AddOneWayTrigger()
    {
        var t = gameObject.AddComponent<BoxCollider2D>();
        t.isTrigger = true; t.size = Vector2.one;
    }

    // One-way: cancel ball travel against the arrow (bounce it back).
    void OnTriggerStay2D(Collider2D other)
    {
        if (Data == null || Data.oneWay == Sides.None || other.attachedRigidbody == null) return;
        Vector2 dir = SideUtil.World(Data.oneWay);
        var rb = other.attachedRigidbody;
        Vector2 v = BallController.GetVelocity(rb);
        float dot = Vector2.Dot(v, dir);
        if (dot < 0) BallController.SetVelocity(rb, v - 1.6f * dot * dir);
    }

    static void EnsureSprites()
    {
        if (square != null) return;
        const int S = 64;
        var sq = new Texture2D(1, 1); sq.SetPixel(0, 0, Color.white); sq.Apply();
        square = Sprite.Create(sq, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        var ct = new Texture2D(S, S) { filterMode = FilterMode.Bilinear };
        var tt = new Texture2D(S, S) { filterMode = FilterMode.Bilinear };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(S / 2f, S / 2f));
                ct.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(S / 2f - d)));
                tt.SetPixel(x, y, new Color(1, 1, 1, Mathf.Abs(x + .5f - S / 2f) <= (S - y) * 0.5f ? 1 : 0));
            }
        ct.Apply(); tt.Apply();
        circle = Sprite.Create(ct, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
        triangle = Sprite.Create(tt, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
    }
}