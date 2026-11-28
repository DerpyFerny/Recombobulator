using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Tiny deterministic random generator: level N is identical on every device and every Unity version.
public class LevelRng
{
    uint s;
    public LevelRng(int seed)
    {
        s = (uint)seed * 2654435761u + 0x9E3779B9u;
        if (s == 0) s = 1;
        for (int i = 0; i < 4; i++) NextUInt();
    }
    uint NextUInt() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
    public int Next(int max) => max <= 1 ? 0 : (int)(NextUInt() % (uint)max);
    public double NextDouble() => (NextUInt() & 0xFFFFFF) / 16777216.0;
}

public class LevelData
{
    public int level, size;
    public int[] ballCols, goalCols;          // pair i = ball i + goal i (same colour); 1 or 2 pairs
    public int Pairs => ballCols.Length;
    public bool crossing;                     // two-ball level whose paths must cross (needs a cross piece)
    public Vector2Int[] ballCells, goalCells; // start tile / goal tile of each pair (top and bottom row, or anywhere on lift levels)
    public Sides[] goalOpen;                  // open side of each goal tile (N = the ball falls in from above)
    public bool freeLayout;                   // lift levels: start and goal can be anywhere on the board
    public bool failed;                       // the generator gave up on this seed (only happens with unusual seeds)
    public bool HasLifts { get { foreach (var sp in solutionPieces) if (sp.data.lift) return true; return false; } }

    public List<PieceData> tray = new List<PieceData>();   // pieces the player must place
    public List<(Vector2Int cell, PieceData data)> prefilled =
        new List<(Vector2Int, PieceData)>();                // pre-placed pieces, starting in RANDOM cells (big levels)
    public List<Vector2Int> rocks = new List<Vector2Int>(); // blocked cells: nothing can be placed here
    public List<(Vector2Int cell, PieceData data)> solutionPieces =
        new List<(Vector2Int, PieceData)>();                // the intended solution (tests / hints)

    // ---- mechanics ----
    public bool shortOnPipe;                  // tray is short: empty cells hold the ball, reuse pieces it has passed
    public int shortBy;
    public List<(Vector2Int from, Vector2Int to)> recycle = new List<(Vector2Int, Vector2Int)>(); // intended reuse moves
    public int[] weightCols = new int[0];     // grey weight balls (top row); weight i rolls to plates[i]
    public List<Vector2Int> plates = new List<Vector2Int>();
    public List<Vector2Int> gates = new List<Vector2Int>();  // open only while a ball sits on a plate
    public List<Vector2Int> gaps = new List<Vector2Int>();   // pits: nothing can be placed, the ball must be boosted over
    public bool HasGates => gates.Count > 0;
    public bool HasGaps => gaps.Count > 0;

    public int parMoves;              // fewest moves that build the solution (LevelGenerator.OptimalMoves): 3 stars
    public int twoStarMoves;          // finish within this many moves for 2 stars
}

// Everything the generator needs to build one level. The same rule and seed always build the same layout.
public class LevelRule
{
    public int seed;
    public int size;                    // the board is size x size
    public int pairs = 1;               // coloured balls, each with its own goal
    public bool crossing;               // two balls whose paths must cross (needs a cross piece)
    public int rocks;                   // blocked cells wanted (fewer if the board gets too cramped)
    public float oneWayChance;          // chance each single straight on the path becomes one-way
    public int shortBy;                 // short on pipe: pieces the tray is missing (reuse ones the ball has passed)
    public bool gates;                  // a grey ball, a pressure plate, and a gate the plate opens
    public bool gap;                    // a pit the ball is boosted over
    public bool freeLayout;             // lift level: start and goal anywhere, lift pipes carry the ball up
    public int minLifts = 2;            // lift levels: upward steps the path must contain
    public bool goalAboveStart;         // lift levels: the goal sits higher than the start
    public int minPathCells = 6;        // lift levels: shortest allowed path
    public int twoStarExtra = 1;        // moves over the best that still earn 2 stars (more on early levels)
    public (int ball, int goal, Sides goalSide, Vector2Int[] path)? handMade;   // tiny boards: ball column, goal column, goal side, path

    public string Mechanics
    {
        get
        {
            var parts = new List<string>();
            if (shortBy > 0) parts.Add("short on pipe");
            if (gates) parts.Add("plates & gates");
            if (gap) parts.Add("gap");
            if (freeLayout) parts.Add("lifts + start/goal anywhere");
            return string.Join(" + ", parts);
        }
    }
}

// The 10 demo levels, in order. Each was picked from the original 50-level set and keeps that level's seed and rules,
// so its layout is exactly the one that was tested. All 50 originals (seeds, rules, stats) are in LevelCurve.csv.
public static class LevelCurve
{
    public const int LevelCount = 10;

    // One-way chances are the exact float values the original curve produced (0.08 + 0.01 x old level number).
    // twoStarExtra: moves over the best that still earn 2 stars, 3 on the first levels down to 1 on the last ones.
    static readonly LevelRule[] Levels =
    {
        new LevelRule { seed = 7132, size = 3, twoStarExtra = 3 },                                     // 1 basics (tutorial)    old 1
        new LevelRule { seed = 7263, size = 3, twoStarExtra = 3,                                       // 2 corners              old 2
                        handMade = (2, 0, Sides.N, new[] { new Vector2Int(2, 1), new Vector2Int(1, 1), new Vector2Int(0, 1) }) },
        new LevelRule { seed = 7918, size = 4, rocks = 1, oneWayChance = 0.149999991f, twoStarExtra = 3 },              // 3 one-way pipe         old 7
        new LevelRule { seed = 8704, size = 5, rocks = 2, oneWayChance = 0.21f, twoStarExtra = 2 },                     // 4 rocks + pre-placed   old 13
        new LevelRule { seed = 8311, size = 5, pairs = 2, rocks = 1, oneWayChance = 0.179999992f, twoStarExtra = 2 },   // 5 two balls            old 10
        new LevelRule { seed = 9883, size = 6, rocks = 4, oneWayChance = 0.299999982f, shortBy = 1, twoStarExtra = 2 }, // 6 short on pipe        old 22
        new LevelRule { seed = 10538, size = 7, rocks = 5, oneWayChance = 0.35f, gates = true, twoStarExtra = 2 },      // 7 plates & gates       old 27
        new LevelRule { seed = 11193, size = 7, rocks = 5, oneWayChance = 0.399999976f, gap = true },  // 8 gap + booster        old 32
        new LevelRule { seed = 12896, size = 7, freeLayout = true, goalAboveStart = true, oneWayChance = 0.45f },        // 9 lifts   old 40
        new LevelRule { seed = 13289, size = 7, freeLayout = true, gates = true, minPathCells = 14, oneWayChance = 0.45f }, // 10 lifts + plates & gates   old 48
    };

