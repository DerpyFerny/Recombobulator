using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Easing curves matching the Figma motion frames (EASE_OUT, EASE_OUT_BACK, GENTLE and BOUNCY springs).
public enum Ease { Linear, InCubic, OutCubic, InOutCubic, OutBack, InBack, Gentle, Bouncy }

// Tiny tween engine (no plugin needed). Tween.Run calls 'step' with eased progress 0..1 every frame.
// A new tween on the same owner + channel replaces the old one. Tweens on destroyed Unity objects stop by themselves.
// The first step (progress 0) is applied immediately, so a delayed pop-in hides its target right away.
public static class Tween
{
    class Item
    {
        public object owner; public string channel;
        public float delay, duration, time;
        public Ease ease; public Action<float> step; public Action done;
        public bool dead;
    }

    class Runner : MonoBehaviour { void Update() => Tick(Mathf.Min(Time.unscaledDeltaTime, 0.05f)); }

    static readonly List<Item> items = new List<Item>();
    static Runner runner;

    public static void Run(object owner, string channel, float duration, Ease ease, Action<float> step, float delay = 0f, Action done = null)
    {
        Kill(owner, channel);
        if (!Application.isPlaying) { step(1f); done?.Invoke(); return; }   // edit mode / tests outside play mode: jump to the end
        EnsureRunner();
        var it = new Item { owner = owner, channel = channel, delay = Mathf.Max(0f, delay), duration = Mathf.Max(0.0001f, duration), ease = ease, step = step, done = done };
        items.Add(it);
        step(Evaluate(ease, 0f));
    }

    // Calls 'action' after a delay (bound to 'owner', so it is skipped if the owner is destroyed or killed).
    public static void After(object owner, string channel, float delay, Action action)
        => Run(owner, channel, 0.0001f, Ease.Linear, _ => { }, delay, action);

    public static void Kill(object owner, string channel = null)
    {
        for (int i = 0; i < items.Count; i++)
            if (ReferenceEquals(items[i].owner, owner) && (channel == null || items[i].channel == channel)) items[i].dead = true;
    }

    public static bool IsRunning(object owner, string channel)
    {
        foreach (var it in items) if (!it.dead && ReferenceEquals(it.owner, owner) && it.channel == channel) return true;
        return false;
    }

    static void EnsureRunner()
    {
        if (runner != null) return;
        var go = new GameObject("[Tween]") { hideFlags = HideFlags.HideAndDontSave };
        if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
        runner = go.AddComponent<Runner>();
    }

    static void Tick(float dt)
    {
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            if (it.dead) continue;
            if (it.owner is UnityEngine.Object uo && uo == null) { it.dead = true; continue; }
            float step = dt;
            if (it.delay > 0f) { it.delay -= dt; if (it.delay > 0f) continue; step = -it.delay; it.delay = 0f; }
            it.time += step;
            float k = Mathf.Clamp01(it.time / it.duration);
            try { it.step(k >= 1f ? 1f : Evaluate(it.ease, k)); }
            catch (MissingReferenceException) { it.dead = true; continue; }
            if (k >= 1f)
            {
                it.dead = true;
                try { it.done?.Invoke(); } catch (MissingReferenceException) { }
            }
        }
        items.RemoveAll(x => x.dead);
    }

    public static float Evaluate(Ease ease, float t)
    {
        switch (ease)
        {
            case Ease.InCubic: return t * t * t;
            case Ease.OutCubic: { float u = 1f - t; return 1f - u * u * u; }
            case Ease.InOutCubic: return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
            case Ease.OutBack: { const float c1 = 1.70158f, c3 = c1 + 1f; float u = t - 1f; return 1f + c3 * u * u * u + c1 * u * u; }
            case Ease.InBack: { const float c1 = 1.70158f, c3 = c1 + 1f; return c3 * t * t * t - c1 * t * t; }
            case Ease.Gentle: return Spring(t, 0.75f, 10f);
            case Ease.Bouncy: return Spring(t, 0.35f, 14f);
            default: return t;
        }
    }

    // Damped spring from 0 to 1, settled by t = 1.
    static float Spring(float t, float zeta, float omega)
    {
        float wd = omega * Mathf.Sqrt(1f - zeta * zeta);
        return 1f - Mathf.Exp(-zeta * omega * t) * (Mathf.Cos(wd * t) + zeta * omega / wd * Mathf.Sin(wd * t));
    }

    // ---------- common helpers ----------
    public static void Scale(Transform t, Vector3 from, Vector3 to, float duration, Ease ease, float delay = 0f, Action done = null)
        => Run(t, "scale", duration, ease, k => t.localScale = Vector3.LerpUnclamped(from, to, k), delay, done);

    public static void Move(Transform t, Vector3 from, Vector3 to, float duration, Ease ease, float delay = 0f, Action done = null)
        => Run(t, "pos", duration, ease, k => t.position = Vector3.LerpUnclamped(from, to, k), delay, done);

    public static void Anchored(RectTransform r, Vector2 from, Vector2 to, float duration, Ease ease, float delay = 0f, Action done = null)
        => Run(r, "anchored", duration, ease, k => r.anchoredPosition = Vector2.LerpUnclamped(from, to, k), delay, done);

    public static void Fade(CanvasGroup g, float from, float to, float duration, Ease ease, float delay = 0f, Action done = null)
        => Run(g, "alpha", duration, ease, k => g.alpha = Mathf.LerpUnclamped(from, to, k), delay, done);

    public static void Fade(SpriteRenderer s, float from, float to, float duration, Ease ease, float delay = 0f, Action done = null)
        => Run(s, "alpha", duration, ease, k => { var c = s.color; c.a = Mathf.LerpUnclamped(from, to, k); s.color = c; }, delay, done);

    public static void Fade(Graphic g, float from, float to, float duration, Ease ease, float delay = 0f, Action done = null)
        => Run(g, "alpha", duration, ease, k => { var c = g.color; c.a = Mathf.LerpUnclamped(from, to, k); g.color = c; }, delay, done);

    public static void Rotate(Transform t, float fromZ, float toZ, float duration, Ease ease, float delay = 0f)
        => Run(t, "rot", duration, ease, k => t.localRotation = Quaternion.Euler(0, 0, Mathf.LerpUnclamped(fromZ, toZ, k)), delay);

    // Quick grow-and-settle used for counters, goal tiles and buttons.
    public static void Bump(Transform t, float amount = 1.15f, float duration = 0.4f, float delay = 0f)
    {
        var rest = Vector3.one;
        Run(t, "scale", duration, Ease.Linear, k =>
        {
            float s = k < 0.3f ? Mathf.Lerp(1f, amount, Evaluate(Ease.OutCubic, k / 0.3f))
                               : Mathf.LerpUnclamped(amount, 1f, Evaluate(Ease.Bouncy, (k - 0.3f) / 0.7f));
            t.localScale = rest * s;
        }, delay);
    }

    // Decaying horizontal shake (wrong move, fail message).
    public static void Shake(Transform t, float amplitude, float duration = 0.3f, float delay = 0f)
    {
        Vector3 rest = t.localPosition;
        Run(t, "shake", duration, Ease.Linear, k => t.localPosition = rest + Vector3.right * Mathf.Sin(k * Mathf.PI * 6f) * amplitude * (1f - k), delay,
            () => t.localPosition = rest);
    }
}
