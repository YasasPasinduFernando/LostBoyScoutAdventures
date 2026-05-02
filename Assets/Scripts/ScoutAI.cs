using UnityEngine;
using LostBoyScout.AI;
using System;
using System.Collections.Generic;
using System.IO;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// ScoutAI - Thin facade over <see cref="ScoutBrain"/>.
///
/// The MonoBehaviour is responsible for things Unity needs (Inspector
/// fields, triggers, component lifecycle), while every decision is made
/// by a Behaviour Tree inside <see cref="ScoutBrain"/>.
///
/// The BT branches (in priority order):
///   1. Critical danger (wolf very close)        -&gt; flee with cached target
///   2. Go to exit (in range + stats safe)       -&gt; move to exit
///   3. Normal danger (wolf in danger range)     -&gt; flee with cached target
///   4. Hunger crisis                            -&gt; see / remember / crisis-wander
///   5. Water crisis                             -&gt; see / remember / crisis-wander
///   6. Shelter (night/rain AND not starving/thirsty) -&gt; see / remember
///   7. Wander (map-wide random waypoint)        -&gt; default
///
/// Fixes vs. the old FSM:
///   * Flee target is sticky (no more frame-by-frame blinking).
///   * Memory-only resource targets self-heal on arrival (no more ghost
///     food spots).
///   * Crisis branches never fall through to shelter (no more "sit safely
///     and starve").
///   * Shared stuck detection (re-picks wander target and nudges).
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(ScoutMemory))]
[RequireComponent(typeof(ScoutPerception))]
public class ScoutAI : MonoBehaviour
{
    // ===============================================================
    // PUBLIC MIRRORED STATE (read by debug panel, visual controller)
    // ===============================================================

    public enum State
    {
        Idle,
        Explore,
        SearchFood,
        SearchWater,
        RecoverEnergy,
        EscapeDanger,
        GoToShelter,
        GoToExit,
        HelicopterRescue,
        Win,
        Lose
    }

    [Header("Current State (read-only in play mode)")]
    public State currentState = State.Idle;

    [Tooltip("Reason string for the current decision (used by the debug panel).")]
    public string CurrentReason = "";

    [Tooltip("Friendly name of the current target (shown in debug panel).")]
    public string CurrentTargetName = "";

    [Tooltip("True if a wolf is currently perceived within danger range.")]
    public bool DangerDetected = false;

    /// <summary>Active BT path for the debug panel (e.g. Root/Danger/FleeSticky).</summary>
    public string ActiveBTPath { get; private set; } = "";

    /// <summary>True when an exit is remembered or currently visible.</summary>
    public bool ExitKnown { get; private set; }
    /// <summary>True when an exit is in the current field of view.</summary>
    public bool ExitVisible { get; private set; }
    /// <summary>Distance to the nearest known/visible exit; 0 when unknown.</summary>
    public float ExitDistance { get; private set; }
    /// <summary>Human-readable diagnosis of the exit decision this frame.</summary>
    public string ExitDecision { get; private set; } = "No exit known";

    // ===============================================================
    // SURVIVAL STATS
    // ===============================================================

    [Header("Survival Stats (0 - 100)")]
    [Range(0f, 100f)] public float hunger = 100f;
    [Range(0f, 100f)] public float water  = 100f;
    [Range(0f, 100f)] public float energy = 100f;

    [Header("Drain Rates (per second)")]
    [SerializeField] private float hungerDrain = 1.5f;
    [SerializeField] private float waterDrain  = 2.0f;
    [SerializeField] private float energyDrain = 0.5f;
    [SerializeField, Tooltip("Energy recovered per second while the scout is effectively standing still.")]
    private float idleEnergyRecoverPerSecond = 3.4f;
    [SerializeField, Tooltip("Movement speed at or below this is treated as waiting/idle for energy recovery.")]
    private float idleMovementSpeedThreshold = 0.05f;
    [SerializeField, Tooltip("Extra energy drained per second at full movement speed. This makes long travel consume energy while true idle can recover it.")]
    private float movementEnergyDrainPerSecond = 0.18f;

    [Header("Weather Modifiers")]
    [SerializeField, Tooltip("Energy drains faster when raining.")]
    private float rainEnergyDrainMultiplier = 1.8f;
    [SerializeField, Tooltip("Water drains SLOWER when raining (wet scout stays hydrated).")]
    private float rainWaterDrainMultiplier  = 0.6f;

    [Header("Thresholds")]
    [SerializeField, Tooltip("CRISIS. Below this, scout hunts food aggressively (visible + memory + crisis-wander).")]
    private float hungerLowThreshold = 40f;
    [SerializeField, Tooltip("CRISIS. Below this, scout hunts water aggressively (visible + memory + crisis-wander).")]
    private float waterLowThreshold  = 40f;
    [SerializeField, Tooltip("Stats above this are considered safe (exit allowed).")]
    private float statsSafeThreshold = 50f;
    [SerializeField, Tooltip("When in hunger/water crisis, wolf inside this panic range still forces danger response.")]
    private float crisisWolfPanicRange = 3.2f;

    [SerializeField, Tooltip("PROACTIVE. Below this, scout interrupts wander/shelter to eat VISIBLE or REMEMBERED food. Higher = more opportunistic.")]
    private float hungerSeekThreshold = 70f;
    [SerializeField, Tooltip("PROACTIVE. Below this, scout interrupts wander/shelter to drink VISIBLE or REMEMBERED water. Higher = more opportunistic.")]
    private float waterSeekThreshold  = 70f;

    // ===============================================================
    // MOVEMENT
    // ===============================================================

    [Header("Movement")]
    [SerializeField] private float moveSpeed      = 3f;
    [SerializeField] private float arriveDistance = 0.2f;

