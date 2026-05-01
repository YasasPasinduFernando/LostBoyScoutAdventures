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
    [Tooltip("Optional AudioSource used for wolf chase SFX. If empty, one is auto-created on the Wolf object.")]
    [SerializeField] private AudioSource chaseSfxSource;
    [Tooltip("Howl/growl played when the wolf starts chasing the scout.")]
    [SerializeField] private AudioClip chaseSfxClip;
    [SerializeField, Range(0f, 1f)] private float chaseSfxVolume = 1f;
    [Tooltip("Minimum seconds between repeat chase howls so it doesn't spam if chase quickly re-triggers.")]
    [SerializeField] private float chaseSfxCooldown = 4f;

    [Header("Game Manager (optional)")]
    [SerializeField] private GameManager gameManager;
    [Header("Shelter Safety")]
    [SerializeField, Tooltip("Extra distance around shelter treated as safe zone where wolf should not enter/catch.")]
    private float shelterSafetyPadding = 0.45f;
    [SerializeField, Tooltip("Fallback radius if shelter has no collider.")]
    private float shelterFallbackRadius = 1.2f;
    [SerializeField, Tooltip("No-go radius around shelter where wolf keeps distance while shelter safety is active.")]
    private float shelterOuterAvoidRadius = 3.2f;
    [SerializeField, Tooltip("Extra scout-near-shelter buffer that still counts as shelter-safe (prevents edge re-trigger).")]
    private float scoutShelterBufferRadius = 1.1f;
    [SerializeField, Tooltip("Seconds to disengage/patrol away after shelter avoidance before normal chase resumes.")]
    private float shelterAvoidDisengageSeconds = 2.4f;
    [SerializeField, Tooltip("After scout leaves shelter, keep chase blocked briefly to avoid instant re-lock at shelter edge.")]
    private float shelterScoutCooldownSeconds = 1.4f;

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
    private float          nextChaseSfxTime;
    private float          baseMoveSpeed;
    private float          difficultySpeedMultiplier = 1f;
    private bool           avoidingShelter;
    private float          shelterDisengageUntil;
    private Vector2        shelterDisengageTarget;
    private bool           hasShelterDisengageTarget;
    private float          scoutShelterBlockUntil;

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
    public bool IsAvoidingShelter => avoidingShelter;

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
        if (chaseSfxSource == null) chaseSfxSource = GetComponent<AudioSource>();
        if (chaseSfxSource == null) chaseSfxSource = gameObject.AddComponent<AudioSource>();
        chaseSfxSource.playOnAwake = false;
        chaseSfxSource.loop = false;
        chaseSfxSource.spatialBlend = 0f;
        chaseSfxSource.mute = false;
        chaseSfxSource.ignoreListenerPause = true;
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

        // Re-resolve player and enforce shelter-safe disengage.
        GameObject scoutObj = GameObject.FindGameObjectWithTag("Player");
        if (brain != null)
        {
            if (scoutObj != null) brain.SetPlayer(scoutObj.transform);
            else brain.SetPlayer(null);
        }

        Vector2 scoutPos = scoutObj != null ? (Vector2)scoutObj.transform.position : GetScoutPosition();
        bool scoutInShelter = IsScoutInsideShelterZone(scoutPos);
        bool scoutNearShelter = IsScoutNearShelterZone(scoutPos);
        bool scoutShelterProtected = scoutInShelter || scoutNearShelter;
        if (scoutShelterProtected) scoutShelterBlockUntil = Time.time + Mathf.Max(0.1f, shelterScoutCooldownSeconds);
        bool scoutShelterBlocked = Time.time < scoutShelterBlockUntil;
        Vector2 protectedShelterCenter = Vector2.zero;
        bool hasProtectedShelterCenter = scoutShelterProtected;
        if (hasProtectedShelterCenter)
        {
            hasProtectedShelterCenter = TryGetProtectedShelterCenter(scoutPos, out protectedShelterCenter);
        }

        if (brain != null)
        {
            if (scoutObj != null && !scoutShelterBlocked) brain.SetPlayer(scoutObj.transform);
            else brain.SetPlayer(null);
        }
        if (scoutShelterBlocked)
        {
            ClearShelterPursuitState();
        }

        // Hard shelter safety: wolf should not stay inside shelter area.
        if (TryGetContainingShelterCenter(transform.position, out Vector2 shelterCenter))
        {
            avoidingShelter = true;
            Vector2 away = ((Vector2)transform.position - shelterCenter).normalized;
            if (away.sqrMagnitude < 0.0001f) away = Vector2.right;
            Vector2 target = (Vector2)transform.position + away * Mathf.Max(1f, catchRange + shelterSafetyPadding);
            ForcePatrolFacing(away, target);
            transform.position = Vector2.MoveTowards(transform.position, target, moveSpeed * Time.deltaTime);
            BeginShelterDisengage(GetScoutPosition(), shelterCenter);
            return;
        }
        if (hasProtectedShelterCenter
            && Vector2.Distance(transform.position, protectedShelterCenter) < Mathf.Max(0.5f, shelterOuterAvoidRadius))
        {
            avoidingShelter = true;
            Vector2 away = ((Vector2)transform.position - protectedShelterCenter).normalized;
            if (away.sqrMagnitude < 0.0001f) away = Vector2.right;
            Vector2 target = protectedShelterCenter + away * Mathf.Max(1f, shelterOuterAvoidRadius + shelterSafetyPadding);
            ForcePatrolFacing(away, target);
            transform.position = Vector2.MoveTowards(transform.position, target, moveSpeed * Time.deltaTime);
            BeginShelterDisengage(scoutPos, protectedShelterCenter);
            return;
        }
        if (Time.time < shelterDisengageUntil)
        {
            avoidingShelter = false;
            if (!hasShelterDisengageTarget || Vector2.Distance(transform.position, shelterDisengageTarget) < 0.25f)
            {
                shelterDisengageTarget = PickRandomPatrolTarget();
                hasShelterDisengageTarget = true;
            }
            Vector2 patrolDir = (shelterDisengageTarget - (Vector2)transform.position).normalized;
            if (patrolDir.sqrMagnitude < 0.0001f) patrolDir = Vector2.right;
            ForcePatrolFacing(patrolDir, shelterDisengageTarget);
            transform.position = Vector2.MoveTowards(transform.position, shelterDisengageTarget, moveSpeed * Time.deltaTime);
            return;
        }
        hasShelterDisengageTarget = false;
        avoidingShelter = false;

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
        if (chaseSfxClip == null)
        {
            Debug.LogWarning("WolfAI: Chase SFX Clip is not assigned.");
            return;
        }
        if (chaseSfxSource == null) EnsureChaseSfxSource();
        if (chaseSfxSource == null) return;
        if (Time.time < nextChaseSfxTime) return;
        if (gameManager != null && (gameManager.win || gameManager.lose)) return;

        chaseSfxSource.mute = false;
        chaseSfxSource.volume = Mathf.Max(chaseSfxSource.volume, chaseSfxVolume);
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
    private bool CatchScout()
    {
        if (caughtScout) return true;

        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager != null && (gameManager.win || gameManager.lose)) return true;
        if (gameManager != null && gameManager.IsHelicopterExtractionActive)
        {
            // During active extraction lock, ignore catch overlap so rescue can complete.
            return false;
        }
        if (IsScoutInsideShelterZone())
        {
            // Shelter is a safe zone: wolf must not kill the scout there.
            return false;
        }
        if (CheatCodeManager.ShouldBlockEnemyKill("Killed by Wolf"))
        {
            return false;
        }

        caughtScout = true;
        if (gameManager != null) gameManager.LoseGame("Killed by Wolf");
        else Debug.LogWarning("WolfAI.CatchScout: no GameManager found, cannot trigger lose UI.");
        return true;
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

    private bool IsScoutInsideShelterZone()
    {
        Vector2 scoutPos = GetScoutPosition();
        if (float.IsNaN(scoutPos.x)) return false;
        return IsScoutInsideShelterZone(scoutPos);
    }

    private bool IsScoutInsideShelterZone(Vector2 scoutPos)
    {
        if (float.IsNaN(scoutPos.x)) return false;
        return IsPointInsideShelterZone(scoutPos);
    }

    private bool IsScoutNearShelterZone(Vector2 scoutPos)
    {
        if (float.IsNaN(scoutPos.x)) return false;
        if (!TryGetNearestShelterCenter(scoutPos, out _, out float d)) return false;
        return d <= Mathf.Max(0.1f, scoutShelterBufferRadius);
    }

    private Vector2 GetScoutPosition()
    {
        GameObject scout = GameObject.FindGameObjectWithTag("Player");
        if (scout == null) return new Vector2(float.NaN, float.NaN);
        return scout.transform.position;
    }

    private bool IsPointInsideShelterZone(Vector2 point)
    {
        try
        {
            GameObject[] shelters = GameObject.FindGameObjectsWithTag("Shelter");
            for (int i = 0; i < shelters.Length; i++)
            {
                GameObject shelter = shelters[i];
                if (shelter == null || !shelter.activeInHierarchy) continue;

                if (IsPointInsideShelter(point, shelter)) return true;
            }
        }
        catch (UnityException)
        {
            // Shelter tag might not exist in some scenes.
        }
        return false;
    }

    private bool TryGetContainingShelterCenter(Vector2 point, out Vector2 center)
    {
        center = Vector2.zero;
        try
        {
            GameObject[] shelters = GameObject.FindGameObjectsWithTag("Shelter");
            for (int i = 0; i < shelters.Length; i++)
            {
                GameObject shelter = shelters[i];
                if (shelter == null || !shelter.activeInHierarchy) continue;
                if (!IsPointInsideShelter(point, shelter)) continue;
                center = shelter.transform.position;
                return true;
            }
        }
        catch (UnityException)
        {
            // Shelter tag might not exist in some scenes.
        }
        return false;
    }

    private bool IsPointInsideShelter(Vector2 point, GameObject shelter)
    {
        Collider2D col = shelter.GetComponent<Collider2D>();
        if (col != null)
        {
            Bounds b = col.bounds;
            b.Expand(new Vector3(shelterSafetyPadding * 2f, shelterSafetyPadding * 2f, 0f));
            return b.Contains(point);
        }

        float radius = Mathf.Max(0.1f, shelterFallbackRadius + shelterSafetyPadding);
        return Vector2.Distance(point, shelter.transform.position) <= radius;
    }

    private bool TryGetNearestShelterCenter(Vector2 point, out Vector2 center, out float distance)
    {
        center = Vector2.zero;
        distance = float.MaxValue;
        bool found = false;
        try
        {
            GameObject[] shelters = GameObject.FindGameObjectsWithTag("Shelter");
            for (int i = 0; i < shelters.Length; i++)
            {
                GameObject shelter = shelters[i];
                if (shelter == null || !shelter.activeInHierarchy) continue;
                float d = Vector2.Distance(point, shelter.transform.position);
                if (d < distance)
                {
                    distance = d;
                    center = shelter.transform.position;
                    found = true;
                }
            }
        }
        catch (UnityException)
        {
            // Shelter tag might not exist in some scenes.
        }
        return found;
    }

    private bool TryGetProtectedShelterCenter(Vector2 scoutPos, out Vector2 center)
    {
        if (TryGetContainingShelterCenter(scoutPos, out center)) return true;
        if (IsScoutNearShelterZone(scoutPos) && TryGetNearestShelterCenter(scoutPos, out center, out _)) return true;
        center = Vector2.zero;
        return false;
    }

    private void ClearShelterPursuitState()
    {
        if (brainState == null) return;
        brainState.HasLastSeen = false;
        if (brainState.ModeLabel == "Chase" || brainState.ModeLabel == "Investigate" || brainState.ModeLabel == "Catch")
        {
            brainState.ModeLabel = "Roam";
            brainState.CurrentTarget = transform.position;
        }
    }

    private void BeginShelterDisengage(Vector2 scoutPos, Vector2 shelterCenter)
    {
        if (float.IsNaN(scoutPos.x)) return;
        shelterDisengageUntil = Time.time + Mathf.Max(0.2f, shelterAvoidDisengageSeconds);

        Vector2 away = ((Vector2)transform.position - shelterCenter).normalized;
        if (away.sqrMagnitude < 0.0001f)
        {
            away = ((Vector2)transform.position - scoutPos).normalized;
        }
        if (away.sqrMagnitude < 0.0001f) away = Random.insideUnitCircle.normalized;
        if (away.sqrMagnitude < 0.0001f) away = Vector2.right;

        float retreatDistance = Mathf.Max(2.6f, catchRange + shelterSafetyPadding + 1.8f);
        shelterDisengageTarget = ClampToWorld((Vector2)transform.position + away * retreatDistance);
        hasShelterDisengageTarget = true;
    }

    private Vector2 PickRandomPatrolTarget()
    {
        Vector2 p = new Vector2(Random.Range(minX, maxX), Random.Range(minY, maxY));
        return ClampToWorld(p);
    }

    private Vector2 ClampToWorld(Vector2 p)
    {
        return new Vector2(
            Mathf.Clamp(p.x, minX, maxX),
            Mathf.Clamp(p.y, minY, maxY));
    }

    private void ForcePatrolFacing(Vector2 facingDir, Vector2 patrolTarget)
    {
        if (brainState == null) return;
        Vector2 dir = facingDir.sqrMagnitude > 0.0001f ? facingDir.normalized : Vector2.right;
        brainState.Facing = dir;
        brainState.ModeLabel = "Roam";
        brainState.HasLastSeen = false;
        brainState.CurrentTarget = patrolTarget;
    }
}