    public static LevelRule Rule(int level) => Levels[Mathf.Clamp(level, 1, LevelCount) - 1];
    public static bool TwoBalls(int level) => Rule(level).pairs == 2;

    // Stars for finishing in 'moves': 3 = the fewest possible ('best'), 2 = within 'good' (best + the level's extra), 1 = any finish.
    public static int Stars(int moves, int best, int good) => moves <= best ? 3 : moves <= good ? 2 : 1;

    public static int Spares(int n) => n <= 4 ? 2 : n == 5 ? 1 : 0;
    public static float PrefillFraction(int n) => n <= 4 ? 0f : n == 5 ? 0.25f : n == 6 ? 0.4f : 0.5f;
}


public static class LevelGenerator
{
    static readonly Sides N = Sides.N, E = Sides.E, S = Sides.S, W = Sides.W;

    static readonly Sides[][] Shapes =
    {
        new[] { N | S, E | W },                               // straight
        new[] { N | E, E | S, S | W, W | N },                 // corner
        new[] { N | E | S, E | S | W, S | W | N, W | N | E }, // T
        new[] { N | E | S | W }                               // cross
    };

    // ---------- building a level ----------
    // A level is fully set by its rule and seed: the same pair builds exactly the same layout on every device.
    public static LevelData Generate(int level) => Build(LevelCurve.Rule(level), LevelCurve.Rule(level).seed, level);

    // Builds 'rule' with 'seed'. Endless passes its own rules (EndlessRun.Pool) and seeds. 'level' is only recorded.
    public static LevelData Build(LevelRule rule, int seed, int level)
    {
        var rng = new LevelRng(seed);
        if (rule.freeLayout) return GenerateFree(rule, level, rng);
        int n = rule.size;
        int pairs = rule.pairs;
        bool crossing = rule.crossing;
        int wantRocks = rule.rocks;
        int shortBy = rule.shortBy;
        bool gates = rule.gates;
        bool gap = rule.gap;

        var a = new int[pairs];
        var b = new int[pairs];
        var paths = new List<List<Vector2Int>>();
        var rocks = new List<Vector2Int>();
        var gapCells = new HashSet<Vector2Int>();
        var boosterCells = new HashSet<Vector2Int>();
        int weightCol = -1;
        Vector2Int gateCell = new Vector2Int(-1, -1), plateCell = new Vector2Int(-1, -1);
        var weightPath = new List<Vector2Int>();
        List<(Vector2Int from, Vector2Int to)> recycle = new List<(Vector2Int, Vector2Int)>();
        bool built = false;
        Sides goalSide = Sides.N;
        if (rule.handMade != null && pairs == 1 && !gates && shortBy == 0 && !gap)
        {
            var hand = rule.handMade.Value;
            a[0] = hand.ball; b[0] = hand.goal; goalSide = hand.goalSide;
            paths.Add(new List<Vector2Int>(hand.path));
            built = true;
        }

        // Pick columns and rocks, then try to route the path(s). If the board is too cramped, use fewer rocks.
        for (int attempt = 0; attempt < 50000 && !built; attempt++)
        {
            PickColumns(n, pairs, crossing, rng, a, b);
            if (gates) { do { weightCol = rng.Next(n); } while (System.Array.IndexOf(a, weightCol) >= 0); }
            int count = Mathf.Max(0, wantRocks - attempt / 600);
            var keep = new List<Vector2Int>();
            if (gates) keep.Add(new Vector2Int(weightCol, 1));
            rocks = PickRocks(n, a, b, count, rng, keep);
            int gapRow = gap ? 1 + rng.Next(n - 2) : -1;
            gapCells.Clear(); boosterCells.Clear();
            built = TryBuildAll(n, a, b, rocks, crossing, rng, paths, gapRow, gapCells, boosterCells);
            if (!built) continue;
            if (gates && !TryBuildWeight(n, weightCol, rocks, paths, gapCells, boosterCells, rng, out gateCell, out plateCell, weightPath)) { built = false; continue; }
            if (shortBy > 0)
            {
                recycle = PickRecycles(paths, gapCells, boosterCells, gates ? gateCell : new Vector2Int(-1, -1), shortBy, rng);
                if (recycle == null) { built = false; continue; }
            }
        }
        if (!built) Debug.LogError("LevelGenerator: could not build level " + level);

        // Union of the path cells: each cell gets one piece (a cross where the two paths meet).
        // Gap cells get no piece (they are pits), the gate cell gets a fixed gate tile instead.
        var order = new List<Vector2Int>();
        var masks = new Dictionary<Vector2Int, Sides>();
        var outs = new Dictionary<Vector2Int, Sides>();
        var owners = new Dictionary<Vector2Int, int>();
        var allPaths = new List<List<Vector2Int>>(paths);
        if (gates) allPaths.Add(weightPath);
        for (int pi = 0; pi < allPaths.Count; pi++)
        {
            var path = allPaths[pi];
            Vector2Int end = pi < paths.Count ? new Vector2Int(b[pi], n - 1) : plateCell;   // the tile the path runs into
            for (int i = 0; i < path.Count; i++)
            {
                Vector2Int p = path[i];
                if (gapCells.Contains(p) || (gates && p == gateCell)) continue;
                Vector2Int prev = i > 0 ? path[i - 1] : new Vector2Int(p.x, p.y - 1);
                Vector2Int next = i < path.Count - 1 ? path[i + 1] : end;
                Sides inSide = SideUtil.FromDelta(prev.x - p.x, prev.y - p.y);
                Sides outSide = SideUtil.FromDelta(next.x - p.x, next.y - p.y);
                if (masks.ContainsKey(p)) { masks[p] |= inSide | outSide; owners[p]++; }
                else { order.Add(p); masks[p] = inSide | outSide; outs[p] = outSide; owners[p] = 1; }
            }
        }

        var removed = new HashSet<Vector2Int>();
        var noOneWay = new HashSet<Vector2Int>();
        foreach (var rc in recycle) { removed.Add(rc.to); noOneWay.Add(rc.to); noOneWay.Add(rc.from); }

        var data = new LevelData { level = level, size = n, ballCols = a, goalCols = b, crossing = crossing, failed = !built };
        foreach (var p in order)
        {
            Sides open = masks[p];
            bool isBooster = boosterCells.Contains(p);
            bool oneWay = owners[p] == 1 && SideUtil.IsStraight(open) && !isBooster && !noOneWay.Contains(p)
                          && rng.NextDouble() < rule.oneWayChance;
            var piece = new PieceData { open = open, oneWay = (oneWay || isBooster) ? outs[p] : Sides.None, booster = isBooster };
            data.solutionPieces.Add((p, piece));
        }

        // Which solution pieces start already on the board (big levels only)? Pieces the tray is short of never do.
        var candidates = new List<int>();
        for (int i = 0; i < order.Count; i++) if (!removed.Contains(order[i])) candidates.Add(i);
        int preCount = Mathf.RoundToInt(candidates.Count * LevelCurve.PrefillFraction(n));
        var idx = new List<int>(candidates);
        Shuffle(idx, rng);
        var pre = new HashSet<int>(idx.GetRange(0, preCount));

        var prePieces = new List<(Vector2Int home, PieceData piece)>();
        for (int i = 0; i < order.Count; i++)
        {
            if (removed.Contains(order[i])) continue;              // short on pipe: this one has to be reused
            if (pre.Contains(i)) prePieces.Add(data.solutionPieces[i]);
            else data.tray.Add(data.solutionPieces[i].data);
        }

        // Pre-placed pieces start in RANDOM cells: never their own solution cell, a fixed tile, a rock or a gap.
        var rockSet = new HashSet<Vector2Int>(rocks);
        var tiles = new HashSet<Vector2Int>();
        for (int i = 0; i < pairs; i++) { tiles.Add(new Vector2Int(a[i], 0)); tiles.Add(new Vector2Int(b[i], n - 1)); }
        if (gates) { tiles.Add(new Vector2Int(weightCol, 0)); tiles.Add(plateCell); tiles.Add(gateCell); }
        var free = new List<Vector2Int>();
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                var cell = new Vector2Int(c, r);
                if (!tiles.Contains(cell) && !rockSet.Contains(cell) && !gapCells.Contains(cell)) free.Add(cell);
            }
        Shuffle(free, rng);
        foreach (var pp in prePieces)
        {
            int pick = free.FindIndex(cell => cell != pp.home);
            data.prefilled.Add((free[pick], pp.piece));
            free.RemoveAt(pick);
        }

