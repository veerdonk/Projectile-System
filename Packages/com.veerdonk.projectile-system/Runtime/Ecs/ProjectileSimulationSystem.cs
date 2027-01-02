using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    sealed class SimulationBridge
    {
        public IHitQuery HitQuery;
        public RecipeStore Recipes;
        public ProjectilePool Pool;
        public ModifierContext ModifierContext;
        public IModifierProcGate ProcGate;
        public IInnerContactSource InnerContacts;
        public System.Action<HitInfo> Hit;
        public System.Action<ExpireInfo> Expired;
        public System.Action<HomingLockInfo> HomingLocked;
        public System.Action<StatusInfo> StatusApplied;
        public System.Action<AreaBurstInfo> AreaBurst;
        public GroundFieldSet GroundFields;
        public ShieldSphereSet Shields;
        public System.Action<ShieldBlockInfo> ShieldBlocked;
        public readonly List<ProjectileId> RetiredIds = new List<ProjectileId>();
        // Enabled pooled entities by the id they carry: added where a rent gets its id, removed where it is returned.
        public readonly Dictionary<ProjectileId, Entity> LiveEntities = new Dictionary<ProjectileId, Entity>();
    }

    [DisableAutoCreation]
    partial class ProjectileSimulationSystem : SystemBase
    {
        const int OccupancyOnTravel = 1;
        const int OccupancyOnTick = 2;
        const int OccupancyOnInterval = 3;
        const int OccupancyOnHit = 4;
        const int OccupancyOnExpire = 5;
        const int MaxInnerContacts = 64;

        List<HitInfo> overlapResults = new List<HitInfo>();
        List<Vector3> beamPoints = new List<Vector3>();
        internal IReadOnlyList<Vector3> BeamPoints => beamPoints;
        HashSet<TargetId> seenAreaTargets = new HashSet<TargetId>();
        TargetSet occupancyCurrent = new TargetSet();
        readonly List<int> expiringIds = new List<int>();
        readonly Dictionary<OccupancyKey, OccupancyState> occupancyInside = new Dictionary<OccupancyKey, OccupancyState>();
        readonly List<HitInfo> noOverlaps = new List<HitInfo>();
        int occupancyFlush;
        readonly Dictionary<ProjectileId, List<OccupancyKey>> occupancyKeysByInstance = new Dictionary<ProjectileId, List<OccupancyKey>>();
        readonly Stack<List<OccupancyKey>> spareOccupancyKeys = new Stack<List<OccupancyKey>>();
        readonly List<NestedFrame> nestedFrames = new List<NestedFrame>();
        int nestedDepth;

        public SimulationBridge Bridge;

        sealed class NestedFrame
        {
            public ModifierContext OuterContext;
            public ModifierContext Context;
            public List<HitInfo> OverlapResults = new List<HitInfo>();
            public List<Vector3> BeamPoints = new List<Vector3>();
            public HashSet<TargetId> SeenAreaTargets = new HashSet<TargetId>();
            public TargetSet OccupancyCurrent = new TargetSet();
            public float BeamDrawCap;
            public bool HasPendingShieldStop;
            public ShieldBlockInfo PendingShieldStop;
        }

        /// <summary>
        /// Gives a Spawn made from an event handler its own modifier context and scratch, so the shot being resolved keeps
        /// its outputs. The random stream stays shared. Pair with <see cref="ExitNested"/>.
        /// </summary>
        internal void EnterNested()
        {
            if (nestedDepth == nestedFrames.Count)
                nestedFrames.Add(new NestedFrame());
            NestedFrame frame = nestedFrames[nestedDepth++];

            ModifierContext outer = Bridge.ModifierContext;
            if (frame.Context == null)
                frame.Context = outer.CreateNested();
            frame.Context.TakeRandom(outer);
            frame.OuterContext = outer;
            Bridge.ModifierContext = frame.Context;

            SwapScratch(frame);
            frame.BeamDrawCap = beamDrawCap;
            frame.HasPendingShieldStop = hasPendingShieldStop;
            frame.PendingShieldStop = pendingShieldStop;
        }

        internal void ExitNested()
        {
            NestedFrame frame = nestedFrames[--nestedDepth];
            frame.OuterContext.TakeRandom(Bridge.ModifierContext);
            Bridge.ModifierContext = frame.OuterContext;
            frame.OuterContext = null;

            SwapScratch(frame);
            frame.OverlapResults.Clear();
            frame.BeamPoints.Clear();
            frame.SeenAreaTargets.Clear();
            frame.OccupancyCurrent.Clear();
            beamDrawCap = frame.BeamDrawCap;
            hasPendingShieldStop = frame.HasPendingShieldStop;
            pendingShieldStop = frame.PendingShieldStop;
        }

        void SwapScratch(NestedFrame frame)
        {
            (overlapResults, frame.OverlapResults) = (frame.OverlapResults, overlapResults);
            (beamPoints, frame.BeamPoints) = (frame.BeamPoints, beamPoints);
            (seenAreaTargets, frame.SeenAreaTargets) = (frame.SeenAreaTargets, seenAreaTargets);
            (occupancyCurrent, frame.OccupancyCurrent) = (frame.OccupancyCurrent, occupancyCurrent);
        }

        protected override void OnUpdate()
        {
            Dependency.Complete();
            if (Bridge == null)
                return;

            float dt = SystemAPI.GetSingleton<SimDeltaTime>().Value;
            EntityManager em = EntityManager;

            var expire = new NativeList<Entity>(Allocator.Temp);
            foreach (var (projectile, entity) in SystemAPI.Query<RefRO<Projectile>>().WithEntityAccess())
            {
                if (projectile.ValueRO.RemainingLifetime <= 0f)
                    expire.Add(entity);
            }

            for (int i = 0; i < expire.Length; i++)
                Despawn(expire[i], runOnHit: false, default, reason: ExpireReason.Lifetime);
            expire.Dispose();

            var live = new NativeList<Entity>(Allocator.Temp);
            foreach (var (_, entity) in SystemAPI.Query<RefRO<Projectile>>().WithEntityAccess())
                live.Add(entity);

            for (int i = 0; i < live.Length; i++)
            {
                Entity entity = live[i];
                if (!em.Exists(entity) || !em.IsEnabled(entity))
                    continue;

                Projectile projectile = em.GetComponentData<Projectile>(entity);
                Recipe recipe = Bridge.Recipes.Get(projectile.RecipeIndex);
                RunStage(recipe.OnTick, RecipeStage.OnTick, entity, hasHit: false, default, dt);
                FlushAreaOverlaps(entity, OccupancyOnTick);
                RunIntervals(entity, dt);
            }

            new IntegrateJob { Dt = dt }.ScheduleParallel();
            Dependency.Complete();

            for (int i = 0; i < live.Length; i++)
            {
                Entity entity = live[i];
                if (!em.Exists(entity) || !em.IsEnabled(entity))
                    continue;
                TryMoveOrHit(entity);
            }

            for (int i = 0; i < live.Length; i++)
            {
                Entity entity = live[i];
                if (!em.Exists(entity) || !em.IsEnabled(entity))
                    continue;

                PulseBeamIfDue(entity);
            }

            live.Dispose();
        }

        internal void RunSpawnStages(Entity entity, int multicastGenerationsLeft)
        {
            Projectile projectile = EntityManager.GetComponentData<Projectile>(entity);
            Recipe recipe = Bridge.Recipes.Get(projectile.RecipeIndex);
            Bridge.ModifierContext.MulticastGenerationsForExtras = multicastGenerationsLeft - 1;
            RunStage(recipe.OnSpawn, RecipeStage.OnSpawn, entity, hasHit: false, default, dt: 0f, skipMulticast: multicastGenerationsLeft <= 0);
            RunStage(recipe.OnTravel, RecipeStage.OnTravel, entity, hasHit: false, default, dt: 0f);
            FlushAreaOverlaps(entity, OccupancyOnTravel);
            FlushGroundFields(entity);
        }

        internal void DespawnInstance(Entity entity)
        {
            Despawn(entity, runOnHit: false, default, reason: ExpireReason.Despawned);
        }

        /// <summary>
        /// One polyline of Radius SphereCasts, then pool. Homing on OnTick is max degrees of kink
        /// per segment (dt = 1). Length is Recipe.MaxRange, or 10 km when that is &lt;= 0.
        /// </summary>
        internal void ResolveHitscan(Entity entity)
        {
            ResolvePolyline(entity, keepInstance: false);
        }

        /// <summary>
        /// One Beam pulse, then restore the spawn pose. Pierce does not pool the instance.
        /// Homing steps along the polyline and turns at degrees per second (dt = distance / speed).
        /// </summary>
        internal void PulseBeam(Entity entity)
        {
            ResolvePolyline(entity, keepInstance: true);
        }

        internal void AnchorBeam(Entity entity)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(entity) || !em.IsEnabled(entity))
                return;

            Projectile projectile = em.GetComponentData<Projectile>(entity);
            ProjectileVelocity velocity = em.GetComponentData<ProjectileVelocity>(entity);
            float3 direction = velocity.Value;
            if (math.lengthsq(direction) < 1e-12f)
                direction = new float3(0f, 0f, 1f);
            else
                direction = math.normalize(direction);

            projectile.BeamOrigin = em.GetComponentData<ProjectilePosition>(entity).Value;
            projectile.BeamDirection = direction;
            em.SetComponentData(entity, projectile);
        }

        internal void AimBeam(
            Entity entity,
            Vector3 position,
            Vector3 direction,
            HomingTarget target = default,
            bool setTarget = false)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(entity) || !em.IsEnabled(entity))
                return;

            Projectile projectile = em.GetComponentData<Projectile>(entity);
            if (projectile.Delivery != Delivery.Beam)
                return;

            float3 origin = new float3(position.x, position.y, position.z);
            float3 dir = new float3(direction.x, direction.y, direction.z);
            if (math.lengthsq(dir) < 1e-12f)
                dir = new float3(0f, 0f, 1f);
            else
                dir = math.normalize(dir);

            projectile.BeamOrigin = origin;
            projectile.BeamDirection = dir;
            bool lockChanged = setTarget && SetBeamLock(ref projectile, target);
            em.SetComponentData(entity, projectile);
            if (lockChanged)
            {
                Bridge.HomingLocked?.Invoke(new HomingLockInfo
                {
                    InstanceId = new ProjectileId(projectile.Id),
                    TargetId = target.Id,
                    Position = position,
                    Kind = HomingLockKind.Assigned
                });
                if (!em.Exists(entity) || !em.IsEnabled(entity)
                    || em.GetComponentData<Projectile>(entity).Id != projectile.Id)
                    return;
            }

            ResolvePolyline(entity, keepInstance: true, raiseContacts: false);
        }

        const float uncappedDrawLength = 40f;
        float beamDrawCap;
        bool hasPendingShieldStop;
        ShieldBlockInfo pendingShieldStop;

        void ResolvePolyline(Entity entity, bool keepInstance, bool raiseContacts = true)
        {
            const float defaultRange = 10000f;
            const int maxSegments = 32;
            const int maxCurveSteps = 128;
            const float curveStep = 0.5f;
            beamPoints.Clear();
            hasPendingShieldStop = false;
            if (keepInstance)
                PrepareBeamPulse(entity);

            EntityManager em = EntityManager;
            if (!em.Exists(entity) || !em.IsEnabled(entity))
                return;

            Projectile seeded = em.GetComponentData<Projectile>(entity);
            Recipe seededRecipe = Bridge.Recipes.Get(seeded.RecipeIndex);
            bool capped = seededRecipe.MaxRange > 0f;
            float remaining = capped ? seededRecipe.MaxRange : defaultRange;
            beamDrawCap = capped ? remaining : uncappedDrawLength;
            bool curve = keepInstance && HasHoming(seededRecipe);

            int limit = curve ? maxCurveSteps : maxSegments;
            bool capturedMuzzleLock = false;
            bool pastHit = false;
            for (int segment = 0; segment < limit && remaining > 1e-4f; segment++)
            {
                if (!em.Exists(entity) || !em.IsEnabled(entity))
                    return;

                Projectile projectile = em.GetComponentData<Projectile>(entity);
                Recipe recipe = Bridge.Recipes.Get(projectile.RecipeIndex);
                Vector3 velocityBefore = ToVector3(em.GetComponentData<ProjectileVelocity>(entity).Value);
                Vector3 directionBefore = velocityBefore.sqrMagnitude > 1e-12f
                    ? velocityBefore.normalized
                    : Vector3.forward;

                bool bend = curve && segment > 0;
                float step = curve ? Mathf.Min(curveStep, remaining) : remaining;
                float speed = projectile.Speed > 1e-3f ? projectile.Speed : 1f;
                float allowedTurn = bend ? Mathf.Max(0f, HomingTurnDegrees(recipe)) * (step / speed) : 0f;
                if (bend || !curve)
                    KinkHitscan(entity, recipe, curve ? step / speed : 1f);
                if (bend && !pastHit && !capturedMuzzleLock)
                {
                    RememberBeamLock(entity);
                    capturedMuzzleLock = true;
                }

                projectile = em.GetComponentData<Projectile>(entity);
                Vector3 origin = ToVector3(em.GetComponentData<ProjectilePosition>(entity).Value);
                Vector3 velocity = ToVector3(em.GetComponentData<ProjectileVelocity>(entity).Value);
                Vector3 direction = velocity.sqrMagnitude > 1e-12f ? velocity.normalized : Vector3.forward;
                float turned = Vector3.Angle(directionBefore, direction);
                bool reachedAim = !curve || (bend && (allowedTurn <= 0.05f || turned + 0.05f < allowedTurn));
                float castDistance = reachedAim || segment >= limit - 1 ? remaining : step;
                if (keepInstance)
                    AppendBeamPoint(origin);

                bool shielded = TryFindShieldEntry(
                    origin,
                    origin + direction * castDistance,
                    out float shieldFraction,
                    out ShieldBlockInfo block);
                if (!Bridge.HitQuery.TryCast(
                        new ProjectileId(projectile.Id),
                        origin,
                        direction,
                        shielded ? castDistance * shieldFraction : castDistance,
                        projectile.Radius,
                        out HitInfo hit))
                {
                    if (shielded)
                    {
                        StopPolylineAtShield(entity, projectile.Id, keepInstance, raiseContacts, origin, block);
                        return;
                    }

                    bool partial = curve && castDistance < remaining - 1e-3f;
                    if (partial)
                    {
                        Vector3 end = origin + direction * castDistance;
                        AppendBeamPoint(end);
                        AdvanceBeam(entity, end);
                        remaining -= castDistance;
                        continue;
                    }

                    if (keepInstance)
                    {
                        AppendBeamSpan(origin, origin + direction * remaining);
                        FinishBeamPulse(entity);
                    }
                    else
                        Despawn(entity, runOnHit: false, default, reason: ExpireReason.HitscanEnd);

                    return;
                }

                hit.Damage = projectile.Damage;
                hit.CriticalChance = projectile.CriticalChance;
                hit.EffectRadius = projectile.EffectRadius;
                hit.Source = HitSource.Direct;
                if (keepInstance)
                    AppendBeamSpan(origin, hit.Point);

                float reachInside = remaining - Mathf.Max(0f, Vector3.Dot(hit.Point - origin, direction));
                bool continuePolyline = raiseContacts
                    ? Despawn(entity, runOnHit: true, hit, expireInstance: !keepInstance, reachInside: reachInside)
                    : PreviewBeamContact(entity, hit, reachInside);
                if (!em.Exists(entity) || !em.IsEnabled(entity))
                    return;
                if (!continuePolyline)
                {
                    if (keepInstance)
                        FinishBeamPulse(entity);
                    return;
                }

                if (hasPendingShieldStop)
                {
                    hasPendingShieldStop = false;
                    StopPolylineAtShield(entity, projectile.Id, keepInstance, raiseContacts, hit.Point, pendingShieldStop);
                    return;
                }

                pastHit = true;
                float traveled = Vector3.Dot(hit.Point - origin, direction);
                if (traveled < 0.01f)
                    traveled = 0.01f;
                remaining -= traveled;
            }

            if (!em.Exists(entity) || !em.IsEnabled(entity))
                return;

            if (keepInstance)
                FinishBeamPulse(entity);
            else
                Despawn(entity, runOnHit: false, default, reason: ExpireReason.HitscanEnd);
        }

        void StopPolylineAtShield(
            Entity entity,
            int instanceId,
            bool keepInstance,
            bool raiseContacts,
            Vector3 origin,
            ShieldBlockInfo block)
        {
            EntityManager em = EntityManager;
            block.InstanceId = new ProjectileId(instanceId);
            block.Outcome = HitOutcome.Ended;
            if (keepInstance)
            {
                AppendBeamSpan(origin, block.Position);
                if (raiseContacts)
                    Bridge.ShieldBlocked?.Invoke(block);
                if (IsLive(entity, instanceId))
                    FinishBeamPulse(entity);
                return;
            }

            AdvanceBeam(entity, block.Position);
            Bridge.ShieldBlocked?.Invoke(block);
            if (IsLive(entity, instanceId))
                ReturnToPool(entity, em.GetComponentData<Projectile>(entity), ExpireReason.Blocked);
        }

        bool TryFindShieldEntry(Vector3 from, Vector3 to, out float fraction, out ShieldBlockInfo block)
        {
            block = default;
            fraction = 1f;
            if (Bridge.Shields == null
                || !Bridge.Shields.TryFindEntry(from, to, out fraction, out int shieldId, out Vector3 point, out Vector3 normal))
                return false;

            block.ShieldId = shieldId;
            block.Position = point;
            block.Normal = normal;
            return true;
        }

        void BlockAtShield(Entity entity, in Projectile projectile, Vector3 velocity, ShieldBlockInfo block)
        {
            const float clearance = 1e-3f;
            EntityManager em = EntityManager;
            bool bounce = projectile.ShieldResponse == ShieldResponse.Bounce;
            Vector3 position = bounce ? block.Position + block.Normal * clearance : block.Position;
            var p = new float3(position.x, position.y, position.z);
            em.SetComponentData(entity, new ProjectilePosition { Value = p });
            em.SetComponentData(entity, new ProjectileCandidate { Value = p });
            if (bounce && Vector3.Dot(velocity, block.Normal) < 0f)
            {
                Bridge.HitQuery?.EndGroundPass(new ProjectileId(projectile.Id), keepIgnore: false);
                velocity = Vector3.Reflect(velocity, block.Normal);
                em.SetComponentData(entity, new ProjectileVelocity { Value = new float3(velocity.x, velocity.y, velocity.z) });
            }

            block.InstanceId = new ProjectileId(projectile.Id);
            block.Outcome = bounce ? HitOutcome.Bounced : HitOutcome.Ended;
            Bridge.ShieldBlocked?.Invoke(block);
            if (!IsLive(entity, projectile.Id))
                return;

            if (bounce)
            {
                if (Bridge.Pool.TryGetView(entity, out ProjectileView view))
                    view.SetPose(position, velocity);
                return;
            }

            ReturnToPool(entity, em.GetComponentData<Projectile>(entity), ExpireReason.Blocked);
        }

        bool IsLive(Entity entity, int instanceId)
        {
            EntityManager em = EntityManager;
            return em.Exists(entity) && em.IsEnabled(entity) && em.GetComponentData<Projectile>(entity).Id == instanceId;
        }

        void AdvanceBeam(Entity entity, Vector3 position)
        {
            float3 point = new float3(position.x, position.y, position.z);
            EntityManager.SetComponentData(entity, new ProjectilePosition { Value = point });
            EntityManager.SetComponentData(entity, new ProjectileCandidate { Value = point });
        }

        static bool HasHoming(Recipe recipe)
        {
            IModifier[] onTick = recipe.OnTick;
            if (onTick == null)
                return false;

            for (int i = 0; i < onTick.Length; i++)
            {
                if (onTick[i] is Homing)
                    return true;
            }

            return false;
        }

        static float HomingTurnDegrees(Recipe recipe)
        {
            IModifier[] onTick = recipe.OnTick;
            if (onTick == null)
                return 0f;

            float sum = 0f;
            for (int i = 0; i < onTick.Length; i++)
            {
                if (onTick[i] is Homing homing)
                    sum += homing.TurnRateDegreesPerSecond;
            }

            return sum;
        }

        void PulseBeamIfDue(Entity entity)
        {
            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            if (projectile.Delivery != Delivery.Beam)
                return;

            Recipe recipe = Bridge.Recipes.Get(projectile.RecipeIndex);
            float period = recipe.BeamPulseSeconds;
            if (!(period > 0f))
            {
                PulseBeam(entity);
                return;
            }

            int guard = 0;
            while (em.Exists(entity) && em.IsEnabled(entity) && guard < 8)
            {
                projectile = em.GetComponentData<Projectile>(entity);
                if (projectile.BeamPulseElapsed < period)
                    break;

                PulseBeam(entity);
                if (!em.Exists(entity) || !em.IsEnabled(entity))
                    return;

                projectile = em.GetComponentData<Projectile>(entity);
                projectile.BeamPulseElapsed -= period;
                if (projectile.BeamPulseElapsed < 0f)
                    projectile.BeamPulseElapsed = 0f;
                em.SetComponentData(entity, projectile);
                guard++;
            }
        }

        void PrepareBeamPulse(Entity entity)
        {
            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            Recipe recipe = Bridge.Recipes.Get(projectile.RecipeIndex);
            ReadHitRemaining(recipe, out int remainingPierce, out int remainingBounce);
            projectile.RemainingPierce = remainingPierce;
            projectile.RemainingBounce = remainingBounce;
            projectile.HomingAimPointUsed = false;
            if (projectile.BeamSetLockSet)
            {
                projectile.HomingHasTarget = true;
                projectile.HomingTargetId = projectile.BeamSetLockId;
                projectile.HomingHasIgnoredTarget = false;
                projectile.HomingAimPointUsed = true;
            }
            else if (!projectile.HomingAssignedAtSpawn)
            {
                if (BeamLockStillAhead(projectile))
                {
                    projectile.HomingHasTarget = true;
                    projectile.HomingTargetId = projectile.BeamHomingLockId;
                    projectile.HomingHasIgnoredTarget = false;
                    projectile.HomingAimPointUsed = true;
                }
                else
                {
                    projectile.HomingHasTarget = false;
                    projectile.HomingHasIgnoredTarget = false;
                    projectile.BeamHomingLockSet = false;
                }
            }

            if (Bridge.HitQuery != null)
                Bridge.HitQuery.ClearIgnore(new ProjectileId(projectile.Id));

            em.SetComponentData(entity, projectile);
            float3 direction = projectile.BeamDirection;
            if (math.lengthsq(direction) < 1e-12f)
                direction = new float3(0f, 0f, 1f);
            float speed = projectile.Speed > 0f ? projectile.Speed : 1f;
            float3 velocity = direction * speed;
            em.SetComponentData(entity, new ProjectilePosition { Value = projectile.BeamOrigin });
            em.SetComponentData(entity, new ProjectileVelocity { Value = velocity });
            em.SetComponentData(entity, new ProjectileCandidate { Value = projectile.BeamOrigin });
        }

        /// <summary>Writes the set lock onto the row. Returns true when the lock changed, so the caller raises HomingLocked.</summary>
        static bool SetBeamLock(ref Projectile projectile, HomingTarget target)
        {
            if (!target.IsAssigned)
            {
                projectile.BeamSetLockSet = false;
                projectile.BeamSetLockId = default;
                projectile.HomingAssignedAtSpawn = false;
                projectile.BeamHomingLockSet = false;
                projectile.BeamHomingLockId = default;
                projectile.HomingHasTarget = false;
                projectile.HomingTargetId = default;
                projectile.HomingHasIgnoredTarget = false;
                projectile.HomingIgnoredTargetId = default;
                return false;
            }

            bool changed = !CurrentBeamLock(projectile, out TargetId current) || !current.Equals(target.Id);
            projectile.BeamSetLockSet = true;
            projectile.BeamSetLockId = target.Id;
            projectile.HomingHasTarget = true;
            projectile.HomingTargetId = target.Id;
            projectile.HomingHasIgnoredTarget = false;
            projectile.HomingIgnoredTargetId = default;
            return changed;
        }

        static bool CurrentBeamLock(in Projectile projectile, out TargetId id)
        {
            if (projectile.BeamSetLockSet)
            {
                id = projectile.BeamSetLockId;
                return true;
            }

            if (projectile.HomingHasTarget)
            {
                id = projectile.HomingTargetId;
                return true;
            }

            if (projectile.BeamHomingLockSet)
            {
                id = projectile.BeamHomingLockId;
                return true;
            }

            id = default;
            return false;
        }

        void RememberBeamLock(Entity entity)
        {
            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            if (!projectile.HomingHasTarget || projectile.HomingAssignedAtSpawn || projectile.BeamSetLockSet)
                return;

            projectile.BeamHomingLockSet = true;
            projectile.BeamHomingLockId = projectile.HomingTargetId;
            em.SetComponentData(entity, projectile);
        }

        bool BeamLockStillAhead(in Projectile projectile)
        {
            if (!projectile.BeamHomingLockSet || Bridge.ModifierContext == null)
                return false;

            if (!Bridge.ModifierContext.TryGetSteeringPosition(
                    HomingTarget.Assigned(projectile.BeamHomingLockId),
                    out Vector3 position))
                return false;

            Vector3 forward = ToVector3(projectile.BeamDirection);
            Vector3 to = position - ToVector3(projectile.BeamOrigin);
            if (forward.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f)
                return false;

            return Vector3.Dot(to.normalized, forward.normalized) > 0.5f;
        }

        void FinishBeamPulse(Entity entity)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(entity) || !em.IsEnabled(entity))
                return;

            if (Bridge.Pool.TryGetView(entity, out ProjectileView view))
                view.SetBeamSegments(beamPoints, em.GetComponentData<Projectile>(entity).Radius);

            Projectile projectile = em.GetComponentData<Projectile>(entity);
            float3 direction = projectile.BeamDirection;
            if (math.lengthsq(direction) < 1e-12f)
                direction = new float3(0f, 0f, 1f);
            float speed = projectile.Speed > 0f ? projectile.Speed : 1f;
            em.SetComponentData(entity, new ProjectilePosition { Value = projectile.BeamOrigin });
            em.SetComponentData(entity, new ProjectileVelocity { Value = direction * speed });
            em.SetComponentData(entity, new ProjectileCandidate { Value = projectile.BeamOrigin });
        }

        void AppendBeamSpan(Vector3 from, Vector3 to)
        {
            const float visualStep = 0.5f;
            float visualCap = beamDrawCap > 0f ? beamDrawCap : uncappedDrawLength;
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 1e-4f)
            {
                AppendBeamPoint(to);
                return;
            }

            float draw = length < visualCap ? length : visualCap;
            int steps = Mathf.Max(1, Mathf.CeilToInt(draw / visualStep));
            Vector3 step = delta / length * (draw / steps);
            for (int i = 1; i <= steps; i++)
                AppendBeamPoint(from + step * i);
        }

        bool PreviewBeamContact(Entity entity, in HitInfo hit, float reachInside)
        {
            if (hit.Protection == ProtectionLevel.Strong)
                return false;

            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            Recipe recipe = Bridge.Recipes.Get(projectile.RecipeIndex);
            bool cancel = false;
            bool pierced = false;
            bool bounced = false;
            Vector3 leaveOffset = default;
            bool retargeted = false;
            IModifier[] onHit = recipe.OnHit;
            RememberHit(hit);
            if (onHit != null)
            {
                for (int i = 0; i < onHit.Length; i++)
                {
                    switch (onHit[i])
                    {
                        case Pierce when projectile.RemainingPierce > 0
                            && (hit.Kind == HitKind.Target || hit.Protection == ProtectionLevel.Basic):
                            projectile.RemainingPierce--;
                            cancel = true;
                            pierced = true;
                            break;
                        case Bounce bounce when projectile.RemainingBounce > 0:
                            projectile.RemainingBounce--;
                            Vector3 vel = ToVector3(em.GetComponentData<ProjectileVelocity>(entity).Value);
                            Vector3 leave = bounce.Leave(
                                vel,
                                hit,
                                projectile.Radius,
                                Bridge.ModifierContext?.HitTargets,
                                Bridge.HitQuery,
                                new ProjectileId(projectile.Id),
                                out leaveOffset,
                                out retargeted);
                            em.SetComponentData(entity, new ProjectileVelocity
                            {
                                Value = new float3(leave.x, leave.y, leave.z)
                            });
                            cancel = true;
                            bounced = true;
                            break;
                    }
                }
            }

            if (cancel)
                Homing.ReleaseLockOnTargetHit(ref projectile, hit);

            em.SetComponentData(entity, projectile);
            if (!cancel)
                return false;

            HitInfo last = hit;
            if (pierced && !bounced && ResolveInnerContacts(entity, ref last, reachInside, redraw: true) != InnerPass.Through)
                return false;

            ContinueAfterHit(entity, hit, leaveOffset, retargeted);
            return true;
        }

        void AppendBeamPoint(Vector3 point)
        {
            if (beamPoints.Count > 0 && (beamPoints[beamPoints.Count - 1] - point).sqrMagnitude < 1e-8f)
                return;

            beamPoints.Add(point);
        }

        static void ReadHitRemaining(Recipe recipe, out int remainingPierce, out int remainingBounce)
        {
            remainingPierce = 0;
            remainingBounce = 0;
            IModifier[] onHit = recipe.OnHit;
            if (onHit == null)
                return;

            for (int i = 0; i < onHit.Length; i++)
            {
                switch (onHit[i])
                {
                    case Pierce pierce:
                        remainingPierce = pierce.Count > 0 ? pierce.Count : 0;
                        break;
                    case Bounce bounce:
                        remainingBounce = bounce.Count > 0 ? bounce.Count : 0;
                        break;
                }
            }
        }

        void KinkHitscan(Entity entity, Recipe recipe, float dt)
        {
            IModifier[] onTick = recipe.OnTick;
            if (onTick == null || onTick.Length == 0)
                return;

            bool any = false;
            for (int i = 0; i < onTick.Length; i++)
            {
                if (onTick[i] is Homing)
                {
                    any = true;
                    break;
                }
            }

            if (!any)
                return;

            BindContext(entity, hasHit: false, default, dt: dt);
            Bridge.ModifierContext.HomingKinks = true;
            for (int i = 0; i < onTick.Length; i++)
            {
                if (onTick[i] is Homing homing)
                    homing.Apply(Bridge.ModifierContext);
            }

            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            ProjectileVelocity velocity = em.GetComponentData<ProjectileVelocity>(entity);
            Bridge.ModifierContext.ApplyTo(ref projectile, ref velocity);
            em.SetComponentData(entity, projectile);
            em.SetComponentData(entity, velocity);
            FlushHomingLocks();
        }

        void TryMoveOrHit(Entity entity)
        {
            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            if (projectile.Delivery == Delivery.Beam)
                return;

            ProjectilePosition position = em.GetComponentData<ProjectilePosition>(entity);
            ProjectileVelocity velocity = em.GetComponentData<ProjectileVelocity>(entity);
            ProjectileCandidate candidate = em.GetComponentData<ProjectileCandidate>(entity);

            Vector3 from = ToVector3(position.Value);
            Vector3 to = ToVector3(candidate.Value);
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            Vector3 direction = distance > 1e-8f ? delta / distance : ToVector3(velocity.Value);
            bool shielded = TryFindShieldEntry(from, to, out float shieldFraction, out ShieldBlockInfo block);

            if (Bridge.HitQuery.TryCast(
                    new ProjectileId(projectile.Id),
                    from,
                    direction,
                    shielded ? distance * shieldFraction : distance,
                    projectile.Radius,
                    out HitInfo hit))
            {
                hit.Damage = projectile.Damage;
                hit.CriticalChance = projectile.CriticalChance;
                hit.EffectRadius = projectile.EffectRadius;
                hit.Source = HitSource.Direct;
                Despawn(entity, runOnHit: true, hit);
                return;
            }

            if (shielded)
            {
                BlockAtShield(entity, projectile, ToVector3(velocity.Value), block);
                return;
            }

            em.SetComponentData(entity, new ProjectilePosition { Value = candidate.Value });
            if (Bridge.Pool.TryGetView(entity, out ProjectileView view))
                view.SetPose(to, ToVector3(velocity.Value));
        }

        bool Despawn(
            Entity entity,
            bool runOnHit,
            in HitInfo hit,
            bool expireInstance = true,
            ExpireReason reason = ExpireReason.Other,
            float reachInside = float.PositiveInfinity)
        {
            EntityManager em = EntityManager;
            if (!em.Exists(entity) || !em.IsEnabled(entity))
                return false;

            Projectile projectile = em.GetComponentData<Projectile>(entity);
            if (expiringIds.Contains(projectile.Id))
                return false;

            Recipe recipe = Bridge.Recipes.Get(projectile.RecipeIndex);

            if (runOnHit && hit.Protection == ProtectionLevel.Strong)
            {
                if (expireInstance)
                    ReturnToPool(entity, projectile, ExpireReason.Absorbed);
                return false;
            }

            HitInfo ending = hit;
            if (runOnHit)
            {
                RememberHit(hit);
                RunStage(recipe.OnHit, RecipeStage.OnHit, entity, hasHit: true, hit, dt: 0f);
                Vector3 leaveOffset = Bridge.ModifierContext.LeaveOffset;
                bool retargeted = Bridge.ModifierContext.Retargeted;
                Projectile afterHit = em.GetComponentData<Projectile>(entity);
                Homing.ReleaseLockOnTargetHit(ref afterHit, hit);
                em.SetComponentData(entity, afterHit);
                HitInfo raised = hit;
                raised.Outcome = ResolveOutcome(projectile, afterHit, Bridge.ModifierContext);
                bool wentThrough = raised.Outcome == HitOutcome.Pierced
                    && afterHit.RemainingBounce >= projectile.RemainingBounce
                    && !Bridge.ModifierContext.BouncedKeepingCharge;
                if (!Bridge.ModifierContext.DirectHitSuppressed)
                    Bridge.Hit?.Invoke(raised);
                if (!Bridge.ModifierContext.DirectStatusSuppressed)
                    FlushStatusApplied(hit);
                if (!em.Exists(entity) || !em.IsEnabled(entity)
                    || em.GetComponentData<Projectile>(entity).Id != projectile.Id)
                    return false;
                FlushAreaOverlaps(entity, OccupancyOnHit);
                FlushGroundFields(entity);
                if (Bridge.ModifierContext.CancelDespawn)
                {
                    InnerPass pass = wentThrough && IsLive(entity, projectile.Id)
                        ? ResolveInnerContacts(entity, ref ending, reachInside, redraw: false)
                        : InnerPass.Through;
                    if (pass == InnerPass.Retired)
                        return false;
                    if (pass == InnerPass.Through)
                    {
                        ContinueAfterHit(entity, hit, leaveOffset, retargeted);
                        return true;
                    }
                }

                if (!expireInstance)
                    return false;
            }

            expiringIds.Add(projectile.Id);
            try
            {
                Bridge.ModifierContext.Expiring = true;
                try
                {
                    RunStage(recipe.OnExpire, RecipeStage.OnExpire, entity, hasHit: runOnHit, ending, dt: 0f);
                }
                finally
                {
                    Bridge.ModifierContext.Expiring = false;
                }

                FlushAreaOverlaps(entity, OccupancyOnExpire);
                FlushGroundFields(entity);
            }
            finally
            {
                expiringIds.Remove(projectile.Id);
            }

            ReturnToPool(
                entity,
                em.GetComponentData<Projectile>(entity),
                runOnHit ? ExpireReason.Hit : reason);
            return false;
        }

        // Kept for every shot, not only one with a Bounce: a child with one starts from what its parent hit (ADR-073).
        void RememberHit(in HitInfo hit)
        {
            if (hit.Kind == HitKind.Target)
                Bridge.ModifierContext?.HitTargets?.RememberHit(hit.InstanceId, hit.TargetId);
        }

        enum InnerPass
        {
            /// <summary>No contact ended the shot; it flies on past the target.</summary>
            Through,
            /// <summary>The shot ends at the last contact.</summary>
            Ended,
            /// <summary>A handler retired the shot.</summary>
            Retired
        }

        /// <summary>
        /// The contacts <see cref="SimulationBridge.InnerContacts"/> names past the surface hit <paramref name="last"/> (ADR-072), each
        /// spending Pierce as a hit on another target would. On <see cref="InnerPass.Ended"/> the instance stands at the
        /// contact, <paramref name="last"/> is that contact, and a Beam's line is drawn to it. A redraw raises nothing and,
        /// as the rest of the redraw, does not ask the proc gate.
        /// </summary>
        InnerPass ResolveInnerContacts(Entity entity, ref HitInfo last, float reach, bool redraw)
        {
            IInnerContactSource source = Bridge.InnerContacts;
            if (source == null || last.Kind != HitKind.Target)
                return InnerPass.Through;

            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            IModifier[] onHit = Bridge.Recipes.Get(projectile.RecipeIndex).OnHit;
            if (!HasPierce(onHit))
                return InnerPass.Through;

            Vector3 velocity = ToVector3(em.GetComponentData<ProjectileVelocity>(entity).Value);
            if (velocity.sqrMagnitude <= 1e-12f)
                return InnerPass.Through;

            Vector3 direction = velocity.normalized;
            Vector3 surface = last.Point;
            last.Outcome = HitOutcome.Pierced;
            float travelled = 0f;
            for (int index = 0; index < MaxInnerContacts; index++)
            {
                if (!source.TryNext(new InnerContactQuery(last, direction, projectile.Radius, index, redraw), out InnerContact contact))
                    return InnerPass.Through;

                float along = Vector3.Dot(contact.Point - surface, direction);
                if (float.IsNaN(along) || float.IsInfinity(along))
                    return InnerPass.Through;

                travelled = Mathf.Max(travelled, along);
                Vector3 point = surface + direction * travelled;
                if (travelled > reach || TryFindShieldEntry(last.Point, point, out _, out _))
                    return InnerPass.Through;

                last = new HitInfo
                {
                    InstanceId = last.InstanceId,
                    Kind = last.Kind,
                    Source = last.Source,
                    Protection = last.Protection,
                    Point = point,
                    Normal = contact.Normal.sqrMagnitude > 1e-12f ? contact.Normal : -direction,
                    TargetId = last.TargetId,
                    Damage = projectile.Damage,
                    CriticalChance = projectile.CriticalChance,
                    EffectRadius = projectile.EffectRadius,
                    Inner = true,
                    InnerId = contact.Id
                };
                bool passes = SpendInnerPierce(entity, onHit, last, redraw);
                last.Outcome = passes ? HitOutcome.Pierced : HitOutcome.Ended;
                if (!redraw)
                {
                    Bridge.Hit?.Invoke(last);
                    if (!IsLive(entity, projectile.Id))
                        return InnerPass.Retired;
                }

                if (passes)
                    continue;

                if (projectile.Delivery == Delivery.Beam)
                    AppendBeamSpan(surface, point);
                AdvanceBeam(entity, point);
                return InnerPass.Ended;
            }

            return InnerPass.Through;
        }

        static bool HasPierce(IModifier[] onHit)
        {
            if (onHit == null)
                return false;

            for (int i = 0; i < onHit.Length; i++)
            {
                if (onHit[i] is Pierce)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Runs only the Pierce modifiers of <paramref name="onHit"/> for an inner contact. True when the shot goes on. A redraw
        /// leaves the shared context alone: a handler may call <c>AimBeam</c> while another shot's hit still resolves.
        /// </summary>
        bool SpendInnerPierce(Entity entity, IModifier[] onHit, in HitInfo contact, bool redraw)
        {
            bool passes = false;
            Projectile projectile = EntityManager.GetComponentData<Projectile>(entity);
            if (redraw)
            {
                for (int i = 0; i < onHit.Length; i++)
                {
                    if (!(onHit[i] is Pierce) || projectile.RemainingPierce <= 0)
                        continue;
                    projectile.RemainingPierce--;
                    passes = true;
                }
            }
            else
            {
                BindContext(entity, hasHit: true, contact, dt: 0f);
                ModifierContext context = Bridge.ModifierContext;
                for (int i = 0; i < onHit.Length; i++)
                {
                    if (onHit[i] is Pierce)
                        ApplyModifier(onHit[i], i, RecipeStage.OnHit);
                }

                projectile.RemainingPierce = context.RemainingPierce;
                passes = context.CancelDespawn;
            }

            EntityManager.SetComponentData(entity, projectile);
            return passes;
        }

        static HitOutcome ResolveOutcome(in Projectile before, in Projectile after, ModifierContext context)
        {
            if (!context.CancelDespawn)
                return HitOutcome.Ended;
            if (after.RemainingPierce < before.RemainingPierce || context.PiercedKeepingCharge)
                return HitOutcome.Pierced;
            if (after.RemainingBounce < before.RemainingBounce || context.BouncedKeepingCharge)
                return HitOutcome.Bounced;
            return HitOutcome.Continued;
        }

        void ReturnToPool(Entity entity, in Projectile projectile, ExpireReason reason)
        {
            EntityManager em = EntityManager;
            var instanceId = new ProjectileId(projectile.Id);
            Vector3 position = ToVector3(em.GetComponentData<ProjectilePosition>(entity).Value);
            Vector3 velocity = ToVector3(em.GetComponentData<ProjectileVelocity>(entity).Value);
            Vector3 direction = velocity.sqrMagnitude > 1e-12f
                ? velocity.normalized
                : ToVector3(projectile.BeamDirection);
            ClearOccupancy(instanceId);
            Bridge.RetiredIds.Add(instanceId);
            if (Bridge.LiveEntities.TryGetValue(instanceId, out Entity live) && live == entity)
                Bridge.LiveEntities.Remove(instanceId);
            Bridge.Pool.Return(projectile.RecipeIndex, entity);
            Bridge.Expired?.Invoke(new ExpireInfo
            {
                InstanceId = instanceId,
                Position = position,
                Direction = direction,
                Reason = reason
            });
        }

        void ContinueAfterHit(Entity entity, in HitInfo hit, Vector3 leaveOffset, bool retargeted)
        {
            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            ProjectileVelocity velocity = em.GetComponentData<ProjectileVelocity>(entity);
            Vector3 vel = ToVector3(velocity.Value);
            Vector3 travel = vel.sqrMagnitude > 1e-12f ? vel.normalized : hit.Normal;
            float clearance = projectile.Radius + (projectile.Delivery == Delivery.Beam ? 0.08f : 0.01f);
            // A Size after the Bounce may have grown the body since.
            float leave = projectile.Radius + Bounce.LeaveGap;
            if (leaveOffset != Vector3.zero && leaveOffset.sqrMagnitude < leave * leave)
                leaveOffset = leaveOffset.normalized * leave;
            Vector3 position = hit.Point + (leaveOffset != Vector3.zero ? leaveOffset : travel * clearance);
            Vector3 before = ToVector3(em.GetComponentData<ProjectilePosition>(entity).Value);
            if (TryFindShieldEntry(before, position, out _, out ShieldBlockInfo block))
            {
                if (projectile.Delivery == Delivery.Beam || projectile.Delivery == Delivery.Hitscan)
                {
                    AdvanceBeam(entity, block.Position);
                    pendingShieldStop = block;
                    hasPendingShieldStop = true;
                    return;
                }

                BlockAtShield(entity, projectile, vel, block);
                return;
            }

            float3 p = new float3(position.x, position.y, position.z);
            em.SetComponentData(entity, new ProjectilePosition { Value = p });
            em.SetComponentData(entity, new ProjectileCandidate { Value = p });
            // Not for a reflected shot: it still touches the collider it left, and it may meet a target it pierced again.
            if (retargeted || projectile.Delivery == Delivery.Beam)
                Bridge.HitQuery?.HoldIgnore(new ProjectileId(projectile.Id));
            if (projectile.Delivery == Delivery.Beam)
                return;

            if (Bridge.Pool.TryGetView(entity, out ProjectileView view))
            {
                view.SetPose(position, vel);
                view.SetRadius(projectile.Radius);
            }
        }

        void RunIntervals(Entity entity, float dt)
        {
            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            Recipe recipe = Bridge.Recipes.Get(projectile.RecipeIndex);
            IModifier[] modifiers = recipe.OnInterval;
            if (modifiers == null || modifiers.Length == 0)
                return;

            float elapsed = projectile.ElapsedSeconds;
            int fires = PulseClock.Crossings(elapsed - dt, elapsed, projectile.IntervalSeconds);
            if (fires <= 0)
                return;

            BindContext(entity, hasHit: false, default, dt);
            for (int f = 0; f < fires; f++)
            {
                Bridge.ModifierContext.ClearAreaRequests();
                for (int i = 0; i < modifiers.Length; i++)
                {
                    IModifier modifier = modifiers[i];
                    if (modifier == null)
                        continue;
                    if (modifier is Multiply && !Bridge.ModifierContext.AllowsMultiply)
                        continue;
                    ApplyModifier(modifier, i, RecipeStage.OnInterval);
                }

                ProjectileVelocity intervalVelocity = em.GetComponentData<ProjectileVelocity>(entity);
                Bridge.ModifierContext.ApplyTo(ref projectile, ref intervalVelocity);
                em.SetComponentData(entity, projectile);
                em.SetComponentData(entity, intervalVelocity);
                FlushHomingLocks();
                FlushAreaOverlaps(entity, OccupancyOnInterval);
            }

            SyncViewRadius(entity);
        }

        void FlushStatusApplied(in HitInfo hit)
        {
            if (hit.Kind != HitKind.Target || hit.Protection != ProtectionLevel.None)
                return;

            IReadOnlyList<IStatusEffect> effects = Bridge.ModifierContext.RequestedStatuses;
            for (int i = 0; i < effects.Count; i++)
            {
                IStatusEffect effect = effects[i];
                if (effect == null)
                    continue;

                Bridge.StatusApplied?.Invoke(new StatusInfo
                {
                    InstanceId = hit.InstanceId,
                    TargetId = hit.TargetId,
                    Effect = effect
                });
            }
        }

        void FlushAreaOverlaps(Entity entity, int occupancyChannel)
        {
            IReadOnlyList<AreaOverlapRequest> requests = Bridge.ModifierContext.RequestedAreaOverlaps;
            if (requests.Count == 0 && occupancyKeysByInstance.Count == 0)
                return;

            Projectile projectile = EntityManager.GetComponentData<Projectile>(entity);
            var instanceId = new ProjectileId(projectile.Id);
            int flush = ++occupancyFlush;
            int lastSlot = -1;
            int ordinal = 0;
            for (int r = 0; r < requests.Count; r++)
            {
                AreaOverlapRequest request = requests[r];
                if (!request.Occupancy)
                {
                    FlushAreaRequest(request, instanceId, projectile, occupancyChannel);
                    continue;
                }

                if (request.Slot != lastSlot)
                {
                    lastSlot = request.Slot;
                    ordinal = 0;
                }

                FlushOccupancyRequest(request, instanceId, projectile, occupancyChannel, request.Slot, ordinal, flush);
                ordinal++;
            }

            ExitUnrequestedOccupancy(entity, instanceId, projectile, occupancyChannel, flush);
        }

        /// <summary>
        /// An occupancy area of this channel that no request kept this flush (the proc gate skipped it, a second proc did
        /// not recur, or its radius became unusable) raises an exit for everyone still inside and is dropped (ADR-069).
        /// </summary>
        void ExitUnrequestedOccupancy(Entity entity, ProjectileId instanceId, in Projectile projectile, int channel, int flush)
        {
            if (!occupancyKeysByInstance.TryGetValue(instanceId, out List<OccupancyKey> keys))
                return;

            for (int k = keys.Count - 1; k >= 0; k--)
            {
                if (k >= keys.Count)
                    continue;

                OccupancyKey key = keys[k];
                if (key.Channel != channel)
                    continue;
                if (!occupancyInside.TryGetValue(key, out OccupancyState state) || state.Flush == flush)
                    continue;

                occupancyInside.Remove(key);
                keys.RemoveAt(k);
                noOverlaps.Clear();
                OccupancyExchange.Exchange(
                    state.Inside,
                    noOverlaps,
                    occupancyCurrent,
                    instanceId,
                    0f,
                    projectile.CriticalChance,
                    state.Radius,
                    null,
                    Bridge.Hit,
                    Bridge.StatusApplied);
                if (!IsLive(entity, projectile.Id)
                    || !occupancyKeysByInstance.TryGetValue(instanceId, out List<OccupancyKey> still)
                    || still != keys)
                    return;
            }
        }

        void FlushAreaRequest(in AreaOverlapRequest request, ProjectileId instanceId, in Projectile projectile, int channel)
        {
            if (!PulseClock.IsUsableRadius(request.Radius))
                return;

            RaiseAreaBurst(request, instanceId, channel);
            overlapResults.Clear();
            seenAreaTargets.Clear();
            Bridge.HitQuery.Overlap(instanceId, request.Center, request.Radius, overlapResults);
            for (int i = 0; i < overlapResults.Count; i++)
                TryEmitAreaHit(overlapResults[i], request, instanceId, projectile);
        }

        void FlushOccupancyRequest(
            in AreaOverlapRequest request,
            ProjectileId instanceId,
            in Projectile projectile,
            int channel,
            int slot,
            int ordinal,
            int flush)
        {
            if (!PulseClock.IsUsableRadius(request.Radius))
                return;

            var key = new OccupancyKey(instanceId, channel, slot, ordinal);
            if (!occupancyInside.TryGetValue(key, out OccupancyState state))
            {
                state = new OccupancyState();
                occupancyInside[key] = state;
                NoteOccupancyKey(key);
                RaiseAreaBurst(request, instanceId, channel);
            }

            state.Flush = flush;
            state.Radius = request.Radius;
            TargetSet previous = state.Inside;

            overlapResults.Clear();
            Bridge.HitQuery.Overlap(instanceId, request.Center, request.Radius, overlapResults);
            OccupancyExchange.Exchange(
                previous,
                overlapResults,
                occupancyCurrent,
                instanceId,
                request.Damage,
                projectile.CriticalChance,
                request.Radius,
                request.Status,
                Bridge.Hit,
                Bridge.StatusApplied);
        }

        void RaiseAreaBurst(in AreaOverlapRequest request, ProjectileId instanceId, int channel)
        {
            Bridge.AreaBurst?.Invoke(new AreaBurstInfo
            {
                InstanceId = instanceId,
                Center = request.Center,
                Radius = request.Radius,
                Stage = StageForChannel(channel),
                Occupancy = request.Occupancy
            });
        }

        static RecipeStage StageForChannel(int channel)
        {
            switch (channel)
            {
                case OccupancyOnTravel: return RecipeStage.OnTravel;
                case OccupancyOnTick: return RecipeStage.OnTick;
                case OccupancyOnInterval: return RecipeStage.OnInterval;
                case OccupancyOnExpire: return RecipeStage.OnExpire;
                default: return RecipeStage.OnHit;
            }
        }

        void NoteOccupancyKey(in OccupancyKey key)
        {
            if (!occupancyKeysByInstance.TryGetValue(key.Instance, out List<OccupancyKey> keys))
            {
                keys = spareOccupancyKeys.Count > 0 ? spareOccupancyKeys.Pop() : new List<OccupancyKey>();
                occupancyKeysByInstance.Add(key.Instance, keys);
            }

            keys.Add(key);
        }

        void ClearOccupancy(ProjectileId instanceId)
        {
            if (!occupancyKeysByInstance.TryGetValue(instanceId, out List<OccupancyKey> keys))
                return;

            occupancyKeysByInstance.Remove(instanceId);
            for (int i = 0; i < keys.Count; i++)
                occupancyInside.Remove(keys[i]);

            keys.Clear();
            spareOccupancyKeys.Push(keys);
        }

        void TryEmitAreaHit(
            HitInfo areaHit,
            in AreaOverlapRequest request,
            ProjectileId instanceId,
            in Projectile projectile)
        {
            if (areaHit.Kind != HitKind.Target || areaHit.Protection == ProtectionLevel.Strong)
                return;
            if (!seenAreaTargets.Add(areaHit.TargetId))
                return;

            areaHit.InstanceId = instanceId;
            areaHit.Source = HitSource.Area;
            areaHit.Damage = request.Damage;
            areaHit.CriticalChance = projectile.CriticalChance;
            areaHit.EffectRadius = request.Radius;
            Bridge.Hit?.Invoke(areaHit);
            if (request.Status == null)
                return;

            Bridge.StatusApplied?.Invoke(new StatusInfo
            {
                InstanceId = instanceId,
                TargetId = areaHit.TargetId,
                Effect = request.Status
            });
        }

        void FlushGroundFields(Entity entity)
        {
            IReadOnlyList<GroundFieldPlantRequest> requests = Bridge.ModifierContext.RequestedGroundFields;
            if (requests.Count == 0 || Bridge.GroundFields == null)
                return;

            Projectile projectile = EntityManager.GetComponentData<Projectile>(entity);
            var instanceId = new ProjectileId(projectile.Id);
            for (int i = 0; i < requests.Count; i++)
                Bridge.GroundFields.Plant(instanceId, requests[i]);
        }

        void RunStage(
            IModifier[] modifiers,
            RecipeStage stage,
            Entity entity,
            bool hasHit,
            in HitInfo hit,
            float dt,
            bool skipMulticast = false)
        {
            Bridge.ModifierContext.CancelDespawn = false;
            Bridge.ModifierContext.PiercedKeepingCharge = false;
            Bridge.ModifierContext.BouncedKeepingCharge = false;
            Bridge.ModifierContext.LeaveOffset = default;
            Bridge.ModifierContext.Retargeted = false;
            Bridge.ModifierContext.ClearRequestedStatus();
            Bridge.ModifierContext.ClearAreaRequests();
            Bridge.ModifierContext.ClearGroundFieldRequests();
            if (modifiers == null || modifiers.Length == 0)
                return;

            BindContext(entity, hasHit, hit, dt);
            if (hasHit)
                RecordPierceExit(hit);

            for (int i = 0; i < modifiers.Length; i++)
            {
                IModifier modifier = modifiers[i];
                if (modifier == null)
                    continue;
                if (skipMulticast && modifier is Multicast)
                    continue;
                if (modifier is Homing && EntityManager.GetComponentData<Projectile>(entity).Delivery == Delivery.Beam)
                    continue;
                if (modifier is Multiply && !Bridge.ModifierContext.AllowsMultiply)
                    continue;
                ApplyModifier(modifier, i, stage);
            }

            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            ProjectileVelocity velocity = em.GetComponentData<ProjectileVelocity>(entity);
            Bridge.ModifierContext.ApplyTo(ref projectile, ref velocity);
            em.SetComponentData(entity, projectile);
            em.SetComponentData(entity, velocity);
            if (Bridge.ModifierContext.PositionMoved)
            {
                Vector3 moved = Bridge.ModifierContext.Position;
                var value = new float3(moved.x, moved.y, moved.z);
                em.SetComponentData(entity, new ProjectilePosition { Value = value });
                em.SetComponentData(entity, new ProjectileCandidate { Value = value });
            }
            FlushHomingLocks();
            SyncViewRadius(entity);
        }

        /// <summary>Applies one modifier of a stage list, as many times as <see cref="SimulationBridge.ProcGate"/> answers (ADR-069).</summary>
        void ApplyModifier(IModifier modifier, int index, RecipeStage stage)
        {
            ModifierContext context = Bridge.ModifierContext;
            context.ModifierSlot = index;
            IModifierProcGate gate = Bridge.ProcGate;
            if (gate == null)
            {
                modifier.Apply(context);
                return;
            }

            int procs;
            switch (modifier)
            {
                case AreaEffect area when !area.WouldAct(context):
                case GroundField ground when !ground.WouldAct():
                case Multiply multiply when !multiply.WouldAct():
                case ApplyStatus _ when !ApplyStatus.WouldAct(context):
                    return;
                case Multiply multiply:
                    procs = AskProcs(gate, modifier, stage);
                    multiply.Apply(context, procs);
                    return;
                case AreaEffect _:
                case GroundField _:
                case ApplyStatus _:
                    procs = AskProcs(gate, modifier, stage);
                    for (int p = 0; p < procs; p++)
                        modifier.Apply(context);
                    return;
                case Pierce _:
                    if (!Pierce.WouldSpend(context))
                        return;
                    procs = AskProcs(gate, modifier, stage);
                    if (procs == 1)
                        modifier.Apply(context);
                    else if (procs > 1)
                        Pierce.PassKeepingCharge(context);
                    return;
                case Bounce bounce:
                    if (!Bounce.WouldSpend(context))
                        return;
                    procs = AskProcs(gate, modifier, stage);
                    if (procs == 1)
                        modifier.Apply(context);
                    else if (procs > 1)
                        bounce.BounceKeepingCharge(context);
                    return;
                case Multicast multicast:
                    procs = AskProcs(gate, modifier, stage);
                    long total = (long)Math.Max(multicast.Count, 1) + procs - 1;
                    multicast.Apply(context, total > int.MaxValue ? int.MaxValue : (int)total);
                    return;
                default:
                    modifier.Apply(context);
                    return;
            }
        }

        int AskProcs(IModifierProcGate gate, IModifier modifier, RecipeStage stage)
        {
            ModifierContext context = Bridge.ModifierContext;
            int procs = gate.Procs(new ModifierProc(
                context.InstanceId,
                modifier,
                stage,
                context.HasHit,
                context.Hit,
                context.MultiplyDepth));
            return procs > 0 ? procs : 0;
        }

        void FlushHomingLocks()
        {
            IReadOnlyList<HomingLockInfo> locks = Bridge.ModifierContext.AcquiredHomingLocks;
            for (int i = 0; i < locks.Count; i++)
                Bridge.HomingLocked?.Invoke(locks[i]);
            Bridge.ModifierContext.ClearHomingLocks();
        }

        void SyncViewRadius(Entity entity)
        {
            if (!Bridge.Pool.TryGetView(entity, out ProjectileView view))
                return;

            view.SetRadius(EntityManager.GetComponentData<Projectile>(entity).Radius);
        }

        void BindContext(Entity entity, bool hasHit, in HitInfo hit, float dt)
        {
            EntityManager em = EntityManager;
            Projectile projectile = em.GetComponentData<Projectile>(entity);
            ProjectilePosition position = em.GetComponentData<ProjectilePosition>(entity);
            ProjectileVelocity velocity = em.GetComponentData<ProjectileVelocity>(entity);
            HomingTarget homing = projectile.HomingHasTarget
                ? HomingTarget.Assigned(projectile.HomingTargetId)
                : default;
            HomingTarget ignored = projectile.HomingHasIgnoredTarget
                ? HomingTarget.Assigned(projectile.HomingIgnoredTargetId)
                : default;
            var state = new ModifierBindState
            {
                InstanceId = new ProjectileId(projectile.Id),
                Position = ToVector3(position.Value),
                Velocity = ToVector3(velocity.Value),
                AimDirection = ToVector3(projectile.BeamDirection),
                Speed = projectile.Speed,
                Gravity = projectile.Gravity,
                Delivery = projectile.Delivery,
                RemainingLifetime = projectile.RemainingLifetime,
                RemainingPierce = projectile.RemainingPierce,
                RemainingBounce = projectile.RemainingBounce,
                Radius = projectile.Radius,
                Damage = projectile.Damage,
                CriticalChance = projectile.CriticalChance,
                ManaCost = projectile.ManaCost,
                EffectRadius = projectile.EffectRadius,
                EffectRadiusScale = projectile.EffectRadiusScale,
                Spread = projectile.Spread,
                IntervalSeconds = projectile.IntervalSeconds,
                MultiplyGenerationsLeft = projectile.MultiplyGenerationsLeft,
                MultiplyDepth = projectile.MultiplyDepth,
                HomingTarget = homing,
                HomingIgnoredTarget = ignored,
                HomingIgnoredPassed = projectile.HomingHasIgnoredTarget && projectile.HomingIgnoredPassed,
                HomingAcquirePointSet = projectile.HomingAcquirePointSet,
                HomingAcquirePoint = ToVector3(projectile.HomingAcquirePoint),
                HomingAimPointUsed = projectile.HomingAimPointUsed,
                HomingHeldLock = projectile.BeamSetLockSet
                    ? HomingTarget.Assigned(projectile.BeamSetLockId)
                    : default,
                ShieldResponse = projectile.ShieldResponse
            };
            Bridge.ModifierContext.Bind(state, hasHit, hit, dt);
        }

        void RecordPierceExit(in HitInfo hit)
        {
            ModifierContext context = Bridge.ModifierContext;
            if (context.PierceAtContact <= 0)
                return;
            if (hit.Kind != HitKind.Target && hit.Protection != ProtectionLevel.Basic)
                return;
            if (Bridge.HitQuery == null)
                return;
            if (Bridge.HitQuery.TryPierceExit(context.InstanceId, context.ContactVelocity, out Vector3 surface))
                context.SetPierceExit(surface);
        }

        static Vector3 ToVector3(float3 value)
        {
            return new Vector3(value.x, value.y, value.z);
        }

        sealed class OccupancyState
        {
            public readonly TargetSet Inside = new TargetSet();
            public int Flush;
            public float Radius;
        }

        readonly struct OccupancyKey : IEquatable<OccupancyKey>
        {
            public OccupancyKey(ProjectileId instance, int channel, int slot, int ordinal)
            {
                Instance = instance;
                Channel = channel;
                Slot = slot;
                Ordinal = ordinal;
            }

            public ProjectileId Instance { get; }
            public int Channel { get; }
            public int Slot { get; }
            public int Ordinal { get; }

            public bool Equals(OccupancyKey other)
            {
                return Instance == other.Instance && Channel == other.Channel && Slot == other.Slot
                    && Ordinal == other.Ordinal;
            }

            public override bool Equals(object obj) => obj is OccupancyKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = Instance.GetHashCode();
                    hash = (hash * 397) ^ Channel;
                    hash = (hash * 397) ^ Slot;
                    return (hash * 397) ^ Ordinal;
                }
            }
        }
    }

    [BurstCompile]
    partial struct IntegrateJob : IJobEntity
    {
        public float Dt;

        void Execute(
            in Projectile projectile,
            in ProjectilePosition position,
            ref ProjectileVelocity velocity,
            ref ProjectileCandidate candidate)
        {
            if (projectile.Delivery == Delivery.Beam)
                return;

            if (projectile.Delivery == Delivery.Arc && projectile.Gravity > 0f)
                velocity.Value += new float3(0f, -1f, 0f) * projectile.Gravity * Dt;

            candidate.Value = position.Value + velocity.Value * Dt;
        }
    }
}