    [Header("Movement - Weather / Fatigue")]
    [SerializeField, Range(0.2f, 1f), Tooltip("Speed multiplier when raining.")]
    private float rainSpeedMultiplier     = 0.75f;
    [SerializeField, Range(0.2f, 1f), Tooltip("Speed multiplier when night.")]
    private float nightSpeedMultiplier    = 0.9f;
    [SerializeField, Tooltip("Below this energy, the scout slows down.")]
    private float lowEnergyThreshold      = 30f;
    [SerializeField, Range(0.2f, 1f), Tooltip("Speed multiplier when exhausted.")]
    private float lowEnergySpeedMultiplier = 0.7f;
    [SerializeField, Tooltip("If energy drops below this and no urgent danger/survival crisis exists, scout will briefly wait to recover.")]
    private float energyRestStartThreshold = 50f;
    [SerializeField, Tooltip("While in recover mode, scout keeps waiting until energy reaches this value.")]
    private float energyRestStopThreshold = 75f;
    [SerializeField, Tooltip("Show the keep-idle energy warning below this value in both AI and manual mode.")]
    private float energyWarningThreshold = 50f;
    [SerializeField, Tooltip("Hide the low-energy warning after recovering above this value.")]
    private float energyWarningResetThreshold = 60f;
    [SerializeField, Tooltip("Emergency rest starts at or below this energy even during hunger/water crisis, unless a wolf is nearby.")]
    private float energyEmergencyRestThreshold = 28f;
    [SerializeField, Tooltip("During hunger/water crisis, emergency rest stops here so scout can resume resource search before starving.")]
    private float energyEmergencyRestStopThreshold = 45f;
    [SerializeField, Tooltip("If hunger or water drops below this, emergency energy rest is aborted and food/water search resumes.")]
    private float energyRestCriticalStatFloor = 24f;

    // ===============================================================
    // DANGER
    // ===============================================================

    [Header("Danger")]
    [SerializeField, Tooltip("Wolf within this triggers EscapeDanger (normal).")]
    private float dangerRange         = 4f;
    [SerializeField, Tooltip("Wolf within this overrides EVERYTHING (even GoToExit).")]
    private float criticalDangerRange = 2f;
    [SerializeField, Tooltip("How far the scout aims when fleeing.")]
    private float fleeDistance        = 5f;
    [SerializeField, Tooltip("Nudge radius for overlap separation.")]
    private float separationDistance  = 0.6f;
    [SerializeField, Tooltip("Nudge strength per second.")]
    private float separationStrength  = 3f;

    [Header("Flee Stability (anti-flicker)")]
    [SerializeField, Tooltip("After picking a flee point, keep using it for at least this many seconds.")]
    private float fleeRetargetMinInterval = 0.35f;
    [SerializeField, Tooltip("Re-pick flee direction if the wolf moved farther than this since the last pick.")]
    private float fleeRetargetWolfMove = 1.25f;
    [SerializeField, Tooltip("Re-pick when scout is within arriveDistance * this factor of the flee point.")]
    private float fleeArrivedSlack = 1.75f;

    // ===============================================================
    // EXIT
    // ===============================================================

    [Header("Exit")]
    [SerializeField, Tooltip("Scout will commit to Exit if within this range AND stats safe.")]
    private float exitDetectRange = 8f;
    [SerializeField, Tooltip("When stats are safe, scout can commit to a known/sensed exit from farther away to reduce missed exits on larger maps.")]
    private float exitCommitRangeWhenSafe = 18f;

    [SerializeField, Tooltip("When in a hunger/water crisis, the exit is taken as a survival lifeline if within this range, even if stats are below the safe threshold.")]
    private float exitLifelineRange = 6f;
    [SerializeField, Tooltip("In crisis, if no exit is visible/remembered, scout may globally probe nearest Exit within this range as an emergency lifeline target.")]
    private float exitEmergencyProbeRange = 18f;
    [SerializeField, Tooltip("Peckish (seek) mode: max distance to nearest tagged Food/Water for a global nearest probe before random explore.")]
    private float resourceSeekProbeRange = 36f;
    [SerializeField, Tooltip("Crisis mode minimum cap; actual reach uses max(this, map diagonal) so pickups anywhere on the map can be targeted.")]
    private float resourceEmergencyProbeRange = 28f;

    // ===============================================================
    // EXPLORE
    // ===============================================================

    [Header("Explore")]
    [SerializeField] private float exploreRadius     = 5f;
    [SerializeField] private float exploreChangeTime = 3f;
    [SerializeField, Tooltip("Faster target refresh while hunting for food/water.")]
    private float crisisExploreChangeTime = 2f;

    [Header("Search Quality")]
    [SerializeField, Tooltip("Number of map-wide candidates scored when picking a search target.")]
    private int searchSampleCount = 16;
    [SerializeField, Tooltip("How far from map edges search targets should stay when possible.")]
    private float edgeAvoidanceMargin = 1.25f;
    [SerializeField, Tooltip("Distance from edge where search score starts applying heavy penalty.")]
    private float searchEdgePenaltyDistance = 2f;
    [SerializeField, Tooltip("Seconds to keep committing to the same food/water target before re-scoring.")]
    private float resourceCommitSeconds = 1.4f;

    // ===============================================================
    // WORLD BOUNDS
    // ===============================================================

    [Header("World Bounds")]
    [SerializeField, Tooltip("If true, min/max world bounds are auto-read from a map SpriteRenderer at runtime so Scout/Wolf/Camera stay in the same playable rectangle.")]
    private bool autoBoundsFromMap = true;
    [SerializeField, Tooltip("Optional explicit map SpriteRenderer. If empty, the largest SpriteRenderer in scene is used.")]
    private SpriteRenderer mapRenderer;
    [SerializeField] private float minX = -10f;
    [SerializeField] private float maxX =  10f;
    [SerializeField] private float minY = -5f;
    [SerializeField] private float maxY =  5f;