        // Spare pieces: fewer on big boards so the player has fewer choices.
        for (int i = 0; i < LevelCurve.Spares(n); i++)
        {
            Sides[] group = Shapes[rng.Next(Shapes.Length)];
            Sides open = group[rng.Next(group.Length)];
            Sides ow = Sides.None;
            if (SideUtil.IsStraight(open) && rng.NextDouble() < 0.3)
                ow = open == (N | S) ? (rng.Next(2) == 0 ? N : S) : (rng.Next(2) == 0 ? E : W);
            data.tray.Add(new PieceData { open = open, oneWay = ow });
        }
        Shuffle(data.tray, rng);

        data.rocks = rocks;
        data.shortOnPipe = shortBy > 0;
        data.shortBy = recycle.Count;
        data.recycle = recycle;
        data.gaps = new List<Vector2Int>(gapCells);
        if (gates)
        {
            data.weightCols = new[] { weightCol };
            data.plates.Add(plateCell);
            data.gates.Add(gateCell);
        }
        data.ballCells = new Vector2Int[pairs]; data.goalCells = new Vector2Int[pairs]; data.goalOpen = new Sides[pairs];
        for (int i = 0; i < pairs; i++) { data.ballCells[i] = new Vector2Int(a[i], 0); data.goalCells[i] = new Vector2Int(b[i], n - 1); data.goalOpen[i] = i == 0 ? goalSide : Sides.N; }
        data.parMoves = OptimalMoves(data);
        data.twoStarMoves = data.parMoves + rule.twoStarExtra;
        return data;
    }

    // ---------- free layout (lift levels): start and goal anywhere, lift pipes carry the ball up ----------
    // A lift rule can add the earlier mechanics on top (short on pipe, gaps, plates & gates). Random numbers for a
    // mechanic are only drawn when the rule has it, so the plain lift layouts stay exactly the same.
    // A combo layout is thrown away and rebuilt if the player could skip its mechanics with a shortcut.
    static LevelData GenerateFree(LevelRule rule, int level, LevelRng rng)
    {
        bool combo = rule.shortBy > 0 || rule.gates || rule.gap;
        LevelData data = null;
        for (int round = 0; round < 300; round++)
        {
            data = GenerateFreeOnce(rule, level, rng);
            if (data.failed) continue;                       // no layout found this round: try again
            if (!combo) return data;
            bool solvable = data.solutionPieces.Count > 0;
            for (int b = 0; b < data.Pairs && solvable; b++) solvable = FindRoute(data, b, true, true, new Vector2Int(-1, -1));
            if (solvable && !MechanicsSkippable(data)) return data;
        }
        data.failed = true;
        Debug.LogError("LevelGenerator: could not build a fair layout for level " + level);
        return data;
    }

    // Combo levels must have no shortcut. With the pieces the player really has (orientations are fixed), there must be
    // no route that needs no reused piece, no route around the gap, and no route that avoids the gate.
    public static bool MechanicsSkippable(LevelData d)
    {
        var none = new Vector2Int(-1, -1);
        if (d.shortOnPipe && FindRoute(d, 0, true, false, none)) return true;
        if (d.HasGaps && FindRoute(d, 0, false, true, none)) return true;
        if (d.HasGates && FindRoute(d, 0, true, true, d.gates[0])) return true;
        return false;
    }

    // Is there any way to lay the available pieces so ball 'ball' rolls from its start into its goal?
    // allowGap: the ball may be boosted over a pit. withReused: pieces the tray is short of count as available.
    // avoid: a cell the route may not use. Only lifts carry the ball upward; one-way pieces and lifts only flow one way.
    public static bool FindRoute(LevelData d, int ball, bool allowGap, bool withReused, Vector2Int avoid)
    {
        int n = d.size;
        var removed = new HashSet<Vector2Int>();
        if (!withReused) foreach (var rc in d.recycle) removed.Add(rc.to);
        var kinds = new List<PieceData>();
        var counts = new List<int>();
        foreach (var sp in d.solutionPieces)
        {
            if (removed.Contains(sp.cell)) continue;
            int k = kinds.FindIndex(p => p.SameShape(sp.data));
            if (k < 0) { kinds.Add(sp.data); counts.Add(1); } else counts[k]++;
        }
        var blocked = new HashSet<Vector2Int>(d.rocks);
        for (int i = 0; i < d.Pairs; i++) { blocked.Add(d.ballCells[i]); blocked.Add(d.goalCells[i]); }
        foreach (var w in d.weightCols) blocked.Add(new Vector2Int(w, 0));
        foreach (var p in d.plates) blocked.Add(p);
        if (avoid.x >= 0) blocked.Add(avoid);
        var gates = new HashSet<Vector2Int>(d.gates);
        var gaps = new HashSet<Vector2Int>(d.gaps);
        var goal = d.goalCells[ball];
        var goalOpen = d.goalOpen[ball];
        var visited = new HashSet<Vector2Int>();
        int budget = 2000000;

        bool Step(Vector2Int from, Sides outSide, bool booster)
        {
            var next = from + SideUtil.GridDelta(outSide);
            if (next == goal) return SideUtil.Opposite(outSide) == goalOpen;
            if (gaps.Contains(next))
            {
                if (!allowGap || !booster) return false;
                next += SideUtil.GridDelta(outSide);                  // the booster throws the ball over the pit
                if (next == goal) return false;
            }
            return Walk(next, SideUtil.Opposite(outSide));
        }
        bool Walk(Vector2Int c, Sides inSide)
        {
            if (--budget <= 0) return true;                           // too many routes to rule out: treat as a shortcut
            if (!InBoard(n, c) || blocked.Contains(c) || visited.Contains(c) || gaps.Contains(c)) return false;
            visited.Add(c);
            bool found = false;
            if (gates.Contains(c))
                found = inSide == Sides.N && Step(c, Sides.S, false);   // a gate is a fixed tile the ball drops through
            else
                for (int k = 0; k < kinds.Count && !found; k++)
                {
                    var p = kinds[k];
                    if (counts[k] == 0 || (p.open & inSide) == 0 || SideUtil.Count(p.open) != 2) continue;
                    var o = p.open & ~inSide;
                    if (p.lift) { if (o != p.oneWay) continue; }
                    else
                    {
                        if (o == Sides.N || inSide == Sides.S) continue;    // only lifts carry the ball upward
                        if (p.oneWay != Sides.None && o != p.oneWay) continue;
                    }
                    counts[k]--;
                    found = Step(c, o, p.booster);
                    counts[k]++;
                }
            visited.Remove(c);
            return found;
        }
        return Walk(d.ballCells[ball] + new Vector2Int(0, 1), Sides.N);
    }

    static LevelData GenerateFreeOnce(LevelRule rule, int level, LevelRng rng)
    {
        int n = rule.size;
        int pairs = rule.pairs;
        int minLifts = rule.minLifts;
        bool goalAbove = rule.goalAboveStart;
        int minCells = rule.minPathCells;
        int shortBy = rule.shortBy;
        bool gates = rule.gates;
        bool gap = rule.gap;
        int wantRocks = pairs == 2 ? 2 : 3;
        Sides[] dirs = { N, E, S, W };
        var starts = new Vector2Int[pairs];
        var goals = new Vector2Int[pairs];
        var gopen = new Sides[pairs];
        var paths = new List<List<Vector2Int>>();
        var rocks = new List<Vector2Int>();
        var mech = new FreeMech();
        bool built = false;

        for (int attempt = 0; attempt < 20000 && !built; attempt++)
        {
            var tiles = new HashSet<Vector2Int>();
            var ends = new List<(Vector2Int exit, Vector2Int entry)>();   // cell under each start, cell in front of each goal
            bool ok = true;
            for (int i = 0; i < pairs && ok; i++)
            {
                var s = new Vector2Int(rng.Next(n), rng.Next(n - 1));      // start tile: the ball drops out of its bottom
                var g = new Vector2Int(rng.Next(n), rng.Next(n));
                var gs = dirs[rng.Next(4)];                                 // goal opens on any side
                var exit = s + new Vector2Int(0, 1);
                var entry = g + SideUtil.GridDelta(gs);
                ok = InBoard(n, entry) && s != g && exit != g && entry != s && exit != entry
                     && !tiles.Contains(s) && !tiles.Contains(g) && !tiles.Contains(exit) && !tiles.Contains(entry)
                     && Mathf.Abs(s.x - g.x) + Mathf.Abs(s.y - g.y) >= 3
                     && (!goalAbove || g.y < s.y);
                foreach (var e in ends)
                    if (e.exit == exit || e.entry == entry || e.exit == entry || e.entry == exit || e.exit == s || e.exit == g || e.entry == s || e.entry == g) ok = false;
                if (!ok) break;
                starts[i] = s; goals[i] = g; gopen[i] = gs;
                tiles.Add(s); tiles.Add(g);
                ends.Add((exit, entry));
            }
            if (!ok) continue;

            rocks = new List<Vector2Int>();
            int count = Mathf.Max(0, wantRocks - attempt / 3000);
            for (int k = 0; k < 40 && rocks.Count < count; k++)
            {
                var c = new Vector2Int(rng.Next(n), rng.Next(n));
                bool free = !tiles.Contains(c) && !rocks.Contains(c);
                foreach (var e in ends) if (e.exit == c || e.entry == c) free = false;
                if (free) rocks.Add(c);
            }
            var blocked = new HashSet<Vector2Int>(tiles);
            foreach (var r in rocks) blocked.Add(r);
            paths.Clear();
            for (int i = 0; i < pairs && ok; i++)
            {
                var mine = new HashSet<Vector2Int>(blocked);
                for (int j = 0; j < pairs; j++) if (j != i) { mine.Add(ends[j].exit); mine.Add(ends[j].entry); }
                var p = RandomPath(n, ends[i].exit, ends[i].entry, mine, rng, 20);
                if (p == null || p.Count < minCells) { ok = false; break; }
                int ups = 0;                                              // upward steps, including the one into the goal
                for (int k = 0; k < p.Count; k++) { var next = k < p.Count - 1 ? p[k + 1] : goals[i]; if (next.y < p[k].y) ups++; }
                if (ups < minLifts) { ok = false; break; }
                paths.Add(p);
                foreach (var c in p) blocked.Add(c);
            }
            if (ok && (gap || gates || shortBy > 0))
            {
                mech = new FreeMech();
                ok = TryFreeMechanics(n, starts, goals, paths, blocked, gap, gates, shortBy, rng, mech);
            }
            built = ok;
        }
        var data = new LevelData { level = level, size = n, freeLayout = true, crossing = false, ballCells = starts, goalCells = goals, goalOpen = gopen, failed = !built };
        data.ballCols = new int[pairs]; data.goalCols = new int[pairs];
        for (int i = 0; i < pairs; i++) { data.ballCols[i] = starts[i].x; data.goalCols[i] = goals[i].x; }

        var removed = new HashSet<Vector2Int>();                       // short on pipe: rebuilt from a passed piece
        var noOneWay = new HashSet<Vector2Int>();
        foreach (var rc in mech.recycle) { removed.Add(rc.to); noOneWay.Add(rc.to); noOneWay.Add(rc.from); }

        var order = new List<Vector2Int>();
        for (int i = 0; i < paths.Count; i++)
        {
            var path = paths[i];
            for (int k = 0; k < path.Count; k++)
            {
                var p = path[k];
                if (p == mech.gap || p == mech.gate) continue;             // a pit holds no piece; the gate is a fixed tile
                FreeSides(path, k, starts[i], goals[i], out var inSide, out var outSide);
                Sides open = inSide | outSide;
                bool isBooster = p == mech.booster;
                bool lift = !isBooster && (outSide == N || inSide == S);  // the ball moves upward here: powered pipe
                bool oneWay = !lift && !isBooster && !noOneWay.Contains(p) && SideUtil.IsStraight(open)
                              && rng.NextDouble() < rule.oneWayChance;
                data.solutionPieces.Add((p, new PieceData { open = open, lift = lift, booster = isBooster,
                                                            oneWay = (lift || oneWay || isBooster) ? outSide : Sides.None }));
                order.Add(p);
            }
        }
        for (int k = 0; k < mech.weightPath.Count; k++)                   // the grey ball's own path down into its plate
        {
            var p = mech.weightPath[k];
            FreeSides(mech.weightPath, k, new Vector2Int(mech.weightCol, 0), mech.plate, out var inSide, out var outSide);
            Sides open = inSide | outSide;
            bool oneWay = SideUtil.IsStraight(open) && rng.NextDouble() < rule.oneWayChance;
            data.solutionPieces.Add((p, new PieceData { open = open, oneWay = oneWay ? outSide : Sides.None }));
            order.Add(p);
        }

        // Pre-placed pieces start in RANDOM cells (never their own cell, a tile or a rock); the rest go in the tray.
        // Pieces the tray is short of are never pre-placed.
        var candidates = new List<int>();
        for (int i = 0; i < order.Count; i++) if (!removed.Contains(order[i])) candidates.Add(i);
        int preCount = Mathf.RoundToInt(candidates.Count * LevelCurve.PrefillFraction(n));
        var idx = new List<int>(candidates);
        Shuffle(idx, rng);
        var pre = new HashSet<int>(idx.GetRange(0, preCount));
        var prePieces = new List<(Vector2Int home, PieceData piece)>();
        for (int i = 0; i < order.Count; i++)
        {
            if (removed.Contains(order[i])) continue;
            if (pre.Contains(i)) prePieces.Add(data.solutionPieces[i]);
            else data.tray.Add(data.solutionPieces[i].data);
        }
        var rockSet = new HashSet<Vector2Int>(rocks);
        var tileSet = new HashSet<Vector2Int>();
        for (int i = 0; i < pairs; i++) { tileSet.Add(starts[i]); tileSet.Add(goals[i]); }
        if (gates) { tileSet.Add(new Vector2Int(mech.weightCol, 0)); tileSet.Add(mech.plate); tileSet.Add(mech.gate); }
        if (gap) tileSet.Add(mech.gap);
        var freeCells = new List<Vector2Int>();
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                var cell = new Vector2Int(c, r);
                if (!tileSet.Contains(cell) && !rockSet.Contains(cell)) freeCells.Add(cell);
            }
        Shuffle(freeCells, rng);
        foreach (var pp in prePieces)
        {
            int pick = freeCells.FindIndex(cell => cell != pp.home);
            data.prefilled.Add((freeCells[pick], pp.piece));
            freeCells.RemoveAt(pick);
        }
        Shuffle(data.tray, rng);

        data.rocks = rocks;
        data.shortOnPipe = shortBy > 0;
        data.shortBy = mech.recycle.Count;
        data.recycle = mech.recycle;
        if (gap) data.gaps.Add(mech.gap);
        if (gates)
        {
            data.weightCols = new[] { mech.weightCol };
            data.plates.Add(mech.plate);
            data.gates.Add(mech.gate);
        }
        data.parMoves = OptimalMoves(data);
        data.twoStarMoves = data.parMoves + rule.twoStarExtra;
        return data;
    }

    // Mechanics placed on a free-layout level (all on the first ball's path).
    class FreeMech
    {
        public Vector2Int gap = NoCell, booster = NoCell, gate = NoCell, plate = NoCell;
        public int weightCol = -1;
        public List<Vector2Int> weightPath = new List<Vector2Int>();
        public List<(Vector2Int from, Vector2Int to)> recycle = new List<(Vector2Int, Vector2Int)>();
    }
    static readonly Vector2Int NoCell = new Vector2Int(-1, -1);

    // The sides a free-layout path enters and leaves cell k by (the start tile is before the path, the goal after it).
    static void FreeSides(List<Vector2Int> path, int k, Vector2Int before, Vector2Int after, out Sides inSide, out Sides outSide)
    {
        var p = path[k];
        var prev = k > 0 ? path[k - 1] : before;
        var next = k < path.Count - 1 ? path[k + 1] : after;
        inSide = SideUtil.FromDelta(prev.x - p.x, prev.y - p.y);
        outSide = SideUtil.FromDelta(next.x - p.x, next.y - p.y);
    }

    // Gap: a straight horizontal run of 4 path cells becomes entry pipe, booster, pit, landing pipe.
    // Gate: a cell the ball falls straight down through; the grey ball gets its own path from the top row into a plate.
    // Short on pipe: pieces that can be rebuilt from an identical piece the ball has already passed.
    static bool TryFreeMechanics(int n, Vector2Int[] starts, Vector2Int[] goals, List<List<Vector2Int>> paths, HashSet<Vector2Int> blocked,
                                 bool gap, bool gates, int shortBy, LevelRng rng, FreeMech m)
    {
        var p0 = paths[0];
        if (gap)
        {
            var options = new List<int>();
            for (int k = 1; k + 2 < p0.Count; k++)
            {
                int dx = p0[k].x - p0[k - 1].x;
                bool run = dx != 0 && p0[k - 1].y == p0[k].y && p0[k + 1].y == p0[k].y && p0[k + 2].y == p0[k].y
                           && p0[k + 1].x - p0[k].x == dx && p0[k + 2].x - p0[k + 1].x == dx;
                if (!run) continue;
                FreeSides(p0, k + 2, starts[0], goals[0], out _, out var landOut);
                if (landOut == N) continue;                              // never land in a lift: it would fight the jump
                options.Add(k);
            }
            if (options.Count == 0) return false;
            int b = options[rng.Next(options.Count)];
            m.booster = p0[b]; m.gap = p0[b + 1];
        }
        if (gates)
        {
            var options = new List<Vector2Int>();
            for (int k = 2; k < p0.Count; k++)                         // not right under the start: let the ball roll first
            {
                var c = p0[k];
                if (c == m.gap || c == m.booster) continue;
                FreeSides(p0, k, starts[0], goals[0], out var inSide, out var outSide);
                if (inSide == N && outSide == S) options.Add(c);       // the ball drops straight down through the gate
            }
            if (options.Count == 0) return false;
            m.gate = options[rng.Next(options.Count)];

            var wb = new HashSet<Vector2Int>(blocked);                 // tiles, rocks and every ball path
            int w = rng.Next(n);
            if (wb.Contains(new Vector2Int(w, 0)) || wb.Contains(new Vector2Int(w, 1))) return false;
            wb.Add(new Vector2Int(w, 0));
            bool placed = false;
            for (int tries = 0; tries < 30 && !placed; tries++)
            {
                var cand = new Vector2Int(rng.Next(n), 2 + rng.Next(n - 3));   // plate in a middle row, pipe above it
                if (wb.Contains(cand)) continue;
                if (TryBuildPath(n, w, cand.x, 1, cand.y - 1, wb, rng, m.weightPath, -1, null, null)) { m.plate = cand; placed = true; }
            }
            if (!placed) return false;
            m.weightCol = w;
        }
        if (shortBy > 0)
        {
            bool Special(Vector2Int c) => c == m.gap || c == m.booster || c == m.gate;
            var cand = new List<(Vector2Int from, Vector2Int to)>();
            for (int pi = 0; pi < paths.Count; pi++)
            {
                var path = paths[pi];
                var key = new List<(Sides open, Sides outSide)>();
                for (int k = 0; k < path.Count; k++)
                {
                    FreeSides(path, k, starts[pi], goals[pi], out var inSide, out var outSide);
                    bool lift = outSide == N || inSide == S;
                    key.Add((inSide | outSide, lift ? outSide : Sides.None));   // a lift is only the same piece if it flows the same way
                }
                for (int j = 2; j < path.Count; j++)
                {
                    if (Special(path[j]) || Special(path[j - 1]) || path[j - 2] == m.gap) continue;
                    for (int i = 0; i <= j - 2; i++)
                        if (!Special(path[i]) && key[i] == key[j]) cand.Add((path[i], path[j]));
                }
            }
            Shuffle(cand, rng);
            var used = new HashSet<Vector2Int>();
            foreach (var c in cand)
            {
                if (used.Contains(c.from) || used.Contains(c.to)) continue;
                m.recycle.Add(c); used.Add(c.from); used.Add(c.to);
                if (m.recycle.Count == shortBy) break;
            }
            if (m.recycle.Count < shortBy) return false;
        }
        return true;
    }

    static bool InBoard(int n, Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < n && c.y < n;

    // Random self-avoiding walk from 'from' to 'to' (both included), biased toward the target. Null if none found.
    static List<Vector2Int> RandomPath(int n, Vector2Int from, Vector2Int to, HashSet<Vector2Int> blocked, LevelRng rng, int maxLen)
    {
        if (blocked.Contains(from) || blocked.Contains(to)) return null;
        var path = new List<Vector2Int> { from };
        var onPath = new HashSet<Vector2Int> { from };
        int budget = 3000;
        var steps = new[] { new Vector2Int(0, -1), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0) };
        bool Walk(Vector2Int cur)
        {
            if (cur == to) return true;
            if (path.Count >= maxLen || --budget <= 0) return false;
            var opts = new List<(Vector2Int c, double score)>();
            foreach (var d in steps)
            {
                var c = cur + d;
                if (!InBoard(n, c) || blocked.Contains(c) || onPath.Contains(c)) continue;
                opts.Add((c, Mathf.Abs(c.x - to.x) + Mathf.Abs(c.y - to.y) + rng.NextDouble() * 3.0));
            }
            opts.Sort((x, y) => x.score.CompareTo(y.score));
            foreach (var o in opts)
            {
                path.Add(o.c); onPath.Add(o.c);
                if (Walk(o.c)) return true;
                path.RemoveAt(path.Count - 1); onPath.Remove(o.c);
            }
            return false;
        }
        return Walk(from) ? path : null;
    }

    // One ball per pair. Two balls: ball0 is left of ball1; the goals keep that order, or swap it for crossing levels.
    static void PickColumns(int n, int pairs, bool crossing, LevelRng rng, int[] a, int[] b)
    {
        if (pairs == 1)
        {
            a[0] = rng.Next(n);
            do { b[0] = rng.Next(n); } while (b[0] == a[0]);      // never the same column: no straight drop
            return;
        }
        while (true)
        {
            int x = rng.Next(n), y = rng.Next(n), u = rng.Next(n), v = rng.Next(n);
            if (x == y || u == v) continue;
            int a0 = Mathf.Min(x, y), a1 = Mathf.Max(x, y);
            int g0 = Mathf.Min(u, v), g1 = Mathf.Max(u, v);
            int b0 = crossing ? g1 : g0, b1 = crossing ? g0 : g1;
            if (a0 == b0 || a1 == b1) continue;                    // each ball's own goal is in a different column
            a[0] = a0; a[1] = a1; b[0] = b0; b[1] = b1;
            return;
        }
    }

    // Rocks sit near the straight line between each ball and its goal, so the paths have to detour around them.
    static List<Vector2Int> PickRocks(int n, int[] a, int[] b, int count, LevelRng rng, List<Vector2Int> keepFree)
    {
        var result = new List<Vector2Int>();
        if (count <= 0) return result;

        var scored = new List<(Vector2Int cell, float score)>();
        for (int r = 1; r < n - 1; r++)
            for (int c = 0; c < n; c++)
            {
                bool keep = false;                                  // cells right under a ball / above a goal stay free
                for (int i = 0; i < a.Length; i++)
                    if ((c == a[i] && r == 1) || (c == b[i] && r == n - 2)) keep = true;
                if (keep || keepFree.Contains(new Vector2Int(c, r))) continue;
                float best = 99f;
                for (int i = 0; i < a.Length; i++)
                {
                    float lineCol = a[i] + (b[i] - a[i]) * (r / (float)(n - 1));
                    best = Mathf.Min(best, Mathf.Abs(c - lineCol));
                }
                scored.Add((new Vector2Int(c, r), best + (float)rng.NextDouble() * 0.9f));
            }
        scored.Sort((p, q) => p.score.CompareTo(q.score));

        int pool = Mathf.Min(scored.Count, count + 4);
        var idx = new List<int>();
        for (int i = 0; i < pool; i++) idx.Add(i);
        Shuffle(idx, rng);
        for (int i = 0; i < Mathf.Min(count, pool); i++) result.Add(scored[idx[i]].cell);
        return result;
    }

    static bool TryBuildAll(int n, int[] a, int[] b, List<Vector2Int> rocks, bool crossing, LevelRng rng, List<List<Vector2Int>> paths,
                            int gapRow, HashSet<Vector2Int> gapCells, HashSet<Vector2Int> boosterCells)
    {
        paths.Clear();
        var blocked = new HashSet<Vector2Int>(rocks);
        for (int i = 0; i < a.Length; i++)
        {
            var p = new List<Vector2Int>();
            if (!TryBuildPath(n, a[i], b[i], 1, n - 2, blocked, rng, p, i == 0 ? gapRow : -1, gapCells, boosterCells)) return false;
            paths.Add(p);
            if (!crossing) foreach (var c in p) blocked.Add(c);     // separate paths: the first one is an obstacle for the second
        }
        return !crossing || ValidCrossing(paths[0], paths[1], gapCells, boosterCells);
    }

    // Crossing levels: the two paths must share exactly one cell, one passing straight down and the other straight across.
    static bool ValidCrossing(List<Vector2Int> p0, List<Vector2Int> p1, HashSet<Vector2Int> gapCells, HashSet<Vector2Int> boosterCells)
    {
        var set0 = new HashSet<Vector2Int>(p0);
        bool found = false;
        Vector2Int hit = Vector2Int.zero;
        foreach (var c in p1)
            if (set0.Contains(c))
            {
                if (found) return false;
                found = true; hit = c;
            }
        if (!found || gapCells.Contains(hit) || boosterCells.Contains(hit)) return false;
        int o0 = Orientation(p0, hit), o1 = Orientation(p1, hit);
        return (o0 == 1 && o1 == 2) || (o0 == 2 && o1 == 1);
    }

    // 1 = passes straight down, 2 = passes straight across, 0 = bends
    static int Orientation(List<Vector2Int> path, Vector2Int cell)
    {
        int i = path.IndexOf(cell);
        Vector2Int prev = i > 0 ? path[i - 1] : new Vector2Int(cell.x, cell.y - 1);
        Vector2Int next = i < path.Count - 1 ? path[i + 1] : new Vector2Int(cell.x, cell.y + 1);
        if (prev.x == cell.x && next.x == cell.x) return 1;
        if (prev.y == cell.y && next.y == cell.y) return 2;
        return 0;
    }

    // Random walk down rows rowFrom..rowTo that avoids blocked cells and ends above column 'end'.
    // On gapRow the run is exactly 3 cells across: entry corner, booster, gap (pit), landing pipe.
    static bool TryBuildPath(int n, int start, int end, int rowFrom, int rowTo, HashSet<Vector2Int> blocked, LevelRng rng, List<Vector2Int> path,
                             int gapRow, HashSet<Vector2Int> gapCells, HashSet<Vector2Int> boosterCells)
    {
        path.Clear();
        int ec = start;
        for (int r = rowFrom; r <= rowTo; r++)
        {
            var options = new List<int>();
            if (r == gapRow)
            {
                foreach (int sgn in new[] { -1, 1 })
                {
                    int xc = ec + 3 * sgn;
                    if (xc < 0 || xc >= n) continue;
                    if (r == rowTo ? xc != end : Mathf.Abs(xc - end) > 2 * (rowTo - r)) continue;
                    if (Clear(blocked, ec, xc, r)) options.Add(xc);
                }
            }
            else
            {
                for (int xc = 0; xc < n; xc++)
                {
                    if (r == rowTo) { if (xc != end) continue; }                // last row must end above the target
                    else
                    {
                        if (Mathf.Abs(xc - ec) > 2) continue;                    // short horizontal runs keep the ball's speed
                        if (Mathf.Abs(xc - end) > 2 * (rowTo - r)) continue;     // must still be able to reach the target column
                    }
                    if (Clear(blocked, ec, xc, r)) options.Add(xc);
                }
            }
            if (options.Count == 0) return false;

            int x = options[rng.Next(options.Count)];
            int s = ec <= x ? 1 : -1;
            for (int c = ec; ; c += s)
            {
                path.Add(new Vector2Int(c, r));
                if (c == x) break;
            }
            if (r == gapRow)
            {
                boosterCells.Add(new Vector2Int(ec + s, r));
                gapCells.Add(new Vector2Int(ec + 2 * s, r));
            }
            ec = x;
        }
        return true;
    }

    static bool Clear(HashSet<Vector2Int> blocked, int from, int to, int r)
    {
        int step = from <= to ? 1 : -1;
        for (int c = from; ; c += step)
        {
            if (blocked.Contains(new Vector2Int(c, r))) return false;
            if (c == to) return true;
        }
    }

    // Plates & gates: a vertical stretch of the main path becomes a gate, and the grey weight ball gets
    // its own path from the top row down into a plate (a cup) somewhere else on the board.
    static bool TryBuildWeight(int n, int w, List<Vector2Int> rocks, List<List<Vector2Int>> paths, HashSet<Vector2Int> gapCells,
                               HashSet<Vector2Int> boosterCells, LevelRng rng, out Vector2Int gate, out Vector2Int plate, List<Vector2Int> weightPath)
    {
        gate = plate = new Vector2Int(-1, -1);
        var p0 = paths[0];
        var shared = new HashSet<Vector2Int>();
        for (int i = 1; i < paths.Count; i++) foreach (var c in paths[i]) shared.Add(c);
        var gateOptions = new List<Vector2Int>();
        for (int k = 0; k < p0.Count; k++)
        {
            var cell = p0[k];
            if (shared.Contains(cell) || gapCells.Contains(cell) || boosterCells.Contains(cell)) continue;
            Vector2Int prev = k > 0 ? p0[k - 1] : new Vector2Int(cell.x, cell.y - 1);
            Vector2Int next = k < p0.Count - 1 ? p0[k + 1] : new Vector2Int(cell.x, cell.y + 1);
            if (prev.x == cell.x && next.x == cell.x) gateOptions.Add(cell);
        }
        if (gateOptions.Count == 0) return false;
        gate = gateOptions[rng.Next(gateOptions.Count)];

        var blocked = new HashSet<Vector2Int>(rocks);
        foreach (var path in paths) foreach (var c in path) blocked.Add(c);
        foreach (var c in gapCells) blocked.Add(c);
        if (blocked.Contains(new Vector2Int(w, 1))) return false;
        for (int tries = 0; tries < 30; tries++)
        {
            int row = 2 + rng.Next(n - 3);                        // plate sits in a middle row with at least one row of pipe above it
            int col = rng.Next(n);
            var cand = new Vector2Int(col, row);
            if (blocked.Contains(cand)) continue;
            if (TryBuildPath(n, w, col, 1, row - 1, blocked, rng, weightPath, -1, null, null)) { plate = cand; return true; }
        }
        return false;
    }

    // Short on pipe: remove pieces from the tray that can be rebuilt from identical pieces the ball has already passed.
    // A donor must be at least two cells earlier on the same path, so it is free while the ball waits at the missing pipe.
    static List<(Vector2Int from, Vector2Int to)> PickRecycles(List<List<Vector2Int>> paths, HashSet<Vector2Int> gapCells, HashSet<Vector2Int> boosterCells,
                                                               Vector2Int gateCell, int count, LevelRng rng)
    {
        var useCount = new Dictionary<Vector2Int, int>();
        foreach (var path in paths) foreach (var c in path) useCount[c] = useCount.TryGetValue(c, out var u) ? u + 1 : 1;
        bool Special(Vector2Int c) => gapCells.Contains(c) || boosterCells.Contains(c) || c == gateCell || useCount[c] > 1;

        var cand = new List<(Vector2Int from, Vector2Int to)>();
        foreach (var path in paths)
        {
            for (int j = 2; j < path.Count; j++)
            {
                if (Special(path[j]) || Special(path[j - 1]) || gapCells.Contains(path[j - 2])) continue;
                var mj = Mask(path, j);
                for (int i = 0; i <= j - 2; i++)
                    if (!Special(path[i]) && Mask(path, i) == mj) cand.Add((path[i], path[j]));
            }
        }
        Shuffle(cand, rng);
        var result = new List<(Vector2Int, Vector2Int)>();
        var used = new HashSet<Vector2Int>();
        foreach (var c in cand)
        {
            if (used.Contains(c.from) || used.Contains(c.to)) continue;
            result.Add(c); used.Add(c.from); used.Add(c.to);
            if (result.Count == count) return result;
        }
        return null;
    }

    static Sides Mask(List<Vector2Int> path, int i)
    {
        Vector2Int p = path[i];
        Vector2Int prev = i > 0 ? path[i - 1] : new Vector2Int(p.x, p.y - 1);
        Vector2Int next = i < path.Count - 1 ? path[i + 1] : new Vector2Int(p.x, p.y + 1);
        return SideUtil.FromDelta(prev.x - p.x, prev.y - p.y) | SideUtil.FromDelta(next.x - p.x, next.y - p.y);
    }

    static void Shuffle<T>(List<T> list, LevelRng rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            T tmp = list[i]; list[i] = list[j]; list[j] = tmp;
        }
    }

    // Fewest moves that build the intended solution. Every solution cell needs a piece moved into it, except:
    // a pre-placed piece already standing on a cell of its own shape needs no move, and pre-placed pieces that sit on
    // each other's cells are fixed by swapping (a ring of k such pieces takes k-1 swaps). So the count is
    // cells - (most rings that can be formed). Each reused piece on a short-on-pipe level adds one move.
    public static int OptimalMoves(LevelData d)
    {
        var reused = new HashSet<Vector2Int>();
        foreach (var rc in d.recycle) reused.Add(rc.to);
        var need = new Dictionary<Vector2Int, PieceData>();
        foreach (var sp in d.solutionPieces) if (!reused.Contains(sp.cell)) need[sp.cell] = sp.data;
        var onCells = new List<(Vector2Int at, PieceData piece)>();
        foreach (var pf in d.prefilled) if (need.ContainsKey(pf.cell)) onCells.Add(pf);
        int k = onCells.Count;
        var fits = new bool[k, k];                         // piece i can go to the cell piece j stands on
        for (int i = 0; i < k; i++)
            for (int j = 0; j < k; j++) fits[i, j] = onCells[i].piece.SameShape(need[onCells[j].at]);
        return need.Count - MostRings(fits, k, new bool[k], 0) + d.recycle.Count;
    }

    // Largest number of separate rings (cycles, a ring of one included) among the unused pieces from index 'from' up.
    static int MostRings(bool[,] fits, int k, bool[] used, int from)
    {
        while (from < k && used[from]) from++;
        if (from >= k) return 0;
        used[from] = true;
        int best = MostRings(fits, k, used, from + 1);                 // 'from' joins no ring
        best = Mathf.Max(best, RingsThrough(fits, k, used, from, from));
        used[from] = false;
        return best;
    }

    // Extends a ring that starts at 'start' and has reached 'at'; closes it when 'at' fits back into 'start'.
    static int RingsThrough(bool[,] fits, int k, bool[] used, int start, int at)
    {
        int best = int.MinValue;
        if (fits[at, start]) best = 1 + MostRings(fits, k, used, start + 1);
        for (int next = start + 1; next < k; next++)
        {
            if (used[next] || !fits[at, next]) continue;
            used[next] = true;
            best = Mathf.Max(best, RingsThrough(fits, k, used, start, next));
            used[next] = false;
        }
        return best;
    }

    // One row per level, for looking at the whole curve in a spreadsheet.
    public static string CurveCsv()
    {
        var sb = new StringBuilder();
        sb.AppendLine("level,board,balls,paths_cross,mechanics,solution_pieces,pre_placed,spares,tray_at_start,short_by,rocks,gaps,gates,one_way_pieces,optimal_moves,two_star_moves");
        for (int level = 1; level <= LevelCurve.LevelCount; level++)
        {
            var d = Generate(level);
            int oneWays = 0;
            foreach (var sp in d.solutionPieces) if (sp.data.oneWay != Sides.None && !sp.data.booster && !sp.data.lift) oneWays++;
            int spares = d.tray.Count + d.prefilled.Count + d.shortBy - d.solutionPieces.Count;
            sb.AppendLine($"{level},{d.size}x{d.size},{d.Pairs},{(d.crossing ? "yes" : "no")},{LevelCurve.Rule(level).Mechanics},{d.solutionPieces.Count},{d.prefilled.Count},{spares},{d.tray.Count},{d.shortBy},{d.rocks.Count},{d.gaps.Count},{d.gates.Count},{oneWays},{d.parMoves},{d.twoStarMoves}");
        }
        return sb.ToString();
    }
}