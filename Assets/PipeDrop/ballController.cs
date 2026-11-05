using System;
using UnityEngine;

public enum BallResult { Won, Stuck, FellOut }

// One rolling ball. GameManager drives it every physics step (Tick), so the whole game can also be stepped by tests.
[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
public class BallController : MonoBehaviour
{
    [Header("Tuning")]
    public float gravity = 16f;        // cells / s^2
    public float bounciness = 0.2f;
    public float friction = 0f;        // frictionless ball (no surface friction, no air drag)
    public float maxSpeed = 12f;
    public float winRadius = 0.25f;

    public bool Running { get; private set; }
    public bool HasArrived { get; private set; }     // reached its target (its goal, or the plate for a weight ball)
    public bool IsWeight { get; set; }              // grey weight ball: its target is a pressure plate
    public event Action<BallResult> Finished;

    [NonSerialized] public object lastBoost;        // booster piece that last launched this ball
    [NonSerialized] public float boostTime = -99f;  // simulation time of that launch

    Rigidbody2D rb;
    Vector2 spawn, target;
    float bottomY = -100f;
    bool inited;

    public const float Radius = 0.1f;
    // Where the grey weight ball comes to rest on its plate, relative to the plate centre: on top of the sunken pad.
    static readonly Vector2 WeightRest = new Vector2(0f, -0.06f);
    public Vector2 Position => rb.position;
    public Vector2 Velocity { get => GetVelocity(rb); set => SetVelocity(rb, value); }

    void Awake() => Init();

    void Init()
    {
        if (inited) return;
        inited = true;
        rb = GetComponent<Rigidbody2D>();
        var col = GetComponent<CircleCollider2D>();
        float scale = Mathf.Max(0.0001f, Mathf.Max(transform.lossyScale.x, transform.lossyScale.y));
        col.radius = Radius / scale;                     // collider radius is local space: undo the sprite scale so the physical ball is really 0.1
        col.sharedMaterial = new PhysicsMaterial2D { bounciness = bounciness, friction = friction };

        rb.gravityScale = gravity / 9.81f;               // Physics2D.gravity is the default (0,-9.81)
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep;
        rb.freezeRotation = true;
#if UNITY_6000_0_OR_NEWER
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
#else
        rb.drag = 0f;
        rb.angularDrag = 0f;
#endif
    }

    // Place the ball at its spawn and wait (no physics) until Drop() is called.
    public void Setup(Vector2 spawnPos, Vector2 targetPos, float boardBottomY)
    {
        Init();
        spawn = spawnPos; target = targetPos; bottomY = boardBottomY;
        ResetToSpawn();
    }

    public void ResetToSpawn()
    {
        Init();
        Running = false;
        HasArrived = false;
        lastBoost = null;
        boostTime = -99f;
        rb.bodyType = RigidbodyType2D.Kinematic;
        SetVelocity(rb, Vector2.zero);
        rb.angularVelocity = 0f;
        rb.position = spawn;
        transform.position = spawn;
    }

    // Reset to the spawn point and release. Can be pressed again at any time ("Drop again").
    public void Drop()
    {
        ResetToSpawn();
        rb.bodyType = RigidbodyType2D.Dynamic;
        Running = true;
    }

    // Called by GameManager once per physics step.
    public void Tick(float dt)
    {
        if (!Running) return;

        Vector2 v = GetVelocity(rb);
        if (v.magnitude > maxSpeed) SetVelocity(rb, v.normalized * maxSpeed);

        // Rolled out of an open pipe end and fell below the board.
        if (rb.position.y < bottomY - 1f)
        {
            ResetToSpawn();
            Finished?.Invoke(BallResult.FellOut);
            return;
        }

        if (Vector2.Distance(rb.position, target) < winRadius)
        {
            Running = false;
            HasArrived = true;
            rb.bodyType = RigidbodyType2D.Kinematic;
            SetVelocity(rb, Vector2.zero);
            if (IsWeight)   // settle onto the pressure pad instead of stopping in the pipe above it
            {
                rb.position = target + WeightRest;
                transform.position = rb.position;
            }
            Finished?.Invoke(BallResult.Won);
        }
    }

    // Balls never bump into each other.
    public void IgnoreCollisionWith(BallController other)
    {
        Physics2D.IgnoreCollision(GetComponent<CircleCollider2D>(), other.GetComponent<CircleCollider2D>());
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