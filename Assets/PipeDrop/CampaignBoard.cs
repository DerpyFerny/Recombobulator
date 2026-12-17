using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// A saved campaign slot. The editor works on a draft and copies it here only on Save.
public class CampaignBoard : ScriptableObject
{
    [Serializable] public struct Pipe { public Vector2Int cell; public PieceData piece; }
    [Serializable] public struct Reuse { public Vector2Int from, to; }
    [Serializable] public struct Pair { public Vector2Int start, goal; public Sides goalSide; }

    public int size, rows, par, twoStarExtra;
    public int Height => rows > 0 ? rows : size;
    public bool crossing, freeLayout;
    public List<Pair> pairs = new List<Pair>();
    public List<int> weights = new List<int>();
    public List<Vector2Int> rocks = new List<Vector2Int>(), pits = new List<Vector2Int>(),
        gates = new List<Vector2Int>(), plates = new List<Vector2Int>();
    public List<Pipe> starting = new List<Pipe>(), solution = new List<Pipe>();
    public List<PieceData> tray = new List<PieceData>();
    public List<Reuse> reuse = new List<Reuse>();

    public static string ResourceName(int slot) => $"CampaignBoards/Level{slot:D2}";
    public static CampaignBoard Load(int slot) => Resources.Load<CampaignBoard>(ResourceName(slot));

    public void ReadLevel(LevelData d)
    {
        size = d.size;
        rows = d.Height;
        par = d.parMoves;
        twoStarExtra = d.twoStarMoves - par;
        crossing = d.crossing;
        freeLayout = d.freeLayout;
        pairs.Clear();
        for (int i = 0; i < d.Pairs; i++)
            pairs.Add(new Pair { start = d.ballCells[i], goal = d.goalCells[i], goalSide = d.goalOpen[i] });
        weights = d.weightCols.ToList();
        rocks = d.rocks.ToList(); pits = d.gaps.ToList();
        gates = d.gates.ToList(); plates = d.plates.ToList();
        starting = d.prefilled.Select(p => new Pipe { cell = p.cell, piece = p.data }).ToList();
        solution = d.solutionPieces.Select(p => new Pipe { cell = p.cell, piece = p.data }).ToList();
        tray = d.tray.ToList();
        reuse = d.recycle.Select(r => new Reuse { from = r.from, to = r.to }).ToList();
    }

    public LevelData ToLevel(int slot)
    {
        return new LevelData {
            level = slot, size = size, rows = Height, parMoves = par, twoStarMoves = par + twoStarExtra,
            crossing = crossing, freeLayout = freeLayout, shortOnPipe = reuse.Count > 0, shortBy = reuse.Count,
            ballCells = pairs.Select(p => p.start).ToArray(), goalCells = pairs.Select(p => p.goal).ToArray(),
            ballCols = pairs.Select(p => p.start.x).ToArray(), goalCols = pairs.Select(p => p.goal.x).ToArray(),
            goalOpen = pairs.Select(p => p.goalSide).ToArray(), weightCols = weights.ToArray(),
            rocks = rocks.ToList(), gaps = pits.ToList(), gates = gates.ToList(), plates = plates.ToList(),
            prefilled = starting.Select(p => (p.cell, p.piece)).ToList(),
            solutionPieces = solution.Select(p => (p.cell, p.piece)).ToList(),
            tray = tray.ToList(), recycle = reuse.Select(r => (r.from, r.to)).ToList()
        };
    }
}
