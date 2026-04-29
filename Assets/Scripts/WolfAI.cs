using UnityEngine;
using LostBoyScout.AI;

/// <summary>
/// WolfAI - Thin facade over <see cref="WolfBrain"/>.
///
/// This MonoBehaviour intentionally keeps every Inspector-exposed field
/// that the old FSM exposed. Internally, all decisions are made by a
/// Behaviour Tree in <see cref="WolfBrain"/>. That separation means:
///   * Inspector tuning carries over 1:1 (no prefab re-linking needed).
///   * The tree, steering, and stuck detection live in testable, plain
///     C# classes that don't depend on MonoBehaviour.
///   * Existing callers (WolfVisualController, gizmos) keep reading the
///     same public fields/properties they always have.
///
/// Tree (see WolfBrain):
///
///   Selector
///     Sequence Catch        : distance &lt;= catchRange  -&gt; lose game (one-shot)
///     Sequence Chase        : CanSeeScout              -&gt; remember + move to scout
///     Sequence Investigate  : HasLastSeen + timer&gt;0    -&gt; move to last-seen
///     Action   Roam         : map-wide patrol with last-seen bias
///
/// The catchRange distance check runs every frame as the top-priority
/// branch so visual overlaps always trigger the lose state regardless
/// of the sprite vs. collider mismatch that used to break things.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class WolfAI : MonoBehaviour
{
    // ---------------------------------------------------------------
    // INSPECTOR - kept identical to the old FSM for tuning continuity
    // ---------------------------------------------------------------

    public enum State { Patrol, Chase, Investigate }

    [Header("Current State (read-only in play mode)")]
    public State currentState = State.Patrol;

    [Header("Ranges")]
    [SerializeField] private float patrolRange    = 4f;
    [SerializeField] private float detectionRange = 5f;
    [SerializeField] private float chaseRange     = 8f;

    [Header("Vision Cone")]
    [SerializeField, Range(30f, 360f)] private float visionAngle = 160f;

    [Header("Night Vision")]
    [SerializeField, Range(1f, 2f), Tooltip("Detection range multiplier at night.")]
    private float nightDetectionMultiplier = 1.25f;

    [Header("Hearing")]
    [SerializeField, Tooltip("Short omni-directional detection radius. Covers scout-behind-wolf cases where the vision cone doesn't reach. Keep this a few units so the wolf always reacts at point-blank range.")]
    private float hearingRange = 3f;

    [Header("Investigate")]
    [SerializeField, Tooltip("Seconds to linger at last known scout position after losing sight.")]
    private float investigateDuration = 4f;

    [Header("Chase Give-Up")]
    [SerializeField, Tooltip("Max continuous chase time before the wolf gives up. " +
                              "Prevents the scout/wolf bouncing off the map edge forever.")]
    private float chasePatience = 6f;

    [SerializeField, Tooltip("After giving up, seconds the wolf ignores the scout so both sides can disengage.")]
    private float chaseGiveUpCooldown = 4f;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 2.5f;
    [SerializeField, Range(0f, 0.5f), Tooltip("Random speed variation factor per roam target (0 = none).")]
    private float speedJitter = 0.2f;

    [Header("Patrol Timing")]
    [SerializeField] private float arriveDistance = 0.2f;
    [SerializeField] private float patrolWaitTime = 1.5f;

    [Header("Catch Settings")]
    [Tooltip("If the scout gets within this world-space distance, the wolf catches them. " +
             "Tune in the Scene view using the red gizmo until it visually matches where the " +
             "wolf's jaws reach the scout sprite.")]
    [SerializeField] private float catchRange = 1.0f;

    [Header("Hunting Bias")]
    [SerializeField, Range(0f, 1f), Tooltip("Chance a new roam waypoint is biased toward the scout's last-seen position.")]
    private float lastSeenBiasChance = 0.3f;
    [SerializeField, Tooltip("Radius around last-seen pos that biased waypoints are drawn from.")]
    private float lastSeenBiasRadius = 5f;

    [Header("Stuck Recovery")]
    [SerializeField, Tooltip("Seconds of negligible movement that triggers a fresh roam waypoint + nudge.")]
    private float stuckRepickSeconds = 1.5f;

    [Header("Chase SFX (optional)")]
    [Tooltip("Howl/growl played when the wolf starts chasing the scout.")]
    [SerializeField] private AudioClip chaseSfxClip;
    [SerializeField, Range(0f, 1f)] private float chaseSfxVolume = 1f;
    [Tooltip("Minimum seconds between repeat chase howls so it doesn't spam if chase quickly re-triggers.")]
    [SerializeField] private float chaseSfxCooldown = 4f;

    [Header("Game Manager (optional)")]
    [SerializeField] private GameManager gameManager;

    [Header("World Bounds")]
    [SerializeField, Tooltip("If true, min/max world bounds are auto-read from a map SpriteRenderer at runtime so Wolf/Scout/Camera share the same playable rectangle.")]
    private bool autoBoundsFromMap = true;
    [SerializeField, Tooltip("Optional explicit map SpriteRenderer. If empty, the largest SpriteRenderer in scene is used.")]
    private SpriteRenderer mapRenderer;
    [SerializeField] private float minX = -10f;
    [SerializeField] private float maxX =  10f;
    [SerializeField] private float minY = -5f;
    [SerializeField] private float maxY =  5f;

    // ---------------------------------------------------------------
    // INTERNAL
    // ---------------------------------------------------------------

    private WolfBrain      brain;
    private WolfBrainState brainState;
    private bool           caughtScout;
    private State          previousState = State.Patrol;
    private AudioSource    chaseSfxSource;
    private float          nextChaseSfxTime;
    private float          baseMoveSpeed;
    private float          difficultySpeedMultiplier = 1f;

    // Kept for gizmo compatibility - populated from brainState each frame.
    private Vector2 homePosition;

    public string ActivePath => brainState != null ? brainState.ActivePath : "";
    public Vector2 CurrentFacing => brainState != null && brainState.Facing.sqrMagnitude > 0.0001f
        ? brainState.Facing.normalized
        : Vector2.right;
    public float VisionAngle => visionAngle;
    public float DetectionRange => detectionRange;
    public float CurrentVisionRange
    {
        get
        {
            float range = detectionRange;
            if (gameManager != null && gameManager.isNight)
                range *= nightDetectionMultiplier;
            return range;
        }
    }

    // ---------------------------------------------------------------
    // LIFECYCLE
    // ---------------------------------------------------------------

    private void Start()
    {
        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb != null) rb.bodyType = RigidbodyType2D.Kinematic;

        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        TryAutoAssignBoundsFromMap();
        baseMoveSpeed = moveSpeed;

        homePosition = transform.position;

        WolfConfig cfg = new WolfConfig
        {
            detectionRange     = detectionRange,
            chaseRange         = chaseRange,
            visionAngle        = visionAngle,
            nightDetectionMult = nightDetectionMultiplier,
            hearingRange       = hearingRange,
            investigateDuration = investigateDuration,
            chasePatience       = chasePatience,
            chaseGiveUpCooldown = chaseGiveUpCooldown,
            moveSpeed          = baseMoveSpeed * difficultySpeedMultiplier,
            speedJitter        = speedJitter,
            arriveDistance     = arriveDistance,
            catchRange         = catchRange,
            roamWaitTime       = patrolWaitTime,
            lastSeenBiasChance = lastSeenBiasChance,
            lastSeenBiasRadius = lastSeenBiasRadius,
            stuckRepickSeconds = stuckRepickSeconds,
            minX = minX, maxX = maxX, minY = minY, maxY = maxY
        };

        brainState = new WolfBrainState();
        brain      = new WolfBrain(transform, cfg, brainState, CatchScout);
        brain.SetGameManager(gameManager);

        EnsureChaseSfxSource();

        GameObject scout = GameObject.FindGameObjectWithTag("Player");
        if (scout != null) brain.SetPlayer(scout.transform);
    }

    public void SetDifficultySpeedMultiplier(float multiplier)
    {
        if (baseMoveSpeed <= 0f) baseMoveSpeed = moveSpeed;
        difficultySpeedMultiplier = Mathf.Max(0.1f, multiplier);
        float nextMoveSpeed = baseMoveSpeed * difficultySpeedMultiplier;
        if (Mathf.Abs(moveSpeed - nextMoveSpeed) < 0.0001f) return;
        moveSpeed = nextMoveSpeed;

        if (brain != null)
        {
            WolfConfig cfg = new WolfConfig
            {
                detectionRange     = detectionRange,
                chaseRange         = chaseRange,
                visionAngle        = visionAngle,
                nightDetectionMult = nightDetectionMultiplier,
                hearingRange       = hearingRange,
                investigateDuration = investigateDuration,
                chasePatience       = chasePatience,
                chaseGiveUpCooldown = chaseGiveUpCooldown,
                moveSpeed          = moveSpeed,
                speedJitter        = speedJitter,
                arriveDistance     = arriveDistance,
                catchRange         = catchRange,
                roamWaitTime       = patrolWaitTime,
                lastSeenBiasChance = lastSeenBiasChance,
                lastSeenBiasRadius = lastSeenBiasRadius,
                stuckRepickSeconds = stuckRepickSeconds,
                minX = minX, maxX = maxX, minY = minY, maxY = maxY
            };
            brainState = new WolfBrainState();
            brain = new WolfBrain(transform, cfg, brainState, CatchScout);
            brain.SetGameManager(gameManager);
            GameObject scout = GameObject.FindGameObjectWithTag("Player");
            if (scout != null) brain.SetPlayer(scout.transform);
        }
    }

    private void EnsureChaseSfxSource()
    {
        chaseSfxSource = GetComponent<AudioSource>();
        if (chaseSfxSource == null) chaseSfxSource = gameObject.AddComponent<AudioSource>();
        chaseSfxSource.playOnAwake = false;
        chaseSfxSource.loop = false;
        chaseSfxSource.spatialBlend = 0f;
    }

    private void TryAutoAssignBoundsFromMap()
    {
        if (!autoBoundsFromMap) return;

        SpriteRenderer chosen = mapRenderer;
        if (chosen == null)
        {
            SpriteRenderer[] all = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
            float bestArea = -1f;
            for (int i = 0; i < all.Length; i++)
            {
                SpriteRenderer sr = all[i];
                if (sr == null || sr.sprite == null) continue;
                if (sr.GetComponentInParent<Canvas>() != null) continue;
                if (!LooksLikeWorldMap(sr)) continue;

                Bounds b = sr.bounds;
                float area = b.size.x * b.size.y;
                if (area > bestArea)
                {
                    bestArea = area;
                    chosen = sr;
                }
            }
        }

        if (chosen == null) return;

        Bounds mapBounds = chosen.bounds;
        minX = mapBounds.min.x;
        maxX = mapBounds.max.x;
        minY = mapBounds.min.y;
        maxY = mapBounds.max.y;
    }

    private static bool LooksLikeWorldMap(SpriteRenderer sr)
    {
        if (HasMapBoundsTag(sr)) return true;

        string n = sr.gameObject.name.ToLowerInvariant();
        bool nameLooksLikeMap =
            n.Contains("map") ||
            n.Contains("jungle") ||
            n.Contains("background") ||
            n.Contains("terrain") ||
            n.Contains("ground") ||
            n.Contains("floor");
        if (!nameLooksLikeMap) return false;

        Bounds b = sr.bounds;
        return b.size.x >= 10f && b.size.y >= 10f;
    }

    private static bool HasMapBoundsTag(SpriteRenderer sr)
    {
        if (sr == null || sr.gameObject == null) return false;
        string n = sr.gameObject.name.ToLowerInvariant();
        return n.Contains("mapbounds") || n.Contains("map_bounds") || n.Contains("worldbounds");
    }

    private void Update()
    {
        if (gameManager != null && (gameManager.win || gameManager.lose))
        {
            StopChaseSfx();
            return;
        }
        if (caughtScout)
        {
            StopChaseSfx();
            return;
        }

        // Re-resolve the player reference if the scout was spawned late
        // or destroyed and respawned (e.g. on a scene reload).
        if (brain != null)
        {
            GameObject scout = GameObject.FindGameObjectWithTag("Player");
            if (scout != null) brain.SetPlayer(scout.transform);
        }

        brain?.Tick(Time.deltaTime);

        // Reflect the brain's current mode onto the legacy enum so existing
        // gizmos and any external code that reads wolf.currentState keeps
        // working unchanged.
        if (brainState != null)
        {
            switch (brainState.ModeLabel)
            {
                case "Chase":       currentState = State.Chase;       break;
                case "Investigate": currentState = State.Investigate; break;
                default:            currentState = State.Patrol;      break;
            }
        }

        if (currentState == State.Chase && previousState != State.Chase)
        {
            TryPlayChaseSfx();
        }
        previousState = currentState;
    }

    private void TryPlayChaseSfx()
    {
        if (chaseSfxClip == null || chaseSfxSource == null) return;
        if (Time.time < nextChaseSfxTime) return;
        if (gameManager != null && (gameManager.win || gameManager.lose)) return;

        chaseSfxSource.PlayOneShot(chaseSfxClip, chaseSfxVolume);
        nextChaseSfxTime = Time.time + Mathf.Max(0f, chaseSfxCooldown);
    }

    private void StopChaseSfx()
    {
        if (chaseSfxSource != null && chaseSfxSource.isPlaying)
        {
            chaseSfxSource.Stop();
        }
    }

    // ---------------------------------------------------------------
    // CATCH HANDLING
    // ---------------------------------------------------------------

    /// <summary>
    /// Central catch handler. Guaranteed one-shot. Called from the BT
    /// (distance check) and from the physics callbacks below, all of
    /// which funnel here so the lose UI fires exactly once.
    /// </summary>
    private void CatchScout()
    {
        if (caughtScout) return;

        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager != null && (gameManager.win || gameManager.lose)) return;
        if (gameManager != null && gameManager.IsHelicopterExtractionActive)
        {
            // During active extraction lock, ignore catch overlap so rescue can complete.
            return;
        }

        caughtScout = true;
        if (gameManager != null) gameManager.LoseGame("Killed by Wolf");
        else Debug.LogWarning("WolfAI.CatchScout: no GameManager found, cannot trigger lose UI.");
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.collider != null && collision.collider.CompareTag("Player"))
            CatchScout();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other != null && other.CompareTag("Player"))
            CatchScout();
    }

    // ---------------------------------------------------------------
    // GIZMOS
    // ---------------------------------------------------------------

    private void OnDrawGizmosSelected()
    {
        Vector3 center = Application.isPlaying ? (Vector3)homePosition : transform.position;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(center, patrolRange);

        float detR = detectionRange;
        if (Application.isPlaying && gameManager != null && gameManager.isNight)
            detR *= nightDetectionMultiplier;

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, detR);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, chaseRange);

        Gizmos.color = new Color(1f, 0f, 0f, 0.35f);
        Gizmos.DrawSphere(transform.position, catchRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, catchRange);

        Gizmos.color = new Color(1f, 1f, 0.2f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, hearingRange);

        // Vision cone
        Vector2 f = Vector2.right;
        if (Application.isPlaying && brainState != null && brainState.Facing.sqrMagnitude > 0.0001f)
            f = brainState.Facing;

        float half = visionAngle * 0.5f;
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.4f);
        Vector3 origin = transform.position;
        int segs = 24;
        Vector3 prev = origin + (Vector3)RotateVec(f, -half) * detR;
        Gizmos.DrawLine(origin, prev);
        for (int i = 1; i <= segs; i++)
        {
            float t = -half + (visionAngle * (i / (float)segs));
            Vector3 p = origin + (Vector3)RotateVec(f, t) * detR;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
        Gizmos.DrawLine(origin, prev);

        // World bounds
        Gizmos.color = Color.white;
        Vector3 topLeft     = new Vector3(minX, maxY, 0f);
        Vector3 topRight    = new Vector3(maxX, maxY, 0f);
        Vector3 bottomRight = new Vector3(maxX, minY, 0f);
        Vector3 bottomLeft  = new Vector3(minX, minY, 0f);
        Gizmos.DrawLine(topLeft,     topRight);
        Gizmos.DrawLine(topRight,    bottomRight);
        Gizmos.DrawLine(bottomRight, bottomLeft);
        Gizmos.DrawLine(bottomLeft,  topLeft);
    }

    private static Vector2 RotateVec(Vector2 v, float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad); float s = Mathf.Sin(rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }
}
