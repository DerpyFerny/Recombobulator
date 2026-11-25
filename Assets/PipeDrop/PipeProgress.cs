using UnityEngine;

// Saved progress: best star count per level, the level you played last, endless progress and shop stars.
public static class PipeProgress
{
    const string StarKey = "pd_stars_";
    const string LastKey = "pd_last";
    const string EndlessLevelKey = "pd_endless_level";          // the endless number you're on
    const string EndlessSeedKey = "pd_endless_seed";            // the player's own endless sequence
    const string EndlessStarsKey = "pd_endless_stars";          // stars earned in Endless (each stage counts once)

    public static int Stars(int level) => PlayerPrefs.GetInt(StarKey + level, 0);

    public static void Record(int level, int stars)
    {
        if (stars <= Stars(level)) return;
        PlayerPrefs.SetInt(StarKey + level, stars);
        PlayerPrefs.Save();
    }

    // unlockAll = testing mode: every level is open so the whole curve can be walked.
    public static bool Unlocked(int level, bool unlockAll) => unlockAll || level <= 1 || Stars(level - 1) > 0;

    public static int LastLevel
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(LastKey, 1), 1, LevelCurve.LevelCount);
        set { PlayerPrefs.SetInt(LastKey, value); PlayerPrefs.Save(); }
    }

    // Where the Play button goes: the level after the furthest one you've beaten (level 1 for a new player, the last level once all are done).
    public static int FurthestUnbeaten()
    {
        for (int i = LevelCurve.LevelCount; i >= 1; i--)
            if (Stars(i) > 0) return Mathf.Min(i + 1, LevelCurve.LevelCount);
        return 1;
    }

    public static int TotalStars()
    {
        int total = 0;
        for (int i = 1; i <= LevelCurve.LevelCount; i++) total += Stars(i);
        return total;
    }

    // ---------- endless mode ----------
    public static bool EndlessUnlocked => Stars(LevelCurve.LevelCount) > 0;   // beat the last level
    // The endless number you're on (starts at 1). Each number always builds the same layout, so only this is saved.
    public static int EndlessLevel
    {
        get => Mathf.Max(1, PlayerPrefs.GetInt(EndlessLevelKey, 1));
        set { PlayerPrefs.SetInt(EndlessLevelKey, Mathf.Max(1, value)); PlayerPrefs.Save(); }
    }

    // The player's own endless sequence: picked at random the first time it's needed and kept until progress is reset,
    // so the same levels come back after closing the game, and a reset gives a whole new set.
    public static int EndlessSeed
    {
        get
        {
            if (!PlayerPrefs.HasKey(EndlessSeedKey))
            {
                PlayerPrefs.SetInt(EndlessSeedKey, new System.Random().Next(1, int.MaxValue));
                PlayerPrefs.Save();
            }
            return PlayerPrefs.GetInt(EndlessSeedKey);
        }
    }

    // ---------- theme shop ----------
    public static int EndlessStars => PlayerPrefs.GetInt(EndlessStarsKey, 0);
    public static void AddEndlessStars(int stars)
    {
        if (stars <= 0) return;
        PlayerPrefs.SetInt(EndlessStarsKey, EndlessStars + stars);
        PlayerPrefs.Save();
    }
    // Every star the player has earned (best stars on levels 1-10 + Endless). The shop spends from this.
    public static int ShopStarsEarned() => TotalStars() + EndlessStars;

    public static void ResetAll()
    {
        for (int i = 1; i <= LevelCurve.LevelCount; i++) PlayerPrefs.DeleteKey(StarKey + i);
        PlayerPrefs.DeleteKey(LastKey);
        PlayerPrefs.DeleteKey(EndlessLevelKey);
        PlayerPrefs.DeleteKey(EndlessSeedKey);                  // a fresh endless sequence after a reset
        PlayerPrefs.DeleteKey(EndlessStarsKey);
        ThemeShop.ResetAll();                                   // themes lock again, Classic is equipped
        PlayerPrefs.Save();
    }
}
