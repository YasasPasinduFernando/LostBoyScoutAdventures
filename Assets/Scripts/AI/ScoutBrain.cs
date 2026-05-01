using System.Collections.Generic;
using UnityEngine;

namespace LostBoyScout.AI
{
    /// <summary>
    /// Tuning values passed from the ScoutAI facade into ScoutBrain.
    /// Mirrors the Inspector fields on ScoutAI 1:1 so tuning continues
    /// to happen in the Unity Inspector while the brain stays pure C#.
    /// </summary>
    public class ScoutConfig
    {
        public float hungerLowThreshold = 40f;
        public float waterLowThreshold  = 40f;
        public float statsSafeThreshold = 50f;
        public float crisisWolfPanicRange = 3.2f;

        /// <summary>
        /// PROACTIVE food-seek threshold. As soon as hunger drops below
        /// this, the scout will interrupt wander/shelter to go eat
        /// visible or remembered food -- without yet being in crisis.
        /// Default 70 means the scout starts thinking about food at 70%
        /// hunger instead of waiting until 40%. Tune up if the scout
        /// should be more opportunistic, down if it should ignore food
        /// until crisis.
        /// </summary>
        public float hungerSeekThreshold = 70f;
        /// <summary>Proactive water-seek threshold. See hungerSeekThreshold.</summary>
        public float waterSeekThreshold  = 70f;

        /// <summary>Scout pursues resources while fleeing when a stat drops below this (higher = more eager).</summary>
        public float fleeResourceBiasThreshold = 70f;
        /// <summary>Flee candidates within this radius of a known resource get a score bonus.</summary>
        public float fleeResourceBiasRadius    = 4f;
        /// <summary>Strength of the food/water bonus. Tune up if the scout still ignores nearby food while fleeing.</summary>
        public float fleeResourceBiasStrength  = 4f;

        public float moveSpeed               = 3f;
        public float arriveDistance          = 0.2f;
        public float rainSpeedMultiplier     = 0.75f;
        public float nightSpeedMultiplier    = 0.9f;
        public float lowEnergyThreshold      = 30f;
        public float lowEnergySpeedMultiplier = 0.7f;
        public float energyRestStartThreshold = 50f;
        public float energyRestStopThreshold  = 75f;
        public float energyEmergencyRestThreshold = 28f;
        public float energyEmergencyRestStopThreshold = 45f;
        public float energyRestCriticalStatFloor = 24f;

        public float dangerRange         = 4f;
        public float criticalDangerRange = 2f;
        public float fleeDistance        = 5f;
        public float separationDistance  = 0.6f;
        public float separationStrength  = 3f;
        public float fleeRetargetMinInterval = 0.35f;
        public float fleeRetargetWolfMove    = 1.25f;
        public float fleeArrivedSlack        = 1.75f;

        public float exitDetectRange    = 8f;
        /// <summary>
        /// When stats are safe, allow committing to a known/sensed exit
        /// from farther than immediate detect range. Helps avoid cases
        /// where the scout keeps exploring despite a nearby obvious exit.
        /// </summary>
        public float exitCommitRangeWhenSafe = 18f;
        /// <summary>
        /// In an active survival crisis, if no exit is currently visible
        /// or remembered, scout may globally probe the nearest Exit and
        /// treat it as a lifeline target when it is within this range.
        /// This prevents endless crisis-wander loops when wolf is absent.
        /// </summary>
        public float exitEmergencyProbeRange = 18f;
        /// <summary>Seek-mode global nearest Food/Water probe cap (peckish, not yet crisis).</summary>
        public float resourceSeekProbeRange = 36f;
        /// <summary>Crisis-mode cap; actual probe uses max(this, world diagonal) so any on-map pickup is reachable.</summary>
        public float resourceEmergencyProbeRange = 28f;

        /// <summary>
        /// When the scout is in a hunger/water crisis, the exit is
        /// accepted as a "lifeline" if it is at most this close, even if
        /// stats are too low to be considered safe. This stops the
        /// starving-on-the-exit-tile bug: once the exit is within
        /// lifelineRange, the BT prefers the guaranteed win over the
        /// probabilistic "find food before dying" gamble.
        /// </summary>
        public float exitLifelineRange  = 6f;

        public float exploreRadius      = 5f;
        public float exploreChangeTime  = 3f;
        public float crisisExploreChangeTime = 2f;
        public int   searchSampleCount  = 16;
        public float edgeAvoidanceMargin = 1.25f;
        public float searchEdgePenaltyDistance = 2f;
        public float resourceCommitSeconds = 1.4f;

        public float stuckRepickSeconds = 1.5f;

        public float minX, maxX, minY, maxY;
    }

    /// <summary>
    /// Values the brain publishes back to the facade every frame. The
    /// facade mirrors these onto its public fields so the debug panel
    /// and visual controllers keep working without any changes.
    /// </summary>
    public class ScoutBrainState
    {
        public string  ActivePath        = "";
        public string  Reason            = "";
        public string  TargetName        = "-";
        public bool    DangerDetected;

        // One of Idle, Explore, SearchFood, SearchWater, EscapeDanger,
        // GoToShelter, GoToExit, HelicopterRescue. Drives the old enum on ScoutAI.
        public string  StateLabel = "Idle";

        public Vector2 Facing = Vector2.right;

        // ---- Exit diagnostics (shown in the debug panel) --------------
        // These make "why did the scout not take the obvious exit?"
        // answerable without setting breakpoints.
        public bool    ExitKnown;       // we have an exit target (visible OR remembered)
        public bool    ExitVisible;     // we can actually see it right now
        public float   ExitDistance;    // distance to that target (0 = none)
        public string  ExitDecision = "No exit known";
    }

    /// <summary>
    /// ScoutBrain - Behaviour Tree driving the Scout.
    ///
    /// Tree (priority Selector):
    ///
    ///   Selector Root
    ///     Sequence "CriticalDanger"
    ///         WolfInCriticalRange -&gt; RecordDanger -&gt; FleeSticky
    ///     Sequence "HelicopterRescue"
    ///         HelicopterRescueCommitted (AI only) -&gt; Move/hold for extraction
    ///     Sequence "GoToExit"
    ///         ShouldGoToExit (smart: stats-safe OR lifeline) -&gt; MoveToExit
    ///     Sequence "Danger"
    ///         WolfInDangerRange -&gt; RecordDanger -&gt; FleeSticky
    ///     Sequence "HungerCrisis"  (hunger &lt; hungerLowThreshold, default 40)
    ///         Selector[ VisibleFood, MemoryFood, EmergencyGlobalFood, CrisisWander ]
    ///     Sequence "WaterCrisis"   (water &lt; waterLowThreshold, default 40)
    ///         Selector[ VisibleWater, MemoryWater, EmergencyGlobalWater, CrisisWander ]
    ///     Sequence "HungerSeek"    (hunger &lt; hungerSeekThreshold, default 70)
    ///         Selector[ VisibleFood, MemoryFood, SeekEmergencyFood, SeekExplore ]
    ///     Sequence "WaterSeek"     (water &lt; waterSeekThreshold, default 70)
    ///         Selector[ VisibleWater, MemoryWater, SeekEmergencyWater, SeekExplore ]
    ///     Sequence "Shelter"
    ///         NightOrRain -&gt; NOT HungerCrisis -&gt; NOT WaterCrisis
    ///                     -&gt; Selector[ VisibleShelter, MemoryShelter ]
    ///     Action   "Wander"  (default)
    ///
    /// Behaviour preserved from the old FSM, plus fixes:
    ///   * FleeSticky -- flee target is cached and only re-picked when the
    ///     cooldown expires, the wolf moves a lot, or we reach it. Kills
    ///     the "blinking in place" bug when danger/flee ranges are large.
    ///   * MemoryMoveWithForgetOnArrival -- when a memory-based resource
    ///     target is reached without a pickup firing, forget that point so
    ///     the scout never walks back to a ghost spot.
    ///   * CrisisWander -- during a hunger/water crisis, if nothing is
    ///     seen or remembered, keep exploring instead of falling through
    ///     to shelter (which used to mean "sit safely and starve").
    ///   * Stuck detection -- if the scout hasn't moved for 1.5s while
    ///     it has a target, re-pick the wander target and nudge.
    /// </summary>
    public class ScoutBrain
    {
        private readonly ScoutConfig      cfg;
        private readonly ScoutBrainState  state;
        private readonly Transform        selfTr;
        private readonly ScoutMemory      memory;
        private readonly ScoutPerception  perception;
        private readonly SteeringAgent    steering;
        private readonly BehaviorTree     tree;

