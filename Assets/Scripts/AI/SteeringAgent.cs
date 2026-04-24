using UnityEngine;

namespace LostBoyScout.AI
{
    /// <summary>
    /// Shared movement helper used by both ScoutBrain and WolfBrain.
    ///
    /// Responsibilities:
    ///   * <see cref="MoveTowards"/> -- hard MoveTowards with an arrival slow-down ring so
    ///     agents don't overshoot and bounce when they reach their target.
    ///   * World-bound clamping -- every move result is clamped to the
    ///     rectangular world bounds stored on the agent.
    ///   * Stuck detection -- tracks a short sliding window of positions;
    ///     <see cref="HasBeenStuckFor"/> is true when displacement is below a small
    ///     threshold for the requested number of seconds. Brains use this
    ///     to recover when a flee target is pinned against the map edge or
    ///     when two agents collide against each other.
    ///   * <see cref="ApplyNudge"/> -- one-shot perpendicular shove used to
    ///     un-wedge a stuck agent.
    ///   * <see cref="ApplySeparation"/> -- soft push-apart for overlapping agents.
    ///
    /// Not a MonoBehaviour. Created and owned by each brain so stuck-state
    /// doesn't leak across scene reloads.
    /// </summary>
    public class SteeringAgent
    {
        private readonly Transform tr;
        private readonly float minX, maxX, minY, maxY;
        private readonly float arriveRing;
        private readonly float stuckThreshold;

        private Vector2 lastSampledPos;
        private float   sampleAccumulator;
        private float   stuckTimer;
        private Vector2 nudgeDir;
        private float   nudgeUntil;

        public Vector2 LastFacing { get; private set; } = Vector2.right;

        /// <summary>
        /// Create a steering agent bound to the given transform.
        /// <paramref name="arriveRing"/> is the distance from the target at which the
        /// agent starts slowing down so it lands softly instead of overshooting.
        /// <paramref name="stuckThreshold"/> is the world-units displacement below which
        /// the agent is considered "not moving enough" for <see cref="HasBeenStuckFor"/>.
        /// </summary>
        public SteeringAgent(Transform tr,
                             float minX, float maxX, float minY, float maxY,
                             float arriveRing = 1f,
                             float stuckThreshold = 0.15f)
        {
            this.tr             = tr;
            this.minX           = minX;
            this.maxX           = maxX;
            this.minY           = minY;
            this.maxY           = maxY;
            this.arriveRing     = arriveRing;
            this.stuckThreshold = stuckThreshold;

            lastSampledPos = tr.position;
        }

        // -----------------------------------------------------------------
        // MOVEMENT
        // -----------------------------------------------------------------

        /// <summary>
        /// Moves the attached Transform toward <paramref name="target"/> at
        /// <paramref name="speed"/> units per second. When the agent is within
        /// the arrival ring the effective speed is reduced linearly to zero so
        /// the agent settles instead of bouncing.
        /// Returns true when the agent is essentially at the target.
        /// </summary>
        public bool MoveTowards(Vector2 target, float speed, float dt, float arriveDistance)
        {
            Vector2 clampedTarget = ClampToWorld(target);
            Vector2 pos           = tr.position;

            Vector2 toTarget = clampedTarget - pos;
            float   dist     = toTarget.magnitude;

            if (dist <= arriveDistance)
            {
                tr.position = ClampToWorld(clampedTarget);
                return true;
            }

            float effectiveSpeed = speed;
            if (dist < arriveRing)
            {
                float t = Mathf.InverseLerp(arriveDistance, arriveRing, dist);
                effectiveSpeed = Mathf.Lerp(speed * 0.25f, speed, t);
            }

            // Active nudge overrides the straight path for a short window so
            // the agent can un-wedge itself from a corner.
            Vector2 step;
            if (Time.time < nudgeUntil)
            {
                step = nudgeDir * effectiveSpeed * dt;
            }
            else
            {
                step = toTarget.normalized * effectiveSpeed * dt;
            }

            Vector2 newPos = pos + step;
            Vector2 clamped = ClampToWorld(newPos);
            tr.position = clamped;

            Vector2 delta = clamped - pos;
            if (delta.sqrMagnitude > 0.0001f) LastFacing = delta.normalized;

            return false;
        }

        public Vector2 ClampToWorld(Vector2 pos)
        {
            pos.x = Mathf.Clamp(pos.x, minX, maxX);
            pos.y = Mathf.Clamp(pos.y, minY, maxY);
            return pos;
        }

