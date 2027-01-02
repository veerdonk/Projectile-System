using System;
using System.Collections.Generic;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// <see cref="HitKind.World"/> and <see cref="HitKind.Target"/> hits consume remaining bounce and reflect
    /// velocity around <see cref="HitInfo.Normal"/>, or, with a <see cref="RetargetRadius"/>, turn it toward the
    /// published hit target in range and in sight that this shot has not hit yet or hit the longest ago (ADR-070, ADR-073).
    /// Off a World hit the shot leaves with its body clear of the surface (ADR-075). The Hit event still fires, so dummy HP
    /// still drops on Target. Despawn is cancelled while remaining is greater than 0.
    /// </summary>
    [Serializable]
    [ModifierStage(RecipeStage.OnHit)]
    public sealed class Bounce : IModifier
    {
        // Less than the 1 and 2 cm within which a collider or a target just hit still counts as touched, so a slow shot does
        // not hit it again.
        internal const float LeaveGap = 0.005f;
        // The ground pass lasts twice as far as the aim point: there the shot meets a target that ran straight away from it
        // at half its speed.
        const float PassReach = 2f;

        [SerializeField] int count;

        [Tooltip("Meters. Above 0, a bounce turns toward a published hit target whose aim point is within this distance of the hit point and in sight of it, instead of reflecting: the nearest one this shot has not hit yet, else the one it hit the longest ago. 0 only reflects.")]
        [SerializeField] float retargetRadius;

        public Bounce()
        {
        }

        public Bounce(int count)
        {
            this.count = count;
        }

        public Bounce(int count, float retargetRadius)
        {
            this.count = count;
            this.retargetRadius = retargetRadius;
        }

        /// <summary>Hits this instance can still reflect.</summary>
        public int Count
        {
            get => count;
            set => count = value;
        }

        /// <summary>
        /// Meters, default 0. When finite and above 0, a bounce looks for a target published with
        /// <c>IProjectileWorld.SetHitTarget</c> or <c>SetHitTargetCapsule</c> whose aim point (the point Homing steers
        /// to) is within this distance of <see cref="HitInfo.Point"/>, skipping the target just hit and the shot's
        /// <see cref="SpawnRequest.IgnoreTarget"/>. Targets the shot has not hit yet come first, nearest first, then the ones
        /// it hit, the longest ago first (ADR-073). The first one whose aim point the shot can see from where its body
        /// met the surface, past world colliders on <c>IProjectileWorld.HitLayers</c>, gets the shot, at its current speed;
        /// with none the shot reflects. Other targets and shield spheres do not block the sight line. On its way the body
        /// passes over ground its lower half touches. 0 or less only reflects.
        /// <para>A Direct hit counts as hit by the shot, a pierced one included; area damage does not. A spawned child starts
        /// with what its parent had hit and keeps its own order from there. Each Beam pulse starts afresh.</para>
        /// </summary>
        public float RetargetRadius
        {
            get => retargetRadius;
            set => retargetRadius = value;
        }

        /// <inheritdoc />
        public void Apply(ModifierContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));
            if (!WouldSpend(context))
                return;

            context.RemainingBounce--;
            Turn(context);
            context.CancelDespawn = true;
        }

        internal static bool WouldSpend(ModifierContext context)
        {
            return context.HasHit && context.RemainingBounce > 0;
        }

        internal void BounceKeepingCharge(ModifierContext context)
        {
            Turn(context);
            context.CancelDespawn = true;
            context.BouncedKeepingCharge = true;
        }

        void Turn(ModifierContext context)
        {
            context.Velocity = Leave(
                context.Velocity,
                context.Hit,
                context.Radius,
                context.HitTargets,
                context.HitQuery,
                context.InstanceId,
                out Vector3 offset,
                out bool retargeted);
            context.LeaveOffset = offset;
            context.Retargeted = retargeted;
        }

        internal Vector3 Leave(
            Vector3 velocity,
            in HitInfo hit,
            float bodyRadius,
            HitTargetCatalog targets,
            IHitQuery sight,
            ProjectileId instanceId,
            out Vector3 offset,
            out bool retargeted)
        {
            float gap = bodyRadius + LeaveGap;
            Vector3 up = hit.ContactNormal != Vector3.zero ? hit.ContactNormal : hit.Normal;
            offset = up * gap;
            Vector3 direction = default;
            retargeted = PulseClock.IsUsableRadius(retargetRadius)
                && targets != null
                && sight != null
                && TryRetarget(hit, up, gap, retargetRadius, targets, sight, instanceId, out direction);
            if (retargeted)
                return direction * velocity.magnitude;

            if (hit.Kind != HitKind.World)
                offset = default;
            sight?.EndGroundPass(instanceId, keepIgnore: true);
            return Vector3.Reflect(velocity, hit.Normal);
        }

        // Tries candidates by hit rank, then nearest first, ties in catalog order, until one is in sight. Each pass takes
        // the first candidate after the one the last pass rejected, so nothing is sorted or allocated.
        static bool TryRetarget(
            in HitInfo hit,
            Vector3 up,
            float gap,
            float radius,
            HitTargetCatalog targets,
            IHitQuery sight,
            ProjectileId instanceId,
            out Vector3 direction)
        {
            direction = default;
            int candidates = targets.GatherWithin(hit.Point, radius);
            if (candidates == 0)
                return false;

            bool skipHit = hit.Kind == HitKind.Target;
            bool skipShooter = targets.TryGetShooter(instanceId, out TargetId shooter);
            Vector3 from = hit.Point + up * gap;
            List<TargetId> hits = targets.HitsOf(instanceId);
            var floor = new PickOrder(int.MinValue, 0f, -1);
            while (true)
            {
                int best = -1;
                PickOrder bestOrder = default;
                Vector3 bestAim = default;
                for (int i = 0; i < candidates; i++)
                {
                    targets.WithinAt(i, out TargetId id, out Vector3 aim, out float sqrDistance);
                    aim = LiftOff(aim, hit.Point, up, gap);
                    // The body is already there, so no direction leads to it.
                    if ((aim - from).sqrMagnitude < gap * gap)
                        continue;
                    if (skipHit && id.Equals(hit.TargetId))
                        continue;
                    if (skipShooter && id.Equals(shooter))
                        continue;

                    var order = new PickOrder(hits == null ? -1 : hits.IndexOf(id), sqrDistance, i);
                    if (!floor.Before(order) || (best >= 0 && !order.Before(bestOrder)))
                        continue;

                    best = i;
                    bestOrder = order;
                    bestAim = aim;
                }

                if (best < 0)
                    return false;

                if (sight.InSight(instanceId, from, bestAim))
                {
                    float distance = Vector3.Distance(from, bestAim);
                    direction = (bestAim - from) / distance;
                    sight.PassOverGround(instanceId, from, distance * PassReach);
                    return true;
                }

                floor = bestOrder;
            }
        }

        // An aim point nearer to the surface just left than the body's radius would sink the body into it. The body flies
        // level to the point above it instead, at most the gap away, so it still touches the target around it.
        static Vector3 LiftOff(Vector3 aim, Vector3 surface, Vector3 up, float gap)
        {
            float height = Vector3.Dot(aim - surface, up);
            return height > 0f && height < gap ? aim + up * (gap - height) : aim;
        }

        readonly struct PickOrder
        {
            readonly int rank;
            readonly float sqrDistance;
            readonly int index;

            public PickOrder(int rank, float sqrDistance, int index)
            {
                this.rank = rank;
                this.sqrDistance = sqrDistance;
                this.index = index;
            }

            public bool Before(in PickOrder other)
            {
                if (rank != other.rank)
                    return rank < other.rank;
                if (sqrDistance != other.sqrDistance)
                    return sqrDistance < other.sqrDistance;
                return index < other.index;
            }
        }
    }
}
