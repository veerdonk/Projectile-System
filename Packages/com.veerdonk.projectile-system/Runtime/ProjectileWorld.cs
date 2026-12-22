using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>Default <see cref="IProjectileWorld"/>: ECS instances, kinematic move, PhysX hits, entity recycle.</summary>
    public sealed class ProjectileWorld : IProjectileWorld, IDisposable
    {
        const int MaxPrewarmChainDepth = 8;
        const int MaxPrewarmPerRecipe = 512;
        const float DefaultPredictionStep = 1f / 60f;
        const int DefaultPredictionSteps = 1024;
        static readonly ProjectileId PredictionId = new ProjectileId(int.MinValue);

        readonly IHitQuery hitQuery;
        readonly HitTargetCatalog hitTargets = new HitTargetCatalog();
        readonly RecipeStore recipes = new RecipeStore();
        readonly System.Collections.Generic.List<SpawnRequest> pendingSpawns = new System.Collections.Generic.List<SpawnRequest>();
        readonly HomingCatalog homingCatalog = new HomingCatalog();
        readonly ModifierContext modifierContext;
        readonly SimulationBridge bridge;
        readonly GroundFieldSet groundFields;
        readonly ShieldSphereSet shields = new ShieldSphereSet();
        World ecsWorld;
        ProjectilePool pool;
        SimulationSystemGroup simulationGroup;
        ProjectileSimulationSystem simulation;
        Entity deltaTimeEntity;
        EntityQuery liveQuery;
        int nextId = 1;
        int pendingHead;
        int pendingFloor = -1;
        int raising;
        LayerMask hitLayers = ~0;
        bool disposed;

        /// <summary>
        /// Owns an isolated Entities world, the instance pool, and lingering ground fields.
        /// Pass factories to choose meshes; omit them for the primitive sphere / disk.
        /// </summary>
        public ProjectileWorld(
            Transform poolParent = null,
            IProjectileViewFactory viewFactory = null,
            IGroundFieldViewFactory groundFieldViewFactory = null)
            : this(new PhysicsHitQuery(), createViews: true, poolParent, seed: 1u, viewFactory, groundFieldViewFactory)
        {
        }

        internal ProjectileWorld(IHitQuery hitQuery, bool createViews, uint seed = 1u)
            : this(hitQuery, createViews, null, seed)
        {
        }

        internal ProjectileWorld(
            IHitQuery hitQuery,
            bool createViews,
            IGroundFieldViewFactory groundFieldViewFactory,
            uint seed = 1u)
            : this(hitQuery, createViews, null, seed, null, groundFieldViewFactory)
        {
        }

        ProjectileWorld(
            IHitQuery hitQuery,
            bool createViews,
            Transform poolParent,
            uint seed = 1u,
            IProjectileViewFactory viewFactory = null,
            IGroundFieldViewFactory groundFieldViewFactory = null)
        {
            this.hitQuery = hitQuery ?? throw new ArgumentNullException(nameof(hitQuery));
            this.hitQuery.HitTargets = hitTargets;
            modifierContext = new ModifierContext(pendingSpawns, homingCatalog, seed);
            modifierContext.HitTargets = hitTargets;
            modifierContext.HitQuery = this.hitQuery;
            groundFields = new GroundFieldSet(
                this.hitQuery,
                createViews,
                poolParent,
                info => Raise(Hit, info),
                info => Raise(StatusApplied, info),
                groundFieldViewFactory,
                info => Raise(GroundFieldPlanted, info),
                info => Raise(GroundFieldPulsed, info),
                info => Raise(GroundFieldEnded, info));
            ecsWorld = new World("ProjectileSimulation");
            pool = new ProjectilePool(ecsWorld, poolParent, createViews, viewFactory);

            EntityManager em = ecsWorld.EntityManager;
            deltaTimeEntity = em.CreateEntity(typeof(SimDeltaTime));
            em.SetComponentData(deltaTimeEntity, new SimDeltaTime { Value = 0f });
            liveQuery = em.CreateEntityQuery(ComponentType.ReadOnly<Projectile>());

            simulationGroup = ecsWorld.GetOrCreateSystemManaged<SimulationSystemGroup>();
            SystemHandle lifetime = ecsWorld.CreateSystem<LifetimeSystem>();
            simulation = ecsWorld.CreateSystemManaged<ProjectileSimulationSystem>();
            simulationGroup.AddSystemToUpdateList(lifetime);
            simulationGroup.AddSystemToUpdateList(simulation);
            simulationGroup.SortSystems();

            bridge = new SimulationBridge
            {
                HitQuery = this.hitQuery,
                Recipes = recipes,
                Pool = pool,
                ModifierContext = modifierContext,
                Hit = info => Raise(Hit, info),
                Expired = info => Raise(Expired, info),
                HomingLocked = info => Raise(HomingLocked, info),
                StatusApplied = info => Raise(StatusApplied, info),
                AreaBurst = info => Raise(AreaBurst, info),
                GroundFields = groundFields,
                Shields = shields,
                ShieldBlocked = info => Raise(ShieldBlocked, info)
            };
            simulation.Bridge = bridge;
        }

        /// <inheritdoc />
        public event Action<HitInfo> Hit;

        /// <inheritdoc />
        public event Action<ExpireInfo> Expired;

        /// <inheritdoc />
        public event Action<StatusInfo> StatusApplied;

        /// <inheritdoc />
        public event Action<SpawnInfo> Spawned;

        /// <inheritdoc />
        public event Action<HomingLockInfo> HomingLocked;

        /// <inheritdoc />
        public event Action<GroundFieldInfo> GroundFieldPlanted;

        /// <inheritdoc />
        public event Action<GroundFieldPulseInfo> GroundFieldPulsed;

        /// <inheritdoc />
        public event Action<GroundFieldInfo> GroundFieldEnded;

        /// <inheritdoc />
        public event Action<AreaBurstInfo> AreaBurst;

        /// <inheritdoc />
        public event Action<ShieldBlockInfo> ShieldBlocked;

        /// <inheritdoc />
        public IGroundFieldSurface GroundFieldSurface
        {
            get => groundFields.Surface;
            set => groundFields.Surface = value;
        }

        /// <summary>Live instances (not Disabled pool entities).</summary>
        public int ActiveCount
        {
            get
            {
                ThrowIfDisposed();
                return liveQuery.CalculateEntityCount();
            }
        }

        /// <summary>Pooled inactive entities ready to rent.</summary>
        public int AvailableCount
        {
            get
            {
                ThrowIfDisposed();
                return pool.AvailableCount;
            }
        }

        /// <summary>
        /// Creates inactive pooled entities (and views when enabled) for <paramref name="recipe"/> and for the Recipes
        /// its spawn modifiers chain into, following the multicast and multiply generations those Recipes allow.
        /// Child counts estimate how many are in the air at once; the pool still creates on demand beyond them.
        /// </summary>
        public void Prewarm(Recipe recipe, int count)
        {
            ThrowIfDisposed();
            if (recipe == null)
                throw new ArgumentNullException(nameof(recipe));
            if (count < 0)
                throw new ArgumentOutOfRangeException(nameof(count));

            PrewarmChain(
                recipe,
                count,
                ChainBudget.Start(recipe.MulticastGenerations),
                ChainBudget.Start(recipe.MultiplyGenerations),
                depth: 0);
        }

        /// <inheritdoc />
        public ProjectileId Spawn(in SpawnRequest request)
        {
            ThrowIfDisposed();
            if (raising == 0)
            {
                ProjectileId id = SpawnCore(request);
                FlushPendingSpawns();
                return id;
            }

            simulation.EnterNested();
            groundFields.EnterNested();
            int outerHead = pendingHead;
            int outerFloor = pendingFloor;
            int floor = pendingSpawns.Count;
            pendingHead = floor;
            pendingFloor = floor;
            try
            {
                ProjectileId id = SpawnCore(request);
                FlushPendingSpawns();
                return id;
            }
            finally
            {
                if (pendingSpawns.Count > floor)
                    pendingSpawns.RemoveRange(floor, pendingSpawns.Count - floor);
                pendingHead = outerHead;
                pendingFloor = outerFloor;
                groundFields.ExitNested();
                simulation.ExitNested();
            }
        }

        void Raise<T>(Action<T> handler, T info)
        {
            if (handler == null)
                return;

            raising++;
            try
            {
                handler(info);
            }
            finally
            {
                raising--;
            }
        }

        /// <inheritdoc />
        public bool PredictPath(
            in SpawnRequest request,
            in PathPrediction settings,
            System.Collections.Generic.List<Vector3> points,
            out PathHit hit)
        {
            ThrowIfDisposed();
            if (points == null)
                throw new ArgumentNullException(nameof(points));

            points.Clear();
            hit = default;
            Recipe recipe = RequireRecipe(request);
            if (recipe.Delivery == Delivery.Hitscan || recipe.Delivery == Delivery.Beam)
                return false;
            if (!TryResolveDirection(request, recipe, out Vector3 direction))
                return false;

            Vector3 velocity = direction * recipe.Speed;
            float gravity = recipe.Gravity;
            float radius = recipe.Radius;
            ApplyMotionModifiers(recipe.OnSpawn, ref velocity, ref gravity, ref radius);
            ApplyMotionModifiers(recipe.OnTravel, ref velocity, ref gravity, ref radius);

            float dt = settings.StepSeconds > 0f ? settings.StepSeconds : DefaultPredictionStep;
            int maxSteps = settings.MaxSteps > 0 ? settings.MaxSteps : DefaultPredictionSteps;
            bool falls = recipe.Delivery == Delivery.Arc && gravity > 0f;
            float remaining = recipe.LifetimeSeconds;
            float elapsed = 0f;
            Vector3 position = request.Position;
            points.Add(position);

            ArmPredictionIgnore(request);
            try
            {
                for (int step = 0; step < maxSteps; step++)
                {
                    remaining -= dt;
                    elapsed += dt;
                    if (remaining <= 0f)
                        return false;

                    if (falls)
                        velocity += Vector3.down * gravity * dt;

                    Vector3 candidate = position + velocity * dt;
                    Vector3 delta = candidate - position;
                    float distance = delta.magnitude;
                    Vector3 castDirection = distance > 1e-8f ? delta / distance : velocity;
                    if (hitQuery.TryCast(PredictionId, position, castDirection, distance, radius, out HitInfo contact))
                    {
                        points.Add(contact.Point);
                        hit = new PathHit
                        {
                            Point = contact.Point,
                            Normal = contact.Normal,
                            Kind = contact.Kind,
                            TargetId = contact.TargetId,
                            Time = elapsed
                        };
                        return true;
                    }

                    position = candidate;
                    points.Add(position);
                }

                return false;
            }
            finally
            {
                ReleasePredictionIgnore();
            }
        }

        /// <inheritdoc />
        public void Despawn(ProjectileId id)
        {
            ThrowIfDisposed();
            if (!TryGetLiveEntity(id, out Entity entity))
                return;

            simulation.DespawnInstance(entity);
            FlushPendingSpawns();
        }

        /// <inheritdoc />
        public void AimBeam(ProjectileId id, Vector3 position, Vector3 direction)
        {
            ThrowIfDisposed();
            if (!TryGetLiveEntity(id, out Entity entity))
                return;

            simulation.AimBeam(entity, position, direction);
        }

        /// <inheritdoc />
        public void AimBeam(ProjectileId id, Vector3 position, Vector3 direction, HomingTarget target)
        {
            ThrowIfDisposed();
            if (!TryGetLiveEntity(id, out Entity entity))
                return;

            simulation.AimBeam(entity, position, direction, target, setTarget: true);
        }

        /// <inheritdoc />
        public void Tick(float dt)
        {
            ThrowIfDisposed();
            if (dt < 0f)
                dt = 0f;

            ecsWorld.EntityManager.SetComponentData(deltaTimeEntity, new SimDeltaTime { Value = dt });
            groundFields.ClearPlantedThisTick();
            simulationGroup.Update();
            FlushPendingSpawns();
            groundFields.Tick(dt);
        }

        /// <inheritdoc />
        public void SetHomingCandidate(TargetId id, Vector3 position)
        {
            ThrowIfDisposed();
            homingCatalog.Set(id, position);
        }

        /// <inheritdoc />
        public void RemoveHomingCandidate(TargetId id)
        {
            ThrowIfDisposed();
            homingCatalog.Remove(id);
        }

        /// <inheritdoc />
        public void SetHitTarget(TargetId id, Vector3 position, float radius, ProtectionLevel protection = ProtectionLevel.None)
        {
            ThrowIfDisposed();
            hitTargets.Set(id, position, radius, protection);
        }

        /// <inheritdoc />
        public void SetHitTarget(
            TargetId id,
            Vector3 bottom,
            float radius,
            float height,
            float homingHeight,
            ProtectionLevel protection = ProtectionLevel.None)
        {
            ThrowIfDisposed();
            hitTargets.SetCapsule(id, bottom, radius, height, homingHeight, protection);
        }

        /// <inheritdoc />
        public void RemoveHitTarget(TargetId id)
        {
            ThrowIfDisposed();
            hitTargets.Remove(id);
        }

        /// <inheritdoc />
        public LayerMask HitLayers
        {
            get => hitLayers;
            set
            {
                ThrowIfDisposed();
                hitLayers = value;
                if (hitQuery is PhysicsHitQuery physics)
                    physics.Layers = value;
            }
        }

        /// <inheritdoc />
        public IModifierProcGate ProcGate
        {
            get => bridge.ProcGate;
            set
            {
                ThrowIfDisposed();
                bridge.ProcGate = value;
            }
        }

        /// <inheritdoc />
        public IInnerContactSource InnerContacts
        {
            get => bridge.InnerContacts;
            set
            {
                ThrowIfDisposed();
                bridge.InnerContacts = value;
            }
        }

        /// <inheritdoc />
        public int AddShieldSphere(Vector3 center, float radius)
        {
            ThrowIfDisposed();
            return shields.Add(center, radius);
        }

        /// <inheritdoc />
        public void RemoveShieldSphere(int id)
        {
            ThrowIfDisposed();
            shields.Remove(id);
        }

        bool TryGetLiveEntity(ProjectileId id, out Entity entity)
        {
            return bridge.LiveEntities.TryGetValue(id, out entity);
        }

        internal bool TryGetState(ProjectileId id, out Vector3 position, out Vector3 velocity, out Recipe recipe)
        {
            ThrowIfDisposed();
            EntityManager em = ecsWorld.EntityManager;
            if (TryGetLiveEntity(id, out Entity entity))
            {
                Projectile projectile = em.GetComponentData<Projectile>(entity);
                position = ToVector3(em.GetComponentData<ProjectilePosition>(entity).Value);
                velocity = ToVector3(em.GetComponentData<ProjectileVelocity>(entity).Value);
                recipe = recipes.Get(projectile.RecipeIndex);
                return true;
            }

            position = default;
            velocity = default;
            recipe = null;
            return false;
        }

        /// <summary>
        /// Instance mana-cost copy after spawn and any <see cref="Mana"/> scales. The Recipe field is unchanged.
        /// </summary>
        public bool TryGetManaCost(ProjectileId id, out float manaCost)
        {
            return TryGetCombatStats(id, out _, out _, out manaCost, out _);
        }

        /// <summary>
        /// Instance radius after spawn and any <see cref="Size"/> scales. The Recipe field is unchanged.
        /// </summary>
        public bool TryGetRadius(ProjectileId id, out float radius)
        {
            ThrowIfDisposed();
            EntityManager em = ecsWorld.EntityManager;
            if (TryGetLiveEntity(id, out Entity entity))
            {
                Projectile projectile = em.GetComponentData<Projectile>(entity);
                radius = projectile.Radius;
                return true;
            }

            radius = 0f;
            return false;
        }

        /// <summary>The line of the Beam or Hitscan resolved last, muzzle first.</summary>
        internal System.Collections.Generic.IReadOnlyList<Vector3> LastBeamPoints => simulation.BeamPoints;

        internal bool TryGetGravity(ProjectileId id, out float gravity)
        {
            ThrowIfDisposed();
            EntityManager em = ecsWorld.EntityManager;
            if (TryGetLiveEntity(id, out Entity entity))
            {
                Projectile projectile = em.GetComponentData<Projectile>(entity);
                gravity = projectile.Gravity;
                return true;
            }

            gravity = 0f;
            return false;
        }

        internal bool TryGetSpread(ProjectileId id, out float spread)
        {
            ThrowIfDisposed();
            EntityManager em = ecsWorld.EntityManager;
            if (TryGetLiveEntity(id, out Entity entity))
            {
                Projectile projectile = em.GetComponentData<Projectile>(entity);
                spread = projectile.Spread;
                return true;
            }

            spread = 0f;
            return false;
        }

        internal bool TryGetCombatStats(
            ProjectileId id,
            out float damage,
            out float criticalChance,
            out float manaCost,
            out float effectRadius)
        {
            ThrowIfDisposed();
            EntityManager em = ecsWorld.EntityManager;
            if (TryGetLiveEntity(id, out Entity entity))
            {
                Projectile projectile = em.GetComponentData<Projectile>(entity);
                damage = projectile.Damage;
                criticalChance = projectile.CriticalChance;
                manaCost = projectile.ManaCost;
                effectRadius = projectile.EffectRadius;
                return true;
            }

            damage = 0f;
            criticalChance = 0f;
            manaCost = 0f;
            effectRadius = 0f;
            return false;
        }

        internal bool TryGetRemaining(ProjectileId id, out int remainingPierce, out int remainingBounce)
        {
            ThrowIfDisposed();
            EntityManager em = ecsWorld.EntityManager;
            if (TryGetLiveEntity(id, out Entity entity))
            {
                Projectile projectile = em.GetComponentData<Projectile>(entity);
                remainingPierce = projectile.RemainingPierce;
                remainingBounce = projectile.RemainingBounce;
                return true;
            }

            remainingPierce = 0;
            remainingBounce = 0;
            return false;
        }

        internal bool TryGetHomingTarget(ProjectileId id, out HomingTarget target)
        {
            ThrowIfDisposed();
            EntityManager em = ecsWorld.EntityManager;
            if (TryGetLiveEntity(id, out Entity entity))
            {
                Projectile projectile = em.GetComponentData<Projectile>(entity);
                target = projectile.HomingHasTarget
                    ? HomingTarget.Assigned(projectile.HomingTargetId)
                    : default;
                return true;
            }

            target = default;
            return false;
        }

        internal bool TryGetActiveAt(int index, out ProjectileId id, out Vector3 position, out Vector3 velocity, out Recipe recipe)
        {
            ThrowIfDisposed();
            if (index < 0)
            {
                id = default;
                position = default;
                velocity = default;
                recipe = null;
                return false;
            }

            EntityManager em = ecsWorld.EntityManager;
            NativeArray<Entity> entities = liveQuery.ToEntityArray(Allocator.Temp);
            try
            {
                if (index >= entities.Length)
                {
                    id = default;
                    position = default;
                    velocity = default;
                    recipe = null;
                    return false;
                }

                Entity entity = entities[index];
                Projectile projectile = em.GetComponentData<Projectile>(entity);
                id = new ProjectileId(projectile.Id);
                position = ToVector3(em.GetComponentData<ProjectilePosition>(entity).Value);
                velocity = ToVector3(em.GetComponentData<ProjectileVelocity>(entity).Value);
                recipe = recipes.Get(projectile.RecipeIndex);
                return true;
            }
            finally
            {
                entities.Dispose();
            }
        }

        /// <summary>Disposes the Entities world, pool views, and ground-field views.</summary>
        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;

            groundFields?.Dispose();
            pool?.Dispose();
            pool = null;
            bridge.LiveEntities.Clear();

            if (ecsWorld != null && ecsWorld.IsCreated)
            {
                liveQuery.Dispose();
                liveQuery = default;
                ecsWorld.Dispose();
            }

            simulation = null;
            simulationGroup = null;
            ecsWorld = null;
        }

        static Recipe RequireRecipe(in SpawnRequest request)
        {
            Recipe recipe = request.Recipe;
            if (recipe == null)
                throw new ArgumentException("SpawnRequest.Recipe is required.", nameof(request));
            if (string.IsNullOrEmpty(recipe.Id))
                throw new ArgumentException("Recipe.Id is required.", nameof(request));
            return recipe;
        }

        static bool TryResolveDirection(in SpawnRequest request, Recipe recipe, out Vector3 direction)
        {
            direction = request.Direction;
            if (direction.sqrMagnitude < 1e-12f)
                direction = Vector3.forward;
            else
                direction.Normalize();

            if (recipe.Delivery != Delivery.Arc || !request.HomingAcquirePointSet)
                return true;

            if (request.LoftTargetSet)
            {
                if (BallisticAim.TrySolve(request.Position, request.LoftTarget, recipe.Speed, recipe.Gravity, out Vector3 loft)
                    && loft.sqrMagnitude > 1e-12f)
                    direction = (request.LoftTurn * loft).normalized;
                return true;
            }

            if (!BallisticAim.TrySolve(
                    request.Position,
                    request.HomingAcquirePoint,
                    recipe.Speed,
                    recipe.Gravity,
                    out direction))
                return false;

            if (direction.sqrMagnitude < 1e-12f)
                direction = Vector3.forward;
            else
                direction.Normalize();
            return true;
        }

        static void ApplyMotionModifiers(IModifier[] modifiers, ref Vector3 velocity, ref float gravity, ref float radius)
        {
            if (modifiers == null)
                return;

            for (int i = 0; i < modifiers.Length; i++)
            {
                switch (modifiers[i])
                {
                    case Speed speed when speed.Scale > 0f:
                        velocity *= speed.Scale;
                        break;
                    case Gravity scale when scale.Scale > 0f:
                        gravity *= scale.Scale;
                        break;
                    case Size size when size.Scale > 0f:
                        radius *= size.Scale;
                        break;
                }
            }
        }

        void ArmPredictionIgnore(in SpawnRequest request)
        {
            ReleasePredictionIgnore();
            hitQuery.CopyIgnore(request.InheritIgnoreFrom, PredictionId);
            if (request.IgnoreCollider != null)
                hitQuery.SetIgnore(PredictionId, request.IgnoreCollider);
            hitQuery.SetIgnoreSet(PredictionId, request.IgnoreColliders);
            if (request.IgnoreTargetSet)
                hitTargets.SetShooter(PredictionId, request.IgnoreTarget);
        }

        void ReleasePredictionIgnore()
        {
            hitQuery.ClearIgnore(PredictionId);
            hitQuery.ReleaseIgnoreSet(PredictionId);
            hitTargets.Release(PredictionId);
        }

        ProjectileId SpawnCore(in SpawnRequest request)
        {
            Recipe recipe = RequireRecipe(request);
            if (!TryResolveDirection(request, recipe, out Vector3 direction))
                return default;

            int recipeIndex = recipes.GetOrAdd(recipe);
            bool attachView = recipe.Delivery != Delivery.Hitscan;
            Entity entity = pool.Rent(recipeIndex, recipe, out ProjectileView view, attachView);
            int idValue = nextId++;
            ReadHitRemaining(recipe, out int remainingPierce, out int remainingBounce);
            int multicastLeft = request.MulticastChain.Resolve(recipe.MulticastGenerations);
            int multiplyLeft = request.MultiplyChain.Resolve(recipe.MultiplyGenerations);

            float3 position = new float3(request.Position.x, request.Position.y, request.Position.z);
            float3 velocity = new float3(direction.x, direction.y, direction.z) * recipe.Speed;

            EntityManager em = ecsWorld.EntityManager;
            em.SetComponentData(entity, new Projectile
            {
                Id = idValue,
                RecipeIndex = recipeIndex,
                Speed = recipe.Speed,
                Gravity = recipe.Gravity,
                Radius = recipe.Radius,
                Damage = recipe.Damage,
                CriticalChance = recipe.CriticalChance,
                ManaCost = recipe.ManaCost,
                EffectRadius = recipe.EffectRadius,
                EffectRadiusScale = 1f,
                Spread = ReadMultiplySpread(recipe),
                RemainingLifetime = recipe.LifetimeSeconds,
                ElapsedSeconds = 0f,
                IntervalSeconds = 0f,
                RemainingPierce = remainingPierce,
                RemainingBounce = remainingBounce,
                MultiplyGenerationsLeft = multiplyLeft,
                MultiplyDepth = request.MultiplyDepth,
                HomingHasTarget = request.HomingTarget.IsAssigned,
                HomingTargetId = request.HomingTarget.Id,
                HomingHasIgnoredTarget = request.HomingFallbackSet,
                HomingIgnoredTargetId = request.HomingFallbackSet ? request.HomingFallback : default,
                HomingIgnoredPassed = request.HomingFallbackSet,
                HomingAcquirePointSet = request.HomingAcquirePointSet,
                HomingAcquirePoint = request.HomingAcquirePointSet
                    ? new float3(request.HomingAcquirePoint.x, request.HomingAcquirePoint.y, request.HomingAcquirePoint.z)
                    : default,
                HomingAimPointUsed = false,
                Delivery = recipe.Delivery,
                BeamPulseElapsed = 0f,
                BeamOrigin = position,
                BeamDirection = new float3(direction.x, direction.y, direction.z),
                HomingAssignedAtSpawn = request.HomingTarget.IsAssigned,
                ShieldResponse = request.ShieldResponse
            });
            bridge.LiveEntities[new ProjectileId(idValue)] = entity;
            em.SetComponentData(entity, new ProjectilePosition { Value = position });
            em.SetComponentData(entity, new ProjectileVelocity { Value = velocity });
            em.SetComponentData(entity, new ProjectileCandidate { Value = position });

            var id = new ProjectileId(idValue);
            hitQuery.CopyIgnore(request.InheritIgnoreFrom, id);
            if (request.IgnoreCollider != null)
                hitQuery.SetIgnore(id, request.IgnoreCollider);
            hitQuery.SetIgnoreSet(id, request.IgnoreColliders);
            if (request.IgnoreTargetSet)
                hitTargets.SetShooter(id, request.IgnoreTarget);
            Raise(Spawned, new SpawnInfo
            {
                InstanceId = id,
                ParentId = request.ParentId,
                Cause = request.Cause,
                Position = request.Position,
                Direction = direction,
                Recipe = recipe
            });
            if (request.HomingTarget.IsAssigned)
            {
                Raise(HomingLocked, new HomingLockInfo
                {
                    InstanceId = id,
                    TargetId = request.HomingTarget.Id,
                    Position = request.Position,
                    Kind = HomingLockKind.Assigned
                });
            }

            simulation.RunSpawnStages(entity, multicastLeft);
            if (recipe.Delivery == Delivery.Hitscan)
            {
                simulation.ResolveHitscan(entity);
                return id;
            }

            if (view != null)
            {
                Projectile spawned = em.GetComponentData<Projectile>(entity);
                view.Bind(ToVector3(em.GetComponentData<ProjectilePosition>(entity).Value), spawned.Radius);
            }

            if (recipe.Delivery == Delivery.Beam)
            {
                simulation.AnchorBeam(entity);
                simulation.PulseBeam(entity);
            }

            return id;
        }

        void FlushPendingSpawns()
        {
            // The head is shared, so a flush started from a handler (a nested Spawn, Despawn, or Tick) carries on where
            // this one stopped. Inside a nested Spawn the queue below its floor belongs to the outer flush: drain only
            // above it, and leave retired ids for the outermost flush.
            while (pendingHead < pendingSpawns.Count)
            {
                SpawnRequest request = pendingSpawns[pendingHead];
                pendingHead++;
                SpawnCore(request);
            }

            if (pendingFloor >= 0)
            {
                if (pendingSpawns.Count > pendingFloor)
                    pendingSpawns.RemoveRange(pendingFloor, pendingSpawns.Count - pendingFloor);
                pendingHead = pendingFloor;
                return;
            }

            pendingSpawns.Clear();
            pendingHead = 0;

            for (int i = 0; i < bridge.RetiredIds.Count; i++)
            {
                hitQuery.ReleaseIgnoreSet(bridge.RetiredIds[i]);
                hitQuery.ReleaseInstance(bridge.RetiredIds[i]);
                hitTargets.Release(bridge.RetiredIds[i]);
            }
            bridge.RetiredIds.Clear();
        }

        void ThrowIfDisposed()
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(ProjectileWorld));
        }

        void PrewarmChain(Recipe recipe, int count, int multicastLeft, int multiplyLeft, int depth)
        {
            if (recipe == null || count <= 0)
                return;
            if (count > MaxPrewarmPerRecipe)
                count = MaxPrewarmPerRecipe;

            int index = recipes.GetOrAdd(recipe);
            pool.Prewarm(index, recipe, count);

            if (depth >= MaxPrewarmChainDepth)
                return;

            if (multicastLeft > 0)
                PrewarmMulticastExtras(recipe, count, multicastLeft, depth);

            if (multiplyLeft > 0)
            {
                PrewarmMultiplyChildren(recipe, recipe.OnInterval, count, multiplyLeft, depth, onInterval: true);
                PrewarmMultiplyChildren(recipe, recipe.OnHit, count, multiplyLeft, depth, onInterval: false);
                PrewarmMultiplyChildren(recipe, recipe.OnExpire, count, multiplyLeft, depth, onInterval: false);
            }
        }

        void PrewarmMulticastExtras(Recipe recipe, int count, int multicastLeft, int depth)
        {
            IModifier[] onSpawn = recipe.OnSpawn;
            if (onSpawn == null)
                return;

            for (int i = 0; i < onSpawn.Length; i++)
            {
                if (onSpawn[i] is not Multicast multicast || multicast.Count <= 1)
                    continue;

                Recipe extra = multicast.ExtraRecipe;
                PrewarmChain(
                    extra,
                    count * (multicast.Count - 1),
                    multicastLeft - 1,
                    ChainBudget.Start(extra.MultiplyGenerations),
                    depth + 1);
            }
        }

        void PrewarmMultiplyChildren(Recipe recipe, IModifier[] modifiers, int count, int multiplyLeft, int depth, bool onInterval)
        {
            if (modifiers == null)
                return;

            float intervalSeconds = onInterval ? ReadIntervalSeconds(recipe) : 0f;
            for (int i = 0; i < modifiers.Length; i++)
            {
                if (modifiers[i] is not Multiply multiply)
                    continue;

                int childCount = multiply.Pattern.ResolveCount(multiply.Count);
                if (childCount <= 0)
                    continue;

                Recipe child = multiply.ChildRecipe;
                int perParent = onInterval
                    ? childCount * IntervalSpawnsInFlight(recipe, child, intervalSeconds)
                    : childCount;
                PrewarmChain(
                    child,
                    count * perParent,
                    ChainBudget.Start(child.MulticastGenerations),
                    multiplyLeft - 1,
                    depth + 1);
            }
        }

        /// <summary>Interval children one parent has in the air at once: spawns over a child lifetime, capped by the parent's.</summary>
        static int IntervalSpawnsInFlight(Recipe parent, Recipe child, float intervalSeconds)
        {
            if (intervalSeconds <= 0f)
                return 1;

            float window = Mathf.Min(parent.LifetimeSeconds, child.LifetimeSeconds);
            int spawns = Mathf.CeilToInt(window / intervalSeconds);
            return spawns > 1 ? spawns : 1;
        }

        static float ReadMultiplySpread(Recipe recipe)
        {
            float spread = 0f;
            spread = LastMultiplySpread(recipe.OnInterval, spread);
            spread = LastMultiplySpread(recipe.OnHit, spread);
            spread = LastMultiplySpread(recipe.OnExpire, spread);
            return spread;
        }

        static float LastMultiplySpread(IModifier[] modifiers, float current)
        {
            if (modifiers == null)
                return current;

            for (int i = 0; i < modifiers.Length; i++)
            {
                if (modifiers[i] is Multiply multiply)
                    current = multiply.Spread;
            }

            return current;
        }

        /// <summary>The period an instance of <paramref name="recipe"/> will carry, from <see cref="Interval"/> on its OnSpawn list.</summary>
        static float ReadIntervalSeconds(Recipe recipe)
        {
            IModifier[] onSpawn = recipe.OnSpawn;
            if (onSpawn == null)
                return 0f;

            float seconds = 0f;
            for (int i = 0; i < onSpawn.Length; i++)
            {
                if (onSpawn[i] is Interval interval)
                    seconds = PulseClock.Clamp(interval.Seconds);
            }

            return seconds;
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

        static Vector3 ToVector3(float3 value)
        {
            return new Vector3(value.x, value.y, value.z);
        }
    }
}
