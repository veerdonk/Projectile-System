using System;
using System.Collections.Generic;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// Façade for spawn, simulation, hits, and expire. Instances do not tick themselves.
    /// </summary>
    public interface IProjectileWorld
    {
        /// <summary>
        /// Rents an instance from the pool and starts it from <paramref name="request"/>.
        /// <see cref="Delivery.Arc"/> with <see cref="SpawnRequest.HomingAcquirePointSet"/> calls
        /// <see cref="BallisticAim.TrySolve"/> before OnSpawn. Unreachable returns <c>default</c>
        /// and does not raise <see cref="Expired"/>.
        /// <see cref="Delivery.Hitscan"/> runs its polyline inside this call and returns the instance
        /// to the pool before returning, after <see cref="Hit"/> and <see cref="Expired"/> have been raised.
        /// <see cref="Delivery.Beam"/> runs the first pulse inside this call and stays live.
        /// </summary>
        ProjectileId Spawn(in SpawnRequest request);

        /// <summary>
        /// Flies one Straight or Arc instance from <paramref name="request"/> without spawning it and fills
        /// <paramref name="points"/> (cleared first) with the position at the start of every step plus the end point.
        /// The start matches <see cref="Spawn"/>, including the Arc ballistic solve. The shipped <see cref="Speed"/>,
        /// <see cref="Gravity"/>, and <see cref="Size"/> modifiers on OnSpawn and OnTravel apply; other modifiers,
        /// OnTick, OnInterval, and Homing steering do not, so the path is unsteered and a <see cref="Multicast"/> turn
        /// of the main shot is not shown. Each step runs the live tick order and the
        /// live Direct cast, with the request's ignore collider, ignore set, and ignore target.
        /// Returns true when a contact ends the path; its point is the last entry and <paramref name="hit"/> holds it.
        /// Returns false when the lifetime or <see cref="PathPrediction.MaxSteps"/> ends it (the last point is the
        /// position then), and with an empty list for Hitscan, Beam, or an unreachable Arc. Bounce and Pierce do not
        /// continue the path. Raises no events, rents no pool entity, and allocates nothing after warm-up. Safe inside a
        /// <see cref="Hit"/> handler; not re-entrant from <see cref="IDamageable"/> or <see cref="IProjectileProtection"/> code.
        /// A live shot moves by the game's <see cref="Tick"/> dt, so a fixed step can differ from it by a few centimetres.
        /// </summary>
        bool PredictPath(in SpawnRequest request, in PathPrediction settings, List<Vector3> points, out PathHit hit);

        /// <summary>Advances all live instances by <paramref name="dt"/> seconds. Beam pulses that are due run here.</summary>
        void Tick(float dt);

        /// <summary>
        /// Runs OnExpire, returns the instance to the pool, and raises <see cref="Expired"/>.
        /// Unknown or already pooled ids do nothing. Allowed on any live instance, including Beam.
        /// An instance already running its OnExpire (from an event handler) is left to finish it.
        /// </summary>
        void Despawn(ProjectileId id);

        /// <summary>
        /// Moves a live Beam's origin and direction and redraws the polyline. Does not raise
        /// <see cref="Hit"/>. Damage still follows <see cref="Recipe.BeamPulseSeconds"/>.
        /// Other deliveries and unknown ids do nothing. The package does not read the mouse;
        /// the caller copies the current muzzle pose. The homing lock is left as it is.
        /// </summary>
        void AimBeam(ProjectileId id, Vector3 position, Vector3 direction);

        /// <summary>
        /// Same redraw as <see cref="AimBeam(ProjectileId, Vector3, Vector3)"/>, and replaces the Beam's
        /// homing lock with <paramref name="target"/> from that redraw on. A set lock is kept across redraws
        /// and pulses whether or not it is in front of the muzzle; <c>Homing(n)</c> still caps the bend.
        /// A Target hit drops it for the rest of that polyline only; the next pulse starts on it again.
        /// <c>default</c> clears the set lock and any spawn-assigned lock, and the Beam self-acquires again.
        /// <see cref="HomingLocked"/> is raised only when the target differs from the current lock.
        /// Without a <c>Homing</c> modifier the target is stored but does not steer.
        /// Other deliveries and unknown ids do nothing.
        /// </summary>
        void AimBeam(ProjectileId id, Vector3 position, Vector3 direction, HomingTarget target);

        /// <summary>Publishes a live pose Homing can lock onto and steer toward. Call again to move it.</summary>
        void SetHomingCandidate(TargetId id, Vector3 position);

        /// <summary>
        /// Drops a previously published homing pose. Locked instances that used it, and whose id is not a published
        /// hit target, re-acquire through their Homing acquisition on their next tick; a Beam does so on its next pulse,
        /// and keeps a lock set by <c>AimBeam</c>. A Hitscan has already resolved inside <see cref="Spawn"/>.
        /// </summary>
        void RemoveHomingCandidate(TargetId id);

        /// <summary>
        /// Publishes a sphere that Direct casts, <c>AreaEffect</c>, and <c>GroundField</c> treat as
        /// <see cref="HitKind.Target"/>. Call again to move, resize, or change <paramref name="protection"/>.
        /// <paramref name="radius"/> &lt;= 0 removes it. Homing also reads this pose. The same id in
        /// <see cref="SetHomingCandidate"/> is one candidate, and this position wins.
        /// <see cref="ProtectionLevel.Basic"/> matches a Basic collider. <see cref="ProtectionLevel.Strong"/> eats the shot.
        /// </summary>
        void SetHitTarget(TargetId id, Vector3 position, float radius, ProtectionLevel protection = ProtectionLevel.None);

        /// <summary>
        /// Publishes an upright capsule under the same rules as the sphere form of <c>SetHitTarget</c>.
        /// <paramref name="bottom"/> is its lowest point and <paramref name="height"/> its total height including
        /// both caps, as on a <c>CapsuleCollider</c>. A height below twice <paramref name="radius"/> is raised to
        /// that, which is a sphere resting on <paramref name="bottom"/>. Direct casts (Straight, Arc, Hitscan, Beam),
        /// <c>AreaEffect</c>, and <c>GroundField</c> test the capsule; <see cref="HitInfo.Point"/> is the contact on it.
        /// Homing acquires and steers toward the point <paramref name="homingHeight"/> above <paramref name="bottom"/>,
        /// clamped to the capsule. Call either form again to move, resize, or change shape.
        /// </summary>
        void SetHitTarget(
            TargetId id,
            Vector3 bottom,
            float radius,
            float height,
            float homingHeight,
            ProtectionLevel protection = ProtectionLevel.None);

        /// <summary>
        /// Drops a previously published hit volume, sphere or capsule. Locked instances whose id is not also a
        /// homing pose re-acquire through their Homing acquisition on their next tick; a Beam does so on its next pulse,
        /// and keeps a lock set by <c>AimBeam</c>. A Hitscan has already resolved inside <see cref="Spawn"/>.
        /// </summary>
        void RemoveHitTarget(TargetId id);

        /// <summary>
        /// Adds a one-way shield sphere and returns its id (above 0). A Straight or Arc shot whose centre moves from outside
        /// the sphere to inside it during a tick, or passes through it, is stopped where its centre first meets the surface,
        /// and then breaks or bounces by its <see cref="SpawnRequest.ShieldResponse"/>. A shot that starts inside (spawned
        /// there, or moving out) is not affected. Hitscan and Beam polylines end at the crossing whatever the response.
        /// A Direct contact before the crossing hits as usual. Spheres may overlap; each blocks on its own. The sphere stays
        /// until <see cref="RemoveShieldSphere"/>. A non-finite center, or a radius that is not finite and above 0,
        /// adds nothing and returns 0. <see cref="PredictPath"/>, area, and ground queries ignore shields.
        /// </summary>
        int AddShieldSphere(Vector3 center, float radius);

        /// <summary>Removes a shield sphere added by <see cref="AddShieldSphere"/>. Unknown ids do nothing.</summary>
        void RemoveShieldSphere(int id);

        /// <summary>
        /// Ground for <c>GroundField</c> plants. When set and it returns true, a field is centered on the returned
        /// point, lies across the returned normal, and its pulses and occupancy test that plane
        /// (<see cref="GroundField.HeightMargin"/>). Null, the default, or a false return plants at Y = 0 with normal up.
        /// Read at plant time; changing it does not move live fields. When it also implements
        /// <see cref="IGroundFieldAreaSurface"/>, that overload is called with the field's radius instead.
        /// </summary>
        IGroundFieldSurface GroundFieldSurface { get; set; }

        /// <summary>
        /// Layers whose colliders shots can hit. Default every layer. A collider on a layer outside the mask is skipped,
        /// as a trigger is, by Direct sweeps (Straight, Arc, Hitscan, Beam, and so Bounce and Pierce), <c>AreaEffect</c>
        /// bursts and occupancy, <c>GroundField</c> pulses and occupancy, and <see cref="PredictPath"/>. A skip is not a hit.
        /// The layer is the collider's own, not its parent's. Read on every query, so a change applies to live shots
        /// and fields from the next query on; a target inside an occupancy area whose layer is then masked out leaves it
        /// (<see cref="HitSource.OccupancyExit"/>).
        /// Published hit targets (<c>SetHitTarget</c>) and shield spheres have no layer and are not filtered.
        /// </summary>
        LayerMask HitLayers { get; set; }

        /// <summary>
        /// Asked how many times a chance-driven modifier applies on each trigger (ADR-069). Null, the default, applies every
        /// modifier once. The package draws nothing for it. Read on every trigger, so a change applies to live shots.
        /// </summary>
        IModifierProcGate ProcGate { get; set; }

        /// <summary>
        /// Names further contacts inside a target that a Direct hit pierced (ADR-072). Null, the default, is none. Each
        /// contact raises a Direct <see cref="Hit"/> with <see cref="HitInfo.Inner"/> set and uses <see cref="Pierce"/> as a
        /// hit on another target would, the proc gate included; the rest of the OnHit list does not run for it. With no
        /// charge left the shot, or a Hitscan's or Beam's line, ends at the contact. Not asked after a hit that ended or
        /// bounced the shot, nor for World, area, or ground hits, nor by <see cref="PredictPath"/>.
        /// Read on every hit, so a change applies to live shots.
        /// </summary>
        IInnerContactSource InnerContacts { get; set; }

        /// <summary>Raised for each hit produced by the query pipeline.</summary>
        event Action<HitInfo> Hit;

        /// <summary>Raised when an instance is returned to the pool.</summary>
        event Action<ExpireInfo> Expired;

        /// <summary>
        /// Raised after the OnHit list (and after area flush) when a status was requested.
        /// The package does not apply the effect.
        /// </summary>
        event Action<StatusInfo> StatusApplied;

        /// <summary>
        /// Raised once for every instance that becomes live: from <see cref="Spawn"/> and from every
        /// package-made spawn (Multicast extras, Multiply children, other queued spawns). An unreachable
        /// Arc raises nothing. Hitscan raises it before its <see cref="Hit"/> and <see cref="Expired"/>.
        /// Comes before that instance's first <see cref="HomingLocked"/>, <see cref="Hit"/>, or <see cref="Expired"/>.
        /// Raised before OnSpawn runs, so a shot that an <see cref="IMulticastOffsetPattern"/> moves or re-aims reports
        /// the request position and direction.
        /// </summary>
        event Action<SpawnInfo> Spawned;

        /// <summary>
        /// Raised when an instance gets a new Homing lock: assigned at spawn (right after its
        /// <see cref="Spawned"/>), or acquired or re-acquired. Not raised while the same lock is kept.
        /// </summary>
        event Action<HomingLockInfo> HomingLocked;

        /// <summary>
        /// Raised when a ground field is planted, before its immediate pulse. Carries the id that
        /// <see cref="GroundFieldPulsed"/> and <see cref="GroundFieldEnded"/> repeat.
        /// </summary>
        event Action<GroundFieldInfo> GroundFieldPlanted;

        /// <summary>
        /// Raised for every pulse, including one over an empty disk and the immediate pulse inside the plant.
        /// Raised after that pulse's Area <see cref="Hit"/> and <see cref="StatusApplied"/> events, so
        /// <see cref="GroundFieldPulseInfo.TargetsHit"/> is final. Occupancy fields never pulse.
        /// </summary>
        event Action<GroundFieldPulseInfo> GroundFieldPulsed;

        /// <summary>
        /// Raised when a field's lifetime runs out (after any occupancy exit hits) and for each live field
        /// when the world is disposed. <see cref="GroundFieldInfo.Reason"/> says which.
        /// </summary>
        event Action<GroundFieldInfo> GroundFieldEnded;

        /// <summary>
        /// Raised for every <c>AreaEffect</c> overlap that runs, empty or not, before that overlap's Area
        /// <see cref="Hit"/> events. An occupancy overlap raises it only when it is first made, not each tick.
        /// </summary>
        event Action<AreaBurstInfo> AreaBurst;

        /// <summary>
        /// Raised when a shot crosses a shield sphere inward (<see cref="AddShieldSphere"/>), at the crossing.
        /// For a break it comes before that shot's <see cref="Expired"/> (<see cref="ExpireReason.Blocked"/>).
        /// A Beam raises it on every pulse that reaches the shield, not on an <c>AimBeam</c> redraw.
        /// </summary>
        event Action<ShieldBlockInfo> ShieldBlocked;
    }

    /// <summary>Payload for <see cref="IProjectileWorld.StatusApplied"/>.</summary>
    public struct StatusInfo
    {
        /// <summary>Instance that requested the status.</summary>
        public ProjectileId InstanceId;
        /// <summary>Target that was hit.</summary>
        public TargetId TargetId;
        /// <summary>Effect to apply. The package does not call <see cref="IStatusReceiver"/>.</summary>
        public IStatusEffect Effect;
    }

    /// <summary>Input to <see cref="IProjectileWorld.Spawn"/>.</summary>
    public struct SpawnRequest
    {
        /// <summary>Definition for this instance. Not mutated by the world.</summary>
        public Recipe Recipe;
        /// <summary>World-space spawn position.</summary>
        public Vector3 Position;
        /// <summary>Launch direction. Does not need to be normalized.</summary>
        public Vector3 Direction;
        /// <summary>Optional lock. When assigned, Homing skips acquisition.</summary>
        public HomingTarget HomingTarget;
        /// <summary>
        /// When true, Homing’s first lock is the catalog candidate closest to <see cref="HomingAcquirePoint"/>.
        /// The game copies a world point (the package does not read the mouse). Later empty locks still use travel direction.
        /// </summary>
        public bool HomingAcquirePointSet;
        /// <summary>Fire-time world point. Ignored unless <see cref="HomingAcquirePointSet"/> is true.</summary>
        public Vector3 HomingAcquirePoint;
        /// <summary>
        /// Collider that fired this shot. Direct overlap and sweep skip it until the instance body no longer overlaps it.
        /// That skip is not a hit. After the body is clear, a later contact is a normal hit. Null is no skip.
        /// Multicast extras and multiply children copy the skip. Area and ground queries are unchanged.
        /// </summary>
        public Collider IgnoreCollider;
        /// <summary>
        /// Colliders that Direct, area, and ground queries skip for the instance's whole life. A skip is not a hit.
        /// Copied at <see cref="IProjectileWorld.Spawn"/>, so later changes to the caller's list do not affect live shots.
        /// Children (Multicast, Multiply, `RequestSpawn`) copy it. Null or empty means no set. Does not change <see cref="IgnoreCollider"/>.
        /// </summary>
        public IReadOnlyList<Collider> IgnoreColliders;
        /// <summary>
        /// When true, Direct overlap and sweep skip the published hit target <see cref="IgnoreTarget"/> until the instance body
        /// no longer overlaps it, like <see cref="IgnoreCollider"/> for a collider. The skip is not a hit. A Beam arms it again
        /// at the start of every pulse. Homing never acquires that target for the instance's whole life. Children (Multicast,
        /// Multiply, `RequestSpawn`) copy it. Area and ground queries are unchanged. A target that is not published (yet) keeps
        /// the skip armed until it is published and the body has cleared it.
        /// </summary>
        public bool IgnoreTargetSet;
        /// <summary>Hit target that fired this shot. Ignored unless <see cref="IgnoreTargetSet"/> is true.</summary>
        public TargetId IgnoreTarget;
        /// <summary>
        /// What this shot does at a shield sphere (<see cref="IProjectileWorld.AddShieldSphere"/>). Default
        /// <see cref="ShieldResponse.Break"/>. Multicast extras, Multiply children, and other package-made spawns copy it.
        /// Hitscan and Beam always stop at the shield.
        /// </summary>
        public ShieldResponse ShieldResponse;
        internal ProjectileId InheritIgnoreFrom;
        internal ProjectileId ParentId;
        internal SpawnCause Cause;
        internal ChainBudget MulticastChain;
        internal ChainBudget MultiplyChain;
        internal int MultiplyDepth;
        internal bool HomingFallbackSet;
        internal TargetId HomingFallback;
        internal bool LoftTargetSet;
        internal Vector3 LoftTarget;
        internal Quaternion LoftTurn;
    }

    /// <summary>Opaque handle for a live instance.</summary>
    public readonly struct ProjectileId : IEquatable<ProjectileId>
    {
        readonly int value;

        /// <summary>Wraps a world-assigned integer. Do not mint these from game code.</summary>
        public ProjectileId(int value)
        {
            this.value = value;
        }

        public bool Equals(ProjectileId other) => value == other.value;

        public override bool Equals(object obj) => obj is ProjectileId other && Equals(other);

        public override int GetHashCode() => value;

        public static bool operator ==(ProjectileId left, ProjectileId right) => left.Equals(right);

        public static bool operator !=(ProjectileId left, ProjectileId right) => !left.Equals(right);

        public override string ToString() => value.ToString();
    }

    /// <summary>
    /// Homing lock for one instance. When <see cref="IsAssigned"/>, Homing uses this id and does not acquire.
    /// The pose still comes from <see cref="IProjectileWorld.SetHomingCandidate"/>.
    /// </summary>
    public struct HomingTarget
    {
        /// <summary>False means no lock; Homing may acquire.</summary>
        public bool IsAssigned;
        /// <summary>Published through <see cref="IProjectileWorld.SetHomingCandidate"/>.</summary>
        public TargetId Id;

        /// <summary>Assigned lock on <paramref name="id"/>.</summary>
        public static HomingTarget Assigned(TargetId id)
        {
            return new HomingTarget { IsAssigned = true, Id = id };
        }
    }

    /// <summary>Payload for <see cref="IProjectileWorld.Expired"/>.</summary>
    public struct ExpireInfo
    {
        /// <summary>Instance that returned to the pool.</summary>
        public ProjectileId InstanceId;
        /// <summary>Last simulated position, read before the view was released.</summary>
        public Vector3 Position;
        /// <summary>Last simulated travel direction (normalized).</summary>
        public Vector3 Direction;
        /// <summary>Why the instance ended.</summary>
        public ExpireReason Reason;
    }
}
