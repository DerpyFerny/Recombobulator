using System;
using Unity.Services.LevelPlay;
using UnityEngine;
using UnityEngine.UI;

// Ads through Unity LevelPlay: a rewarded ad that pays for a hint, and an interstitial between levels
// (after 5 levels, or when 3+ minutes passed since the last ad). In the editor a stand-in "ad" screen is
// shown instead, so the whole flow can be tested without a phone.
public static class Ads
{
    // Your LevelPlay app key and ad unit IDs (LevelPlay dashboard). An iPhone build needs your iOS app's own IDs on the first line.
#if UNITY_IOS
    const string AppKey = "2932df185", RewardedId = "0ulgug8y3mtndy7b", InterstitialId = "cr05abeuu6h6r020";
#else
    const string AppKey = "2932df185", RewardedId = "0ulgug8y3mtndy7b", InterstitialId = "cr05abeuu6h6r020";
#endif
    public const int LevelsBetweenAds = 5;
    public const float SecondsBetweenAds = 180f;

    static LevelPlayRewardedAd rewarded;
    static LevelPlayInterstitialAd interstitial;
    static bool started, ready, initializing, rewardEarned, rewardedClosed;
    static float lastInitTry;
    static Action pendingReward, afterInterstitial;
    static int levelsSinceAd;
    static float lastAdTime;

    public static void Init()
    {
        if (started) return;
        started = true;
        lastAdTime = Time.realtimeSinceStartup;
        if (Application.isEditor) return;
        LevelPlay.OnInitSuccess += _ =>
        {
            initializing = false; ready = true; Status = "LevelPlay ready, loading ads";
            rewarded = new LevelPlayRewardedAd(RewardedId);
            rewarded.OnAdRewarded += (info, reward) => { rewardEarned = true; GrantReward(); };
            rewarded.OnAdClosed += info => { rewardedClosed = true; GrantReward(); rewarded.LoadAd(); };
            rewarded.OnAdDisplayFailed += (info, error) => { pendingReward = null; rewarded.LoadAd(); };
            rewarded.OnAdLoadFailed += error => { Status = "rewarded ad failed to load: " + error; Debug.LogWarning(Status); };
            rewarded.OnAdLoaded += info => Status = "rewarded ad loaded";
            rewarded.LoadAd();
            interstitial = new LevelPlayInterstitialAd(InterstitialId);
            interstitial.OnAdClosed += info => FinishInterstitial();
            interstitial.OnAdDisplayFailed += (info, error) => FinishInterstitial();
            interstitial.OnAdLoadFailed += error => Debug.LogWarning("LevelPlay interstitial failed to load: " + error);
            interstitial.LoadAd();
        };
        LevelPlay.OnInitFailed += error => { initializing = false; Status = "LevelPlay init failed: " + error; Debug.LogWarning(Status); };
        if (Debug.isDebugBuild) LevelPlay.SetMetaData("is_test_suite", "enable");   // development builds: Settings > Ad test suite
        TryInit();
    }

    // Starts LevelPlay, and again later if that failed (e.g. the game was opened offline): at most every 30 s, when an ad is wanted.
    static void TryInit()
    {
        if (ready || initializing || Application.isEditor) return;
        if (lastInitTry > 0f && Time.realtimeSinceStartup - lastInitTry < 30f) return;
        initializing = true; lastInitTry = Time.realtimeSinceStartup; Status = "starting LevelPlay";
        LevelPlay.Init(AppKey);
    }

    // Development builds on a phone: LevelPlay's own checker for the SDK, the ad networks and test ads.
    public static bool TestSuiteAvailable => Debug.isDebugBuild && !Application.isEditor;
    public static bool LaunchTestSuite() { if (ready) LevelPlay.LaunchTestSuite(); return ready; }

    // What the ads are doing, in words (shown in development builds when no ad is available).
    public static string Status { get; private set; } = "not started";


    // Shows a rewarded ad. onReward runs once the player has watched it and closed it; onUnavailable runs if no ad is loaded.
    public static void ShowRewarded(Action onReward, Action onUnavailable)
    {
        if (Application.isEditor) { Played(); FakeAd("Rewarded ad (test)", onReward); return; }
        if (rewarded == null || !rewarded.IsAdReady()) { TryInit(); rewarded?.LoadAd(); onUnavailable?.Invoke(); return; }
        Played();
        pendingReward = onReward; rewardEarned = false; rewardedClosed = false;
        rewarded.ShowAd();
    }

    // The reward event and the close event can arrive in either order: pay out after both.
    static void GrantReward()
    {
        if (!rewardEarned || !rewardedClosed || pendingReward == null) return;
        var r = pendingReward; pendingReward = null;
        r();
    }

    // Called when the player moves on from a finished level. Plays an interstitial if one is due, then runs 'then'.
    public static void LevelFinished(Action then)
    {
        levelsSinceAd++;
        bool due = levelsSinceAd >= LevelsBetweenAds || Time.realtimeSinceStartup - lastAdTime >= SecondsBetweenAds;
        if (!due) { then(); return; }
        if (Application.isEditor) { Played(); FakeAd("Interstitial ad (test)", then); return; }
        if (interstitial == null || !interstitial.IsAdReady()) { TryInit(); interstitial?.LoadAd(); then(); return; }
        Played();
        afterInterstitial = then;
        interstitial.ShowAd();
    }

    static void FinishInterstitial()
    {
        var then = afterInterstitial; afterInterstitial = null;
        interstitial.LoadAd();
        then?.Invoke();
    }

    // Any ad restarts the count, so a hint ad and an interstitial never come back to back.
    static void Played() { levelsSinceAd = 0; lastAdTime = Time.realtimeSinceStartup; }

    // Editor stand-in: a dark full-screen card for 1.5 s that blocks taps, then the callback.
    static void FakeAd(string title, Action then)
    {
        var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
        if (canvas == null) { then(); return; }
        var root = UIKit.Stretch(UIKit.Rect("FakeAd", canvas.transform));
        root.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.92f);
        var t = UIKit.Text(root, title + "\n<size=60%>closes in a moment</size>", UIKit.Skin.display, 80, Color.white);
        UIKit.Stretch(t.rectTransform);
        Tween.After(root, "fake-ad", 1.5f, () => { UnityEngine.Object.Destroy(root.gameObject); then(); });
    }
}