        public Vector2 WorldCenter()
        {
            return new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
        }

        public bool IsNearWorldEdge(Vector2 pos, float margin)
        {
            return pos.x <= minX + margin || pos.x >= maxX - margin ||
                   pos.y <= minY + margin || pos.y >= maxY - margin;
        }

        public float DistanceToNearestEdge(Vector2 pos)
        {
            float dx = Mathf.Min(Mathf.Abs(pos.x - minX), Mathf.Abs(maxX - pos.x));
            float dy = Mathf.Min(Mathf.Abs(pos.y - minY), Mathf.Abs(maxY - pos.y));
            return Mathf.Min(dx, dy);
        }

        // -----------------------------------------------------------------
        // STUCK DETECTION
        // -----------------------------------------------------------------

        /// <summary>
        /// Called every frame by the brain. Maintains a sliding window of
        /// displacement so <see cref="HasBeenStuckFor"/> can answer quickly.
        /// </summary>
        public void SampleStuck(float dt)
        {
            Vector2 pos = tr.position;
            sampleAccumulator += dt;

            // Every 0.25s, measure how far we have drifted since the last sample.
            // If that drift is below the stuck threshold, accumulate stuck time,
            // otherwise reset it.
            if (sampleAccumulator >= 0.25f)
            {
                float drift = Vector2.Distance(pos, lastSampledPos);
                if (drift < stuckThreshold) stuckTimer += sampleAccumulator;
                else                        stuckTimer = 0f;

                lastSampledPos    = pos;
                sampleAccumulator = 0f;
            }
        }

        /// <summary>
        /// True when the agent has barely moved for at least <paramref name="sec"/>
        /// seconds. The brain should react (pick a new target, nudge, etc.) and
        /// then call <see cref="ResetStuck"/> so the timer starts fresh.
        /// </summary>
        public bool HasBeenStuckFor(float sec) { return stuckTimer >= sec; }

        public void ResetStuck()
        {
            stuckTimer        = 0f;
            lastSampledPos    = tr.position;
            sampleAccumulator = 0f;
        }

        /// <summary>
        /// Requests a one-shot nudge for <paramref name="duration"/> seconds
        /// pointing away from <paramref name="awayFrom"/> with a random
        /// perpendicular component so we slide sideways instead of marching
        /// straight back into whatever we were fleeing.
        ///
        /// Edge-aware: any component of the away vector that would push
        /// us THROUGH a world boundary is flipped so the nudge slides
        /// along the edge instead of into it. Without this, a scout
        /// pinned against the east wall with the wolf to the west has
        /// away=(+1, 0) and would just press harder into the wall.
        /// </summary>
        public void ApplyNudge(Vector2 awayFrom, float duration = 0.5f)
        {
            Vector2 pos  = tr.position;
            Vector2 away = pos - awayFrom;
            if (away.sqrMagnitude < 0.0001f) away = Vector2.right;
            away.Normalize();

            const float edgeBuffer = 0.5f;
            if (pos.x >= maxX - edgeBuffer && away.x > 0f) away.x = -away.x;
            if (pos.x <= minX + edgeBuffer && away.x < 0f) away.x = -away.x;
            if (pos.y >= maxY - edgeBuffer && away.y > 0f) away.y = -away.y;
            if (pos.y <= minY + edgeBuffer && away.y < 0f) away.y = -away.y;

            if (away.sqrMagnitude < 0.0001f) away = Vector2.right;
            away.Normalize();

            Vector2 perp = new Vector2(-away.y, away.x);
            if (Random.value < 0.5f) perp = -perp;

            nudgeDir   = (away + perp * 0.5f).normalized;
            nudgeUntil = Time.time + duration;
        }

        // -----------------------------------------------------------------
        // SEPARATION
        // -----------------------------------------------------------------

        /// <summary>
        /// If <paramref name="other"/> is within <paramref name="radius"/>, push this
        /// agent away from it at <paramref name="strength"/> units per second.
        /// </summary>
        public void ApplySeparation(Transform other, float radius, float strength, float dt)
        {
            if (other == null) return;

            Vector2 myPos    = tr.position;
            Vector2 otherPos = other.position;
            float   dist     = Vector2.Distance(myPos, otherPos);

            if (dist < radius && dist > 0.0001f)
            {
                Vector2 pushDir = (myPos - otherPos).normalized;
                Vector2 newPos  = myPos + pushDir * strength * dt;
                tr.position = ClampToWorld(newPos);
            }
        }
    }
}
