using UnityEngine;

/// <summary>
/// WolfAI - A simple 2D top-down wolf enemy for "Lost Boy Scout Adventure".
///
/// Behaviour:
///   - Patrol: wanders between random points around a home position.
///   - Chase:  if the scout (tagged "Player") enters detectionRange,
///             the wolf chases it using MoveTowards.
///   - Return: if the scout leaves chaseRange, the wolf goes back to patrolling.
///
/// Attach this script to the Wolf GameObject (see setup notes at bottom of file).
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class WolfAI : MonoBehaviour
{
    // ---------------------------------------------------------------
    // STATE MACHINE
    // ---------------------------------------------------------------

    public enum State { Patrol, Chase }

    [Header("Current State (read-only in play mode)")]
    public State currentState = State.Patrol;

    // ---------------------------------------------------------------
    // INSPECTOR SETTINGS
    // ---------------------------------------------------------------

    [Header("Ranges")]
    [Tooltip("Radius around the wolf's home point where patrol targets are chosen.")]
    public float patrolRange    = 4f;

    [Tooltip("If the scout gets this close, the wolf starts chasing.")]
    public float detectionRange = 5f;

    [Tooltip("If the scout gets farther than this while being chased, the wolf gives up.")]
    public float chaseRange     = 8f;

    [Header("Movement")]
    [Tooltip("Movement speed in units per second.")]
    public float moveSpeed = 2.5f;

    [Header("Patrol Timing")]
    [Tooltip("How close the wolf must be to a patrol point to pick a new one.")]
    public float arriveDistance = 0.2f;

    [Tooltip("Seconds to wait at a patrol point before moving to the next.")]
    public float patrolWaitTime = 1.5f;

    [Header("Catch Settings")]
    [Tooltip("If the scout gets within this distance, the wolf catches them and the game is lost.")]
    public float catchDistance = 0.5f;

    [Header("Game Manager (optional)")]
    [Tooltip("Leave empty to auto-find a GameManager in the scene.")]
    public GameManager gameManager;

    // ---------------------------------------------------------------
    // WORLD BOUNDS (keeps the wolf inside the visible map)
    // ---------------------------------------------------------------

    [Header("World Bounds")]
    [Tooltip("Left edge of the playable area (world X).")]
    public float minX = -10f;
    [Tooltip("Right edge of the playable area (world X).")]
    public float maxX =  10f;
    [Tooltip("Bottom edge of the playable area (world Y).")]
    public float minY = -5f;
    [Tooltip("Top edge of the playable area (world Y).")]
    public float maxY =  5f;

    // ---------------------------------------------------------------
    // INTERNAL
    // ---------------------------------------------------------------

    private Vector2   homePosition;     // the point patrol wanders around
    private Vector2   patrolTarget;     // current patrol destination
    private float     waitTimer;        // countdown while pausing between patrols
    private Transform player;           // cached reference to the scout

    // ---------------------------------------------------------------
    // UNITY LIFECYCLE
    // ---------------------------------------------------------------

    private void Start()
    {
        // Make the wolf kinematic so its Rigidbody2D never pushes the scout
        // (or gets pushed by the scout) when they collide. All movement is
        // code-driven via transform.position in MoveToward().
        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        if (gameManager == null)
        {
            gameManager = FindObjectOfType<GameManager>();
        }

        homePosition = transform.position;
        PickNewPatrolTarget();

        // Cache the scout (tagged "Player"). If not found yet, we will try again in Update.
        GameObject scout = GameObject.FindGameObjectWithTag("Player");
        if (scout != null) player = scout.transform;
    }

    private void Update()
    {
        // If the game is over (won or lost), the wolf freezes - no more movement or AI.
        if (gameManager != null && (gameManager.win || gameManager.lose))
        {
            return;
        }

        // Lazy-find the player in case it spawned after the wolf.
        if (player == null)
        {
            GameObject scout = GameObject.FindGameObjectWithTag("Player");
            if (scout != null) player = scout.transform;
        }

        // If the wolf is close enough to touch the scout, catch them!
        if (player != null)
        {
            float distToPlayer = Vector2.Distance(transform.position, player.position);
            if (distToPlayer <= catchDistance)
            {
                CatchScout();
                return; // stop running the rest of the AI this frame
            }
        }

        DecideState();
        ExecuteState();
    }

    /// <summary>
    /// Called when the wolf is touching the scout. Triggers the lose state
    /// through the GameManager, which also updates the result UI text.
    /// </summary>
    private void CatchScout()
    {
        if (gameManager != null)
        {
            gameManager.LoseGame("The wolf caught the scout!");
        }
        else
        {
            Debug.LogWarning("WolfAI: no GameManager found - cannot trigger lose.");
        }
    }

    // Backup collision handler in case you turn on "Use Full Kinematic Contacts"
    // on the Rigidbody2D or switch one of the bodies back to Dynamic.
    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.collider != null && collision.collider.CompareTag("Player"))
        {
            CatchScout();
        }
    }

    // ---------------------------------------------------------------
    // STATE SELECTION
    // ---------------------------------------------------------------

    private void DecideState()
    {
        if (player == null)
        {
            currentState = State.Patrol;
            return;
        }

        float distToPlayer = Vector2.Distance(transform.position, player.position);

        if (currentState == State.Patrol)
        {
            // Patrol -> Chase when scout enters detection range.
            if (distToPlayer <= detectionRange)
            {
                currentState = State.Chase;
            }
        }
        else // currentState == State.Chase
        {
            // Chase -> Patrol when scout escapes beyond chase range.
            if (distToPlayer > chaseRange)
            {
                currentState = State.Patrol;
                PickNewPatrolTarget();
            }
        }
    }

    // ---------------------------------------------------------------
    // STATE EXECUTION
    // ---------------------------------------------------------------

    private void ExecuteState()
    {
        switch (currentState)
        {
            case State.Patrol:
                DoPatrol();
                break;

            case State.Chase:
                DoChase();
                break;
        }
    }

    private void DoPatrol()
    {
        // If we've arrived, wait a bit then pick a new target.
        if (Vector2.Distance(transform.position, patrolTarget) < arriveDistance)
        {
            waitTimer -= Time.deltaTime;
            if (waitTimer <= 0f)
            {
                PickNewPatrolTarget();
            }
            return;
        }

        MoveToward(patrolTarget);
    }

    private void DoChase()
    {
        if (player == null) return;
        MoveToward(player.position);
    }

    // ---------------------------------------------------------------
    // HELPERS
    // ---------------------------------------------------------------

    private void MoveToward(Vector2 target)
    {
        // Clamp the destination so we never aim outside the map.
        target = ClampToWorld(target);

        Vector2 newPos = Vector2.MoveTowards(
            transform.position,
            target,
            moveSpeed * Time.deltaTime);

        // Final safety clamp - the wolf can never end up outside the map.
        transform.position = ClampToWorld(newPos);
    }

    private void PickNewPatrolTarget()
    {
        Vector2 randomOffset = Random.insideUnitCircle * patrolRange;
        patrolTarget = homePosition + randomOffset;

        // Keep patrol targets inside the map.
        patrolTarget = ClampToWorld(patrolTarget);

        waitTimer = patrolWaitTime;
    }

    /// <summary>
    /// Clamps a position so that it stays within [minX..maxX] and [minY..maxY].
    /// </summary>
    private Vector2 ClampToWorld(Vector2 pos)
    {
        pos.x = Mathf.Clamp(pos.x, minX, maxX);
        pos.y = Mathf.Clamp(pos.y, minY, maxY);
        return pos;
    }

    // ---------------------------------------------------------------
    // DEBUG GIZMOS (visible in Scene view when wolf is selected)
    // ---------------------------------------------------------------

    private void OnDrawGizmosSelected()
    {
        Vector3 center = Application.isPlaying ? (Vector3)homePosition : transform.position;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(center, patrolRange);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, chaseRange);

        // Catch distance (magenta) - very close circle.
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, catchDistance);

        // World bounds rectangle (white).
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
}
