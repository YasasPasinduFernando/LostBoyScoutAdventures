using UnityEngine;
using LostBoyScout.AI;

/// <summary>
/// LionAI - Wolf-like predator using the same behavior tree.
/// Add this to a lion GameObject and tag that object as "Lion".
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class LionAI : MonoBehaviour
{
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
    [SerializeField, Range(1f, 2f)] private float nightDetectionMultiplier = 1.25f;

    [Header("Hearing")]
    [SerializeField] private float hearingRange = 3f;

    [Header("Investigate")]
    [SerializeField] private float investigateDuration = 4f;

    [Header("Chase Give-Up")]
    [SerializeField] private float chasePatience = 6f;
    [SerializeField] private float chaseGiveUpCooldown = 4f;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 2.5f;
    [SerializeField, Range(0f, 0.5f)] private float speedJitter = 0.2f;

    [Header("Patrol Timing")]
    [SerializeField] private float arriveDistance = 0.2f;
    [SerializeField] private float patrolWaitTime = 1.5f;

    [Header("Catch Settings")]
    [SerializeField] private float catchRange = 1.0f;

    [Header("Hunting Bias")]
    [SerializeField, Range(0f, 1f)] private float lastSeenBiasChance = 0.3f;
    [SerializeField] private float lastSeenBiasRadius = 5f;

    [Header("Stuck Recovery")]
    [SerializeField] private float stuckRepickSeconds = 1.5f;

    [Header("Chase SFX (optional)")]
    [Tooltip("Optional AudioSource used for lion chase SFX. If empty, one is auto-created on the Lion object.")]
    [SerializeField] private AudioSource chaseSfxSource;
    [Tooltip("Roar played when the lion starts chasing the scout.")]
    [SerializeField] private AudioClip chaseSfxClip;
    [SerializeField, Range(0f, 1f)] private float chaseSfxVolume = 1f;
    [Tooltip("Minimum seconds between repeat chase roars.")]
    [SerializeField] private float chaseSfxCooldown = 4f;

    [Header("Game Manager (optional)")]
    [SerializeField] private GameManager gameManager;
    [Header("Shelter Safety")]
    [SerializeField, Tooltip("Extra distance around shelter treated as safe zone where lion should not enter/catch.")]
    private float shelterSafetyPadding = 0.45f;
    [SerializeField, Tooltip("Fallback radius if shelter has no collider.")]
    private float shelterFallbackRadius = 1.2f;
    [SerializeField, Tooltip("No-go radius around shelter where lion keeps distance while shelter safety is active.")]
    private float shelterOuterAvoidRadius = 3.2f;
    [SerializeField, Tooltip("Extra scout-near-shelter buffer that still counts as shelter-safe (prevents edge re-trigger).")]
    private float scoutShelterBufferRadius = 1.1f;
    [SerializeField, Tooltip("Seconds to disengage/patrol away after shelter avoidance before normal chase resumes.")]
    private float shelterAvoidDisengageSeconds = 2.4f;
    [SerializeField, Tooltip("After scout leaves shelter, keep chase blocked briefly to avoid instant re-lock at shelter edge.")]
    private float shelterScoutCooldownSeconds = 1.4f;

    [Header("World Bounds")]
    [SerializeField] private bool autoBoundsFromMap = true;
    [SerializeField] private SpriteRenderer mapRenderer;
    [SerializeField] private float minX = -10f;
    [SerializeField] private float maxX = 10f;
    [SerializeField] private float minY = -5f;
    [SerializeField] private float maxY = 5f;

    private WolfBrain brain;
    private WolfBrainState brainState;
    private bool caughtScout;
    private Vector2 homePosition;
    private State previousState = State.Patrol;
    private float nextChaseSfxTime;
    private float baseMoveSpeed;
    private float difficultySpeedMultiplier = 1f;
    private bool avoidingShelter;
    private float shelterDisengageUntil;
    private Vector2 shelterDisengageTarget;
    private bool hasShelterDisengageTarget;
    private float scoutShelterBlockUntil;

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
            detectionRange = detectionRange,
            chaseRange = chaseRange,
            visionAngle = visionAngle,
            nightDetectionMult = nightDetectionMultiplier,
            hearingRange = hearingRange,
            investigateDuration = investigateDuration,
            chasePatience = chasePatience,
            chaseGiveUpCooldown = chaseGiveUpCooldown,
            moveSpeed = baseMoveSpeed * difficultySpeedMultiplier,
            speedJitter = speedJitter,
            arriveDistance = arriveDistance,
            catchRange = catchRange,
            roamWaitTime = patrolWaitTime,
            lastSeenBiasChance = lastSeenBiasChance,
            lastSeenBiasRadius = lastSeenBiasRadius,
            stuckRepickSeconds = stuckRepickSeconds,
            minX = minX, maxX = maxX, minY = minY, maxY = maxY
        };

        brainState = new WolfBrainState();
        brain = new WolfBrain(transform, cfg, brainState, CatchScout);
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
                detectionRange = detectionRange,
                chaseRange = chaseRange,
                visionAngle = visionAngle,
                nightDetectionMult = nightDetectionMultiplier,
                hearingRange = hearingRange,
                investigateDuration = investigateDuration,
                chasePatience = chasePatience,
                chaseGiveUpCooldown = chaseGiveUpCooldown,
                moveSpeed = moveSpeed,
                speedJitter = speedJitter,
                arriveDistance = arriveDistance,
                catchRange = catchRange,
                roamWaitTime = patrolWaitTime,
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

        // Hard shelter safety: lion should not stay inside shelter area.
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

        if (brainState != null)
        {
            switch (brainState.ModeLabel)
            {
                case "Chase": currentState = State.Chase; break;
                case "Investigate": currentState = State.Investigate; break;
                default: currentState = State.Patrol; break;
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
            Debug.LogWarning("LionAI: Chase SFX Clip is not assigned.");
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
            // Shelter is a safe zone: lion must not kill the scout there.
            return false;
        }
        if (CheatCodeManager.ShouldBlockEnemyKill("Killed by Lion"))
        {
            return false;
        }

        caughtScout = true;
        if (gameManager != null) gameManager.LoseGame("Killed by Lion");
        return true;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.collider != null && collision.collider.CompareTag("Player")) CatchScout();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other != null && other.CompareTag("Player")) CatchScout();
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

                string n = sr.gameObject.name.ToLowerInvariant();
                bool looksLikeMap = n.Contains("mapbounds") || n.Contains("map_bounds") || n.Contains("worldbounds") || n.Contains("map") || n.Contains("jungle") || n.Contains("background");
                if (!looksLikeMap) continue;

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

    // ---------------------------------------------------------------
    // GIZMOS (matches WolfAI patrol visualization)
    // ---------------------------------------------------------------

    private void OnDrawGizmosSelected()
    {
        Vector3 center = Application.isPlaying ? (Vector3)homePosition : transform.position;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(center, patrolRange);
    }
}