    // ===============================================================
    // STUCK RECOVERY
    // ===============================================================

    [Header("Stuck Recovery")]
    [SerializeField, Tooltip("Seconds of negligible movement before picking a fresh wander target + nudge.")]
    private float stuckRepickSeconds = 1.5f;

    // ===============================================================
    // LINKS
    // ===============================================================

    [Header("Links (optional - auto-found)")]
    public GameManager gameManager;

    [Header("AI Debug Logs")]
    [SerializeField, Tooltip("Enable detailed ScoutAI decision logs in Console.")]
    private bool enableAIDebugLogs = true;
    [SerializeField, Tooltip("Minimum seconds between non-critical AI logs.")]
    private float aiDebugLogInterval = 0.35f;
    [SerializeField, Tooltip("Also write AI logs to a .log file.")]
    private bool enableAIDebugFileLog = true;

    // ===============================================================
    // INTERNAL
    // ===============================================================

    private ScoutMemory     memory;
    private ScoutPerception perception;
    private ScoutBrain      brain;
    private ScoutBrainState brainState;
    private ScoutConfig     scoutConfig;        // shared reference with the brain
    private float           baseMoveSpeed;      // captured before any cheat tweaks
    private float           runtimeSpeedMultiplier = 1f;
    private float nextAIDebugLogTime = 0f;
    private bool aiFileLoggerReady = false;
    private bool manualPlayerControl = false;
    private bool fixedEnergyLevelEnabled = false;
    private Vector2 lastStatsSamplePosition;
    private bool warnedLowHunger;
    private bool warnedLowWater;
    private bool warnedLowEnergy;
    private bool warnedRecoveringEnergy;

    /// <summary>Scratch list for manual-mode threat aggregation (matches ScoutBrain perception rules).</summary>
    private readonly List<Transform> manualThreatScratch = new List<Transform>(16);

    public bool IsManualPlayerControl => manualPlayerControl;

    /// <summary>
    /// Non-zero while the scout overlaps at least one Shelter trigger (same colliders used for energy recovery).
    /// </summary>
    public bool IsScoutInsideShelter => shelterTriggerOverlapCount > 0;

    private int shelterTriggerOverlapCount;

    // One-shot guard so a fatal condition (starvation, dehydration,
    // exhaustion, wolf catch) is processed exactly once, no matter how
    // many frames or trigger callbacks fire in the same instant.
    private bool fatalHandled = false;

    // ===============================================================
    // LIFECYCLE
    // ===============================================================

    private void Start()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        memory     = GetComponent<ScoutMemory>();
        perception = GetComponent<ScoutPerception>();
        lastStatsSamplePosition = transform.position;

