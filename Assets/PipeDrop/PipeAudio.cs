using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public enum Sfx { Tap, Pickup, Place, Reject, Drop, Boost, Gate, Goal, Win, Star, Fail, Unlock }

// Sound effects, music and vibration. Everything is synthesized in code (no audio files): short soft blips for the
// UI and pieces, chimes for goals and wins, and a calm looping tune. Real clips can replace these later without
// touching the callers. Sound / Music / Vibration are device settings, so a progress reset keeps them.
public static class PipeAudio
{
    const string SoundKey = "pd_sound", MusicKey = "pd_music", VibrationKey = "pd_vibration";

    public static bool SoundOn
    {
        get => PlayerPrefs.GetInt(SoundKey, 1) == 1;
        set { PlayerPrefs.SetInt(SoundKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }
    public static bool MusicOn
    {
        get => PlayerPrefs.GetInt(MusicKey, 1) == 1;
        set { PlayerPrefs.SetInt(MusicKey, value ? 1 : 0); PlayerPrefs.Save(); if (Application.isPlaying) Host.UpdateMusic(); }
    }
    public static bool VibrationOn
    {
        get => PlayerPrefs.GetInt(VibrationKey, 1) == 1;
        set { PlayerPrefs.SetInt(VibrationKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    static AudioHost host;
    static AudioHost Host
    {
        get
        {
            if (host == null)
            {
                var go = new GameObject("[PipeAudio]");
                Object.DontDestroyOnLoad(go);                  // music keeps playing when a theme reloads the scene
                host = go.AddComponent<AudioHost>();
            }
            return host;
        }
    }

    // Called once at startup: creates the audio player and starts building the music in the background.
    public static void Init() { if (Application.isPlaying) Host.UpdateMusic(); }

    public static void Play(Sfx s, float pitch = 1f, float volume = 1f)
    {
        if (!Application.isPlaying || !SoundOn) return;
        Host.PlaySfx(s, pitch, volume);
    }

    // Short buzz on phones (Android: exact length; iOS: the system tap). Does nothing in the editor.
    public static void Vibrate(int ms)
    {
        if (!Application.isPlaying || !VibrationOn) return;
        Haptics.Buzz(ms);
    }
}

// Plays the clips. Lives on a DontDestroyOnLoad object made by PipeAudio.
public class AudioHost : MonoBehaviour
{
    const float MusicVolume = 0.45f;
    readonly Dictionary<Sfx, AudioClip> clips = new Dictionary<Sfx, AudioClip>();
    AudioSource[] voices;
    int nextVoice;
    AudioSource music;
    Task<float[]> musicBuild;

    void Awake()
    {
        voices = new AudioSource[8];
        for (int i = 0; i < voices.Length; i++) { voices[i] = gameObject.AddComponent<AudioSource>(); voices[i].playOnAwake = false; }
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false; music.loop = true; music.volume = MusicVolume;
    }

    public void PlaySfx(Sfx s, float pitch, float volume)
    {
        if (!clips.TryGetValue(s, out var clip)) { clip = Synth.Make(s); clips[s] = clip; }
        var v = voices[nextVoice]; nextVoice = (nextVoice + 1) % voices.Length;
        v.pitch = pitch; v.volume = volume;
        v.PlayOneShot(clip);
    }

    public void UpdateMusic()
    {
        if (!PipeAudio.MusicOn) { if (music.isPlaying) music.Stop(); return; }
        if (music.clip != null) { if (!music.isPlaying) music.Play(); return; }
        if (musicBuild == null) musicBuild = Task.Run(Synth.MusicData);  // ~20 s of audio: built off the main thread
    }

    void Update()
    {
        if (musicBuild == null || !musicBuild.IsCompleted) return;
        var data = musicBuild.Result; musicBuild = null;
        var clip = AudioClip.Create("music", data.Length, 1, Synth.MusicRate, false);
        clip.SetData(data, 0);
        music.clip = clip;
        if (PipeAudio.MusicOn) music.Play();
    }
}

// The synthesizer: oscillators with pitch glides and simple envelopes.
static class Synth
{
    const int Rate = 44100;
    public const int MusicRate = 22050;
    enum W { Sine, Tri, Soft }

    static float Osc(W w, double phase)
    {
        float p = (float)(phase - System.Math.Floor(phase));
        switch (w)
        {
            case W.Tri: return 4f * Mathf.Abs(p - 0.5f) - 1f;
            case W.Soft: { float s = Mathf.Sin(p * 2f * Mathf.PI); return (float)System.Math.Tanh(2.5f * s) * 0.8f; }
            default: return Mathf.Sin(p * 2f * Mathf.PI);
        }
    }

    // A note from f0 to f1 (exponential glide) with a quick attack and a decay to silence. Writes wrap around (loops).
    static void Tone(float[] d, int rate, float start, float dur, float f0, float f1, float amp, W w, float attack = 0.004f, float curve = 2f)
    {
        int s0 = Mathf.RoundToInt(start * rate), n = Mathf.Max(1, Mathf.RoundToInt(dur * rate));
        float att = Mathf.Max(1f, attack * rate);
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float f = f0 * Mathf.Pow(f1 / f0, t);
            phase += f / rate;
            float env = Mathf.Min(1f, i / att) * Mathf.Pow(1f - t, curve);
            d[(s0 + i) % d.Length] += amp * env * Osc(w, phase);
        }
    }

    // A held note (pad): slow attack, sustain, slow release.
    static void Pad(float[] d, int rate, float start, float dur, float f, float amp, float attack, float release)
    {
        int s0 = Mathf.RoundToInt(start * rate), n = Mathf.RoundToInt((dur + release) * rate);
        int hold = Mathf.RoundToInt(dur * rate);
        double p1 = 0, p2 = 0;
        for (int i = 0; i < n; i++)
        {
            p1 += f / rate; p2 += f * 1.004f / rate;                  // two slightly detuned voices
            float env = Mathf.Min(1f, i / (attack * rate));
            if (i > hold) env *= 1f - (i - hold) / (float)(n - hold);
            float v = (Mathf.Sin((float)(p1 % 1.0) * 2f * Mathf.PI) + Mathf.Sin((float)(p2 % 1.0) * 2f * Mathf.PI)) * 0.5f;
            d[(s0 + i) % d.Length] += amp * env * v;
        }
    }

    static void Noise(float[] d, int rate, float start, float dur, float amp, float smooth, int seed)
    {
        var r = new System.Random(seed);
        int s0 = Mathf.RoundToInt(start * rate), n = Mathf.RoundToInt(dur * rate);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float x = (float)(r.NextDouble() * 2 - 1);
            lp += (x - lp) * smooth;                                   // one-pole low-pass: softer than white noise
            d[(s0 + i) % d.Length] += amp * lp * Mathf.Pow(1f - i / (float)n, 3f);
        }
    }

    static float Note(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

    static AudioClip Finish(string name, float[] d, int rate)
    {
        for (int i = 0; i < d.Length; i++) d[i] = (float)System.Math.Tanh(d[i]);   // gentle limiter
        int fade = Mathf.Min(d.Length / 4, rate / 200);                             // no click at the very end
        for (int i = 0; i < fade; i++) d[d.Length - 1 - i] *= i / (float)fade;
        var clip = AudioClip.Create(name, d.Length, 1, rate, false);
        clip.SetData(d, 0);
        return clip;
    }

    public static AudioClip Make(Sfx s)
    {
        float len = s == Sfx.Win ? 1.1f : s == Sfx.Goal || s == Sfx.Unlock ? 0.8f : s == Sfx.Fail ? 0.5f : s == Sfx.Star ? 0.6f : 0.3f;
        var d = new float[Mathf.CeilToInt(len * Rate)];
        switch (s)
        {
            case Sfx.Tap:
                Tone(d, Rate, 0f, 0.05f, 950f, 720f, 0.32f, W.Sine);
                Tone(d, Rate, 0f, 0.03f, 1900f, 1500f, 0.06f, W.Tri);
                break;
            case Sfx.Pickup:
                Tone(d, Rate, 0f, 0.09f, 480f, 780f, 0.28f, W.Tri, 0.006f);
                break;
            case Sfx.Place:                                               // wooden "thock"
                Tone(d, Rate, 0f, 0.14f, 270f, 140f, 0.6f, W.Sine, 0.002f, 3f);
                Tone(d, Rate, 0f, 0.05f, 900f, 600f, 0.12f, W.Tri, 0.001f);
                Noise(d, Rate, 0f, 0.025f, 0.35f, 0.25f, 3);
                break;
            case Sfx.Reject:                                              // "uh-uh"
                Tone(d, Rate, 0f, 0.09f, 230f, 180f, 0.32f, W.Soft);
                Tone(d, Rate, 0.11f, 0.14f, 200f, 140f, 0.32f, W.Soft);
                break;
            case Sfx.Drop:
                Tone(d, Rate, 0f, 0.2f, 680f, 300f, 0.34f, W.Sine, 0.003f, 1.5f);
                Tone(d, Rate, 0f, 0.12f, 1360f, 600f, 0.06f, W.Tri);
                break;
            case Sfx.Boost:
                Tone(d, Rate, 0f, 0.22f, 280f, 1300f, 0.26f, W.Tri, 0.01f, 1.2f);
                Noise(d, Rate, 0f, 0.2f, 0.12f, 0.5f, 7);
                break;
            case Sfx.Gate:
                Tone(d, Rate, 0f, 0.1f, 150f, 110f, 0.4f, W.Soft, 0.002f, 3f);
                Tone(d, Rate, 0.05f, 0.08f, 700f, 650f, 0.12f, W.Sine, 0.002f);
                break;
            case Sfx.Goal:                                                // two-note chime
                Tone(d, Rate, 0f, 0.5f, Note(84), Note(84), 0.24f, W.Tri, 0.003f, 2.5f);
                Tone(d, Rate, 0.09f, 0.65f, Note(88), Note(88), 0.24f, W.Tri, 0.003f, 2.5f);
                Tone(d, Rate, 0.09f, 0.65f, Note(100), Note(100), 0.05f, W.Sine, 0.003f, 3f);
                break;
            case Sfx.Win:                                                 // rising arpeggio
                {
                    int[] notes = { 72, 76, 79, 84 };
                    for (int i = 0; i < notes.Length; i++)
                    {
                        Tone(d, Rate, i * 0.1f, 0.7f, Note(notes[i]), Note(notes[i]), 0.2f, W.Tri, 0.004f, 2.2f);
                        Tone(d, Rate, i * 0.1f, 0.5f, Note(notes[i] + 12), Note(notes[i] + 12), 0.04f, W.Sine, 0.004f, 3f);
                    }
                    Tone(d, Rate, 0.3f, 0.8f, Note(48), Note(48), 0.18f, W.Sine, 0.01f, 2f);
                    break;
                }
            case Sfx.Star:
                Tone(d, Rate, 0f, 0.5f, Note(91), Note(91), 0.22f, W.Sine, 0.002f, 2.5f);
                Tone(d, Rate, 0f, 0.3f, Note(103), Note(103), 0.05f, W.Tri, 0.002f, 3f);
                break;
            case Sfx.Fail:                                                // soft falling two notes
                Tone(d, Rate, 0f, 0.18f, Note(67), Note(66), 0.24f, W.Tri, 0.005f, 1.5f);
                Tone(d, Rate, 0.16f, 0.3f, Note(64), Note(62), 0.24f, W.Tri, 0.005f, 1.8f);
                break;
            case Sfx.Unlock:                                              // sparkle
                {
                    int[] notes = { 79, 84, 88, 91, 96 };
                    for (int i = 0; i < notes.Length; i++) Tone(d, Rate, i * 0.06f, 0.45f, Note(notes[i]), Note(notes[i]), 0.17f, W.Tri, 0.002f, 2.5f);
                    break;
                }
        }
        return Finish(s.ToString(), d, Rate);
    }

    // A calm 8-bar loop at 92 BPM: pad chords C - Am - F - G, a plucked bass and a light pentatonic melody with an echo.
    // Notes that ring past the end wrap to the start, so the loop is seamless.
    public static float[] MusicData()
    {
        const float bpm = 92f;
        float beat = 60f / bpm, bar = beat * 4f;
        int rate = MusicRate;
        var d = new float[Mathf.RoundToInt(bar * 8 * rate)];
        int[][] chords = { new[] { 48, 52, 55 }, new[] { 45, 48, 52 }, new[] { 41, 45, 48 }, new[] { 43, 47, 50 } };   // C, Am, F, G
        int[] pent = { 72, 74, 76, 79, 81, 84 };                                                                   // C major pentatonic
        var rnd = new System.Random(11);
        int idx = 2;
        for (int c = 0; c < 4; c++)
        {
            float t0 = c * 2 * bar;
            foreach (var n in chords[c]) Pad(d, rate, t0, 2 * bar, Note(n + 12), 0.05f, 0.8f, 1.2f);
            for (int b = 0; b < 8; b++)                                                     // bass on beats 1 and 3 (+ a pickup)
            {
                float at = t0 + b * beat;
                if (b % 2 == 0) Tone(d, rate, at, beat * 1.4f, Note(chords[c][0]), Note(chords[c][0]), 0.16f, W.Tri, 0.01f, 1.6f);
                if (b == 7) Tone(d, rate, at + beat * 0.5f, beat * 0.5f, Note(chords[c][2] - 12), Note(chords[c][2] - 12), 0.1f, W.Tri, 0.01f, 2f);
            }
            for (int e = 0; e < 16; e++)                                                    // melody on eighth notes
            {
                bool strong = e % 4 == 0;
                if (rnd.NextDouble() > (strong ? 0.75 : 0.4)) continue;
                idx = Mathf.Clamp(idx + rnd.Next(-2, 3), 0, pent.Length - 1);
                float at = t0 + e * beat * 0.5f, f = Note(pent[idx]);
                Tone(d, rate, at, beat * 1.1f, f, f, 0.07f, W.Tri, 0.008f, 2f);
                Tone(d, rate, at + beat * 0.75f, beat * 1.1f, f, f, 0.025f, W.Sine, 0.008f, 2f);   // echo
            }
            for (int e = 0; e < 16; e++)                                                    // very soft shaker on the off-beats
                if (e % 2 == 1) Noise(d, rate, t0 + e * beat * 0.5f, 0.04f, 0.03f, 0.9f, c * 31 + e);
        }
        float peak = 0f;
        foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
        float k = peak > 0f ? 0.85f / peak : 1f;
        for (int i = 0; i < d.Length; i++) d[i] *= k;
        return d;
    }
}

// Device vibration. Referencing Handheld.Vibrate makes Unity add the VIBRATE permission to the Android manifest.
static class Haptics
{
#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaObject vibrator;
    static int sdk;
#endif

    public static void Buzz(int ms)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            if (vibrator == null)
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                using (var version = new AndroidJavaClass("android.os.Build$VERSION")) sdk = version.GetStatic<int>("SDK_INT");
            }
            if (sdk >= 26)
            {
                using (var effects = new AndroidJavaClass("android.os.VibrationEffect"))
                using (var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", (long)ms, -1))
                    vibrator.Call("vibrate", effect);
            }
            else vibrator.Call("vibrate", (long)ms);
        }
        catch { Handheld.Vibrate(); }
#elif UNITY_IOS && !UNITY_EDITOR
        Handheld.Vibrate();
#endif
    }
}