        private ScoutAI     owner;
        private GameManager gameManager;

        // Wander
        private Vector2 wanderTarget;
        private float   wanderTimer;

        // FleeSticky
        private bool    fleeCacheValid;
        private Vector2 cachedFleeTarget;
        private float   fleeRetargetCooldown;
        private Vector2 fleeCachedFromWolfPos;
        private bool    energyRestActive;

        // Tracks predator transforms (wolf/lion) for flee decisions.
        private Transform lastWolfTr;
        private readonly List<Transform> activeThreats = new List<Transform>();

        // Memory-based active target position (if any).
        private Vector2? activeMemoryTarget;
        private Transform activeLiveTarget;
        private string activeResourceTag;
        private float activeResourceCommitUntil;

        private Vector2 lastFailedSearchTarget;
        private bool hasFailedSearchTarget;

        public ScoutBrainState State => state;
        public BehaviorTree    Tree  => tree;

        public ScoutBrain(ScoutAI owner,
                          Transform self,
                          ScoutConfig config,
                          ScoutBrainState state,
                          ScoutMemory memory,
                          ScoutPerception perception)
        {
            this.owner      = owner;
            this.cfg        = config;
            this.state      = state;
            this.selfTr     = self;
            this.memory     = memory;
            this.perception = perception;

            this.steering = new SteeringAgent(
                self,
                config.minX, config.maxX, config.minY, config.maxY,
                arriveRing:     1f,
                stuckThreshold: 0.15f);

            PickWanderTarget(fastRepick: false);
            this.tree = new BehaviorTree(BuildRoot());
        }

        public void SetGameManager(GameManager gm) { gameManager = gm; }

        private void DebugDecision(string category, string msg, bool force = false)
        {
            if (owner != null)
                owner.DebugAIDecision(category, msg, force, tree != null ? tree.TickPathSoFar : null, state.Reason);
        }

        // -----------------------------------------------------------------
        // PER-FRAME DRIVER
        // -----------------------------------------------------------------

        public void Tick(float dt)
        {
            steering.SampleStuck(dt);
            RecordVisibleResourcesToMemory();

            // Refresh exit diagnostics even if the GoToExit branch does
            // not run this tick - useful for the debug panel.
            RefreshExitDiagnostics();

            tree.Tick();

            state.ActivePath = tree.LastActivePath;
            state.Facing     = steering.LastFacing;
            if (perception != null) perception.facing = steering.LastFacing;
        }

        /// <summary>
        /// Always keeps <see cref="ScoutBrainState.ExitKnown"/>,
        /// <see cref="ScoutBrainState.ExitVisible"/> and
        /// <see cref="ScoutBrainState.ExitDistance"/> up to date so the
        /// debug panel can show exit info even when the GoToExit branch
        /// is not currently the active branch.
        ///
        /// <see cref="ScoutBrainState.ExitDecision"/> is overwritten
        /// inside <see cref="CondShouldGoToExit"/> when that condition
        /// runs this frame; otherwise the last diagnosis stays.
        /// </summary>
        private void RefreshExitDiagnostics()
        {
            GetExitTarget(out _, out float d, out Transform visEx, out bool fromMem);
            state.ExitKnown    = visEx != null || fromMem;
            state.ExitVisible  = visEx != null;
            state.ExitDistance = state.ExitKnown ? d : 0f;
        }

        /// <summary>
        /// Any resource the scout currently sees is written into memory.
        /// This is where learning happens - after this frame, the scout
        /// can return to the spot even if it walks out of view.
        /// </summary>
        private void RecordVisibleResourcesToMemory()
        {
            if (perception == null || memory == null) return;

            // Use the detectable set (vision OR smell) so resources the
            // scout walks past in night/rain are still committed to
            // memory. Without this, a night+rain playthrough can see
            // the scout brush past food within 3u and never remember it.
            foreach (var t in perception.GetAllDetectableFoodSources())
            {
                if (t != null && IsTargetSafe(t.position))
                    memory.RememberFood(t.position);
            }

            foreach (var t in perception.GetAllDetectableWaterSources())
            {
                if (t != null && IsTargetSafe(t.position))
                    memory.RememberWater(t.position);
            }

            foreach (var t in perception.GetAllDetectableResourcesWithTag("Shelter"))
                memory.RememberShelter(t.position);

            foreach (var t in perception.GetAllDetectableResourcesWithTag("Exit"))
                memory.RememberExit(t.position);
        }

        // -----------------------------------------------------------------
        // MOVEMENT SPEED (weather + fatigue)
        // -----------------------------------------------------------------

        private float EffectiveSpeed()
        {
            float s = cfg.moveSpeed;
            if (gameManager != null)
            {
                if (gameManager.isRaining) s *= cfg.rainSpeedMultiplier;
                if (gameManager.isNight)   s *= cfg.nightSpeedMultiplier;
            }
            if (owner != null && owner.energy < cfg.lowEnergyThreshold)
                s *= cfg.lowEnergySpeedMultiplier;
            return s;
        }

        // -----------------------------------------------------------------
        // TREE CONSTRUCTION
        // -----------------------------------------------------------------

