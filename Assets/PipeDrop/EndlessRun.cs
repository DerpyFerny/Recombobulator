using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

// Endless mode, unlocked by beating the last level: Endless 1, 2, 3... forever, built with the rules of the original
// levels 40-50 except 44 (the 50-level set is listed in LevelCurve.csv). Only those rules live here, not the levels themselves.
// Each player has their own endless sequence, set by a random "world seed" saved with their progress
// (PipeProgress.EndlessSeed). Closing and reopening the game gives the same levels; resetting progress picks a new
// seed, so the whole sequence is different. No level data is stored: each level's rule set and layout are worked out
// from the world seed and the level number. Only the seed and the number you're on are saved.
// Rule sets are picked mostly from the middle of 40-50, with the odd easy 40 and hard 50, never the same one twice in
// a row and never two very hard ones in a row. The next stage is built on a background thread while you play.
public class EndlessRun
{
    // The original rule sets 40-50 and how often each comes up. Rule 44 (two balls whose paths cross) was taken out,
    // so crossing paths no longer appear in the game. The other rules and weights are the original ones.
    static readonly (int level, LevelRule rule, float weight)[] Pool =
    {
        (40, Lifts(goalAbove: true), 2f),                                    // lifts, goal above the start
        (41, Plain(), 2f), (42, Plain(), 2.5f), (43, Plain(), 3f),           // plain 7x7
        (45, Lifts(pairs: 2, minLifts: 1), 2f),                              // two balls on lifts
        (46, Lifts(minCells: 14, shortBy: 1), 3f),                           // lifts + short on pipe
        (47, Lifts(minCells: 15, gap: true), 3f),                            // lifts + gap
        (48, Lifts(minCells: 14, gates: true), 2.5f),                        // lifts + plates & gates
        (49, Lifts(minCells: 17, shortBy: 1, gap: true), 1.5f),              // lifts + short on pipe + gap
        (50, Lifts(pairs: 2, minLifts: 1, minCells: 12, gates: true), 1.5f), // two balls + lifts + plates & gates
    };
    public static bool VeryHard(int level) => level == 45 || level == 49 || level == 50;

    static LevelRule Plain(int pairs = 1, bool crossing = false) =>
        new LevelRule { size = 7, pairs = pairs, crossing = crossing, rocks = 5, oneWayChance = 0.45f };
    static LevelRule Lifts(int pairs = 1, int minLifts = 2, int minCells = 6, bool goalAbove = false, int shortBy = 0, bool gates = false, bool gap = false) =>
        new LevelRule { size = 7, pairs = pairs, freeLayout = true, minLifts = minLifts, minPathCells = minCells,
                        goalAboveStart = goalAbove, shortBy = shortBy, gates = gates, gap = gap, oneWayChance = 0.45f };

    // ---------- a player's endless sequence ----------
    static readonly List<int> ruleCache = new List<int> { -1 };   // index = endless number, for cachedSeed
    static int cachedSeed;

    // The rule set (original level 40-50) of endless number 'stage' in the sequence 'worldSeed'. Each depends on the one before it,
    // so the sequence is walked up from 1 and cached.
    public static int RuleFor(int worldSeed, int stage)
    {
        stage = Mathf.Max(1, stage);
        lock (ruleCache)
        {
            if (worldSeed != cachedSeed) { ruleCache.Clear(); ruleCache.Add(-1); cachedSeed = worldSeed; }
            while (ruleCache.Count <= stage)
            {
                int n = ruleCache.Count;
                ruleCache.Add(Pick(ruleCache[n - 1], new LevelRng(unchecked(worldSeed * 31 + 7777 + n * 104729))));
            }
            return ruleCache[stage];
        }
    }

    // The layout seed of endless number 'stage' in the sequence 'worldSeed'.
    public static int SeedFor(int worldSeed, int stage) => unchecked(worldSeed * 1000003 + 500009 + stage * 7919);

    // Builds endless number 'stage' of the sequence 'worldSeed'. Same seed and number, same layout.
    // In the rare case a seed can't be built, the next backup seed is used (still the same result every time).
    public static LevelData Build(int worldSeed, int stage)
    {
        int rule = RuleFor(worldSeed, stage);
        LevelData data = null;
        for (int k = 0; k < 20; k++)
        {
            data = LevelGenerator.Build(Array.Find(Pool, p => p.level == rule).rule, unchecked(SeedFor(worldSeed, stage) + k * 1000003), rule);
            if (!data.failed) return data;
        }
        return data;
    }

    static int Pick(int previous, LevelRng rng)
    {
        float total = 0f;
        foreach (var p in Pool) if (Allowed(p.level, previous)) total += p.weight;
        float r = (float)rng.NextDouble() * total;
        foreach (var p in Pool)
        {
            if (!Allowed(p.level, previous)) continue;
            r -= p.weight;
            if (r <= 0f) return p.level;
        }
        return 43;
    }

    static bool Allowed(int level, int previous) => level != previous && !(VeryHard(level) && VeryHard(previous));

    // ---------- a play session ----------
    public int WorldSeed { get; }                 // the player's endless sequence
    public int FirstStage { get; }                // the endless number this session started on
    public int Stage { get; private set; }        // the endless number being played
    public int RuleLevel => RuleFor(WorldSeed, Stage);   // its rule set, named by the original level number (40-50)
    public bool NextReady => next != null && next.IsCompleted;   // the next stage has finished building

    Task<LevelData> next;
    int nextStage;

    public EndlessRun(int worldSeed, int firstStage)
    {
        WorldSeed = worldSeed;
        FirstStage = Mathf.Max(1, firstStage);
        Stage = FirstStage - 1;
        Prefetch(FirstStage);
    }

    void Prefetch(int stage)
    {
        nextStage = stage;
        int seed = WorldSeed;
        RuleFor(seed, stage);                                      // fill the rule cache on this thread
        if (Application.platform == RuntimePlatform.WebGLPlayer)   // no threads there: build it right away
            next = Task.FromResult(Build(seed, stage));
        else
            next = Task.Run(() => Build(seed, stage));
    }

    // Moves on to the next endless number and returns its layout. Waits for the background build if needed.
    public LevelData NextStage()
    {
        LevelData data;
        try { data = next.Result; }
        catch (Exception e)
        {
            Debug.LogError("Endless: background build failed, building it now instead. " + e);
            data = Build(WorldSeed, nextStage);
        }
        Stage = nextStage;
        Prefetch(Stage + 1);
        return data;
    }

    // Called when the current stage is won: the saved number moves on, so you continue from the next one.
    public int RecordWin(int stars)
    {
        if (PipeProgress.EndlessSeed != WorldSeed) return 0;      // progress was reset meanwhile: this sequence is gone
        if (PipeProgress.EndlessLevel > Stage) return 0;          // already cleared
        PipeProgress.EndlessLevel = Stage + 1;
        PipeProgress.AddEndlessStars(stars);
        return stars;
    }
}
