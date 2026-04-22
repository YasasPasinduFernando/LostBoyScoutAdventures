using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ScoutAI - Main AI controller for the Lost Boy Scout in a 2D top-down survival game.
///
/// The scout uses a Finite State Machine (FSM) to decide what to do each frame
/// based on hunger, water, energy, nearby dangers, and the time of day.
///
/// Required tags in your Unity project (Edit > Project Settings > Tags and Layers):
///   - Food
///   - Water
///   - Wolf
///   - Shelter
///   - Exit
///
/// Attach this script to the Scout GameObject. See bottom of file for setup steps.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class ScoutAI : MonoBehaviour
{
    // ---------------------------------------------------------------
    // STATE MACHINE
    // ---------------------------------------------------------------

    // All the behaviours the scout can be in at any given moment.
    public enum State
    {
        Idle,
        Explore,
        SearchFood,
        SearchWater,
        EscapeDanger,
        GoToShelter,
        GoToExit,
        Win,
        Lose
    }

    [Header("Current State (read-only in play mode)")]
    public State currentState = State.Idle;

    // ---------------------------------------------------------------
    // SURVIVAL STATS (shown in Inspector)
    // ---------------------------------------------------------------

    [Header("Survival Stats (0 - 100)")]
    [Range(0f, 100f)] public float hunger = 100f;
    [Range(0f, 100f)] public float water  = 100f;
    [Range(0f, 100f)] public float energy = 100f;

    [Header("Drain Rates (per second)")]
    public float hungerDrain = 1.5f;
    public float waterDrain  = 2.0f;
    public float energyDrain = 0.5f;

    [Header("Thresholds")]
    [Tooltip("If hunger falls below this, scout searches for food.")]
    public float hungerLowThreshold = 40f;
    [Tooltip("If water falls below this, scout searches for water.")]
    public float waterLowThreshold  = 40f;
    [Tooltip("Stats are considered OK (safe to head for exit) above this value.")]
    public float statsSafeThreshold = 50f;

    // ---------------------------------------------------------------
    // MOVEMENT
    // ---------------------------------------------------------------

    [Header("Movement")]
    public float moveSpeed     = 3f;
    public float arriveDistance = 0.2f;

    // ---------------------------------------------------------------
    // DANGER DETECTION
    // ---------------------------------------------------------------

    [Header("Danger")]
    [Tooltip("If a wolf is closer than this, scout runs away (normal danger).")]
    public float dangerRange = 4f;

    [Tooltip("If a wolf is closer than this, escaping overrides EVERYTHING (even GoToExit).")]
    public float criticalDangerRange = 2f;

    [Tooltip("How far (units) away from the wolf the scout aims when fleeing.")]
    public float fleeDistance = 5f;

    [Tooltip("If a wolf gets closer than this, a gentle separation nudge is applied to avoid overlap.")]
    public float separationDistance = 0.6f;

    [Tooltip("How strong the separation nudge is (units per second).")]
    public float separationStrength = 3f;

    // ---------------------------------------------------------------
    // EXIT
    // ---------------------------------------------------------------

    [Header("Exit")]
    [Tooltip("Scout can head for exit if Exit is within this range AND stats are safe.")]
    public float exitDetectRange = 8f;

    // ---------------------------------------------------------------
    // EXPLORE BEHAVIOUR
    // ---------------------------------------------------------------

    [Header("Explore")]
    [Tooltip("Radius of the random wander target around the scout.")]
    public float exploreRadius    = 5f;
    [Tooltip("Time before picking a new random wander target.")]
    public float exploreChangeTime = 3f;

    // ---------------------------------------------------------------
    // WORLD BOUNDS (keeps the scout inside the visible map)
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
    // GAME MANAGER LINK
    // ---------------------------------------------------------------

    [Header("Game Manager (optional)")]
    [Tooltip("Leave empty to auto-find a GameManager in the scene.")]
    public GameManager gameManager;

    // ---------------------------------------------------------------
    // INTERNAL
    // ---------------------------------------------------------------

    private Vector2 currentTarget;      // point the scout is currently moving toward
    private float   exploreTimer;       // when to pick a new wander target
    private Transform activeTargetTr;   // transform we are chasing (food/water/etc.)

    // ---------------------------------------------------------------
    // UNITY LIFECYCLE
    // ---------------------------------------------------------------

    private void Start()
    {
        if (gameManager == null)
        {
            gameManager = FindObjectOfType<GameManager>();
        }

        // Make the scout kinematic so physics forces never push it around.
        // Movement is done manually via transform.position in MoveToward().
        // Colliders still work and triggers still fire normally.
        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        currentState = State.Idle;
        PickNewExploreTarget();
    }

    private void Update()
    {
        // 1) Check global game state first (Win / Lose override everything).
        if (gameManager != null)
        {
            if (gameManager.win)  { currentState = State.Win;  return; }
            if (gameManager.lose) { currentState = State.Lose; return; }
        }

        // 2) Update stats.
        UpdateStats();

        // 3) If any stat hits 0, the scout loses.
        if (hunger <= 0f || water <= 0f || energy <= 0f)
        {
            currentState = State.Lose;
            if (gameManager != null) gameManager.TriggerLose();
            return;
        }

        // 4) Decide which state to be in.
        DecideState();

        // 5) Act on the current state.
        ExecuteState();
    }

    // ---------------------------------------------------------------
    // STAT UPDATES
    // ---------------------------------------------------------------

    private void UpdateStats()
    {
        hunger -= hungerDrain * Time.deltaTime;
        water  -= waterDrain  * Time.deltaTime;
        energy -= energyDrain * Time.deltaTime;

        hunger = Mathf.Clamp(hunger, 0f, 100f);
        water  = Mathf.Clamp(water,  0f, 100f);
        energy = Mathf.Clamp(energy, 0f, 100f);
    }

    // ---------------------------------------------------------------
    // STATE SELECTION
    // ---------------------------------------------------------------

    // Priority (highest first):
    //   1. EscapeDanger  - wolf is EXTREMELY close (criticalDangerRange)
    //   2. GoToExit      - exit within range AND stats safe  (WIN FIRST!)
    //      - Also: if already going to exit, keep going (no flicker)
    //   3. EscapeDanger  - wolf within normal dangerRange
    //   4. SearchFood    - hunger too low
    //   5. SearchWater   - water too low
    //   6. GoToShelter   - it is night OR it is raining
    //   7. Explore       - default behaviour
    private void DecideState()
    {
        // Pre-compute nearby info once so we don't scan the scene multiple times.
        Transform wolf       = FindNearestWithTag("Wolf");
        float     distToWolf = (wolf != null)
            ? Vector2.Distance(transform.position, wolf.position)
            : Mathf.Infinity;

        Transform exit       = FindNearestWithTag("Exit");
        float     distToExit = (exit != null)
            ? Vector2.Distance(transform.position, exit.position)
            : Mathf.Infinity;

        bool statsSafe   = hunger > statsSafeThreshold
                        && water  > statsSafeThreshold
                        && energy > statsSafeThreshold;

        bool exitInRange = exit != null && distToExit <= exitDetectRange;

        // 1) CRITICAL danger - the wolf is almost on top of the scout.
        //    This is the ONLY thing that overrides heading to the exit.
        if (wolf != null && distToWolf <= criticalDangerRange)
        {
            currentState   = State.EscapeDanger;
            activeTargetTr = wolf;
            return;
        }

        // 2) Commitment: if we are already going to the exit and it is still
        //    valid, stick with it. This stops the scout from flip-flopping
        //    between GoToExit and other states right before winning.
        if (currentState == State.GoToExit && exit != null && statsSafe)
        {
            activeTargetTr = exit;
            return;
        }

        // 3) Exit is reachable right now AND stats are safe -> go for the WIN.
        //    This now beats food/water/shelter so the scout actually escapes.
        if (exitInRange && statsSafe)
        {
            currentState   = State.GoToExit;
            activeTargetTr = exit;
            return;
        }

        // 4) Normal danger - wolf close but not critically close.
        if (wolf != null && distToWolf <= dangerRange)
        {
            currentState   = State.EscapeDanger;
            activeTargetTr = wolf;
            return;
        }

        // 5) Hunger.
        if (hunger < hungerLowThreshold)
        {
            Transform food = FindNearestWithTag("Food");
            if (food != null)
            {
                currentState   = State.SearchFood;
                activeTargetTr = food;
                return;
            }
        }

        // 6) Water.
        if (water < waterLowThreshold)
        {
            Transform w = FindNearestWithTag("Water");
            if (w != null)
            {
                currentState   = State.SearchWater;
                activeTargetTr = w;
                return;
            }
        }

        // 7) Night OR Rain -> shelter.
        if (gameManager != null && (gameManager.isNight || gameManager.isRaining))
        {
            Transform shelter = FindNearestWithTag("Shelter");
            if (shelter != null)
            {
                currentState   = State.GoToShelter;
                activeTargetTr = shelter;
                return;
            }
        }

        // 8) Default -> Explore.
        currentState   = State.Explore;
        activeTargetTr = null;
    }

    // ---------------------------------------------------------------
    // STATE EXECUTION
    // ---------------------------------------------------------------

    private void ExecuteState()
    {
        switch (currentState)
        {
            case State.Idle:
                // Do nothing, just stand still.
                break;

            case State.Explore:
                DoExplore();
                break;

            case State.SearchFood:
            case State.SearchWater:
            case State.GoToShelter:
            case State.GoToExit:
                // All of these are "move toward the active target" behaviours.
                if (activeTargetTr != null)
                {
                    MoveToward(activeTargetTr.position);
                }
                break;

            case State.EscapeDanger:
                if (activeTargetTr != null)
                {
                    // Pick the best flee direction that ACTUALLY increases
                    // distance from the wolf AND stays inside the world.
                    // This prevents the scout from getting stuck against a
                    // map edge when the direct escape direction is blocked.
                    Vector2 fleeTarget = ChooseFleeTarget(activeTargetTr.position);
                    MoveToward(fleeTarget);

                    // If the wolf is already touching the scout, gently push
                    // the scout further away to avoid overlap / getting stuck.
                    ApplySeparation(activeTargetTr);
                }
                break;

            case State.Win:
            case State.Lose:
                // Game over - scout stops.
                break;
        }
    }

    // ---------------------------------------------------------------
    // MOVEMENT HELPERS
    // ---------------------------------------------------------------

    private void MoveToward(Vector2 target)
    {
        // Make sure the destination itself is inside the world.
        target = ClampToWorld(target);

        Vector2 newPos = Vector2.MoveTowards(
            transform.position,
            target,
            moveSpeed * Time.deltaTime);

        // Final safety clamp - the scout can never end up outside the map.
        transform.position = ClampToWorld(newPos);
    }

    private void DoExplore()
    {
        exploreTimer -= Time.deltaTime;

        if (exploreTimer <= 0f ||
            Vector2.Distance(transform.position, currentTarget) < arriveDistance)
        {
            PickNewExploreTarget();
        }

        MoveToward(currentTarget);
    }

    private void PickNewExploreTarget()
    {
        Vector2 randomOffset = Random.insideUnitCircle * exploreRadius;
        currentTarget = (Vector2)transform.position + randomOffset;

        // Keep wander targets inside the map.
        currentTarget = ClampToWorld(currentTarget);

        exploreTimer  = exploreChangeTime;
    }

    /// <summary>
    /// Clamps a position so that it stays within [minX..maxX] and [minY..maxY].
    /// Used everywhere the scout tries to move or pick a target.
    /// </summary>
    private Vector2 ClampToWorld(Vector2 pos)
    {
        pos.x = Mathf.Clamp(pos.x, minX, maxX);
        pos.y = Mathf.Clamp(pos.y, minY, maxY);
        return pos;
    }

    /// <summary>
    /// Picks the best flee target given the wolf's current position.
    ///
    /// It tries the direct "away from wolf" direction first, and if the
    /// clamped result would pin the scout against a wall, it tries
    /// rotated alternatives (perpendicular and other angles).
    /// It picks whichever valid candidate moves the scout the FURTHEST
    /// from the wolf. If every candidate is blocked by walls, it falls
    /// back to heading toward the center of the map.
    /// </summary>
    private Vector2 ChooseFleeTarget(Vector2 wolfPos)
    {
        Vector2 myPos = transform.position;

        // Base "straight away from wolf" direction.
        Vector2 awayDir = myPos - wolfPos;
        if (awayDir.sqrMagnitude < 0.0001f)
        {
            // If the scout is exactly on top of the wolf, just pick a direction.
            awayDir = Vector2.right;
        }
        awayDir = awayDir.normalized;

        // Candidate angles (degrees) to try, relative to the straight-away direction.
        // 0 = direct away, positive = rotate left, negative = rotate right.
        float[] angles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 120f, -120f, 150f, -150f };

        Vector2 bestTarget     = myPos;
        float   bestDistToWolf = Vector2.Distance(myPos, wolfPos);
        bool    foundValid     = false;

        foreach (float angle in angles)
        {
            Vector2 dir       = RotateVector(awayDir, angle);
            Vector2 candidate = myPos + dir * fleeDistance;
            candidate         = ClampToWorld(candidate);

            // Skip candidates that are basically the same spot (clamped against a wall).
            if (Vector2.Distance(candidate, myPos) < 0.1f) continue;

            float distFromWolf = Vector2.Distance(candidate, wolfPos);

            // Only accept targets that actually increase distance from wolf.
            if (distFromWolf > bestDistToWolf)
            {
                bestDistToWolf = distFromWolf;
                bestTarget     = candidate;
                foundValid     = true;
            }
        }

        // Fallback: no direction worked -> run toward the middle of the map.
        if (!foundValid)
        {
            Vector2 center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            bestTarget = ClampToWorld(center);
        }

        return bestTarget;
    }

    /// <summary>
    /// Rotates a 2D vector by the given angle (in degrees).
    /// </summary>
    private static Vector2 RotateVector(Vector2 v, float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        float c   = Mathf.Cos(rad);
        float s   = Mathf.Sin(rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    /// <summary>
    /// If the given threat is closer than `separationDistance`, nudge the
    /// scout a small amount further away. This prevents the scout from
    /// getting stuck overlapping the wolf when both are kinematic.
    /// </summary>
    private void ApplySeparation(Transform threat)
    {
        if (threat == null) return;

        Vector2 myPos     = transform.position;
        Vector2 threatPos = threat.position;
        float   dist      = Vector2.Distance(myPos, threatPos);

        if (dist < separationDistance && dist > 0.0001f)
        {
            Vector2 pushDir = (myPos - threatPos).normalized;
            Vector2 newPos  = myPos + pushDir * separationStrength * Time.deltaTime;
            transform.position = ClampToWorld(newPos);
        }
    }

    // ---------------------------------------------------------------
    // TARGET SEARCH
    // ---------------------------------------------------------------

    private Transform FindNearestWithTag(string tag)
    {
        GameObject[] objects = GameObject.FindGameObjectsWithTag(tag);
        if (objects == null || objects.Length == 0) return null;

        Transform nearest = null;
        float bestDist = float.MaxValue;
        Vector2 myPos = transform.position;

        foreach (GameObject go in objects)
        {
            float d = Vector2.Distance(myPos, go.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                nearest  = go.transform;
            }
        }

        return nearest;
    }

    // ---------------------------------------------------------------
    // TRIGGER HANDLING
    // ---------------------------------------------------------------
    //
    // When the scout physically touches a Food / Water / Shelter / Exit
    // object, we refill stats or trigger win. Make sure:
    //   - The scout has a Collider2D (e.g. CircleCollider2D) and Rigidbody2D.
    //   - Food / Water / Shelter / Exit colliders have "Is Trigger" = true.
    //
    private void OnTriggerEnter2D(Collider2D other)
    {
        // NOTE: Food and Water pickups are handled by ItemPickup.cs on those
        // items themselves. Here we only handle Shelter and Exit.
        if (other.CompareTag("Shelter"))
        {
            // Resting at shelter restores energy while overlapping.
            // Handled in OnTriggerStay2D below, nothing to do on entry.
        }
        else if (other.CompareTag("Exit"))
        {
            // Reaching the exit with safe stats means the scout escapes the forest!
            if (hunger > statsSafeThreshold &&
                water  > statsSafeThreshold &&
                energy > statsSafeThreshold)
            {
                currentState = State.Win;
                if (gameManager != null)
                {
                    gameManager.WinGame("The scout escaped the forest!");
                }
            }
        }
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        if (other.CompareTag("Shelter"))
        {
            energy += 10f * Time.deltaTime;
            energy  = Mathf.Clamp(energy, 0f, 100f);
        }
    }

    // ---------------------------------------------------------------
    // DEBUG GIZMOS (visible only in Scene view)
    // ---------------------------------------------------------------

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, dangerRange);

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, exitDetectRange);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, exploreRadius);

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
