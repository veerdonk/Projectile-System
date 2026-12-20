using System;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// <see cref="HitKind.World"/> and <see cref="HitKind.Target"/> hits consume remaining bounce and reflect
    /// velocity around <see cref="HitInfo.Normal"/>, or, with a <see cref="RetargetRadius"/>, turn it toward the
    /// nearest published hit target in range and in sight (ADR-070). The Hit event still fires, so dummy HP still drops
    /// on Target. Despawn is cancelled while remaining is greater than 0.
    /// </summary>
    [Serializable]
    [ModifierStage(RecipeStage.OnHit)]
    public sealed class Bounce : IModifier
    {
        const float SightSkin = 0.01f;

        [SerializeField] int count;

        [Tooltip("Meters. Above 0, a bounce turns toward the nearest published hit target whose aim point is within this distance of the hit point and in sight of it, instead of reflecting. 0 only reflects.")]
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
        /// Meters, default 0. When finite and above 0, a bounce looks for the nearest target published with
        /// <c>IProjectileWorld.SetHitTarget</c> or <c>SetHitTargetCapsule</c> whose aim point (the point Homing steers
        /// to) is within this distance of <see cref="HitInfo.Point"/>, skipping the target just hit and the shot's
        /// <see cref="SpawnRequest.IgnoreTarget"/>. The first one whose aim point the hit point can see past world
        /// colliders on <c>IProjectileWorld.HitLayers</c> gets the shot, at its current speed; with none the shot
        /// reflects. Other targets and shield spheres do not block the sight line. 0 or less only reflects.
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
            context.Velocity = Leave(context.Velocity, context.Hit, context.HitTargets, context.HitQuery, context.InstanceId);
            context.CancelDespawn = true;
        }

        internal static bool WouldSpend(ModifierContext context)
        {
            return context.HasHit && context.RemainingBounce > 0;
        }

        internal void BounceKeepingCharge(ModifierContext context)
        {
            context.Velocity = Leave(context.Velocity, context.Hit, context.HitTargets, context.HitQuery, context.InstanceId);
            context.CancelDespawn = true;
            context.BouncedKeepingCharge = true;
        }

        internal Vector3 Leave(
            Vector3 velocity,
            in HitInfo hit,
            HitTargetCatalog targets,
            IHitQuery sight,
            ProjectileId instanceId)
        {
            if (PulseClock.IsUsableRadius(retargetRadius)
                && targets != null
                && sight != null
                && TryRetarget(hit, retargetRadius, targets, sight, instanceId, out Vector3 direction))
                return direction * velocity.magnitude;

            return Vector3.Reflect(velocity, hit.Normal);
        }

        // Tries candidates nearest first, ties in catalog order, until one is in sight. Each pass takes the nearest
        // candidate after the one the last pass rejected, so nothing is sorted or allocated.
        static bool TryRetarget(
            in HitInfo hit,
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
            Vector3 from = hit.Point + hit.Normal * SightSkin;
            float floorDistance = -1f;
            int floorIndex = -1;
            while (true)
            {
                int best = -1;
                float bestDistance = 0f;
                Vector3 bestAim = default;
                for (int i = 0; i < candidates; i++)
                {
                    targets.WithinAt(i, out TargetId id, out Vector3 aim, out float sqrDistance);
                    if (sqrDistance < floorDistance || (sqrDistance == floorDistance && i <= floorIndex))
                        continue;
                    if (best >= 0 && sqrDistance >= bestDistance)
                        continue;
                    if (sqrDistance < 1e-8f)
                        continue;
                    if (skipHit && id.Equals(hit.TargetId))
                        continue;
                    if (skipShooter && id.Equals(shooter))
                        continue;

                    best = i;
                    bestDistance = sqrDistance;
                    bestAim = aim;
                }

                if (best < 0)
                    return false;

                if (sight.InSight(instanceId, from, bestAim))
                {
                    direction = (bestAim - hit.Point) / Mathf.Sqrt(bestDistance);
                    return true;
                }

                floorDistance = bestDistance;
                floorIndex = best;
            }
        }
    }
}