        TryAutoAssignBoundsFromMap();
        SanitizeThresholds();
        SetupAIDebugFileLog();

        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb != null) rb.bodyType = RigidbodyType2D.Kinematic;

        baseMoveSpeed = moveSpeed;

        ScoutConfig cfg = new ScoutConfig
        {
            hungerLowThreshold = hungerLowThreshold,
            waterLowThreshold  = waterLowThreshold,
            statsSafeThreshold = statsSafeThreshold,
            crisisWolfPanicRange = crisisWolfPanicRange,
            hungerSeekThreshold = hungerSeekThreshold,
            waterSeekThreshold  = waterSeekThreshold,

            moveSpeed       = moveSpeed,
            arriveDistance  = arriveDistance,
            rainSpeedMultiplier     = rainSpeedMultiplier,
            nightSpeedMultiplier    = nightSpeedMultiplier,
            lowEnergyThreshold      = lowEnergyThreshold,
            lowEnergySpeedMultiplier = lowEnergySpeedMultiplier,
            energyRestStartThreshold = energyRestStartThreshold,
            energyRestStopThreshold  = energyRestStopThreshold,
            energyEmergencyRestThreshold = energyEmergencyRestThreshold,
            energyEmergencyRestStopThreshold = energyEmergencyRestStopThreshold,
            energyRestCriticalStatFloor = energyRestCriticalStatFloor,

            dangerRange         = dangerRange,
            criticalDangerRange = criticalDangerRange,
            fleeDistance        = fleeDistance,
            separationDistance  = separationDistance,
            separationStrength  = separationStrength,
            fleeRetargetMinInterval = fleeRetargetMinInterval,
            fleeRetargetWolfMove    = fleeRetargetWolfMove,
            fleeArrivedSlack        = fleeArrivedSlack,

            exitDetectRange   = exitDetectRange,
            exitCommitRangeWhenSafe = exitCommitRangeWhenSafe,
            exitLifelineRange = exitLifelineRange,
            exitEmergencyProbeRange = exitEmergencyProbeRange,
            resourceSeekProbeRange = resourceSeekProbeRange,
            resourceEmergencyProbeRange = resourceEmergencyProbeRange,
            exploreRadius     = exploreRadius,
            exploreChangeTime = exploreChangeTime,
            crisisExploreChangeTime = crisisExploreChangeTime,
            searchSampleCount = searchSampleCount,
            edgeAvoidanceMargin = edgeAvoidanceMargin,
            searchEdgePenaltyDistance = searchEdgePenaltyDistance,
            resourceCommitSeconds = resourceCommitSeconds,

            stuckRepickSeconds = stuckRepickSeconds,

            minX = minX, maxX = maxX, minY = minY, maxY = maxY,
        };

        brainState = new ScoutBrainState();
        brain      = new ScoutBrain(this, transform, cfg, brainState, memory, perception);
        brain.SetGameManager(gameManager);

        // Hold a ref to the same cfg the brain sees so cheats / runtime
        // tweaks can update fields like moveSpeed and have the AI brain
        // pick them up without rebuilding the brain.
        scoutConfig = cfg;

        // Re-apply any runtime cheat speed multiplier left over from the
        // previous round (CheatCodeManager survives scene reloads).
        ApplyRuntimeSpeedMultiplier(runtimeSpeedMultiplier);

        currentState = State.Idle;
    }

    /// <summary>
    /// Multiplies the scout's base move speed by the supplied factor and
    /// keeps the AI brain in sync (so AI mode and Manual mode both react
    /// to the cheat). Pass 1.0 to clear any previous boost / slow-down.
    /// </summary>
    public void ApplyRuntimeSpeedMultiplier(float multiplier)
    {
        if (multiplier < 0.05f) multiplier = 0.05f;
        runtimeSpeedMultiplier = multiplier;

        float baseSpeed = baseMoveSpeed > 0f ? baseMoveSpeed : moveSpeed;
        moveSpeed = baseSpeed * multiplier;
        if (scoutConfig != null) scoutConfig.moveSpeed = moveSpeed;
    }

    /// <summary>Currently applied runtime speed multiplier (1.0 = normal).</summary>
    public float RuntimeSpeedMultiplier => runtimeSpeedMultiplier;

    /// <summary>
    /// Scene/prefab drift guard.
    ///
    /// Unity can deserialize newly added serialized fields as 0 on older
    /// scene/prefab data. If that happens, seek/crisis thresholds become
    /// invalid and the scout may stay in Explore until death.
    ///
    /// This method normalizes thresholds to sane ranges at runtime so the
    /// BT always has valid decision gates.
    /// </summary>
    private void SanitizeThresholds()
    {
        // Hard minimum defaults if fields were deserialized as zero.
        if (hungerLowThreshold <= 0f) hungerLowThreshold = 40f;
        if (waterLowThreshold  <= 0f) waterLowThreshold  = 40f;
        if (hungerSeekThreshold <= 0f) hungerSeekThreshold = 70f;
        if (waterSeekThreshold  <= 0f) waterSeekThreshold  = 70f;
        if (statsSafeThreshold <= 0f) statsSafeThreshold = 50f;

        // Keep values inside sensible range and preserve ordering.
        hungerLowThreshold  = Mathf.Clamp(hungerLowThreshold, 5f, 95f);
        waterLowThreshold   = Mathf.Clamp(waterLowThreshold, 5f, 95f);
        hungerSeekThreshold = Mathf.Clamp(hungerSeekThreshold, hungerLowThreshold + 1f, 100f);
        waterSeekThreshold  = Mathf.Clamp(waterSeekThreshold,  waterLowThreshold + 1f, 100f);
        statsSafeThreshold  = Mathf.Clamp(statsSafeThreshold, 15f, 95f);

        if (exitEmergencyProbeRange <= 0f) exitEmergencyProbeRange = 18f;
        if (resourceSeekProbeRange <= 0f) resourceSeekProbeRange = 36f;
        if (resourceEmergencyProbeRange <= 0f) resourceEmergencyProbeRange = 28f;
        if (crisisWolfPanicRange <= 0f) crisisWolfPanicRange = 3.2f;
        if (searchSampleCount < 4) searchSampleCount = 4;
        if (edgeAvoidanceMargin < 0f) edgeAvoidanceMargin = 0f;
        if (searchEdgePenaltyDistance <= 0f) searchEdgePenaltyDistance = 2f;
        if (resourceCommitSeconds <= 0f) resourceCommitSeconds = 1.4f;
        if (energyRestStartThreshold <= 0f) energyRestStartThreshold = 50f;
        if (energyRestStopThreshold <= 0f) energyRestStopThreshold = 75f;
        if (energyWarningThreshold <= 0f) energyWarningThreshold = 50f;
        if (energyWarningResetThreshold <= 0f) energyWarningResetThreshold = 60f;
        if (energyEmergencyRestThreshold <= 0f) energyEmergencyRestThreshold = 28f;
        if (energyEmergencyRestStopThreshold <= 0f) energyEmergencyRestStopThreshold = 45f;
        if (energyRestCriticalStatFloor <= 0f) energyRestCriticalStatFloor = 24f;
        if (idleEnergyRecoverPerSecond <= 0f) idleEnergyRecoverPerSecond = 3.4f;
        if (movementEnergyDrainPerSecond < 0f) movementEnergyDrainPerSecond = 0f;
        energyRestStartThreshold = Mathf.Clamp(energyRestStartThreshold, 1f, 95f);
        energyRestStopThreshold = Mathf.Clamp(energyRestStopThreshold, energyRestStartThreshold + 1f, 100f);
        energyWarningThreshold = Mathf.Clamp(energyWarningThreshold, 1f, 99f);
        energyWarningResetThreshold = Mathf.Clamp(energyWarningResetThreshold, energyWarningThreshold + 1f, 100f);
        energyEmergencyRestThreshold = Mathf.Clamp(energyEmergencyRestThreshold, 1f, energyRestStartThreshold);
        energyEmergencyRestStopThreshold = Mathf.Clamp(energyEmergencyRestStopThreshold, energyEmergencyRestThreshold + 1f, energyRestStopThreshold);
        energyRestCriticalStatFloor = Mathf.Clamp(energyRestCriticalStatFloor, 1f, Mathf.Min(hungerLowThreshold, waterLowThreshold) - 1f);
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
        // Self-terminating guards: once the scout is dead/won, Update
        // is a no-op so no trigger callback or stale BT tick can flip
        // the state back. The facade's own state is the authority.
        if (fatalHandled)               return;
        if (currentState == State.Win)  return;
        if (currentState == State.Lose) return;

        if (gameManager != null)
        {
            if (gameManager.win)  { currentState = State.Win;  return; }
            if (gameManager.lose) { currentState = State.Lose; return; }
        }

        UpdateStats();
        if (CheckFatalStats()) return;

        if (manualPlayerControl)
        {
            HandleManualPlayerMovement();
            return;
        }

        brain?.Tick(Time.deltaTime);

        if (brainState != null)
        {
            CurrentReason     = brainState.Reason;
            CurrentTargetName = brainState.TargetName;
            DangerDetected    = brainState.DangerDetected;
            ActiveBTPath      = brainState.ActivePath;

            ExitKnown    = brainState.ExitKnown;
            ExitVisible  = brainState.ExitVisible;
            ExitDistance = brainState.ExitDistance;
            ExitDecision = brainState.ExitDecision;

            currentState = MapLabelToState(brainState.StateLabel);
        }
    }

    public void SetManualPlayerControl(bool enabled)
    {
        manualPlayerControl = enabled;
        if (!enabled) return;

        CurrentReason = "Manual control";
        CurrentTargetName = "Player input";
        DangerDetected = false;
        ActiveBTPath = "ManualControl";
        ExitDecision = "Manual mode active";
        currentState = State.Explore;
    }

    private static State MapLabelToState(string label)
    {
        switch (label)
        {
            case "Explore":      return State.Explore;
            case "SearchFood":   return State.SearchFood;
            case "SearchWater":  return State.SearchWater;
            case "RecoverEnergy": return State.RecoverEnergy;
            case "EscapeDanger": return State.EscapeDanger;
            case "GoToShelter":  return State.GoToShelter;
            case "GoToExit":     return State.GoToExit;
            case "HelicopterRescue": return State.HelicopterRescue;
            default:             return State.Idle;
        }
    }

    private void HandleManualPlayerMovement()
    {
        Vector2 input = ReadMovementInput();
        if (input.sqrMagnitude > 1f) input.Normalize();

        float speed = moveSpeed;
        if (gameManager != null)
        {
            if (gameManager.isRaining) speed *= rainSpeedMultiplier;
            if (gameManager.isNight) speed *= nightSpeedMultiplier;
        }
        if (energy < lowEnergyThreshold) speed *= lowEnergySpeedMultiplier;

        Vector2 currentPos = transform.position;
        Vector2 nextPos = currentPos + input * (speed * Time.deltaTime);
        nextPos.x = Mathf.Clamp(nextPos.x, minX, maxX);
        nextPos.y = Mathf.Clamp(nextPos.y, minY, maxY);
        transform.position = nextPos;

        if (perception != null && input.sqrMagnitude > 0.0001f)
        {
            perception.facing = input.normalized;
        }

        bool isMoving = input.sqrMagnitude > 0.0001f;
        bool isRecoveringEnergy = !isMoving && energy < energyWarningResetThreshold;
        CurrentReason = isMoving
            ? "Manual move"
            : (isRecoveringEnergy ? "Manual idle - recovering energy" : "Manual idle");
        CurrentTargetName = "Player input";
        ActiveBTPath = isRecoveringEnergy ? "ManualControl/RecoverEnergy" : "ManualControl";
        ExitKnown = false;
        ExitVisible = false;
        ExitDistance = 0f;
        ExitDecision = "Manual mode active";
        currentState = isRecoveringEnergy ? State.RecoverEnergy : State.Explore;

        ApplyManualModeHudSignals(isRecoveringEnergy);
    }

    /// <summary>
    /// Keeps <see cref="DangerDetected"/>, <see cref="CurrentReason"/>, and <see cref="currentState"/>
    /// aligned with perception while the behaviour tree is not ticking (manual control).
    /// </summary>
    private void ApplyManualModeHudSignals(bool isRecoveringEnergy)
    {
        DangerDetected = false;

        bool hungerCrisis = hunger < hungerLowThreshold;
        bool waterCrisis = water < waterLowThreshold;

        manualThreatScratch.Clear();
        CollectManualThreatsForHud("Wolf");
        CollectManualThreatsForHud("Lion");

        Transform nearestThreat = null;
        float nearestDist = float.MaxValue;
        for (int i = 0; i < manualThreatScratch.Count; i++)
        {
            Transform t = manualThreatScratch[i];
            if (t == null) continue;
            float d = Vector2.Distance(transform.position, t.position);
            if (d < nearestDist)
            {
                nearestDist = d;
                nearestThreat = t;
            }
        }

        bool wolfInDangerRange = false;
        if (nearestThreat != null)
        {
            bool inDangerRing = nearestDist <= dangerRange;
            if (hungerCrisis || waterCrisis)
                wolfInDangerRange = nearestDist <= crisisWolfPanicRange;
            else
                wolfInDangerRange = inDangerRing;
        }

        // Same priority as ScoutBrain: wolf danger + shelter in exit range → shelter (not flee).
        if (wolfInDangerRange
            && !hungerCrisis
            && !waterCrisis
            && TryGetManualEmergencyShelter(out _, out float emShelterDist, out Transform emVisible, out bool emFromMem))
        {
            if (emShelterDist <= exitDetectRange)
            {
                currentState = State.GoToShelter;
                CurrentReason = "Wolf nearby - taking shelter";
                CurrentTargetName = emFromMem ? "Shelter @ memory" : (emVisible != null ? emVisible.name : "Shelter");
                ActiveBTPath = "ManualControl/EmergencyShelter";
                DangerDetected = false;
                return;
            }
        }

        if (wolfInDangerRange && nearestThreat != null)
        {
            currentState = State.EscapeDanger;
            DangerDetected = true;
            int n = manualThreatScratch.Count;
            if (n > 1)
                CurrentReason = "Fleeing from predators";
            else if (nearestThreat.CompareTag("Lion"))
                CurrentReason = "Fleeing from lion";
            else
                CurrentReason = "Fleeing from predator";
            CurrentTargetName = nearestThreat.name;
            ActiveBTPath = "ManualControl/EscapeDanger";
            return;
        }

        if (!isRecoveringEnergy
            && gameManager != null
            && (gameManager.isNight || gameManager.isRaining)
            && !hungerCrisis
            && !waterCrisis
            && TryGetManualEmergencyShelter(out _, out _, out Transform visShelter, out bool fromMem))
        {
            currentState = State.GoToShelter;
            CurrentReason = fromMem ? "Shelter from memory" : "GoToShelter - sensed shelter";
            CurrentTargetName = fromMem ? "Shelter @ memory" : (visShelter != null ? visShelter.name : "Shelter");
            ActiveBTPath = "ManualControl/GoToShelter";
        }
    }

    private void CollectManualThreatsForHud(string tag)
    {
        if (perception == null) return;

        GameObject[] predators;
        try
        {
            predators = GameObject.FindGameObjectsWithTag(tag);
        }
        catch (UnityException)
        {
            return;
        }

        for (int i = 0; i < predators.Length; i++)
        {
            GameObject predator = predators[i];
            if (predator == null || !predator.activeInHierarchy) continue;
            Transform tr = predator.transform;
            if (gameManager != null && gameManager.IsTransformOnHelicopterIndicator(tr)) continue;

            float d = Vector2.Distance(transform.position, tr.position);
            bool closeEnoughToReact = d <= dangerRange;
            bool sensed = perception.CanSense(tr.position);
            bool chasing = ManualPredatorIsChasing(predator) && d <= dangerRange * 1.5f;

            if (sensed || closeEnoughToReact || chasing)
                manualThreatScratch.Add(tr);
        }
    }

    private static bool ManualPredatorIsChasing(GameObject predator)
    {
        WolfAI wolf = predator.GetComponent<WolfAI>();
        if (wolf != null) return wolf.currentState == WolfAI.State.Chase;

        LionAI lion = predator.GetComponent<LionAI>();
        if (lion != null) return lion.currentState == LionAI.State.Chase;

        return false;
    }

    private bool TryGetManualEmergencyShelter(out Vector2 pos, out float dist, out Transform visibleTr, out bool fromMemory)
    {
        pos = Vector2.zero;
        dist = float.PositiveInfinity;
        visibleTr = null;
        fromMemory = false;

        if (perception != null)
        {
            Transform visible = perception.FindNearestDetectableResourceWithTag("Shelter");
            if (visible != null)
            {
                pos = visible.position;
                dist = Vector2.Distance(transform.position, pos);
                visibleTr = visible;
                return true;
            }
        }

        if (memory != null && memory.TryGetNearest(memory.knownShelters, transform.position, out Vector2 remembered))
        {
            pos = remembered;
            dist = Vector2.Distance(transform.position, pos);
            fromMemory = true;
            return true;
        }

        return false;
    }

    private static Vector2 ReadMovementInput()
    {
        Vector2 input = Vector2.zero;

#if ENABLE_LEGACY_INPUT_MANAGER
        input.x = Input.GetAxisRaw("Horizontal");
        input.y = Input.GetAxisRaw("Vertical");
#endif

#if ENABLE_INPUT_SYSTEM
        if (Mathf.Abs(input.x) < 0.01f && Mathf.Abs(input.y) < 0.01f)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) input.x -= 1f;
                if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) input.x += 1f;
                if (kb.downArrowKey.isPressed || kb.sKey.isPressed) input.y -= 1f;
                if (kb.upArrowKey.isPressed || kb.wKey.isPressed) input.y += 1f;
            }
        }
