using System;
using UnityEngine;

[Flags]
public enum Sides { None = 0, N = 1, E = 2, S = 4, W = 8 }

public static class SideUtil
{
    public static readonly Sides[] All = { Sides.N, Sides.E, Sides.S, Sides.W };

    // Unity world direction (y is up).
    public static Vector2 World(Sides s) => s switch
    {
        Sides.N => Vector2.up,
        Sides.E => Vector2.right,
        Sides.S => Vector2.down,
        _ => Vector2.left
    };

    // Grid delta as (dcol, drow). Rows grow downward, so N is row -1.
    public static Sides FromDelta(int dc, int dr)
    {
        if (dc == 0 && dr == -1) return Sides.N;
        if (dc == 1 && dr == 0) return Sides.E;
        if (dc == 0 && dr == 1) return Sides.S;
        return Sides.W;
    }

    public static Vector2Int GridDelta(Sides s) => s switch
    {
        Sides.N => new Vector2Int(0, -1),
        Sides.E => new Vector2Int(1, 0),
        Sides.S => new Vector2Int(0, 1),
        _ => new Vector2Int(-1, 0)
    };

    public static Sides Opposite(Sides s) => s switch
    {
        Sides.N => Sides.S,
        Sides.S => Sides.N,
        Sides.E => Sides.W,
        _ => Sides.E
    };

    public static int Count(Sides s)
    {
        int n = 0;
        foreach (var k in All) if ((s & k) != 0) n++;
        return n;
    }

    // Rotate a set of sides clockwise by 90 degrees * steps (N -> E -> S -> W -> N).
    public static Sides Rotate(Sides s, int steps)
    {
        int m = (int)s;
        for (int i = 0; i < (steps & 3); i++) m = ((m << 1) & 15) | ((m >> 3) & 1);
        return (Sides)m;
    }

    public static bool IsStraight(Sides s) => s == (Sides.N | Sides.S) || s == (Sides.E | Sides.W);
}

public enum PieceShape { Straight, Corner, Tee, Cross, Ball, Goal }

public static class PieceShapes
{
    // Open sides of each prefab AS DRAWN (before any rotation). Draw your art to match:
    // Straight = vertical, Corner = opens up + right, Tee = opens up/right/down (closed on the left),
    // Ball tile = opens down, Goal tile = opens up.
    public static Sides BaseOpen(PieceShape s) => s switch
    {
        PieceShape.Straight => Sides.N | Sides.S,
        PieceShape.Corner => Sides.N | Sides.E,
        PieceShape.Tee => Sides.N | Sides.E | Sides.S,
        PieceShape.Cross => Sides.N | Sides.E | Sides.S | Sides.W,
        PieceShape.Ball => Sides.S,
        _ => Sides.N
    };

    // Which prefab shape + how many clockwise 90-degree turns produce this set of open sides.
    public static PieceShape Classify(Sides open, out int steps)
    {
        foreach (var shape in new[] { PieceShape.Straight, PieceShape.Corner, PieceShape.Tee, PieceShape.Cross })
            for (int k = 0; k < 4; k++)
                if (SideUtil.Rotate(BaseOpen(shape), k) == open) { steps = k; return shape; }
        steps = 0; return PieceShape.Cross;
    }
}

[Serializable]
public class PieceData
{
    public Sides open;          // which sides of the piece are hollow
    public Sides oneWay;        // None, or the only direction the ball may travel through
    public bool booster;        // horizontal straight that launches the ball (in the oneWay direction) over a gap
    public bool lift;           // powered pipe: carries the ball along its flow toward the oneWay side at a steady speed, even upward
    public bool isBall;         // fixed ball tile in the top row (colorIndex 2 = grey weight ball)
    public bool isGoal;         // fixed goal tile in the bottom row
    public bool isPlate;        // fixed pressure plate: a cup the weight ball rests in
    public bool isGate;         // fixed vertical gate: open only while a ball sits on the plate
    public int colorIndex;      // 0 = orange, 1 = blue, 2 = grey weight ball
    public bool IsFixed => isBall || isGoal || isPlate || isGate;

    public bool SameShape(PieceData o) => o != null && open == o.open && oneWay == o.oneWay && booster == o.booster && lift == o.lift;
}

// Colours that match each ball to its goal, plus the grey weight ball and the plate/gate colour (from the theme on screen).
public static class PairColors
{
    public const int Weight = 2;
    static ThemePalette P => ThemeShop.Current.palette;
    public static Color Link => P.gold;          // plates and gates
    public static Color Booster => P.green;      // booster chevrons
    public static Color Pit => P.pitBase;        // gap / pit cells
    public static Color Lift => P.lift;          // lift pipe chevrons
    public static Color Get(int i) => i == 1 ? P.blue : i >= 2 ? P.grey : P.orange;
}