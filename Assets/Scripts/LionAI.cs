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
    [Tooltip("Roar played when the lion starts chasing the scout.")]
    [SerializeField] private AudioClip chaseSfxClip;
    [SerializeField, Range(0f, 1f)] private float chaseSfxVolume = 1f;
    [Tooltip("Minimum seconds between repeat chase roars.")]
    [SerializeField] private float chaseSfxCooldown = 4f;

    [Header("Game Manager (optional)")]
    [SerializeField] private GameManager gameManager;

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
    private AudioSource chaseSfxSource;
    private float nextChaseSfxTime;
    private float baseMoveSpeed;
    private float difficultySpeedMultiplier = 1f;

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
        chaseSfxSource = GetComponent<AudioSource>();
        if (chaseSfxSource == null) chaseSfxSource = gameObject.AddComponent<AudioSource>();
        chaseSfxSource.playOnAwake = false;
        chaseSfxSource.loop = false;
        chaseSfxSource.spatialBlend = 0f;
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

        if (brain != null)
        {
            GameObject scout = GameObject.FindGameObjectWithTag("Player");
            if (scout != null) brain.SetPlayer(scout.transform);
        }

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
        if (gameManager != null) gameManager.LoseGame("Killed by Lion");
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
}
