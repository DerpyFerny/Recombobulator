using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

// Endless mode, unlocked by beating the last level: Endless 1, 2, 3... forever, built with the rules of levels 40-50.
// Each player has their own endless sequence, set by a random "world seed" saved with their progress
// (PipeProgress.EndlessSeed). Closing and reopening the game gives the same levels; resetting progress picks a new
// seed, so the whole sequence is different. No level data is stored: each level's rule set and layout are worked out
// from the world seed and the level number. Only the seed and the number you're on are saved.
// Rule sets are picked mostly from the middle of 40-50, with the odd easy 40 and hard 50, never the same one twice in
// a row and never two very hard ones in a row. The next stage is built on a background thread while you play.
public class EndlessRun
{
    // Rule set (level number) and how often it comes up.
    static readonly (int level, float weight)[] Pool =
    {
        (40, 2f), (41, 2f), (42, 2.5f), (43, 3f), (44, 3f), (45, 2f),
        (46, 3f), (47, 3f), (48, 2.5f), (49, 1.5f), (50, 1.5f),
    };
    public static bool VeryHard(int level) => level == 45 || level == 49 || level == 50;

    // ---------- a player's endless sequence ----------
    static readonly List<int> ruleCache = new List<int> { -1 };   // index = endless number, for cachedSeed
    static int cachedSeed;

    // The 40-50 rule set of endless number 'stage' in the sequence 'worldSeed'. Each depends on the one before it,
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
            data = LevelGenerator.GenerateWithSeed(rule, unchecked(SeedFor(worldSeed, stage) + k * 1000003));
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
    public int RuleLevel => RuleFor(WorldSeed, Stage);   // its 40-50 rule set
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
