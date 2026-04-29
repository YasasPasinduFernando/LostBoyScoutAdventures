using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace LostBoyScout.AI
{
    /// <summary>
    /// Tick result for every node in a behaviour tree.
    /// </summary>
    public enum NodeStatus
    {
        /// <summary>Node finished this frame with a positive outcome.</summary>
        Success,
        /// <summary>Node could not run (guard failed or ran out of options).</summary>
        Failure,
        /// <summary>Node is still working and wants to be re-ticked next frame.</summary>
        Running
    }

    /// <summary>
    /// Base class for every node in a behaviour tree. Each tick the node
    /// returns one of the three NodeStatus values; parents short-circuit
    /// based on that result.
    ///
    /// DebugName is used by the debug panel to show which branch of the
    /// tree is currently running.
    /// </summary>
    public abstract class BTNode
    {
        public string DebugName;

        protected BTNode(string name) { DebugName = name; }

        /// <summary>
        /// Tick the node for one frame. A node may start Running and
        /// keep returning Running across many frames until it produces
        /// a Success or Failure. Parents are expected to re-tick a
        /// Running child on the next frame.
        /// </summary>
        public abstract NodeStatus Tick(BTContext ctx);
    }

    /// <summary>
    /// Shared per-tick context. Holds the active-path string builder
    /// that composites write to as they descend so the debug panel can
    /// show "Root/Flee/FleeSticky [Running]".
    /// </summary>
    public class BTContext
    {
        public StringBuilder PathBuilder = new StringBuilder(128);
        public NodeStatus    LastStatus  = NodeStatus.Failure;

        public void Reset()
        {
            PathBuilder.Length = 0;
            LastStatus = NodeStatus.Failure;
        }

        public void AppendPath(string name)
        {
            if (PathBuilder.Length > 0) PathBuilder.Append('/');
            PathBuilder.Append(name);
        }
    }

    // -----------------------------------------------------------------
    // COMPOSITES
    // -----------------------------------------------------------------

    /// <summary>
    /// Selector (priority OR). REACTIVE: every tick, children are
    /// re-evaluated left-to-right from index 0. Returns the first
    /// non-Failure result.
    ///
    /// This is deliberately NOT a latching selector. Latching (re-start
    /// from the previously-running child) breaks priority pre-emption:
    /// e.g. if the scout is running "CrisisWander" on frame N, a
    /// latching selector wouldn't re-check "MoveToVisibleFood" on
    /// frame N+1 -- so food walking into the scout's vision cone would
    /// be ignored until wander somehow Succeeded. Same story for the
    /// wolf: once it started Roam, it would stop re-checking Catch /
    /// Chase and just walk past the scout.
    ///
    /// Per-frame re-evaluation means every condition gets a fair shot
    /// every tick, which is the whole point of a priority tree.
    /// </summary>
    public class Selector : BTNode
    {
        private readonly List<BTNode> children;

        public Selector(string name, params BTNode[] kids) : base(name)
        {
            children = new List<BTNode>(kids);
        }

        public override NodeStatus Tick(BTContext ctx)
        {
            ctx.AppendPath(DebugName);

            for (int i = 0; i < children.Count; i++)
            {
                int markerLen = ctx.PathBuilder.Length;

                NodeStatus s = children[i].Tick(ctx);

                if (s == NodeStatus.Running) return NodeStatus.Running;
                if (s == NodeStatus.Success) return NodeStatus.Success;

                ctx.PathBuilder.Length = markerLen;
            }

            return NodeStatus.Failure;
        }
    }

    /// <summary>
    /// Sequence (AND). REACTIVE: every tick, children are re-evaluated
    /// from the start. Returns the first non-Success result.
    ///
    /// Conditions are re-checked every frame so a guard that becomes
    /// false (e.g. "HungerCrisis" after eating) aborts the sequence on
    /// the same frame, which is the correct behaviour for a game AI.
    /// Actions inside the sequence implement their own per-frame state
    /// (e.g. FleeSticky's cached target) so they don't need the
    /// sequence to "remember" which action was running.
    /// </summary>
    public class Sequence : BTNode
    {
        private readonly List<BTNode> children;

        public Sequence(string name, params BTNode[] kids) : base(name)
        {
            children = new List<BTNode>(kids);
        }

        public override NodeStatus Tick(BTContext ctx)
        {
            ctx.AppendPath(DebugName);

            for (int i = 0; i < children.Count; i++)
            {
                NodeStatus s = children[i].Tick(ctx);

                if (s == NodeStatus.Running) return NodeStatus.Running;
                if (s == NodeStatus.Failure) return NodeStatus.Failure;
            }

            return NodeStatus.Success;
        }
    }

    // -----------------------------------------------------------------
    // DECORATORS
    // -----------------------------------------------------------------

    /// <summary>
    /// Inverts the child's Success/Failure. Running stays Running.
    /// Useful for "NOT" conditions (e.g. "NOT hunger crisis").
    /// </summary>
    public class Inverter : BTNode
    {
        private readonly BTNode child;

        public Inverter(BTNode child) : base("Not(" + child.DebugName + ")")
        {
            this.child = child;
        }

        public override NodeStatus Tick(BTContext ctx)
        {
            ctx.AppendPath(DebugName);
            NodeStatus s = child.Tick(ctx);
            if (s == NodeStatus.Success) return NodeStatus.Failure;
            if (s == NodeStatus.Failure) return NodeStatus.Success;
            return NodeStatus.Running;
        }
    }

    /// <summary>
    /// After the child returns Success, lock the node to Failure for
    /// <c>seconds</c> before re-running the child. Useful for rate-limiting
    /// expensive or jittery actions (e.g. "don't re-pick a wander target
    /// for 2 seconds after the last pick").
    /// </summary>
    public class Cooldown : BTNode
    {
        private readonly BTNode child;
        private readonly float  seconds;
        private float lockoutUntil;

        public Cooldown(float seconds, BTNode child) : base("Cooldown(" + child.DebugName + ")")
        {
            this.child   = child;
            this.seconds = seconds;
        }

        public override NodeStatus Tick(BTContext ctx)
        {
            ctx.AppendPath(DebugName);

            if (Time.time < lockoutUntil) return NodeStatus.Failure;

            NodeStatus s = child.Tick(ctx);
            if (s == NodeStatus.Success) lockoutUntil = Time.time + seconds;
            return s;
        }
    }

    // -----------------------------------------------------------------
    // LEAVES
    // -----------------------------------------------------------------

    /// <summary>
    /// Wraps a predicate. Returns Success when the predicate is true,
    /// Failure otherwise. Never returns Running.
    /// </summary>
    public class ConditionLeaf : BTNode
    {
        private readonly Func<bool> predicate;

        public ConditionLeaf(string name, Func<bool> predicate) : base(name)
        {
            this.predicate = predicate;
        }

        public override NodeStatus Tick(BTContext ctx)
        {
            ctx.AppendPath(DebugName);
            return predicate() ? NodeStatus.Success : NodeStatus.Failure;
        }
    }

    /// <summary>
    /// Wraps a delegate that directly returns a NodeStatus. The delegate
    /// is free to return Running across multiple frames for long-lived
    /// actions (e.g. "move to target until we arrive").
    /// </summary>
    public class ActionLeaf : BTNode
    {
        private readonly Func<NodeStatus> body;

        public ActionLeaf(string name, Func<NodeStatus> body) : base(name)
        {
            this.body = body;
        }

        public override NodeStatus Tick(BTContext ctx)
        {
            ctx.AppendPath(DebugName);
            return body();
        }
    }

    // -----------------------------------------------------------------
    // ROOT / DRIVER
    // -----------------------------------------------------------------

    /// <summary>
    /// Thin wrapper that owns the root node plus the shared BTContext.
    /// Call <see cref="Tick"/> once per frame from MonoBehaviour.Update.
    /// After ticking, <see cref="LastActivePath"/> is a human-readable
    /// string like <c>Root/Escape/FleeSticky</c> for the debug panel.
    /// </summary>
    public class BehaviorTree
    {
        private readonly BTNode    root;
        private readonly BTContext ctx = new BTContext();

        public BehaviorTree(BTNode root) { this.root = root; }

        public NodeStatus LastStatus     { get; private set; } = NodeStatus.Failure;
        public string     LastActivePath { get; private set; } = "";

        public NodeStatus Tick()
        {
            ctx.Reset();
            LastStatus     = root.Tick(ctx);
            LastActivePath = ctx.PathBuilder.ToString();
            return LastStatus;
        }

        /// <summary>
        /// BT path accumulated so far during the current <see cref="Tick"/> call.
        /// Use for debug logs inside action bodies; <see cref="LastActivePath"/> is only
        /// finalized after <see cref="Tick"/> returns.
        /// </summary>
        public string TickPathSoFar => ctx.PathBuilder.ToString();
    }
}
