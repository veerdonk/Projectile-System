using System;
using System.Runtime.Serialization;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// OnTick: steer toward a homing target. <see cref="TurnRateDegreesPerSecond"/> is the maximum turn in
    /// degrees per second — Homing(100) turns at 100°/s, Homing(10) at 10°/s.
    /// Hitscan uses the same value as the maximum kink in degrees per polyline segment.
    /// Beam steps along the pulse and turns at degrees per second, using distance / speed as the step time,
    /// so the polyline curves the way a Straight shot with this turn rate would.
    /// If spawn did not assign a target,
    /// the first lock is <see cref="ClosestToPointAcquisition"/> when <see cref="SpawnRequest.HomingAcquirePointSet"/>
    /// is true, and <see cref="Acquisition"/> otherwise. After that first lock, empty locks use <see cref="Acquisition"/>.
    /// A lock whose <see cref="TargetId"/> is in neither catalog is dropped the next time Homing runs and re-acquired
    /// through <see cref="Acquisition"/>, never the aim point; with nothing in the cone the instance flies on unlocked.
    /// On Hitscan that covers a spawn-assigned target that is not published when the query resolves.
    /// A lock whose target is still published is kept, even when another candidate is nearer.
    /// A Beam lock set by the four-argument <c>AimBeam</c> is kept when its target is gone. A Beam that drops its
    /// spawn-assigned lock this way self-acquires from then on, like a Beam that was never assigned one.
    /// Candidates are <see cref="IProjectileWorld.SetHomingCandidate"/> poses and published hit-target positions.
    /// The same <see cref="TargetId"/> in both catalogs is one candidate, and the hit-target position wins.
    /// The default acquisition only takes candidates inside <see cref="AcquireHalfAngleDegrees"/> of travel.
    /// A Target hit drops the lock and ignores that TargetId while it stays in front of travel, so a pierce shot
    /// does not re-lock the dummy it is still overlapping. Once it is behind travel it stays a fallback: the default
    /// acquisition locks it only when no other candidate is in the cone. Multiply children spawned by a Target hit
    /// start with that target as their fallback.
    /// On Straight and Arc, while the steering position is beside or behind travel and inside the shot's turning circle
    /// (radius = speed / turn rate in radians per second, on the target's side of travel) the lock is kept and the shot
    /// does not turn: it flies on until the target is on or outside that circle, so it never circles a target it cannot
    /// turn onto. A target in front of travel is always turned toward.
    /// On an Arc that gravity curves, the shot turns toward the direction whose fall passes through the steering position
    /// at its present speed and gravity, not straight at that position, so a shot aimed to fall on its target still does.
    /// Of the two such directions it takes the one nearer to travel, so a lob stays a lob, and the flatter one when the
    /// steeper arc would take longer than the lifetime left. A position out of reach at that speed is turned straight at,
    /// but for one that only the ticks' own error puts out of reach, which gets the direction of the longest reach.
    /// A position whose fall is too small to solve for (almost no gravity, or under a millisecond away) is turned straight at too.
    /// </summary>
    [Serializable]
    [ModifierStage(RecipeStage.OnTick)]
    public sealed class Homing : IModifier, IDeserializationCallback
    {
        static readonly ClosestToPointAcquisition AimPoint = new ClosestToPointAcquisition();

        /// <summary>Half-angle a new Homing starts with. 90 takes every candidate in front of travel.</summary>
        public const float DefaultAcquireHalfAngleDegrees = 90f;

        [SerializeField] float turnRateDegreesPerSecond;
        [SerializeField, Range(0f, 180f)] float acquireHalfAngleDegrees = DefaultAcquireHalfAngleDegrees;
        IHomingAcquisition acquisition;

        public Homing()
        {
            acquisition = new ClosestInTravelDirectionAcquisition();
        }

        public Homing(float turnRateDegreesPerSecond, IHomingAcquisition acquisition = null)
        {
            this.turnRateDegreesPerSecond = turnRateDegreesPerSecond;
            this.acquisition = acquisition ?? new ClosestInTravelDirectionAcquisition();
        }

        /// <summary>
        /// Homing with an acquire cone. <paramref name="acquireHalfAngleDegrees"/> is clamped to 0..180
        /// (<see cref="AcquireHalfAngleDegrees"/>). Null <paramref name="acquisition"/> is closest-in-travel-direction.
        /// </summary>
        public Homing(float turnRateDegreesPerSecond, float acquireHalfAngleDegrees, IHomingAcquisition acquisition = null)
            : this(turnRateDegreesPerSecond, acquisition)
        {
            AcquireHalfAngleDegrees = acquireHalfAngleDegrees;
        }

        /// <summary>
        /// Maximum turn in degrees per second on Straight, Arc, and Beam.
        /// On Hitscan, maximum kink in degrees per polyline segment.
        /// </summary>
        public float TurnRateDegreesPerSecond
        {
            get => turnRateDegreesPerSecond;
            set => turnRateDegreesPerSecond = value;
        }

        /// <summary>
        /// Degrees between travel and the offset to a candidate below which the default acquisition takes it.
        /// Clamped to 0..180 when set: 90 (default) takes every candidate in front of travel, 180 every candidate, 0 none.
        /// A serialized value outside that range is clamped when the acquisition reads it.
        /// Applies to every lock through <see cref="Acquisition"/>, not to the aim-point first lock or a kept lock.
        /// </summary>
        public float AcquireHalfAngleDegrees
        {
            get => acquireHalfAngleDegrees;
            set => acquireHalfAngleDegrees = Mathf.Clamp(value, 0f, 180f);
        }

        /// <summary>
        /// Picks a lock when spawn did not assign one, every empty lock after the first, and a new lock when the
        /// locked target is no longer published.
        /// When <see cref="SpawnRequest.HomingAcquirePointSet"/> is true, the first lock uses
        /// <see cref="ClosestToPointAcquisition"/> instead. Default is closest-in-travel-direction.
        /// </summary>
        public IHomingAcquisition Acquisition => acquisition;

        void IDeserializationCallback.OnDeserialization(object sender)
        {
            if (acquisition == null)
                acquisition = new ClosestInTravelDirectionAcquisition();
        }

        internal static void ReleaseLockOnTargetHit(ref Projectile projectile, in HitInfo hit)
        {
            if (hit.Kind != HitKind.Target)
                return;

            projectile.HomingHasTarget = false;
            projectile.HomingTargetId = default;
            projectile.HomingHasIgnoredTarget = true;
            projectile.HomingIgnoredTargetId = hit.TargetId;
            projectile.HomingIgnoredPassed = false;
        }

        /// <inheritdoc />
        public void Apply(ModifierContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            DropIgnoredIfPassed(context);

            HomingTarget target = context.HomingTarget;
            if (target.IsAssigned && SameTarget(target, context.HomingIgnoredTarget))
            {
                target = default;
                context.HomingTarget = default;
            }

            Vector3 targetPosition = default;
            bool steer = false;
            if (target.IsAssigned)
            {
                if (context.HomingAcquirePointSet)
                    context.HomingAimPointUsed = true;
                steer = context.TryGetSteeringPosition(target, out targetPosition);
                if (!steer && !context.IsHeldLock(target))
                {
                    target = default;
                    context.HomingTarget = default;
                    context.HomingLockDropped = true;
                }
            }

            if (!target.IsAssigned)
            {
                if (!TryAcquireLock(context, out target, out steer, out targetPosition))
                    return;
                context.HomingTarget = target;
                context.NoteHomingAcquired(target);
            }

            if (!steer)
                return;

            Vector3 toTarget = targetPosition - context.Position;
            if (toTarget.sqrMagnitude < 1e-12f)
                return;

            Vector3 current = context.Velocity;
            float speed = current.magnitude;
            if (speed < 1e-6f)
            {
                speed = context.Speed;
                if (speed < 1e-6f)
                    return;
                current = toTarget.normalized * speed;
            }

            Vector3 currentDir = current / speed;
            if (!context.HomingKinks
                && Vector3.Dot(toTarget, currentDir) <= 0f
                && InsideTurnCircle(toTarget, currentDir, TurnRadius(speed, TurnRateDegreesPerSecond)))
                return;

            float maxRadians = TurnRateDegreesPerSecond * context.DeltaTime * Mathf.Deg2Rad;
            if (maxRadians < 0f)
                maxRadians = 0f;

            if (!context.Falls
                || !BallisticAim.TrySolveNearest(
                    toTarget,
                    speed,
                    context.Gravity,
                    currentDir,
                    context.DeltaTime,
                    context.RemainingLifetime,
                    out Vector3 aim))
                aim = toTarget.normalized;

            Vector3 newDir = Vector3.RotateTowards(currentDir, aim, maxRadians, 0f);
            context.Velocity = newDir * speed;
        }

        /// <summary>Meters, or 0 when the shot does not turn or does not move.</summary>
        internal static float TurnRadius(float speed, float turnRateDegreesPerSecond)
        {
            return speed > 0f && turnRateDegreesPerSecond > 0f ? speed / (turnRateDegreesPerSecond * Mathf.Deg2Rad) : 0f;
        }

        /// <summary>
        /// True when a shot flying along <paramref name="travelDirection"/> (unit) cannot turn onto the point at
        /// <paramref name="toTarget"/> from it: the point is inside the circle of <paramref name="turnRadius"/> that
        /// touches travel on the point's side.
        /// </summary>
        internal static bool InsideTurnCircle(Vector3 toTarget, Vector3 travelDirection, float turnRadius)
        {
            if (!(turnRadius > 0f))
                return false;

            float along = Vector3.Dot(toTarget, travelDirection);
            float side = (toTarget - travelDirection * along).magnitude;
            return toTarget.sqrMagnitude < 2f * side * turnRadius;
        }

        bool TryAcquireLock(ModifierContext context, out HomingTarget target, out bool steer, out Vector3 position)
        {
            steer = false;
            position = default;
            if (!TryPick(context, out target))
                return false;

            steer = context.TryGetSteeringPosition(target, out position);
            if (steer || context.IsHeldLock(target))
                return true;

            target = default;
            return false;
        }

        bool TryPick(ModifierContext context, out HomingTarget target)
        {
            if (context.HomingAcquirePointSet && !context.HomingAimPointUsed)
            {
                if (!AimPoint.TryAcquire(context, out target))
                    return false;

                context.HomingAimPointUsed = true;
                return true;
            }

            context.HomingAcquireHalfAngleDegrees = AcquireHalfAngleDegrees;
            return Acquisition.TryAcquire(context, out target) && !SameTarget(target, context.ShooterTarget);
        }

        static void DropIgnoredIfPassed(ModifierContext context)
        {
            HomingTarget ignored = context.HomingIgnoredTarget;
            if (!ignored.IsAssigned)
                return;

            if (!context.TryGetSteeringPosition(ignored, out Vector3 position))
            {
                context.HomingIgnoredTarget = default;
                return;
            }

            Vector3 travel = context.Velocity;
            if (travel.sqrMagnitude < 1e-12f)
                return;

            if (Vector3.Dot(position - context.Position, travel) <= 0f)
            {
                context.HomingFallbackTarget = ignored;
                context.HomingIgnoredTarget = default;
            }
        }

        static bool SameTarget(HomingTarget left, HomingTarget right)
        {
            return left.IsAssigned && right.IsAssigned && left.Id.Equals(right.Id);
        }
    }
}