#endif

        return input;
    }

    // ===============================================================
    // STATS + FATAL HANDLING
    // ===============================================================

    private void UpdateStats()
    {
        float speedSinceLastTick = 0f;
        float dt = Time.deltaTime;
        if (dt > 0f)
        {
            speedSinceLastTick = Vector2.Distance(transform.position, lastStatsSamplePosition) / dt;
        }
        lastStatsSamplePosition = transform.position;

        if (gameManager != null && gameManager.IsHelicopterScoutSurvivalPause())
        {
            // Fairness: while helicopter extraction is pending/active, do not
            // drain survival stats. This prevents unavoidable starvation during
            // the rescue-hold phase in manual mode.
            return;
        }

        float hDrain = hungerDrain;
        float wDrain = waterDrain;
        float eDrain = energyDrain;

        if (gameManager != null && gameManager.isRaining)
        {
            wDrain *= rainWaterDrainMultiplier;
            eDrain *= rainEnergyDrainMultiplier;
        }

        float fullSpeed = Mathf.Max(0.01f, moveSpeed);
        float movementFactor = Mathf.Clamp01(speedSinceLastTick / fullSpeed);
        eDrain += Mathf.Max(0f, movementEnergyDrainPerSecond) * movementFactor;

        hunger -= hDrain * dt;
        water  -= wDrain * dt;
        energy -= eDrain * dt;

        bool isIdle = speedSinceLastTick <= Mathf.Max(0f, idleMovementSpeedThreshold);
        if (isIdle)
        {
            energy += Mathf.Max(0f, idleEnergyRecoverPerSecond) * dt;
        }

        if (fixedEnergyLevelEnabled)
        {
            energy = 100f;
        }

        hunger = Mathf.Clamp(hunger, 0f, 100f);
        water  = Mathf.Clamp(water,  0f, 100f);
        energy = Mathf.Clamp(energy, 0f, 100f);

        UpdateScoutWarnings();
    }

    private void UpdateScoutWarnings()
    {
        if (gameManager == null) return;
        if (gameManager.win || gameManager.lose) return;

        if (hunger < 50f)
        {
            if (!warnedLowHunger)
            {
                warnedLowHunger = true;
                gameManager.ShowScoutWarning("Warning: hunger low - find food", new Color(0.99f, 0.78f, 0.3f, 1f));
            }
        }
        else if (warnedLowHunger && hunger > 60f)
        {
            warnedLowHunger = false;
        }

        if (water < 50f)
        {
            if (!warnedLowWater)
            {
                warnedLowWater = true;
                gameManager.ShowScoutWarning("Warning: water low - find water", new Color(0.48f, 0.86f, 1f, 1f));
            }
        }
        else if (warnedLowWater && water > 60f)
        {
            warnedLowWater = false;
        }

        if (energy < energyWarningThreshold)
        {
            if (!warnedLowEnergy)
            {
                warnedLowEnergy = true;
                gameManager.ShowScoutWarning("Warning: energy low - keep idle to recover", new Color(0.77f, 0.96f, 0.45f, 1f));
            }
        }
        else if (warnedLowEnergy && energy > energyWarningResetThreshold)
        {
            warnedLowEnergy = false;
        }

        bool recovering = currentState == State.RecoverEnergy;
        if (recovering)
        {
            if (!warnedRecoveringEnergy)
            {
                warnedRecoveringEnergy = true;
                gameManager.ShowScoutWarning("Recovering energy... keep idle", new Color(0.75f, 0.95f, 0.52f, 1f));
            }
        }
        else
        {
            warnedRecoveringEnergy = false;
        }
    }

    public void SetFixedEnergyLevelEnabled(bool enabled)
    {
        fixedEnergyLevelEnabled = enabled;
        if (fixedEnergyLevelEnabled)
        {
            energy = Mathf.Clamp(100f, 0f, 100f);
        }
    }

    /// <summary>
    /// Returns true if any survival stat hit zero this frame, AND routes
    /// through the one-shot TriggerLose() helper so the UI always fires.
    /// </summary>
    private bool CheckFatalStats()
    {
        if (hunger <= 0f) { TriggerLose("Starved");    return true; }
        if (water  <= 0f) { TriggerLose("Dehydrated"); return true; }
        if (energy <= 0f) { TriggerLose("Exhausted");  return true; }
        return false;
    }

    /// <summary>
    /// Central lose entry-point. Guaranteed one-shot.
    /// Must not set local "lost" presentation until <see cref="GameManager.LoseGame"/>
    /// actually applies — otherwise <c>currentState == Lose</c> with no game-over UI.
    /// </summary>
    public void TriggerLose(string reason)
    {
        if (fatalHandled) return;
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager == null)
        {
            Debug.LogWarning("ScoutAI.TriggerLose: no GameManager found, UI cannot be shown. Reason: " + reason);
            return;
        }

        if (gameManager.win || gameManager.lose) return;

        gameManager.LoseGame(reason);

        if (!gameManager.lose) return;

        fatalHandled = true;

        currentState      = State.Lose;
        CurrentReason     = reason;
        CurrentTargetName = "-";
        DangerDetected    = false;
    }

    public void DebugAIDecision(string category, string message, bool force = false, string btPathSoFar = null, string reasonOverride = null)
    {
        if (!enableAIDebugLogs) return;
        if (!force && Time.time < nextAIDebugLogTime) return;
        nextAIDebugLogTime = Time.time + Mathf.Max(0.05f, aiDebugLogInterval);

        string path   = !string.IsNullOrEmpty(btPathSoFar) ? btPathSoFar : ActiveBTPath;
        string reason = reasonOverride ?? CurrentReason;

        string line =
            "[ScoutAI][" + category + "] " + message +
            " | state=" + currentState +
            " hunger=" + hunger.ToString("F1") +
            " water=" + water.ToString("F1") +
            " energy=" + energy.ToString("F1") +
            " reason='" + reason + "'" +
            " path='" + path + "'";
        Debug.Log(line, this);
        if (enableAIDebugFileLog && aiFileLoggerReady)
        {
            string stamped = DateTime.Now.ToString("HH:mm:ss.fff") + " " + line;
            AIDebugFileLogger.Log(stamped);
        }
    }

    private void SetupAIDebugFileLog()
    {
        if (!enableAIDebugFileLog) return;
        AIDebugFileLogger.Initialize("scout_ai");
        aiFileLoggerReady = !string.IsNullOrEmpty(AIDebugFileLogger.LogPath);
        if (aiFileLoggerReady)
        {
            Debug.Log("[ScoutAI] AI debug file: " + AIDebugFileLogger.LogPath, this);
            AIDebugFileLogger.Log(DateTime.Now.ToString("HH:mm:ss.fff") + " [ScoutAI] Session start");
        }
    }

    // ===============================================================
    // TRIGGERS
    // ===============================================================

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (fatalHandled || currentState == State.Lose || currentState == State.Win) return;

        if (other.CompareTag("Shelter"))
        {
            bool firstShelterOverlap = shelterTriggerOverlapCount == 0;
            shelterTriggerOverlapCount++;
            if (firstShelterOverlap)
            {
                if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
                if (gameManager != null) gameManager.PlayShelterEnterSfx();
            }
            if (memory != null) memory.RememberShelter(other.transform.position);
        }
        else if (other.CompareTag("Exit"))
        {
            if (memory != null) memory.RememberExit(other.transform.position);

            // Reaching the Exit physically IS the success condition for
            // this survival sim. The old stats gate ("only win if
            // hunger/water/energy all > 50") caused the unfair
            // "GAME OVER - Starved" outcome where the scout collapsed on
            // top of the exit tile because a lower-priority branch had
            // already decided the exit was not allowed.
            //
            // The BT decides WHEN to approach the exit (that is where
            // the stats-based judgement belongs). Once the agent is
            // actually on the trigger, it wins.
            currentState  = State.Win;
            fatalHandled  = true;
            CurrentReason = "Escaped the forest!";
            if (gameManager != null) gameManager.WinGame("Escaped the forest!");
        }
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        if (fatalHandled || currentState == State.Lose || currentState == State.Win) return;

        if (other.CompareTag("Shelter"))
        {
            energy += 10f * Time.deltaTime;
            energy  = Mathf.Clamp(energy, 0f, 100f);
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (fatalHandled || currentState == State.Lose || currentState == State.Win) return;

        if (other.CompareTag("Shelter"))
            shelterTriggerOverlapCount = Mathf.Max(0, shelterTriggerOverlapCount - 1);
    }

    // ===============================================================
    // GIZMOS
    // ===============================================================

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, dangerRange);

        Gizmos.color = new Color(1f, 0.3f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, criticalDangerRange);

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, exitDetectRange);

        // Lifeline exit range: while starving/thirsty, the scout grabs
        // the exit if it is inside this smaller ring even without safe
        // stats. Drawn in orange so it is visibly distinct from the
        // normal exitDetectRange green ring.
        Gizmos.color = new Color(1f, 0.6f, 0.2f);
        Gizmos.DrawWireSphere(transform.position, exitLifelineRange);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, exploreRadius);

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

    private void OnValidate()
    {
        // Keep threshold ordering valid while tuning in Inspector.
        hungerLowThreshold  = Mathf.Clamp(hungerLowThreshold, 5f, 95f);
        waterLowThreshold   = Mathf.Clamp(waterLowThreshold, 5f, 95f);
        hungerSeekThreshold = Mathf.Clamp(hungerSeekThreshold, hungerLowThreshold + 1f, 100f);
        waterSeekThreshold  = Mathf.Clamp(waterSeekThreshold,  waterLowThreshold + 1f, 100f);
        statsSafeThreshold  = Mathf.Clamp(statsSafeThreshold, 15f, 95f);

        if (exitEmergencyProbeRange < 0f) exitEmergencyProbeRange = 0f;
        if (resourceSeekProbeRange < 0f) resourceSeekProbeRange = 0f;
        if (resourceEmergencyProbeRange < 0f) resourceEmergencyProbeRange = 0f;
        if (crisisWolfPanicRange < 0f) crisisWolfPanicRange = 0f;
        if (searchSampleCount < 4) searchSampleCount = 4;
        if (edgeAvoidanceMargin < 0f) edgeAvoidanceMargin = 0f;
        if (searchEdgePenaltyDistance < 0.1f) searchEdgePenaltyDistance = 0.1f;
        if (resourceCommitSeconds < 0.1f) resourceCommitSeconds = 0.1f;
        if (movementEnergyDrainPerSecond < 0f) movementEnergyDrainPerSecond = 0f;
        if (idleEnergyRecoverPerSecond < 0f) idleEnergyRecoverPerSecond = 0f;
        energyRestStartThreshold = Mathf.Clamp(energyRestStartThreshold, 1f, 95f);
        energyRestStopThreshold = Mathf.Clamp(energyRestStopThreshold, energyRestStartThreshold + 1f, 100f);
        energyWarningThreshold = Mathf.Clamp(energyWarningThreshold, 1f, 99f);
        energyWarningResetThreshold = Mathf.Clamp(energyWarningResetThreshold, energyWarningThreshold + 1f, 100f);
        energyEmergencyRestThreshold = Mathf.Clamp(energyEmergencyRestThreshold, 1f, energyRestStartThreshold);
        energyEmergencyRestStopThreshold = Mathf.Clamp(energyEmergencyRestStopThreshold, energyEmergencyRestThreshold + 1f, energyRestStopThreshold);
        energyRestCriticalStatFloor = Mathf.Clamp(energyRestCriticalStatFloor, 1f, Mathf.Min(hungerLowThreshold, waterLowThreshold) - 1f);
    }
}