        private BTNode BuildRoot()
        {
            // ---- Critical danger: wolf VERY close ----
            BTNode criticalSeq = new Sequence(
                "CriticalDanger",
                new ConditionLeaf("WolfInCriticalRange", CondWolfInCriticalRange),
                new ActionLeaf   ("RecordDanger",        ActRecordDanger),
                new ActionLeaf   ("FleeSticky",          ActFleeSticky));

            BTNode helicopterCommittedSeq = new Sequence(
                "HelicopterRescue",
                new ConditionLeaf("HelicopterRescueCommitted", CondHelicopterRescueCommittedForAi),
                new ActionLeaf   ("HelicopterPickupNav", ActHelicopterPickupNavigation));

            // ---- GoToExit: single smart condition handles both the
            // "exit is in range and stats are safe" (normal) case AND
            // the "exit is the fastest survival plan" (lifeline) case.
            // See CondShouldGoToExit for the rule set.
            BTNode exitSeq = new Sequence(
                "GoToExit",
                new ConditionLeaf("ShouldGoToExit", CondShouldGoToExit),
                new ActionLeaf   ("MoveToExit",     ActMoveToExit));

            // ---- When wolf is near and shelter is close, prioritize shelter ----
            BTNode dangerShelterEscapeSeq = new Sequence(
                "DangerShelterEscape",
                new ConditionLeaf("WolfInDangerRange", CondWolfInDangerRange),
                new ConditionLeaf("ShelterInEmergencyRange", CondShelterInEmergencyRange),
                new ActionLeaf("MoveToEmergencyShelter", ActMoveToEmergencyShelter));

            // ---- Normal danger: wolf in dangerRange ----
            BTNode dangerSeq = new Sequence(
                "Danger",
                new ConditionLeaf("WolfInDangerRange", CondWolfInDangerRange),
                new ActionLeaf   ("RecordDanger",      ActRecordDanger),
                new ActionLeaf   ("FleeSticky",        ActFleeSticky));

            // ---- Hunger crisis (hunger < hungerLowThreshold, default 40) ----
            // Full aggression: try visible, then memory, then
            // crisis-wander so the scout actively explores for food
            // under starvation pressure.
            BTNode hungerCrisisSeq = new Sequence(
                "HungerCrisis",
                new ConditionLeaf("HungerCrisis", CondHungerCrisis),
                new Selector(
                    "HungerCrisisPath",
                    new ActionLeaf("MoveToVisibleFood", () => ActMoveToVisibleTag("Food", "SearchFood")),
                    new ActionLeaf("MoveToMemoryFood",  () => ActMoveToMemoryList(memory.knownFood, "SearchFood", isFood: true)),
                    new ActionLeaf("EmergencyProbeFood", () => ActMoveToEmergencyGlobalTag("Food", "SearchFood", fullMap: true)),
                    new ActionLeaf("CrisisWander-F",    () => ActCrisisWander("Hunger low - searching for food"))));

            // ---- Water crisis (water < waterLowThreshold, default 40) ----
            BTNode waterCrisisSeq = new Sequence(
                "WaterCrisis",
                new ConditionLeaf("WaterCrisis", CondWaterCrisis),
                new Selector(
                    "WaterCrisisPath",
                    new ActionLeaf("MoveToVisibleWater", () => ActMoveToVisibleTag("Water", "SearchWater")),
                    new ActionLeaf("MoveToMemoryWater",  () => ActMoveToMemoryList(memory.knownWater, "SearchWater", isFood: false)),
                    new ActionLeaf("EmergencyProbeWater", () => ActMoveToEmergencyGlobalTag("Water", "SearchWater", fullMap: true)),
                    new ActionLeaf("CrisisWander-W",     () => ActCrisisWander("Water low - searching for water"))));

            // ---- Proactive HUNGER SEEK (hunger < hungerSeekThreshold, default 70) ----
            // Opportunistic: go to food if we can detect it or remember
            // it. When nothing is known we ACTIVELY EXPLORE instead of
            // falling through to Shelter - otherwise night+rain traps
            // the scout in shelter while hunger keeps draining.
            BTNode hungerSeekSeq = new Sequence(
                "HungerSeek",
                new ConditionLeaf("HungerSeek", CondHungerSeek),
                new Selector(
                    "HungerSeekPath",
                    new ActionLeaf("SeekVisibleFood", () => ActMoveToVisibleTag("Food", "SearchFood")),
                    new ActionLeaf("SeekMemoryFood",  () => ActMoveToMemoryList(memory.knownFood, "SearchFood", isFood: true)),
                    new ActionLeaf("SeekEmergencyFood", () => ActMoveToEmergencyGlobalTag("Food", "SearchFood", fullMap: false)),
                    new ActionLeaf("SeekExplore-F",   () => ActCrisisWander("Hunger low - searching for food"))));

            // ---- Proactive WATER SEEK (water < waterSeekThreshold, default 70) ----
            BTNode waterSeekSeq = new Sequence(
                "WaterSeek",
                new ConditionLeaf("WaterSeek", CondWaterSeek),
                new Selector(
                    "WaterSeekPath",
                    new ActionLeaf("SeekVisibleWater", () => ActMoveToVisibleTag("Water", "SearchWater")),
                    new ActionLeaf("SeekMemoryWater",  () => ActMoveToMemoryList(memory.knownWater, "SearchWater", isFood: false)),
                    new ActionLeaf("SeekEmergencyWater", () => ActMoveToEmergencyGlobalTag("Water", "SearchWater", fullMap: false)),
                    new ActionLeaf("SeekExplore-W",    () => ActCrisisWander("Water low - searching for water"))));

            BTNode recoverEnergySeq = new Sequence(
                "RecoverEnergy",
                new ConditionLeaf("NeedEnergyRecovery", CondNeedEnergyRecovery),
                new ActionLeaf("WaitRecoverEnergy", ActRecoverEnergy));

            // ---- Shelter (only if not in a survival crisis) ----
            BTNode shelterSeq = new Sequence(
                "Shelter",
                new ConditionLeaf("NightOrRain", CondNightOrRain),
                new Inverter(new ConditionLeaf("HungerCrisis", CondHungerCrisis)),
                new Inverter(new ConditionLeaf("WaterCrisis",  CondWaterCrisis)),
                new Selector(
                    "ShelterPath",
                    new ActionLeaf("MoveToVisibleShelter", () => ActMoveToVisibleTag("Shelter", "GoToShelter")),
                    new ActionLeaf("MoveToMemoryShelter",  () => ActMoveToMemoryShelter())));

            // ---- Default wander ----
            BTNode wanderAct = new ActionLeaf("Wander", ActWander);

            // Priority order:
            //   1. CriticalDanger  - wolf in kill range
            //   2. GoToExit        - keep normal win path available even when rescue is on
            //   3. HelicopterRescue - RNG committed: pickup / hold
            //   4. DangerShelterEscape - wolf near + shelter in range
            //   5. Danger          - medium wolf range
            //   6. HungerCrisis    - starving, full aggression
            //   7. WaterCrisis     - dehydrated, full aggression
            //   8. RecoverEnergy   - low-energy brief recovery stop
            //   9. HungerSeek      - proactive eating (opportunistic)
            //   10. WaterSeek      - proactive drinking (opportunistic)
            //   11. Shelter        - night/rain comfort (not during crisis)
            //   12. Wander         - default
            //
            // Both crises rank above both seeks so e.g. a water crisis
            // preempts a hunger seek. Both seeks rank above shelter so
            // the scout fills up BEFORE hiding from rain, which is
            // what matches real survival priorities.
            return new Selector(
                "Root",
                criticalSeq, exitSeq, helicopterCommittedSeq, dangerShelterEscapeSeq, dangerSeq,
                hungerCrisisSeq, waterCrisisSeq,
                recoverEnergySeq,
                hungerSeekSeq,   waterSeekSeq,
                shelterSeq,
                wanderAct);
        }

        // -----------------------------------------------------------------
        // CONDITIONS
        // -----------------------------------------------------------------

        private bool CondWolfInCriticalRange()
        {
            Transform w = NearestSensedThreat(out float dist);
            if (w == null) return false;
            lastWolfTr          = w;
            state.DangerDetected = dist <= cfg.dangerRange;
            return dist <= cfg.criticalDangerRange;
        }

        private bool CondWolfInDangerRange()
        {
            Transform w = NearestSensedThreat(out float dist);
            if (w == null) { state.DangerDetected = false; return false; }
            lastWolfTr           = w;
            state.DangerDetected = dist <= cfg.dangerRange;

            // Survival-risk bypass: when the scout is starving or
            // dehydrated, a distant wolf is the lesser threat compared
            // to certain death from hunger/thirst. In that case the
            // normal Danger branch is skipped entirely -- only the
            // CriticalDanger branch (close-range) can still pre-empt
            // food/water seeking. This is what stops the
            // "scout ignores food to flee a far-away wolf, then dies
            // of hunger" failure mode the player observed.
            // In crisis we still suppress long-range fear, but we do NOT
            // ignore a near wolf entirely. This "panic ring" keeps the
            // scout from calmly walking into the wolf while starving.
            if (CondHungerCrisis() || CondWaterCrisis())
                return dist <= cfg.crisisWolfPanicRange;

            return state.DangerDetected;
        }

        private Transform NearestSensedWolf(out float dist)
        {
            return NearestSensedThreat(out dist);
        }

        private Transform NearestSensedThreat(out float dist)
        {
            dist = Mathf.Infinity;
            activeThreats.Clear();
            if (perception == null) return null;

            AddThreatsWithTag("Wolf");
            AddThreatsWithTag("Lion");

            Transform best = null;
            for (int i = activeThreats.Count - 1; i >= 0; i--)
            {
                Transform threat = activeThreats[i];
                if (threat == null)
                {
                    activeThreats.RemoveAt(i);
                    continue;
                }

                float d = Vector2.Distance(selfTr.position, threat.position);
                if (d < dist)
                {
                    dist = d;
                    best = threat;
                }
            }

            return best;
        }

        private void AddThreatsWithTag(string tag)
        {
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

                float d = Vector2.Distance(selfTr.position, tr.position);
                bool closeEnoughToReact = d <= cfg.dangerRange;
                bool sensed = perception.CanSense(tr.position);
                bool chasingScout = IsPredatorChasingScout(predator) && d <= cfg.dangerRange * 1.5f;

                if (sensed || closeEnoughToReact || chasingScout)
                {
                    activeThreats.Add(tr);
                }
            }
        }

        private static bool IsPredatorChasingScout(GameObject predator)
        {
            global::WolfAI wolf = predator.GetComponent<global::WolfAI>();
            if (wolf != null) return wolf.currentState == global::WolfAI.State.Chase;

            global::LionAI lion = predator.GetComponent<global::LionAI>();
            if (lion != null) return lion.currentState == global::LionAI.State.Chase;

            return false;
        }

        private bool CondExitInRange()
        {
            GetExitTarget(out Vector2 _, out float d, out _, out _);
            return d <= cfg.exitDetectRange;
        }

