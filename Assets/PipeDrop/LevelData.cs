using System.Collections.Generic;
using UnityEngine;

public class LevelData
{
    public int size;
    public int ballCol;               // ball tile sits at (ballCol, row 0)
    public int goalCol;               // goal tile sits at (goalCol, row size-1)
    public List<PieceData> tray;      // path pieces + 2 spares, shuffled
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

    public static LevelData Generate(int level, System.Random rng = null)
    {
        rng ??= new System.Random();
        int n = Mathf.Min(7, 2 + level);            // level 1 = 3x3 ... level 5+ = 7x7
        int a = rng.Next(n), b = rng.Next(n);

        // Walk down the middle rows; horizontal runs are capped at 2 cells so the ball keeps momentum.
        var path = new List<Vector2Int>();          // (col, row)
        int ec = a;
        for (int r = 1; r < n - 1; r++)
        {
            int xc = (r == n - 2) ? b : Mathf.Clamp(ec + rng.Next(5) - 2, 0, n - 1);
            if (r == n - 3) xc = Mathf.Clamp(xc, b - 2, b + 2);
            int step = ec <= xc ? 1 : -1;
            for (int c = ec; ; c += step)
            {
                path.Add(new Vector2Int(c, r));
                if (c == xc) break;
            }
            ec = xc;
        }

        var tray = new List<PieceData>();
        for (int i = 0; i < path.Count; i++)
        {
            Vector2Int p = path[i];
            Vector2Int prev = i > 0 ? path[i - 1] : new Vector2Int(p.x, p.y - 1);
            Vector2Int next = i < path.Count - 1 ? path[i + 1] : new Vector2Int(p.x, p.y + 1);
            Sides inSide = SideUtil.FromDelta(prev.x - p.x, prev.y - p.y);
            Sides outSide = SideUtil.FromDelta(next.x - p.x, next.y - p.y);
            Sides open = inSide | outSide;
            bool oneWay = SideUtil.IsStraight(open) && level > 1 && rng.NextDouble() < 0.3;
            tray.Add(new PieceData { open = open, oneWay = oneWay ? outSide : Sides.None });
        }

        // Two spare pieces that may or may not help.
        for (int i = 0; i < 2; i++)
        {
            Sides[] group = Shapes[rng.Next(Shapes.Length)];
            Sides open = group[rng.Next(group.Length)];
            Sides ow = Sides.None;
            if (SideUtil.IsStraight(open) && rng.NextDouble() < 0.3)
                ow = open == (N | S) ? (rng.Next(2) == 0 ? N : S) : (rng.Next(2) == 0 ? E : W);
            tray.Add(new PieceData { open = open, oneWay = ow });
        }

        for (int i = tray.Count - 1; i > 0; i--)     // Fisher-Yates shuffle
        {
            int j = rng.Next(i + 1);
            (tray[i], tray[j]) = (tray[j], tray[i]);
        }

        return new LevelData { size = n, ballCol = a, goalCol = b, tray = tray };
    }
}