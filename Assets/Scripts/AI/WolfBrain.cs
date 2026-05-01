using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace LostBoyScout.AI
{
    /// <summary>
    /// Tuning values passed from the WolfAI facade into WolfBrain.
    /// Every field mirrors an Inspector-exposed value on WolfAI so the
    /// brain stays pure C# (no [SerializeField] here) and gameplay
    /// tuning continues to happen in the Unity Inspector.
    /// </summary>
    public class WolfConfig
    {
        public float detectionRange        = 5f;
        public float chaseRange             = 8f;
        public float visionAngle            = 160f;
        public float nightDetectionMult     = 1.25f;
        public float hearingRange           = 3f;
        public float investigateDuration    = 4f;
        public float moveSpeed              = 2.5f;
        public float speedJitter            = 0.2f;
        public float arriveDistance         = 0.2f;
        public float catchRange             = 1f;
        public float roamWaitTime           = 1.5f;
        public float lastSeenBiasChance     = 0.3f;
        public float lastSeenBiasRadius     = 5f;
        public float stuckRepickSeconds     = 1.5f;
        public float chasePatience          = 6f;
        public float chaseGiveUpCooldown    = 4f;
        public float minX, maxX, minY, maxY;
    }

    /// <summary>
    /// Runtime state the brain wants to expose back to the facade so the
    /// Inspector, gizmos, and debug tools can still read it.
    /// </summary>
    public class WolfBrainState
    {
        public string  ActivePath  = "";
        public string  ModeLabel   = "Roam";
        public Vector2 LastSeenPos;
        public bool    HasLastSeen;
        public Vector2 CurrentTarget;
        public Vector2 Facing = Vector2.right;
        public bool    Caught;
    }

    /// <summary>
    /// WolfBrain - Behaviour Tree driving the wolf.
    ///
    /// Tree:
    ///
    ///   Selector (priority)
    ///     * Sequence "Catch"       : distance &lt;= catchRange  -&gt; CatchScout (one-shot)
    ///     * Sequence "Chase"       : CanSeeScout              -&gt; RememberLastSeen + MoveToScout
    ///     * Sequence "Investigate" : HasLastSeen + timer&gt;0    -&gt; MoveToLastSeen
    ///     * Action   "Roam"        : map-wide waypoints (with bias to lastSeenPos)
    ///
    /// Key behavioural change vs. the old FSM:
    ///   * Roam waypoints come from the WHOLE map bounds instead of a
    ///     small circle around the wolf's home position, so the wolf
    ///     actually visits every part of the map.
    ///   * A lastSeenBias (30% of picks near the scout's last-seen spot)
    ///     gives the wolf a "hunting" feel after it loses the scout.
    ///   * Stuck detection re-picks a waypoint if the wolf hasn't moved
    ///     for 1.5 seconds while in Roam or Investigate.
    /// </summary>
    public class WolfBrain
    {
        private readonly WolfConfig      cfg;
        private readonly WolfBrainState  state;
        private readonly Transform       selfTr;
        private readonly Func<bool>      onCatch;
        private readonly SteeringAgent   steering;
        private readonly BehaviorTree    tree;

        // Context-like fields shared between leaves.
        private Transform player;
        private GameManager gameManager;

        // Per-state working data.
        private Vector2 roamTarget;
        private float   roamWaitTimer;
        private float   currentSpeed;
        private float   investigateTimer;

        // Chase-give-up: track session start and cooldown after giving up.
        private float chaseStartTime     = 0f;
        private float lastChaseTickTime  = 0f;
        private float chaseCooldownUntil = 0f;

        public WolfBrainState State => state;
        public BehaviorTree   Tree  => tree;

        public WolfBrain(Transform self, WolfConfig config, WolfBrainState state, Func<bool> onCatch)
        {
            this.cfg     = config;
            this.state   = state;
            this.selfTr  = self;
            this.onCatch = onCatch;

            this.steering = new SteeringAgent(
                self,
                config.minX, config.maxX, config.minY, config.maxY,
                arriveRing:     0.5f,
                stuckThreshold: 0.15f);

            this.currentSpeed = config.moveSpeed;
            PickRoamTarget();

            this.tree = new BehaviorTree(BuildRoot());
        }

        public void SetPlayer(Transform p)         { player      = p;  }
        public void SetGameManager(GameManager gm) { gameManager = gm; }

        // -----------------------------------------------------------------
        // PER-FRAME DRIVER
        // -----------------------------------------------------------------

        public void Tick(float dt)
        {
            if (state.Caught) return;

            steering.SampleStuck(dt);
            tree.Tick();

            state.ActivePath = tree.LastActivePath;
            state.Facing     = steering.LastFacing;
        }

        // -----------------------------------------------------------------
        // TREE CONSTRUCTION
        // -----------------------------------------------------------------

        private BTNode BuildRoot()
        {
            BTNode catchSeq = new Sequence(
                "Catch",
                new ConditionLeaf("InCatchRange", CondInCatchRange),
                new ActionLeaf   ("DoCatch",      ActDoCatch));

            BTNode chaseSeq = new Sequence(
                "Chase",
                new ConditionLeaf("CanSeeScout",     CondCanSeeScout),
                new ActionLeaf   ("RememberLastSeen", ActRememberLastSeen),
                new ActionLeaf   ("MoveToScout",     ActMoveToScout));

            BTNode investigateSeq = new Sequence(
                "Investigate",
                new ConditionLeaf("HasLastSeenAndTimer", CondHasLastSeenAndTimer),
                new ActionLeaf   ("MoveToLastSeen",      ActMoveToLastSeen));

            BTNode roamAct = new ActionLeaf("Roam", ActRoam);

            return new Selector("Root", catchSeq, chaseSeq, investigateSeq, roamAct);
        }

        // -----------------------------------------------------------------
        // CONDITIONS
        // -----------------------------------------------------------------

        private bool CondInCatchRange()
        {
            if (player == null) return false;
            return Vector2.Distance(selfTr.position, player.position) <= cfg.catchRange;
        }

        private bool CondCanSeeScout()
        {
            if (player == null) return false;

            // After a recent give-up, the wolf intentionally "breaks
            // contact" for a short cooldown. This stops the edge
            // bouncing where scout and wolf keep reversing into each
            // other at the map border.
            if (Time.time < chaseCooldownUntil) return false;

            Vector2 toPlayer = (Vector2)player.position - (Vector2)selfTr.position;
            float   dist     = toPlayer.magnitude;

            // Hard chase-range cap. The wolf never commits to a target
            // it cannot realistically reach. Adds hysteresis vs. the
            // shorter detectionRange so a scout inside the cone at 7u
            // is still chased, but a scout 12u away is not.
            if (dist > cfg.chaseRange) return false;

            // Short-range omni-directional hearing. Without this, the
            // scout could walk directly behind the wolf and never be
            // detected because the vision cone doesn't cover 360 deg.
            if (dist <= cfg.hearingRange) return true;

            float effectiveRange = cfg.detectionRange;
            if (gameManager != null && gameManager.isNight)
                effectiveRange *= cfg.nightDetectionMult;

            if (dist > effectiveRange) return false;
            if (dist < 0.01f)          return true;

            float angle = Vector2.Angle(state.Facing, toPlayer);
            return angle <= cfg.visionAngle * 0.5f;
        }

        private bool CondHasLastSeenAndTimer()
        {
            if (!state.HasLastSeen) return false;
            return investigateTimer > 0f;
        }

        // -----------------------------------------------------------------
        // ACTIONS
        // -----------------------------------------------------------------

        private NodeStatus ActDoCatch()
        {
            if (state.Caught) return NodeStatus.Success;

            bool accepted = onCatch == null || onCatch.Invoke();
            if (!accepted)
            {
                state.ModeLabel = "Chase";
                return NodeStatus.Failure;
            }

            state.Caught    = true;
            state.ModeLabel = "Catch";
            return NodeStatus.Success;
        }

        private NodeStatus ActRememberLastSeen()
        {
            if (player == null) return NodeStatus.Failure;

            state.LastSeenPos = player.position;
            state.HasLastSeen = true;
            investigateTimer  = cfg.investigateDuration;
            return NodeStatus.Success;
        }

        private NodeStatus ActMoveToScout()
        {
            if (player == null) return NodeStatus.Failure;

            // --- Chase-session tracking + give-up ----------------------
            // A session starts when this action is ticked after a gap
            // (previous frame didn't tick it). If the session runs for
            // longer than chasePatience seconds without catching, the
            // wolf deliberately breaks contact and enters a cooldown.
            // This is what stops the "scout+wolf bounce off edge forever"
            // behaviour: eventually the wolf gives up and investigates,
            // letting the scout breathe.
            if (Time.time - lastChaseTickTime > 0.5f)
            {
                chaseStartTime = Time.time;
            }
            lastChaseTickTime = Time.time;

            if (Time.time - chaseStartTime > cfg.chasePatience)
            {
                chaseCooldownUntil = Time.time + cfg.chaseGiveUpCooldown;
                chaseStartTime     = 0f;
                lastChaseTickTime  = 0f;
                state.ModeLabel    = "Give Up";

                // Clean disengagement: clear last-seen so Investigate is
                // skipped (otherwise the wolf would walk straight back to
                // where the scout just was, sitting on the scout's flee
                // line and re-engaging the moment cooldown ends -> left-
                // right oscillation). Then pick a fresh roam waypoint on
                // the OPPOSITE side of the map from the scout so the
                // wolf actively breaks contact.
                state.HasLastSeen = false;
                investigateTimer  = 0f;
                PickDisengageRoamTarget();

                return NodeStatus.Failure;
            }
            // -----------------------------------------------------------

            state.ModeLabel     = "Chase";
            state.CurrentTarget = player.position;

            steering.MoveTowards(
                player.position,
                currentSpeed,
                Time.deltaTime,
                cfg.arriveDistance);

            return NodeStatus.Running;
        }

        private NodeStatus ActMoveToLastSeen()
        {
            state.ModeLabel     = "Investigate";
            state.CurrentTarget = state.LastSeenPos;

            investigateTimer -= Time.deltaTime;

            bool arrived = steering.MoveTowards(
                state.LastSeenPos,
                currentSpeed,
                Time.deltaTime,
                cfg.arriveDistance);

            if (arrived || investigateTimer <= 0f)
            {
                state.HasLastSeen = false;
                investigateTimer  = 0f;
                return NodeStatus.Success;
            }

            return NodeStatus.Running;
        }

        private NodeStatus ActRoam()
        {
            state.ModeLabel     = "Roam";
            state.CurrentTarget = roamTarget;

            // Un-stuck: if we haven't moved meaningfully for a while
            // we are probably pinned against the map edge or against
            // the scout's collider. Re-pick a waypoint.
            if (steering.HasBeenStuckFor(cfg.stuckRepickSeconds))
            {
                PickRoamTarget();
                steering.ResetStuck();
                steering.ApplyNudge(selfTr.position);
            }

            bool arrived = steering.MoveTowards(
                roamTarget,
                currentSpeed,
                Time.deltaTime,
                cfg.arriveDistance);

            if (arrived)
            {
                roamWaitTimer -= Time.deltaTime;
                if (roamWaitTimer <= 0f) PickRoamTarget();
            }

            return NodeStatus.Running;
        }

        // -----------------------------------------------------------------
        // ROAM WAYPOINT PICKER
        // -----------------------------------------------------------------

        private void PickRoamTarget()
        {
            Vector2 candidate;

            // 30% of the time, bias toward the scout's last-seen spot so
            // the wolf feels like it is hunting, not just wandering.
            if (state.HasLastSeen && Random.value < cfg.lastSeenBiasChance)
            {
                Vector2 offset = Random.insideUnitCircle * cfg.lastSeenBiasRadius;
                candidate = state.LastSeenPos + offset;
            }
            else
            {
                candidate = new Vector2(
                    Random.Range(cfg.minX, cfg.maxX),
                    Random.Range(cfg.minY, cfg.maxY));
            }

            roamTarget = steering.ClampToWorld(candidate);

            roamWaitTimer = cfg.roamWaitTime * Random.Range(0.7f, 1.3f);

            // Pick a slightly different speed every waypoint so the wolf
            // doesn't look mechanical.
            float jitter = 1f + Random.Range(-cfg.speedJitter, cfg.speedJitter);
            currentSpeed = cfg.moveSpeed * jitter;
        }

        /// <summary>
        /// Picks a roam waypoint that is deliberately far from the scout
        /// so the wolf visibly "gives up" after exhausting its patience.
        /// Chosen on the opposite side of the map from the scout's
        /// current position, with some jitter so repeat give-ups don't
        /// always send the wolf to the same corner.
        /// </summary>
        private void PickDisengageRoamTarget()
        {
            Vector2 wolfPos = selfTr.position;
            Vector2 scoutPos = player != null ? (Vector2)player.position : wolfPos;

            float midX = (cfg.minX + cfg.maxX) * 0.5f;
            float midY = (cfg.minY + cfg.maxY) * 0.5f;

            float farX = scoutPos.x < midX ? cfg.maxX : cfg.minX;
            float farY = scoutPos.y < midY ? cfg.maxY : cfg.minY;

            float jitterX = (cfg.maxX - cfg.minX) * 0.15f;
            float jitterY = (cfg.maxY - cfg.minY) * 0.15f;

            Vector2 candidate = new Vector2(
                farX + Random.Range(-jitterX, jitterX),
                farY + Random.Range(-jitterY, jitterY));

            roamTarget    = steering.ClampToWorld(candidate);
            roamWaitTimer = cfg.roamWaitTime * Random.Range(1.2f, 1.8f);

            float jitter = 1f + Random.Range(-cfg.speedJitter, cfg.speedJitter);
            currentSpeed = cfg.moveSpeed * jitter;
        }
    }
}