        private bool CondStatsSafe()
        {
            if (owner == null) return false;
            return owner.hunger > cfg.statsSafeThreshold
                && owner.water  > cfg.statsSafeThreshold
                && owner.energy > cfg.statsSafeThreshold;
        }

        /// <summary>
        /// Exit is allowed only when survival is stable and danger is low.
        /// This prevents "run to exit while starving/thirsty" behaviour.
        /// </summary>
        private bool CondShouldGoToExit()
        {
            GetExitTarget(out Vector2 _, out float exitDist, out Transform visEx, out bool fromMem);

            state.ExitKnown    = visEx != null || fromMem;
            state.ExitVisible  = visEx != null;
            state.ExitDistance = state.ExitKnown ? exitDist : 0f;

            if (!state.ExitKnown)
            {
                state.ExitDecision = "No exit known";
                return false;
            }

            bool statsSafe = CondStatsSafe();
            float commitRange = statsSafe
                ? Mathf.Max(cfg.exitDetectRange, cfg.exitCommitRangeWhenSafe)
                : cfg.exitDetectRange;
            if (exitDist > commitRange)
            {
                state.ExitDecision = "Exit too far (" + exitDist.ToString("F1") + "u > " + commitRange.ToString("F1") + "u)";
                return false;
            }

            bool hungerCrisis = CondHungerCrisis();
            bool waterCrisis  = CondWaterCrisis();
            if (IsWolfDangerActive())
            {
                state.ExitDecision = "Exit ignored - wolf danger nearby";
                return false;
            }

            if (hungerCrisis || waterCrisis)
            {
                // Lifeline rule: in crisis, if the exit is close enough,
                // take the guaranteed survival path instead of gambling
                // on finding another pickup in time.
                if (exitDist <= cfg.exitLifelineRange)
                {
                    state.ExitDecision = "LIFELINE: crisis + close exit";
                    return true;
                }

                // Secondary lifeline: if there are no currently detectable
                // and no remembered resources for the active crisis type,
                // allow taking the exit within normal detect range.
                if (hungerCrisis)
                {
                    if (!HasReachableResourceRoute("Food"))
                    {
                        state.ExitDecision = "LIFELINE: hunger crisis + no food routes";
                        return true;
                    }
                }

                if (waterCrisis)
                {
                    if (!HasReachableResourceRoute("Water"))
                    {
                        state.ExitDecision = "LIFELINE: water crisis + no water routes";
                        return true;
                    }
                }

                state.ExitDecision = hungerCrisis
                    ? "Exit ignored - hunger crisis and resources still reachable"
                    : "Exit ignored - water crisis and resources still reachable";
                return false;
            }

            if (!statsSafe)
            {
                state.ExitDecision = "Exit ignored - stats not safe";
                return false;
            }

            state.ExitDecision = "Moving to exit - stats safe";
            return true;
        }

        private float WorldBoundsDiagonal()
        {
            float w = Mathf.Max(0.001f, cfg.maxX - cfg.minX);
            float h = Mathf.Max(0.001f, cfg.maxY - cfg.minY);
            return Mathf.Sqrt(w * w + h * h);
        }

        private bool CondHungerCrisis() { return owner != null && owner.hunger < cfg.hungerLowThreshold; }
        private bool CondWaterCrisis()  { return owner != null && owner.water  < cfg.waterLowThreshold;  }
        private bool CondHungerSeek()   { return owner != null && owner.hunger < cfg.hungerSeekThreshold; }
        private bool CondWaterSeek()    { return owner != null && owner.water  < cfg.waterSeekThreshold;  }
        private bool CondNeedEnergyRecovery()
        {
            if (owner == null) return false;
            if (IsWolfDangerActive())
            {
                energyRestActive = false;
                return false;
            }

            float start = Mathf.Clamp(cfg.energyRestStartThreshold, 1f, 95f);
            float stop = Mathf.Clamp(cfg.energyRestStopThreshold, start + 1f, 100f);
            float emergencyStart = Mathf.Clamp(cfg.energyEmergencyRestThreshold, 1f, start);
            float emergencyStop = Mathf.Clamp(cfg.energyEmergencyRestStopThreshold, emergencyStart + 1f, stop);
            float statFloor = Mathf.Clamp(cfg.energyRestCriticalStatFloor, 1f, Mathf.Min(cfg.hungerLowThreshold, cfg.waterLowThreshold) - 1f);
            bool survivalCrisis = CondHungerCrisis() || CondWaterCrisis();
            bool statsCanWait = owner.hunger > statFloor && owner.water > statFloor;

            if (energyRestActive)
            {
                if (survivalCrisis)
                {
                    if (!statsCanWait || owner.energy >= emergencyStop)
                    {
                        energyRestActive = false;
                        return false;
                    }
                    return true;
                }

                return owner.energy < stop;
            }

            if (survivalCrisis)
            {
                if (statsCanWait && owner.energy <= emergencyStart)
                {
                    energyRestActive = true;
                    return true;
                }
                return false;
            }

            if (owner.energy <= start)
            {
                energyRestActive = true;
                return true;
            }
            return false;
        }

        private bool CondShelterInEmergencyRange()
        {
            // In survival crisis, do not divert to shelter; keep hunting
            // food/water (or lifeline exit) to prevent starvation loops.
            if (CondHungerCrisis() || CondWaterCrisis()) return false;

            if (!TryGetEmergencyShelterTarget(out _, out float dist, out _, out _)) return false;
            return dist <= cfg.exitDetectRange;
        }

        private bool HasReachableResourceRoute(string tag)
        {
            if (TryFindSafestVisibleResource(tag, out _, out _))
                return true;

            if (HasSafeMemoryResource(tag))
                return true;

            return HasSafeGlobalResource(tag);
        }

        private bool HasSafeMemoryResource(string tag)
        {
            if (memory == null) return false;

            System.Collections.Generic.List<ScoutMemory.MemoryPoint> list =
                tag == "Food" ? memory.knownFood : memory.knownWater;
            if (list == null) return false;

            for (int i = list.Count - 1; i >= 0; i--)
            {
                Vector2 pos = list[i].position;
                if (IsTargetSafe(pos))
                    return true;

                if (tag == "Food") memory.ForgetFoodNear(pos);
                else               memory.ForgetWaterNear(pos);
            }

            return false;
        }

        private bool HasSafeGlobalResource(string tag)
        {
            var candidates = GetGlobalResourceCandidates(tag);
            if (candidates == null || candidates.Count == 0) return false;

            float maxProbe = Mathf.Max(cfg.resourceEmergencyProbeRange, WorldBoundsDiagonal());
            Vector2 myPos = selfTr.position;
            for (int i = 0; i < candidates.Count; i++)
            {
                Transform t = candidates[i];
                if (t == null) continue;
                if (Vector2.Distance(myPos, t.position) > maxProbe) continue;
                if (IsTargetSafe(t.position)) return true;
            }

            return false;
        }
        private bool CondNightOrRain()  { return gameManager != null && (gameManager.isNight || gameManager.isRaining); }

        private bool CondHelicopterRescueCommittedForAi()
        {
            if (owner != null && owner.IsManualPlayerControl) return false;
            if (gameManager == null) return false;
            return gameManager.IsHelicopterRescuePending || gameManager.IsHelicopterRescueSequenceRunning;
        }