/// <summary>
/// Lightweight file logger for AI debugging.
/// Writes one line per event and keeps path deterministic in Editor.
/// </summary>
internal static class AIDebugFileLogger
{
    private static string logPath;
    private static bool initialized;

    public static string LogPath => logPath;

    public static void Initialize(string fileNamePrefix = "scout_ai")
    {
        if (initialized) return;

        try
        {
            string rootDir;
#if UNITY_EDITOR
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            rootDir = Path.Combine(projectRoot, "AI_DebugLogs");
#else
            rootDir = Path.Combine(Application.persistentDataPath, "AI_DebugLogs");
#endif
            Directory.CreateDirectory(rootDir);

            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            string fileName = fileNamePrefix + "_" + stamp + ".log";
            logPath = Path.Combine(rootDir, fileName);

            File.AppendAllText(logPath,
                "=== Lost Boy Scout Adventure AI Debug Session ===" + Environment.NewLine +
                "Started: " + DateTime.Now.ToString("u") + Environment.NewLine +
                "Unity TimeScale: " + Time.timeScale.ToString("F2") + Environment.NewLine +
                "===============================================" + Environment.NewLine);

            initialized = true;
            Debug.Log("[AIDebugFileLogger] Writing to: " + logPath);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[AIDebugFileLogger] Failed to initialize: " + ex.Message);
        }
    }

    public static void Log(string line)
    {
        if (!initialized || string.IsNullOrEmpty(logPath)) return;
        try
        {
            File.AppendAllText(logPath, line + Environment.NewLine);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[AIDebugFileLogger] Write failed: " + ex.Message);
        }
    }
}
