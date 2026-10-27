using System.Collections.Generic;
using UnityEngine;

// Put this on a piece PREFAB. The prefab is drawn in its base orientation (see PieceShapes.BaseOpen);
// GameManager rotates the root in 90-degree steps to get the other orientations.
// A cell is 1x1 Unity unit. The hollow channel is 2*R wide and the ball radius is 0.1.
// One-way and booster behaviour is applied by GameManager each physics step (not by trigger callbacks).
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
    readonly List<SpriteRenderer> tintList = new List<SpriteRenderer>();   // ball ring / goal marker
    Collider2D gateBarrier;
    bool art;                                  // drawn with the Figma tile sprites from the UISkin
    SpriteRenderer artRenderer;
    SpriteRenderer gateBar, platePad;
    bool gateOpen, platePressed;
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
        var skin = UISkin.Current;
        art = skin != null && skin.HasTileArt;
        if (art) BuildArt(skin);
        else if (useDefaultVisual) BuildDefaultVisual();
        if (generateColliders) BuildColliders();
        BuildMechanics();                         // gate bar, plate pad, booster chevrons (always drawn: they show game state)
        SetupArrow();

        foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true))
            sprites.Add(new SpriteInfo { sr = sr, order = sr.sortingOrder, col = sr.color });
        cols = GetComponentsInChildren<Collider2D>(true);
        if (Data.isBall || Data.isGoal) SetTint(PairColors.Get(Data.colorIndex));
        if (Data.isGate) SetGateOpen(false, true);
        if (Data.isPlate) SetPlatePressed(false, true);
    }

    // Colours the ball ring / goal marker so each ball can be matched to its goal.
    public void SetTint(Color c)
    {
        for (int i = 0; i < sprites.Count; i++)
        {
            var info = sprites[i];
            if (!tintList.Contains(info.sr)) continue;
            info.col = c; sprites[i] = info; info.sr.color = c;
        }
    }

    // ---- state helpers used by GameManager ----
    public void SetPhysical(bool on)
    {
        foreach (var c in cols) c.enabled = on;
        if (on && gateBarrier != null) gateBarrier.enabled = !gateOpen;
    }
    public void SetScale(float s) => transform.localScale = Vector3.one * s;
    public void SetSorting(int baseOrder) { foreach (var i in sprites) i.sr.sortingOrder = i.order + baseOrder; }
    public void SetAlpha(float a) { foreach (var i in sprites) i.sr.color = new Color(i.col.r, i.col.g, i.col.b, i.col.a * a); }

    // ---- motion (Figma M1/M4/M5). Only the art sprite moves, never the colliders, so physics is unaffected. ----
    public bool HasArt => artRenderer != null;
    float ArtRest => GameManager.TileArtScale;

    // Tints every sprite toward 'c' by k (0 = normal). Used for the red flash on a rejected drop.
    public void Flash(Color c, float k)
    {
        foreach (var i in sprites) { var col = Color.Lerp(i.col, new Color(c.r, c.g, c.b, i.col.a), k); i.sr.color = col; }
    }

    public void ResetArt()
    {
        if (!HasArt) return;
        var a = artRenderer.transform;
        Tween.Kill(a, "art");
        a.localPosition = Vector3.zero; a.localScale = Vector3.one * ArtRest;
    }

    // Dropped into a cell: glides from the drop point, squashes to 0.9 and settles with a bounce.
    public void Snap(Vector3 fromWorld, float fromScale = 1.12f)
    {
        if (!HasArt) return;
        var a = artRenderer.transform; float rest = ArtRest;
        Tween.Run(a, "art", 0.45f, Ease.Linear, k =>
        {
            float m = Mathf.Min(1f, k / 0.25f);
            a.position = Vector3.LerpUnclamped(fromWorld, transform.position, Tween.Evaluate(Ease.OutCubic, m));
            float s = k < 0.25f ? Mathf.Lerp(fromScale, 0.9f, Tween.Evaluate(Ease.InCubic, k / 0.25f))
                                : Mathf.LerpUnclamped(0.9f, 1f, Tween.Evaluate(Ease.Bouncy, (k - 0.25f) / 0.75f));
            a.localScale = Vector3.one * rest * s;
        }, 0f, () => { a.localPosition = Vector3.zero; a.localScale = Vector3.one * rest; });
    }

    // Swapped out of a cell: the art slides over from where it was.
    public void SlideFrom(Vector3 fromWorld)
    {
        if (!HasArt) return;
        var a = artRenderer.transform; float rest = ArtRest;
        Tween.Run(a, "art", 0.28f, Ease.OutCubic, k => { a.position = Vector3.LerpUnclamped(fromWorld, transform.position, k); a.localScale = Vector3.one * rest; },
                  0f, () => a.localPosition = Vector3.zero);
    }

    // Level intro: grows in from nothing.
    public void PopIn(float delay)
    {
        if (!HasArt) return;
        var a = artRenderer.transform; float rest = ArtRest;
        a.localPosition = Vector3.zero;
        Tween.Run(a, "art", 0.38f, Ease.OutBack, k => a.localScale = Vector3.one * rest * Mathf.Max(0f, k), delay);
    }

    // Goal reached: quick grow to 'amount' and a bouncy settle.
    public void Pop(float amount = 1.18f, float duration = 0.5f, float delay = 0f)
    {
        if (!HasArt) return;
        var a = artRenderer.transform; float rest = ArtRest;
        Tween.Run(a, "art", duration, Ease.Linear, k =>
        {
            float s = k < 0.3f ? Mathf.Lerp(1f, amount, Tween.Evaluate(Ease.OutCubic, k / 0.3f))
                               : Mathf.LerpUnclamped(amount, 1f, Tween.Evaluate(Ease.Bouncy, (k - 0.3f) / 0.7f));
            a.localScale = Vector3.one * rest * s;
        }, delay);
    }

    // Gate: the bar blocks the channel until a ball sits on the plate.
    public void SetGateOpen(bool open, bool force = false)
    {
        if (gateBarrier == null || (open == gateOpen && !force)) return;
        gateOpen = open;
        gateBarrier.enabled = !open;
        if (art && artRenderer != null) artRenderer.sprite = open ? UISkin.Current.gateOpen : UISkin.Current.gate;
        if (gateBar != null) gateBar.color = new Color(PairColors.Link.r, PairColors.Link.g, PairColors.Link.b, open ? 0.18f : 1f);
    }
    public bool GateOpen => gateOpen;

    public void SetPlatePressed(bool pressed, bool force = false)
    {
        if (art && Data.isPlate)
        {
            if (pressed == platePressed && !force) return;
            platePressed = pressed;
            if (artRenderer != null) artRenderer.sprite = pressed ? UISkin.Current.plateHeld : UISkin.Current.plate;
            return;
        }
        if (platePad == null || (pressed == platePressed && !force)) return;
        platePressed = pressed;
        var c = PairColors.Link;
        platePad.color = pressed ? new Color(c.r * 0.75f, c.g * 0.75f, c.b * 0.75f) : c;
        platePad.transform.localPosition = new Vector3(0f, pressed ? -0.24f : -0.2f, 0f);
    }

    void SetupArrow()
    {
        if (oneWayArrow == null) return;
        bool on = Data.oneWay != Sides.None && !Data.booster && !Data.lift;   // boosters and lifts show chevrons instead
        oneWayArrow.SetActive(on);
        if (!on) return;
        Vector2 d = SideUtil.World(Data.oneWay);   // world direction, independent of the piece rotation
        oneWayArrow.transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
    }

    // Figma tile sprite for this piece. Sprites are drawn in the prefab's base orientation and rotate with the piece;
    // arrow-like pieces (one-way, booster, straight lift) are turned to their flow direction instead.
    void BuildArt(UISkin skin)
    {
        bool straight = SideUtil.IsStraight(Data.open);
        Vector2 d = SideUtil.World(Data.oneWay);
        float flowAngle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        float? worldAngle = null;
        Sprite s;
        if (Data.isBall) s = skin.BallTile(Data.colorIndex);
        else if (Data.isGoal) s = skin.Goal(Data.colorIndex);
        else if (Data.isPlate) s = skin.plate;
        else if (Data.isGate) s = skin.gate;
        else if (Data.lift && straight) { s = skin.lift; worldAngle = flowAngle - 90f; }          // art flows up
        else if (Data.lift) s = LiftCornerSprite(skin);
        else if (Data.booster) { s = skin.booster; worldAngle = flowAngle + 90f; }                // art points down
        else if (Data.oneWay != Sides.None && straight) { s = skin.oneWay; worldAngle = flowAngle + 90f; }
        else s = shape == PieceShape.Corner ? skin.corner : shape == PieceShape.Tee ? skin.tee : shape == PieceShape.Cross ? skin.cross : skin.straight;
        artRenderer = Add(s, Vector2.zero, GameManager.TileArtScale, Color.white, 1);
        artRenderer.name = "art";
        if (worldAngle.HasValue) artRenderer.transform.rotation = Quaternion.Euler(0, 0, worldAngle.Value);
    }

    // Lift corners: the base art opens up + right. R→U carries the ball from the right side up, U→R the other way.
    Sprite LiftCornerSprite(UISkin skin)
    {
        int k = Mathf.RoundToInt(-transform.eulerAngles.z / 90f);
        k = ((k % 4) + 4) % 4;                                      // clockwise quarter turns applied to the prefab
        Sides outBase = SideUtil.Rotate(Data.oneWay, 4 - k);       // flow exit in the art's own orientation
        return outBase == Sides.N ? skin.liftCornerRU : skin.liftCornerUR;
    }


    // ---- mechanics visuals and colliders ----
    void BuildMechanics()
    {
        EnsureSprites();
        if (Data.isGate)
        {
            var gate = new GameObject("gate");
            gate.transform.SetParent(transform, false);
            var box = gate.AddComponent<BoxCollider2D>();
            box.size = new Vector2(2 * R + 0.04f, 0.06f);
            gateBarrier = box;
            if (art) return;                              // the Figma gate sprite shows the bar (swapped when it opens)
            gateBar = Add(square, Vector2.zero, 1f, PairColors.Link, 6);
            gateBar.transform.SetParent(gate.transform, true);
            gateBar.transform.localScale = new Vector3(2 * R + 0.12f, 0.09f, 1f);
            gateBar.name = "gate-bar";
            foreach (float x in new[] { -R - 0.06f, R + 0.06f })
            {
                var post = Add(circle, new Vector2(x, 0f), 0.13f, PairColors.Link, 7);
                post.name = "gate-post";
            }
        }
        if (art) return;                                  // plates, lifts and boosters are drawn in the Figma sprites
        if (Data.isPlate)
        {
            platePad = Add(square, new Vector2(0f, -0.2f), 1f, PairColors.Link, 3);
            platePad.transform.localScale = new Vector3(2 * R + 0.06f, 0.07f, 1f);
            platePad.name = "plate-pad";
        }
        if (Data.lift)
        {
            // purple chevrons along the flow, in world space (independent of the piece rotation)
            var root = new GameObject("lift");
            root.transform.SetParent(transform, false);
            root.transform.rotation = Quaternion.identity;
            Vector2 o = SideUtil.World(Data.oneWay);
            var marks = new List<(Vector2 pos, Vector2 dir)>();
            if (SideUtil.IsStraight(Data.open)) { marks.Add((-o * 0.13f, o)); marks.Add((o * 0.13f, o)); }
            else
            {
                Vector2 i = SideUtil.World(Data.open & ~Data.oneWay);
                Vector2 c = (i + o) * 0.5f;                                   // arc centre (a corner of the cell)
                foreach (float f in new[] { 0.3f, 0.7f })
                {
                    float a = f * Mathf.PI * 0.5f;
                    marks.Add((c - (o * Mathf.Cos(a) + i * Mathf.Sin(a)) * 0.5f, (o * Mathf.Sin(a) - i * Mathf.Cos(a)).normalized));
                }
            }
            foreach (var m in marks)
            {
                var sr = Add(triangle, Vector2.zero, 0.22f, PairColors.Lift, 4);
                sr.transform.SetParent(root.transform, false);
                sr.transform.localPosition = m.pos;
                sr.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(m.dir.y, m.dir.x) * Mathf.Rad2Deg - 90f);
                sr.name = "lift-chevron";
            }
        }
        if (Data.booster)
        {
            // two chevrons pointing in the launch direction (world space, independent of the piece rotation)
            var root = new GameObject("booster");
            root.transform.SetParent(transform, false);
            Vector2 d = SideUtil.World(Data.oneWay);
            root.transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            foreach (float off in new[] { -0.1f, 0.1f })
            {
                var sr = Add(triangle, Vector2.zero, 0.24f, PairColors.Booster, 4);
                sr.transform.SetParent(root.transform, false);
                sr.transform.localPosition = new Vector3(0f, off, 0f);
                sr.name = "chevron";
            }
        }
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

        if (shape == PieceShape.Goal && !Data.isPlate) tintList.Add(Add(circle, Vector2.zero, 0.4f, GoalColor, 2));
        if (shape == PieceShape.Ball)
        {
            tintList.Add(Add(circle, Vector2.zero, 0.42f, AccentColor, 2));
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