        private NodeStatus ActHelicopterPickupNavigation()
        {
            if (owner != null && owner.IsManualPlayerControl) return NodeStatus.Failure;
            if (gameManager == null) return NodeStatus.Failure;

            bool committed = gameManager.IsHelicopterRescuePending || gameManager.IsHelicopterRescueSequenceRunning;
            if (!committed) return NodeStatus.Failure;

            ClearResourceCommit();
            state.DangerDetected = false;

            state.StateLabel = "HelicopterRescue";
            state.TargetName = "Helicopter";

            if (gameManager.TryGetScoutHelicopterPickupWorldPosition(out Vector2 pickup))
            {
                state.Reason = "Rescue active - moving to pickup zone";
                steering.MoveTowards(pickup, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
                return NodeStatus.Running;
            }

            state.Reason = "Rescue pending - holding position (safe window)";
            steering.MoveTowards(selfTr.position, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
            return NodeStatus.Running;
        }

        private void GetExitTarget(out Vector2 pos, out float dist, out Transform visibleTr, out bool fromMemory)
        {
            pos = Vector2.zero;
            dist = Mathf.Infinity;
            visibleTr = null;
            fromMemory = false;

            if (perception != null)
            {
                Transform ve = perception.FindNearestVisibleWithTag("Exit");
                if (ve != null)
                {
                    pos       = ve.position;
                    visibleTr = ve;
                    dist      = Vector2.Distance(selfTr.position, pos);
                    return;
                }

                // Fallback to broader sensing (vision + smell/proximity)
                // so exits are not missed when strict visibility flickers.
                Transform se = perception.FindNearestSensedWithTag("Exit");
                if (se != null)
                {
                    pos       = se.position;
                    visibleTr = se;
                    dist      = Vector2.Distance(selfTr.position, pos);
                    return;
                }
            }

            if (memory != null &&
                memory.TryGetNearest(memory.knownExits, selfTr.position, out Vector2 rem))
            {
                pos        = rem;
                fromMemory = true;
                dist       = Vector2.Distance(selfTr.position, pos);
                return;
            }

            // Emergency fallback: if the scout is already in a food/water
            // crisis and has no visible/remembered exit, allow a global
            // nearest-exit probe. This acts as a "lifeline objective"
            // and avoids wandering in place until starvation when the
            // wolf is not currently forcing flee behavior.
            bool crisis = CondHungerCrisis() || CondWaterCrisis();
            if (!crisis) return;

            GameObject[] exits = GameObject.FindGameObjectsWithTag("Exit");
            if (exits == null || exits.Length == 0) return;

            Transform best = null;
            float bestDist = float.MaxValue;
            Vector2 myPos = selfTr.position;
            for (int i = 0; i < exits.Length; i++)
            {
                Transform et = exits[i].transform;
                float d = Vector2.Distance(myPos, et.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = et;
                }
            }

            if (best == null) return;
            if (bestDist > cfg.exitEmergencyProbeRange) return;

            pos = best.position;
            dist = bestDist;
            fromMemory = true;
            state.ExitDecision = "LIFELINE: emergency global exit probe (" + bestDist.ToString("F1") + "u)";
            state.ExitKnown = true;
            state.ExitVisible = false;
            state.ExitDistance = bestDist;
        }

        private bool IsWolfDangerActive()
        {
            Transform wolf = NearestSensedWolf(out float dist);
            if (wolf == null) return false;
            lastWolfTr = wolf;
            return dist <= cfg.dangerRange;
        }

        private bool IsTargetSafe(Vector2 target)
        {
            if (memory != null && memory.IsNearKnownDanger(target)) return false;
            Transform wolf = NearestSensedWolf(out _);
            if (wolf != null)
            {
                lastWolfTr = wolf;
                float d = Vector2.Distance(wolf.position, target);
                if (d <= cfg.dangerRange) return false;
            }
            return true;
        }

        private bool IsFoodUnsafeBecauseOfWolf(Vector2 foodPosition)
        {
            Transform wolf = NearestSensedWolf(out float _);
            if (wolf == null) return false;
            lastWolfTr = wolf;
            return Vector2.Distance(wolf.position, foodPosition) <= cfg.dangerRange;
        }

        private bool TryFindSafestVisibleResource(string tag, out Transform best, out bool sawUnsafe)
        {
            best = null;
            sawUnsafe = false;
            if (perception == null) return false;

            System.Collections.Generic.List<Transform> detected;
            if (tag == "Food") detected = perception.GetAllDetectableFoodSources();
            else if (tag == "Water") detected = perception.GetAllDetectableWaterSources();
            else detected = perception.GetAllDetectableResourcesWithTag(tag);
            if (detected == null || detected.Count == 0) return false;

            float bestScore = float.MinValue;
            Vector2 myPos = selfTr.position;
            for (int i = 0; i < detected.Count; i++)
            {
                Transform t = detected[i];
                if (t == null) continue;

                bool unsafeBecauseWolf = tag == "Food" && IsFoodUnsafeBecauseOfWolf(t.position);
                bool unsafeTarget = !IsTargetSafe(t.position);
                if (unsafeBecauseWolf || unsafeTarget)
                {
                    sawUnsafe = true;
                    continue;
                }

                float score = -Vector2.Distance(myPos, t.position);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }

            return best != null;
        }

        private Transform GetCommittedVisibleTarget(string tag)
        {
            if (activeLiveTarget == null) return null;
            if (activeResourceTag != tag) return null;
            if (activeMemoryTarget.HasValue) return null;
            if (Time.time > activeResourceCommitUntil) return null;
            if (!activeLiveTarget.gameObject.activeInHierarchy) return null;
            if (!IsTargetSafe(activeLiveTarget.position)) return null;
            if (perception == null || !perception.CanDetectResource(activeLiveTarget.position)) return null;
            return activeLiveTarget;
        }

        private Vector2? GetCommittedMemoryTarget(string tag, System.Collections.Generic.List<ScoutMemory.MemoryPoint> list)
        {
            if (!activeMemoryTarget.HasValue) return null;
            if (activeResourceTag != tag) return null;
            if (Time.time > activeResourceCommitUntil) return null;
            if (list == null || list.Count == 0) return null;

            Vector2 pos = activeMemoryTarget.Value;
            for (int i = 0; i < list.Count; i++)
            {
                if (Vector2.Distance(list[i].position, pos) <= cfg.arriveDistance * 4f)
                    return pos;
            }
            return null;
        }

        private void CommitLiveResource(string tag, Transform target)
        {
            activeResourceTag = tag;
            activeLiveTarget = target;
            activeMemoryTarget = null;
            activeResourceCommitUntil = Time.time + cfg.resourceCommitSeconds;
        }

        private void CommitMemoryResource(string tag, Vector2 target)
        {
            activeResourceTag = tag;
            activeMemoryTarget = target;
            activeLiveTarget = null;
            activeResourceCommitUntil = Time.time + cfg.resourceCommitSeconds;
        }

        private void ClearResourceCommit()
        {
            activeResourceTag = null;
            activeMemoryTarget = null;
            activeLiveTarget = null;
            activeResourceCommitUntil = 0f;
        }

        // -----------------------------------------------------------------
        // ACTIONS
        // -----------------------------------------------------------------

        private NodeStatus ActRecordDanger()
        {
            if (memory == null) return NodeStatus.Success;

            if (activeThreats.Count > 0)
            {
                for (int i = 0; i < activeThreats.Count; i++)
                {
                    if (activeThreats[i] != null) memory.RecordDanger(activeThreats[i].position);
                }
            }
            else if (lastWolfTr != null)
            {
                memory.RecordDanger(lastWolfTr.position);
            }

            return NodeStatus.Success;
        }

        /// <summary>
        /// Flee toward a CACHED flee point. The cache is only refreshed
        /// when the cooldown expires, the wolf has moved far enough to
        /// invalidate it, or we have essentially reached the waypoint.
        /// This stops the "blinking in place" behaviour caused by the old
        /// per-frame flee-target recomputation.
        /// </summary>
        private NodeStatus ActFleeSticky()
        {
            if (lastWolfTr == null) return NodeStatus.Failure;
            ClearResourceCommit();

            state.StateLabel = "EscapeDanger";
            state.Reason     = activeThreats.Count > 1 ? "Fleeing from predators" : "Fleeing from predator";
            state.TargetName = lastWolfTr.name;

            Vector2 wolfPos = lastWolfTr.position;

            fleeRetargetCooldown -= Time.deltaTime;

            bool arrivedNearFlee = fleeCacheValid &&
                Vector2.Distance(selfTr.position, cachedFleeTarget) < cfg.arriveDistance * cfg.fleeArrivedSlack;

            bool wolfMovedALot = fleeCacheValid &&
                Vector2.Distance(wolfPos, fleeCachedFromWolfPos) > cfg.fleeRetargetWolfMove;

            // Edge-trap recovery: if we have been basically frozen
            // against a wall for stuckRepickSeconds, invalidate the
            // cache and apply an edge-aware nudge so the scout slides
            // along the wall instead of pressing against it.
            bool stuck = steering.HasBeenStuckFor(cfg.stuckRepickSeconds);
            if (stuck)
            {
                fleeCacheValid = false;
                steering.ResetStuck();
                steering.ApplyNudge(wolfPos);
            }

            if (!fleeCacheValid || fleeRetargetCooldown <= 0f || arrivedNearFlee || wolfMovedALot)
            {
                cachedFleeTarget      = ChooseFleeTarget(wolfPos);
                fleeCachedFromWolfPos = wolfPos;
                fleeRetargetCooldown  = cfg.fleeRetargetMinInterval;
                fleeCacheValid        = true;
            }

            steering.MoveTowards(cachedFleeTarget, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
            ApplyThreatSeparation();
            DebugDecision("FLEE", "wolf=" + lastWolfTr.name + " fleeTarget=" + cachedFleeTarget.ToString("F2"));

            return NodeStatus.Running;
        }

        private void ApplyThreatSeparation()
        {
            if (activeThreats.Count == 0)
            {
                steering.ApplySeparation(lastWolfTr, cfg.separationDistance, cfg.separationStrength, Time.deltaTime);
                return;
            }

            for (int i = 0; i < activeThreats.Count; i++)
            {
                if (activeThreats[i] != null)
                    steering.ApplySeparation(activeThreats[i], cfg.separationDistance, cfg.separationStrength, Time.deltaTime);
            }
        }

        private NodeStatus ActMoveToExit()
        {
            ClearResourceCommit();
            energyRestActive = false;
            GetExitTarget(out Vector2 pos, out _, out Transform ve, out bool fromMemory);

            state.StateLabel = "GoToExit";
            bool crisis = CondHungerCrisis() || CondWaterCrisis();
            state.Reason = crisis ? "Exit lifeline - crisis escape" : "Moving to exit - stats safe";

            state.TargetName = fromMemory ? "Exit (remembered)" : (ve != null ? ve.name : "Exit");

            steering.MoveTowards(pos, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
            return NodeStatus.Running;
        }

        private NodeStatus ActMoveToEmergencyShelter()
        {
            if (!TryGetEmergencyShelterTarget(out Vector2 pos, out _, out Transform visibleShelter, out bool fromMemory))
                return NodeStatus.Failure;

            ClearResourceCommit();
            state.StateLabel = "GoToShelter";
            state.Reason = "Wolf nearby - taking shelter";
            state.TargetName = fromMemory ? "Shelter @ memory" : (visibleShelter != null ? visibleShelter.name : "Shelter");

            steering.MoveTowards(pos, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
            return NodeStatus.Running;
        }

        private NodeStatus ActRecoverEnergy()
        {
            if (owner == null) return NodeStatus.Failure;

            energyRestActive = true;
            state.StateLabel = "RecoverEnergy";
            state.Reason = "Low energy - waiting to recover";
            state.TargetName = "Current position";
            steering.MoveTowards(selfTr.position, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);

            float stop = Mathf.Clamp(cfg.energyRestStopThreshold, cfg.energyRestStartThreshold + 1f, 100f);
            if (CondHungerCrisis() || CondWaterCrisis())
            {
                stop = Mathf.Clamp(cfg.energyEmergencyRestStopThreshold, cfg.energyEmergencyRestThreshold + 1f, stop);
            }
            if (owner.energy >= stop)
            {
                energyRestActive = false;
                return NodeStatus.Success;
            }

            return NodeStatus.Running;
        }

        /// <summary>
        /// Move to the nearest DETECTABLE (vision OR smell) resource with
        /// the given tag. Returns Failure when nothing is detectable so
        /// the parent Selector can try the next branch (memory / crisis
        /// wander).
        ///
        /// Using the smell-aware lookup is what lets the scout still
        /// find food 3u away in night + rain, when the vision cone has
        /// shrunk to ~2.4u.
        /// </summary>
        private NodeStatus ActMoveToVisibleTag(string tag, string stateLabel)
        {
            if (perception == null) return NodeStatus.Failure;

            if (tag != "Food" && tag != "Water")
            {
                Transform plain = perception.FindNearestDetectableResourceWithTag(tag);
                if (plain == null) return NodeStatus.Failure;

                state.StateLabel = stateLabel;
                state.Reason     = stateLabel + " - sensed " + tag.ToLower();
                state.TargetName = plain.name;

                bool plainArrived = steering.MoveTowards(plain.position, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
                return plainArrived ? NodeStatus.Success : NodeStatus.Running;
            }

            Transform committed = GetCommittedVisibleTarget(tag);
            Transform t = committed;
            bool sawUnsafe = false;
            if (t == null && !TryFindSafestVisibleResource(tag, out t, out sawUnsafe))
            {
                if (sawUnsafe)
                {
                    state.StateLabel = stateLabel;
                    state.Reason = tag == "Food"
                        ? "Food visible but unsafe - wolf nearby"
                        : "Water visible but unsafe - wolf nearby";
                    state.TargetName = "-";
                    DebugDecision(tag.ToUpper() + "_VISIBLE", "Detected but unsafe near wolf/danger");
                }
                else
                {
                    DebugDecision(tag.ToUpper() + "_VISIBLE", "No detectable " + tag);
                }
                return NodeStatus.Failure;
            }

            CommitLiveResource(tag, t);
            state.StateLabel = stateLabel;
            state.Reason = tag == "Food"
                ? "Hunger low - moving to visible food"
                : "Water low - moving to visible water";
            state.TargetName = t.name;
            activeLiveTarget = t;
            DebugDecision(tag.ToUpper() + "_VISIBLE", "Target=" + t.name + " dist=" + Vector2.Distance(selfTr.position, t.position).ToString("F2"));

            bool arrived = steering.MoveTowards(t.position, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
            if (arrived) ClearResourceCommit();
            return arrived ? NodeStatus.Success : NodeStatus.Running;
        }

        /// <summary>
        /// Move to the nearest memory point in <paramref name="list"/>. If we
        /// arrive and no pickup fires, the memory point was stale; forget
        /// it and return Success so the parent Selector re-evaluates next
        /// frame (most likely falling to CrisisWander).
        /// </summary>
        private NodeStatus ActMoveToMemoryList(System.Collections.Generic.List<ScoutMemory.MemoryPoint> list,
                                               string stateLabel, bool isFood)
        {
            if (memory == null) return NodeStatus.Failure;
            string resourceTag = isFood ? "Food" : "Water";

            Vector2? committed = GetCommittedMemoryTarget(resourceTag, list);
            Vector2 pos;
            if (committed.HasValue) pos = committed.Value;
            else if (!memory.TryGetNearest(list, selfTr.position, out pos))
            {
                DebugDecision(resourceTag.ToUpper() + "_MEMORY", "No remembered " + resourceTag);
                return NodeStatus.Failure;
            }

            if (!IsTargetSafe(pos))
            {
                if (isFood) memory.ForgetFoodNear(pos);
                else        memory.ForgetWaterNear(pos);
                ClearResourceCommit();
                state.StateLabel = stateLabel;
                state.Reason = "Target rejected - danger zone";
                state.TargetName = "-";
                DebugDecision(resourceTag.ToUpper() + "_MEMORY", "Rejected unsafe memory target " + pos.ToString("F2"), force: true);
                return NodeStatus.Failure;
            }

            state.StateLabel   = stateLabel;
            state.Reason       = isFood ? "Hunger low - using remembered food"
                                        : "Water low - using remembered water";
            state.TargetName   = isFood ? "Food @ memory" : "Water @ memory";
            activeMemoryTarget = pos;
            CommitMemoryResource(resourceTag, pos);

            float dist = Vector2.Distance(selfTr.position, pos);
            DebugDecision(resourceTag.ToUpper() + "_MEMORY", "Target=" + pos.ToString("F2") + " dist=" + dist.ToString("F2"));
            if (dist < cfg.arriveDistance * 1.5f)
            {
                // Stale - forget and let the tree re-evaluate.
                if (isFood) memory.ForgetFoodNear(pos);
                else        memory.ForgetWaterNear(pos);

                activeMemoryTarget = null;
                ClearResourceCommit();
                state.Reason = isFood ? "Forgot invalid food memory" : "Forgot invalid water memory";
                DebugDecision(resourceTag.ToUpper() + "_MEMORY", "Arrived but pickup missing, forgot stale memory @ " + pos.ToString("F2"), force: true);
                return NodeStatus.Failure;
            }

            steering.MoveTowards(pos, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
            return NodeStatus.Running;
        }

        private NodeStatus ActMoveToMemoryShelter()
        {
            ClearResourceCommit();
            if (memory == null) return NodeStatus.Failure;
            if (!memory.TryGetNearest(memory.knownShelters, selfTr.position, out Vector2 pos))
                return NodeStatus.Failure;

            state.StateLabel = "GoToShelter";
            state.Reason     = "Shelter from memory";
            state.TargetName = "Shelter @ memory";

            steering.MoveTowards(pos, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
            return NodeStatus.Running;
        }

        private bool TryGetEmergencyShelterTarget(out Vector2 pos, out float dist, out Transform visibleTr, out bool fromMemory)
        {
            pos = Vector2.zero;
            dist = Mathf.Infinity;
            visibleTr = null;
            fromMemory = false;

            if (perception != null)
            {
                Transform visible = perception.FindNearestDetectableResourceWithTag("Shelter");
                if (visible != null)
                {
                    pos = visible.position;
                    dist = Vector2.Distance(selfTr.position, pos);
                    visibleTr = visible;
                    return true;
                }
            }

            if (memory != null && memory.TryGetNearest(memory.knownShelters, selfTr.position, out Vector2 remembered))
            {
                pos = remembered;
                dist = Vector2.Distance(selfTr.position, pos);
                fromMemory = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Global nearest tagged Food/Water. <paramref name="fullMap"/> true =
        /// hunger/water crisis: allow reach anywhere inside the configured
        /// world bounds (max of emergency cap and map diagonal). false =
        /// peckish seek: capped by <see cref="ScoutConfig.resourceSeekProbeRange"/>.
        /// </summary>
        private NodeStatus ActMoveToEmergencyGlobalTag(string tag, string stateLabel, bool fullMap)
        {
            var candidates = GetGlobalResourceCandidates(tag);
            if (candidates == null || candidates.Count == 0)
            {
                DebugDecision(tag.ToUpper() + "_GLOBAL", "No " + tag + " objects in scene");
                return NodeStatus.Failure;
            }

            Transform best = null;
            float bestDist = float.MaxValue;
            bool rejectedForDanger = false;
            Vector2 myPos = selfTr.position;
            for (int i = 0; i < candidates.Count; i++)
            {
                Transform t = candidates[i];
                if (!IsTargetSafe(t.position))
                {
                    rejectedForDanger = true;
                    continue;
                }
                float d = Vector2.Distance(myPos, t.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = t;
                }
            }

            if (best == null)
            {
                if (rejectedForDanger)
                {
                    state.StateLabel = stateLabel;
                    state.Reason = "Target rejected - danger zone";
                    state.TargetName = "-";
                    DebugDecision(tag.ToUpper() + "_GLOBAL", "All candidates rejected by danger filter");
                }
                return NodeStatus.Failure;
            }

            float maxProbe = fullMap
                ? Mathf.Max(cfg.resourceEmergencyProbeRange, WorldBoundsDiagonal())
                : cfg.resourceSeekProbeRange;
            if (bestDist > maxProbe)
            {
                DebugDecision(tag.ToUpper() + "_GLOBAL", "Nearest " + tag + " too far (" + bestDist.ToString("F2") + " > " + maxProbe.ToString("F2") + ")");
                return NodeStatus.Failure;
            }

            state.StateLabel = stateLabel;
            state.Reason     = tag == "Food"
                ? "Hunger low - searching for food"
                : "Water low - searching for water";
            state.TargetName = best.name;
            DebugDecision(tag.ToUpper() + "_GLOBAL", "Target=" + best.name + " dist=" + bestDist.ToString("F2"));

            CommitLiveResource(tag, best);

            bool arrived = steering.MoveTowards(best.position, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
            if (arrived) ClearResourceCommit();
            return arrived ? NodeStatus.Success : NodeStatus.Running;
        }

        private System.Collections.Generic.List<Transform> GetGlobalResourceCandidates(string tag)
        {
            var result = new System.Collections.Generic.List<Transform>();

            try
            {
                GameObject[] tagged = GameObject.FindGameObjectsWithTag(tag);
                if (tagged != null)
                {
                    for (int i = 0; i < tagged.Length; i++)
                        result.Add(tagged[i].transform);
                }
            }
            catch (UnityException)
            {
                // Tag may not exist in Tag Manager.
            }

            if (tag == "Food" || tag == "Water")
            {
                ItemPickup[] pickups = UnityEngine.Object.FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
                ItemPickup.PickupType wanted = tag == "Food" ? ItemPickup.PickupType.Food : ItemPickup.PickupType.Water;
                for (int i = 0; i < pickups.Length; i++)
                {
                    ItemPickup p = pickups[i];
                    if (p == null || p.pickupType != wanted) continue;
                    if (!result.Contains(p.transform)) result.Add(p.transform);
                }
            }

            return result;
        }

        /// <summary>
        /// Crisis-wander: keep exploring under a hunger/water crisis so
        /// the scout doesn't fall through to the shelter branch. Uses a
        /// shorter target-hold time than the normal wander so the agent
        /// adapts faster when it keeps missing resources.
        /// </summary>
        private NodeStatus ActCrisisWander(string reason)
        {
            ClearResourceCommit();
            state.StateLabel = "Explore";
            state.Reason     = reason;
            state.TargetName = "-";
            DebugDecision("CRISIS_WANDER", reason + " | target=" + wanderTarget.ToString("F2"));

            StepWander(crisis: true);
            return NodeStatus.Running;
        }

        private NodeStatus ActWander()
        {
            ClearResourceCommit();
            state.StateLabel = "Explore";
            state.Reason     = "No urgent needs - exploring";
            state.TargetName = "-";

            StepWander(crisis: false);
            return NodeStatus.Running;
        }

        private void StepWander(bool crisis)
        {
            wanderTimer -= Time.deltaTime;

            bool reached = Vector2.Distance(selfTr.position, wanderTarget) < cfg.arriveDistance;
            bool stuck   = steering.HasBeenStuckFor(cfg.stuckRepickSeconds);
            bool nearEdge = IsNearWorldEdge(selfTr.position);
            bool targetNearEdge = IsNearWorldEdge(wanderTarget);

            if (wanderTimer <= 0f || reached || stuck || (nearEdge && targetNearEdge))
            {
                if (stuck)
                {
                    lastFailedSearchTarget = wanderTarget;
                    hasFailedSearchTarget = true;
                    state.Reason = nearEdge ? "Stuck near boundary - reselecting target" : "Re-picked search target";
                    DebugDecision("WANDER", state.Reason + " old=" + lastFailedSearchTarget.ToString("F2"), force: true);
                }
                else if (nearEdge && targetNearEdge)
                {
                    state.Reason = "Moving away from map edge";
                    DebugDecision("WANDER", state.Reason + " pos=" + ((Vector2)selfTr.position).ToString("F2"), force: true);
                }

                PickWanderTarget(fastRepick: crisis);
                if (stuck)
                {
                    steering.ResetStuck();
                    Vector2 nudgeAnchor = selfTr.position;
                    if (nearEdge)
                    {
                        Vector2 towardCenter = (steering.WorldCenter() - (Vector2)selfTr.position).normalized;
                        nudgeAnchor = (Vector2)selfTr.position - towardCenter;
                    }
                    steering.ApplyNudge(nudgeAnchor);
                }
            }

            steering.MoveTowards(wanderTarget, EffectiveSpeed(), Time.deltaTime, cfg.arriveDistance);
        }

        /// <summary>
        /// Pick a map-wide wander target (not constrained to a small local
        /// radius) so the scout actually covers the whole map. Skips
        /// candidates inside remembered danger zones and candidates that
        /// are where we already are.
        /// </summary>
        private void PickWanderTarget(bool fastRepick)
        {
            wanderTarget = GetSafeSearchTarget();

            float baseHold      = fastRepick ? cfg.crisisExploreChangeTime : cfg.exploreChangeTime;
            float estimatedTravel = Vector2.Distance(selfTr.position, wanderTarget) / Mathf.Max(cfg.moveSpeed, 0.1f);
            wanderTimer           = Mathf.Max(baseHold, estimatedTravel + 1f);
        }

        private Vector2 GetSafeSearchTarget()
        {
            Vector2 best = steering.ClampToWorld(selfTr.position);
            float bestScore = float.MinValue;

            int samples = Mathf.Max(4, cfg.searchSampleCount);
            for (int i = 0; i < samples; i++)
            {
                Vector2 candidate = new Vector2(
                    Random.Range(cfg.minX, cfg.maxX),
                    Random.Range(cfg.minY, cfg.maxY));
                float score = ScoreSearchCandidate(candidate);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            if (bestScore == float.MinValue)
            {
                return steering.ClampToWorld(steering.WorldCenter());
            }

            return steering.ClampToWorld(best);
        }

        private float ScoreSearchCandidate(Vector2 candidate)
        {
            candidate = steering.ClampToWorld(candidate);

            float score = 0f;
            float dist = Vector2.Distance(selfTr.position, candidate);
            if (dist < cfg.exploreRadius * 0.8f) score -= 6f;
            if (dist > cfg.exploreRadius * 5f) score -= 2f;
            else score += 2f;

            if (memory != null && memory.IsNearKnownDanger(candidate)) score -= 12f;
            if (lastWolfTr != null)
            {
                float wolfD = Vector2.Distance(lastWolfTr.position, candidate);
                if (wolfD < cfg.dangerRange * 1.3f) score -= 10f;
                else score += Mathf.Min(4f, wolfD * 0.15f);
            }

            float edgeClearance = steering.DistanceToNearestEdge(candidate);
            if (edgeClearance < cfg.searchEdgePenaltyDistance)
            {
                float t = 1f - (edgeClearance / Mathf.Max(0.1f, cfg.searchEdgePenaltyDistance));
                score -= 8f * t;
            }

            if (hasFailedSearchTarget)
            {
                float failedD = Vector2.Distance(candidate, lastFailedSearchTarget);
                if (failedD < cfg.exploreRadius) score -= 7f;
            }

            if (owner != null && memory != null)
            {
                if (owner.hunger < cfg.hungerSeekThreshold && memory.TryGetNearest(memory.knownFood, candidate, out Vector2 foodPos))
                    score += Mathf.Clamp(6f - Vector2.Distance(candidate, foodPos), 0f, 6f);
                if (owner.water < cfg.waterSeekThreshold && memory.TryGetNearest(memory.knownWater, candidate, out Vector2 waterPos))
                    score += Mathf.Clamp(6f - Vector2.Distance(candidate, waterPos), 0f, 6f);
            }

            return score;
        }

        private bool IsNearWorldEdge(Vector2 position)
        {
            return steering.IsNearWorldEdge(position, cfg.edgeAvoidanceMargin);
        }

        /// <summary>
        /// Pick the best flee target given a wolf position.
        ///
        /// Edge-aware: candidates are scored by a mix of (a) distance to
        /// the wolf and (b) how much of the intended flee distance
        /// survived the world-bounds clamp. Candidates whose clamp
        /// destroyed more than 60% of the intended displacement are
        /// rejected outright -- they would pin the scout against a
        /// wall and look like confusion.
        ///
        /// The angle set includes strong tangential options (+/-90,
        /// +/-110) so that when the scout is at an edge and the naive
        /// "directly away from the wolf" direction points off the map,
        /// an along-the-edge slide wins on score.
        ///
        /// Fallback: if every angle gets rejected (true corner trap),
        /// return the candidate that gave the single biggest actual
        /// displacement so the scout at least moves, instead of
        /// snapping to a map-centre target that cuts through the wolf.
        /// </summary>
        private Vector2 ChooseFleeTarget(Vector2 wolfPos)
        {
            Vector2 myPos = selfTr.position;

            Vector2 awayDir = CombinedThreatAwayDirection(myPos, wolfPos);
            if (awayDir.sqrMagnitude < 0.0001f) awayDir = Vector2.right;
            awayDir = awayDir.normalized;

            float[] angles =
            {
                0f,    20f,  -20f,
                45f,  -45f,
                70f,  -70f,
                90f,  -90f,
                110f, -110f,
                135f, -135f,
                160f, -160f
            };

            Vector2 bestTarget   = myPos;
            float   bestScore    = float.MinValue;

            Vector2 backupTarget     = myPos;
            float   backupDisplace   = -1f;

            float minAcceptedDisplacement = cfg.fleeDistance * 0.4f;

            // Resource-bias: while fleeing, bend the flee direction
            // toward known food / water if the scout is low on either
            // stat. This is what stops the "straight-line flee past
            // every food on the map until starvation" failure mode:
            // the agent now eats ON THE WAY out, not instead of
            // escaping.
            bool biasFood  = owner != null &&
                             owner.hunger < cfg.fleeResourceBiasThreshold &&
                             memory != null && memory.knownFood.Count  > 0;
            bool biasWater = owner != null &&
                             owner.water  < cfg.fleeResourceBiasThreshold &&
                             memory != null && memory.knownWater.Count > 0;

            foreach (float angle in angles)
            {
                Vector2 dir          = Rotate(awayDir, angle);
                Vector2 rawTarget    = myPos + dir * cfg.fleeDistance;
                Vector2 candidate    = steering.ClampToWorld(rawTarget);
                float   displacement = Vector2.Distance(candidate, myPos);

                if (displacement > backupDisplace)
                {
                    backupDisplace = displacement;
                    backupTarget   = candidate;
                }

                if (displacement < minAcceptedDisplacement) continue;

                float score = ThreatClearanceScore(candidate, wolfPos);
                score += displacement * 0.5f;
                if (memory != null && memory.IsNearKnownDanger(candidate)) score -= 3f;

                // Resource bonus: pick the flee branch that happens to
                // pass near food/water the scout already remembers.
                if (biasFood)  score += ResourceBonus(candidate, memory.knownFood);
                if (biasWater) score += ResourceBonus(candidate, memory.knownWater);

                if (score > bestScore)
                {
                    bestScore  = score;
                    bestTarget = candidate;
                }
            }

            if (bestScore == float.MinValue)
            {
                bestTarget = backupDisplace > 0f ? backupTarget : myPos;
            }

            return bestTarget;
        }

        private Vector2 CombinedThreatAwayDirection(Vector2 myPos, Vector2 fallbackThreatPos)
        {
            if (activeThreats.Count == 0) return myPos - fallbackThreatPos;

            Vector2 sum = Vector2.zero;
            for (int i = 0; i < activeThreats.Count; i++)
            {
                Transform threat = activeThreats[i];
                if (threat == null) continue;

                Vector2 away = myPos - (Vector2)threat.position;
                float d = Mathf.Max(0.2f, away.magnitude);
                sum += away.normalized / d;
            }

            return sum.sqrMagnitude > 0.0001f ? sum : myPos - fallbackThreatPos;
        }

        private float ThreatClearanceScore(Vector2 candidate, Vector2 fallbackThreatPos)
        {
            if (activeThreats.Count == 0) return Vector2.Distance(candidate, fallbackThreatPos);

            float nearest = float.MaxValue;
            float total = 0f;
            int count = 0;

            for (int i = 0; i < activeThreats.Count; i++)
            {
                Transform threat = activeThreats[i];
                if (threat == null) continue;

                float d = Vector2.Distance(candidate, threat.position);
                if (d < nearest) nearest = d;
                total += d;
                count++;
            }

            if (count == 0) return Vector2.Distance(candidate, fallbackThreatPos);
            return nearest * 1.35f + (total / count) * 0.35f;
        }

        private static Vector2 Rotate(Vector2 v, float degrees)
        {
            float rad = degrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad); float s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        /// <summary>
        /// Adds a bonus to a flee-target score if a remembered resource
        /// lies near the candidate. The bonus falls off linearly with
        /// distance out to <c>fleeResourceBiasRadius</c>. Returns 0 when
        /// no resource is within the radius, so flee scoring stays
        /// unchanged when the scout has nothing to eat for.
        /// </summary>
        private float ResourceBonus(Vector2 candidate,
                                    System.Collections.Generic.List<ScoutMemory.MemoryPoint> resources)
        {
            if (resources == null || resources.Count == 0) return 0f;

            float best = 0f;
            for (int i = 0; i < resources.Count; i++)
            {
                float d = Vector2.Distance(candidate, resources[i].position);
                if (d >= cfg.fleeResourceBiasRadius) continue;

                float strength = (cfg.fleeResourceBiasRadius - d) / cfg.fleeResourceBiasRadius;
                float bonus    = strength * cfg.fleeResourceBiasStrength;
                if (bonus > best) best = bonus;
            }
            return best;
        }
    }
}
