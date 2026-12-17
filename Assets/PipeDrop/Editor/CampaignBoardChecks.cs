using System.Collections.Generic;
using System.Linq;
using UnityEngine;

internal static class CampaignBoardChecks
{
    // Inventory for the intended route. A reused pipe is counted at its first location only.
    internal static List<PieceData> Missing(CampaignBoard b, bool includeTray)
    {
        var inventory = b.starting.Select(x => x.piece).ToList();
        if (includeTray) inventory.AddRange(b.tray);
        var missing = new List<PieceData>();
        foreach (var p in b.solution)
        {
            if (b.reuse.Any(r => r.to == p.cell)) continue;
            int i = inventory.FindIndex(x => x.SameShape(p.piece));
            if (i >= 0) inventory.RemoveAt(i);
            else missing.Add(p.piece);
        }
        return missing;
    }

    internal static string Check(CampaignBoard b)
    {
        bool Inside(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < b.size && c.y < b.Height;
        var fixedCells = new HashSet<Vector2Int>();
        var endpoints = b.pairs.SelectMany(p => new[] { p.start, p.goal });
        foreach (var cell in endpoints.Concat(b.rocks).Concat(b.pits).Concat(b.gates).Concat(b.plates)
                     .Concat(b.weights.Select(x => new Vector2Int(x, 0))))
        {
            if (!Inside(cell)) return "Place every ball and goal inside the grid.";
            if (!fixedCells.Add(cell)) return $"Two fixed tiles overlap at {cell}.";
        }
        if (b.weights.Count != b.plates.Count || (b.gates.Count > 0) != (b.weights.Count > 0))
            return "A gate needs a grey ball and a pressure plate.";
        foreach (var p in b.starting.Concat(b.solution))
            if (!Inside(p.cell) || fixedCells.Contains(p.cell)) return $"A pipe overlaps a fixed tile at {p.cell}.";
        var reused = new HashSet<Vector2Int>();
        foreach (var r in b.reuse)
        {
            var from = b.solution.Find(x => x.cell == r.from).piece;
            var to = b.solution.Find(x => x.cell == r.to).piece;
            if (from == null || !from.SameShape(to) || !reused.Add(r.from) || !reused.Add(r.to))
                return $"Reuse {r.from} to {r.to} needs two matching solution pipes used by this link only.";
        }
        var missing = Missing(b, true);
        if (missing.Count > 0) return $"The tray needs {missing.Count} more pipe(s). Use Add missing pipes.";
        var paths = new List<List<Vector2Int>>();
        for (int i = 0; i < b.pairs.Count; i++)
        {
            var p = b.pairs[i];
            var route = Trace(b, p.start, p.goal, p.goalSide, true);
            if (route == null) return $"The drawn solution has no connected route from ball {i + 1} to its goal.";
            paths.Add(route);
        }
        for (int i = 0; i < b.weights.Count; i++)
        {
            var route = Trace(b, new Vector2Int(b.weights[i], 0), b.plates[i], Sides.N, false);
            if (route == null) return "The grey ball needs a route into the top of its plate with the gates closed.";
            paths.Add(route);
        }
        foreach (var r in b.reuse)
            if (!paths.Any(path => path.Contains(r.from) && path.IndexOf(r.to) >= path.IndexOf(r.from) + 2))
                return $"Reuse {r.from} to {r.to} must move a pipe forward on the same route.";
        return null;
    }

    // Trace the actual painted cells with directed pieces and one-cell booster jumps.
    // Crosses and tees may have more than one connected exit. Physics is tested in Play mode.
    static List<Vector2Int> Trace(CampaignBoard b, Vector2Int start, Vector2Int goal, Sides goalSide, bool openGates)
    {
        var pipes = b.solution.ToDictionary(p => p.cell, p => p.piece);
        var path = new List<Vector2Int>();
        var visited = new HashSet<(Vector2Int, Sides)>();
        bool Walk(Vector2Int cell, Sides entry)
        {
            if (cell == goal) return entry == goalSide;
            if (!visited.Add((cell, entry))) return false;
            path.Add(cell);
            if (b.gates.Contains(cell))
            {
                if (openGates && entry == Sides.N && Walk(cell + Vector2Int.up, Sides.N)) return true;
            }
            else if (pipes.TryGetValue(cell, out var p) && (p.open & entry) != 0)
            {
                foreach (var side in SideUtil.All)
                {
                    if (side == entry || (p.open & side) == 0 || (p.oneWay != Sides.None && side != p.oneWay)) continue;
                    if (!p.lift && (entry == Sides.S || side == Sides.N)) continue;
                    var delta = SideUtil.GridDelta(side);
                    var next = cell + delta;
                    if (p.booster && b.pits.Contains(next)) next += delta;
                    if (Walk(next, SideUtil.Opposite(side))) return true;
                }
            }
            path.RemoveAt(path.Count - 1);
            return false;
        }
        return Walk(start + SideUtil.GridDelta(Sides.S), Sides.N) ? path : null;
    }
}
