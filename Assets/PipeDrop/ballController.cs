using System;
using UnityEngine;

public enum BallResult { Won, Stuck }

[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
public class BallController : MonoBehaviour
{
    [Header("Tuning (same values as the web prototype)")]
    public float gravity = 16f;        // cells / s^2
    public float bounciness = 0.2f;
    public float damping = 0.3f;
    public float maxSpeed = 12f;
    public float stuckSpeed = 0.25f;
    public float stuckSeconds = 1.8f;
    public float winRadius = 0.25f;

    public bool Running { get; private set; }
    public event Action<BallResult> Finished;

    Rigidbody2D rb;
    Vector2 spawn, goal;
    float stuckTimer;

    public const float Radius = 0.1f;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        var col = GetComponent<CircleCollider2D>();
        col.radius = Radius;
        col.sharedMaterial = new PhysicsMaterial2D { bounciness = bounciness, friction = 0.05f };

        rb.gravityScale = gravity / 9.81f;               // Physics2D.gravity is the default (0,-9.81)
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep;
        rb.freezeRotation = true;
#if UNITY_6000_0_OR_NEWER
        rb.linearDamping = damping;
#else
        rb.drag = damping;
#endif
        Hold();
    }

    // Place the ball at its spawn and wait (no physics) until Drop() is called.
    public void Setup(Vector2 spawnPos, Vector2 goalPos)
    {
        spawn = spawnPos; goal = goalPos;
        Hold();
    }

    void Hold()
    {
        Running = false;
        rb.bodyType = RigidbodyType2D.Kinematic;
        SetVelocity(rb, Vector2.zero);
        rb.angularVelocity = 0f;
        rb.position = spawn;
        transform.position = spawn;
    }

    // Reset to the spawn point and release. Can be pressed again at any time.
    public void Drop()
    {
        Hold();
        rb.bodyType = RigidbodyType2D.Dynamic;
        stuckTimer = 0f;
        Running = true;
    }

    public void Stop() { Hold(); }

    void FixedUpdate()
    {
        if (!Running) return;

        Vector2 v = GetVelocity(rb);
        if (v.magnitude > maxSpeed) SetVelocity(rb, v.normalized * maxSpeed);

        if (Vector2.Distance(rb.position, goal) < winRadius)
        {
            Running = false;
            rb.bodyType = RigidbodyType2D.Kinematic;
            SetVelocity(rb, Vector2.zero);
            Finished?.Invoke(BallResult.Won);
            return;
        }

        if (v.magnitude < stuckSpeed)
        {
            stuckTimer += Time.fixedDeltaTime;
            if (stuckTimer > stuckSeconds)
            {
                Running = false;
                Finished?.Invoke(BallResult.Stuck);
            }
        }
        else stuckTimer = 0f;
    }

    // Unity 6 renamed Rigidbody2D.velocity to linearVelocity; these helpers work on both.
    public static Vector2 GetVelocity(Rigidbody2D r)
    {
#if UNITY_6000_0_OR_NEWER
        return r.linearVelocity;
#else
        return r.velocity;
#endif
    }

    public static void SetVelocity(Rigidbody2D r, Vector2 v)
    {
#if UNITY_6000_0_OR_NEWER
        r.linearVelocity = v;
#else
        r.velocity = v;
#endif
    }
}