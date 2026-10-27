using UnityEngine;

// Saved progress: best star count per level, and the level you played last.
public static class PipeProgress
{
    const string StarKey = "pd_stars_";
    const string LastKey = "pd_last";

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

    public static int TotalStars()
    {
        int total = 0;
        for (int i = 1; i <= LevelCurve.LevelCount; i++) total += Stars(i);
        return total;
    }

    public static void ResetAll()
    {
        for (int i = 1; i <= LevelCurve.LevelCount; i++) PlayerPrefs.DeleteKey(StarKey + i);
        PlayerPrefs.DeleteKey(LastKey);
        PlayerPrefs.Save();
    }
}
