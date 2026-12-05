using System;
using System.Collections.Generic;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// ScriptableObject authoring for a <see cref="Recipe"/>. Call <see cref="ToRecipe"/> before
    /// <see cref="IProjectileWorld.Spawn"/>. Child RecipeAsset references share one Recipe when a cycle is present.
    /// </summary>
    [CreateAssetMenu(fileName = "Recipe", menuName = "Projectile/Recipe")]
    public sealed class RecipeAsset : ScriptableObject
    {
        [Tooltip("Store key. Spawning another Recipe with the same id replaces this one in the world, so every Recipe needs its own.")]
        [SerializeField] string id;
        [Tooltip("How the shot is delivered. Straight flies in a line and ignores Gravity. Arc applies Gravity and lofts to the aim point when one is set. Hitscan resolves its whole path inside Spawn. Beam stays at the muzzle and pulses that path.")]
        [SerializeField] Delivery delivery;
        [Tooltip("Launch speed in meters per second. The Speed modifier scales the shot's copy.")]
        [SerializeField] float speed;
        [Tooltip("Radius in meters of the shot's body, used for its Direct hits. The Size modifier scales the shot's copy. Not the Effect Radius.")]
        [SerializeField] float radius = 0.25f;
        [Tooltip("Seconds until the shot expires if it is still live.")]
        [SerializeField] float lifetimeSeconds;
        [Tooltip("Seconds between Beam pulses. 0 or less pulses on every Tick. Only Beam reads it.")]
        [SerializeField] float beamPulseSeconds = 0.1f;
        [Tooltip("Longest path in meters of a Hitscan query or a Beam pulse, shared by its Pierce, Bounce, and homing segments. 0 or less keeps the 10 km default. Straight and Arc ignore it.")]
        [SerializeField] float maxRange;
        [Tooltip("Downward acceleration in m/s², applied only when Delivery is Arc. 0 or less flies straight. The Gravity modifier scales the shot's copy.")]
        [SerializeField] float gravity;
        [Tooltip("Hit amount reported on every Direct hit; area and ground field hits report their own damage. The package never applies HP. The Damage modifier scales the shot's copy.")]
        [SerializeField] float damage = 1f;
        [Tooltip("Critical chance reported on Direct and AreaEffect hits, 0 or more (1 is 100 %); ground field hits report 0. The package never rolls a crit; above 1 is allowed and the game decides what it means. The Critical modifier scales the shot's copy.")]
        [SerializeField] float criticalChance;
        [Tooltip("Fire-time cost for the game to read. The package never spends mana. The Mana modifier scales the shot's copy.")]
        [SerializeField] float manaCost;
        [Tooltip("Radius in meters of this recipe's area effects (AreaEffect bursts, occupancy). A game may also read it as the size of effects it adds to the shot. An AreaEffect with its own Radius uses that instead. 0 means no radius.")]
        [SerializeField] float effectRadius;
        [Tooltip("Picks the shot's view through the game's view factory. Empty or unknown uses the factory's fallback (the primitive sphere without a factory).")]
        [SerializeField] string presentationId;
        [Tooltip("How many further generations of Multicast the extras of this Recipe may run. 0 means extras do not multicast again.")]
        [SerializeField] int multicastGenerations;
        [Tooltip("How many further generations of Multiply the children of this Recipe may run. 0 means children do not multiply.")]
        [SerializeField] int multiplyGenerations;

        [SerializeReference] IModifier[] onSpawn = Array.Empty<IModifier>();
        [SerializeReference] IModifier[] onTravel = Array.Empty<IModifier>();
        [SerializeReference] IModifier[] onTick = Array.Empty<IModifier>();
        [SerializeReference] IModifier[] onInterval = Array.Empty<IModifier>();
        [SerializeReference] IModifier[] onHit = Array.Empty<IModifier>();
        [SerializeReference] IModifier[] onExpire = Array.Empty<IModifier>();

        /// <inheritdoc cref="Recipe.Id"/>
        public string Id
        {
            get => id;
            set => id = value;
        }

        /// <inheritdoc cref="Recipe.Delivery"/>
        public Delivery Delivery
        {
            get => delivery;
            set => delivery = value;
        }

        /// <inheritdoc cref="Recipe.Speed"/>
        public float Speed
        {
            get => speed;
            set => speed = value;
        }

        /// <inheritdoc cref="Recipe.Radius"/>
        public float Radius
        {
            get => radius;
            set => radius = value;
        }

        /// <inheritdoc cref="Recipe.LifetimeSeconds"/>
        public float LifetimeSeconds
        {
            get => lifetimeSeconds;
            set => lifetimeSeconds = value;
        }

        /// <inheritdoc cref="Recipe.BeamPulseSeconds"/>
        public float BeamPulseSeconds
        {
            get => beamPulseSeconds;
            set => beamPulseSeconds = value;
        }

        /// <inheritdoc cref="Recipe.MaxRange"/>
        public float MaxRange
        {
            get => maxRange;
            set => maxRange = value;
        }

        /// <inheritdoc cref="Recipe.Gravity"/>
        public float Gravity
        {
            get => gravity;
            set => gravity = value;
        }

        /// <inheritdoc cref="Recipe.Damage"/>
        public float Damage
        {
            get => damage;
            set => damage = value;
        }

        /// <inheritdoc cref="Recipe.CriticalChance"/>
        public float CriticalChance
        {
            get => criticalChance;
            set => criticalChance = value;
        }

        /// <inheritdoc cref="Recipe.ManaCost"/>
        public float ManaCost
        {
            get => manaCost;
            set => manaCost = value;
        }

        /// <inheritdoc cref="Recipe.EffectRadius"/>
        public float EffectRadius
        {
            get => effectRadius;
            set => effectRadius = value;
        }

        /// <inheritdoc cref="Recipe.PresentationId"/>
        public string PresentationId
        {
            get => presentationId;
            set => presentationId = value;
        }

        /// <inheritdoc cref="Recipe.MulticastGenerations"/>
        public int MulticastGenerations
        {
            get => multicastGenerations;
            set => multicastGenerations = value;
        }

        /// <inheritdoc cref="Recipe.MultiplyGenerations"/>
        public int MultiplyGenerations
        {
            get => multiplyGenerations;
            set => multiplyGenerations = value;
        }

        /// <inheritdoc cref="Recipe.OnSpawn"/>
        public IModifier[] OnSpawn
        {
            get => onSpawn ?? Array.Empty<IModifier>();
            set => onSpawn = value ?? Array.Empty<IModifier>();
        }

        /// <inheritdoc cref="Recipe.OnTravel"/>
        public IModifier[] OnTravel
        {
            get => onTravel ?? Array.Empty<IModifier>();
            set => onTravel = value ?? Array.Empty<IModifier>();
        }

        /// <inheritdoc cref="Recipe.OnTick"/>
        public IModifier[] OnTick
        {
            get => onTick ?? Array.Empty<IModifier>();
            set => onTick = value ?? Array.Empty<IModifier>();
        }

        /// <inheritdoc cref="Recipe.OnInterval"/>
        public IModifier[] OnInterval
        {
            get => onInterval ?? Array.Empty<IModifier>();
            set => onInterval = value ?? Array.Empty<IModifier>();
        }

        /// <inheritdoc cref="Recipe.OnHit"/>
        public IModifier[] OnHit
        {
            get => onHit ?? Array.Empty<IModifier>();
            set => onHit = value ?? Array.Empty<IModifier>();
        }

        /// <inheritdoc cref="Recipe.OnExpire"/>
        public IModifier[] OnExpire
        {
            get => onExpire ?? Array.Empty<IModifier>();
            set => onExpire = value ?? Array.Empty<IModifier>();
        }

        /// <summary>
        /// Builds a runtime <see cref="Recipe"/>. Cycles through child assets share one instance
        /// so self-multicast cannot stack-overflow in the builder.
        /// </summary>
        public Recipe ToRecipe()
        {
            return ToRecipe(new Dictionary<RecipeAsset, Recipe>());
        }

        Recipe ToRecipe(Dictionary<RecipeAsset, Recipe> visited)
        {
            if (visited.TryGetValue(this, out Recipe existing))
                return existing;

            Recipe recipe = new Recipe
            {
                Id = id,
                Delivery = delivery,
                Speed = speed,
                Radius = radius,
                LifetimeSeconds = lifetimeSeconds,
                BeamPulseSeconds = beamPulseSeconds,
                MaxRange = maxRange,
                Gravity = gravity,
                Damage = damage,
                CriticalChance = criticalChance,
                ManaCost = manaCost,
                EffectRadius = effectRadius,
                PresentationId = presentationId,
                MulticastGenerations = multicastGenerations,
                MultiplyGenerations = multiplyGenerations
            };
            visited.Add(this, recipe);
            recipe.OnSpawn = CloneList(onSpawn, visited);
            recipe.OnTravel = CloneList(onTravel, visited);
            recipe.OnTick = CloneList(onTick, visited);
            recipe.OnInterval = CloneList(onInterval, visited);
            recipe.OnHit = CloneList(onHit, visited);
            recipe.OnExpire = CloneList(onExpire, visited);
            return recipe;
        }

        internal static IModifier[] CloneModifierList(IModifier[] source)
        {
            return CloneList(source, new Dictionary<RecipeAsset, Recipe>());
        }

        static IModifier[] CloneList(IModifier[] source, Dictionary<RecipeAsset, Recipe> visited)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<IModifier>();

            var clone = new IModifier[source.Length];
            for (int i = 0; i < source.Length; i++)
                clone[i] = CloneModifier(source[i], visited);
            return clone;
        }

        static IModifier CloneModifier(IModifier modifier, Dictionary<RecipeAsset, Recipe> visited)
        {
            switch (modifier)
            {
                case Pierce pierce:
                    return new Pierce(pierce.Count);
                case Bounce bounce:
                    return new Bounce(bounce.Count);
                case Interval interval:
                    return new Interval(interval.Seconds);
                case Speed speed:
                    return new Speed(speed.Scale);
                case Damage damage:
                    return new Damage(damage.Scale);
                case Critical critical:
                    return new Critical(critical.Scale);
                case Mana mana:
                    return new Mana(mana.Scale);
                case Spread spread:
                    return new Spread(spread.Scale);
                case EffectRadius effectRadius:
                    return new EffectRadius(effectRadius.Scale);
                case Size size:
                    return new Size(size.Scale);
                case Gravity gravity:
                    return new Gravity(gravity.Scale);
                case Homing homing:
                    return new Homing(homing.TurnRateDegreesPerSecond, homing.AcquireHalfAngleDegrees);
                case ApplyStatus applyStatus:
                    return new ApplyStatus(CloneStatus(applyStatus.Effect) ?? new DummyStatusEffect());
                case AreaEffect area:
                    return new AreaEffect(
                        area.Damage,
                        area.Radius,
                        CloneStatus(area.Status),
                        area.IncludeDirectHit,
                        area.IncludeDirectStatus,
                        area.Occupancy);
                case GroundField field:
                    return new GroundField(
                        field.Radius,
                        field.LifetimeSeconds,
                        field.Damage,
                        CloneStatus(field.Status),
                        field.IntervalSeconds,
                        field.PresentationId,
                        field.Occupancy,
                        field.HeightMargin);
                case Multiply multiply:
                    return new Multiply(
                        multiply.Count,
                        ResolveChild(multiply.ChildAsset, multiply.ChildRecipe, visited),
                        multiply.Spread,
                        ClonePattern(multiply.Pattern),
                        multiply.Direction,
                        multiply.LockRange);
                case Multicast multicast:
                    return new Multicast(
                        multicast.Count,
                        ResolveChild(multicast.ExtraAsset, multicast.ExtraRecipe, visited),
                        CloneMulticastPattern(multicast.Pattern));
                default:
                    return modifier;
            }
        }

        static Recipe ResolveChild(RecipeAsset asset, Recipe runtime, Dictionary<RecipeAsset, Recipe> visited)
        {
            if (asset != null)
                return asset.ToRecipe(visited);
            return runtime;
        }

        static IMultiplyPattern ClonePattern(IMultiplyPattern pattern)
        {
            if (pattern == null)
                return new SquarePattern();
            if (pattern is GridMultiplyPattern grid)
                return grid.Clone();
            return Create<IMultiplyPattern>(pattern.GetType()) ?? new SquarePattern();
        }

        static IMulticastPattern CloneMulticastPattern(IMulticastPattern pattern)
        {
            switch (pattern)
            {
                case null:
                    return new RandomConePattern();
                case RandomConePattern cone:
                    return new RandomConePattern(cone.HalfAngleDegrees);
                case GridMulticastPattern grid:
                    return grid.Clone();
                default:
                    return Create<IMulticastPattern>(pattern.GetType()) ?? pattern;
            }
        }

        static IStatusEffect CloneStatus(IStatusEffect effect)
        {
            if (effect == null)
                return null;
            return Create<IStatusEffect>(effect.GetType()) ?? effect;
        }

        static T Create<T>(Type type) where T : class
        {
            if (type == null || type.IsAbstract)
                return null;
            try
            {
                return Activator.CreateInstance(type) as T;
            }
            catch (MissingMethodException)
            {
                return null;
            }
        }
    }
}
