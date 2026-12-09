using System;
using System.Collections.Generic;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// ScriptableObject authoring for a <see cref="Recipe"/>. Call <see cref="ToRecipe"/> before
    /// <see cref="IProjectileWorld.Spawn"/>. Child RecipeAsset references share one Recipe when a cycle is present.
    /// Every modifier, status, and pattern on the Recipe is a copy (see <see cref="Recipe.Clone"/>).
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

        internal Recipe ToRecipe(Dictionary<RecipeAsset, Recipe> visited)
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
            var cloner = new ModifierCloner(visited);
            recipe.OnSpawn = cloner.CloneList(onSpawn);
            recipe.OnTravel = cloner.CloneList(onTravel);
            recipe.OnTick = cloner.CloneList(onTick);
            recipe.OnInterval = cloner.CloneList(onInterval);
            recipe.OnHit = cloner.CloneList(onHit);
            recipe.OnExpire = cloner.CloneList(onExpire);
            return recipe;
        }

        internal static ModifierCloner NewCloner()
        {
            return new ModifierCloner(new Dictionary<RecipeAsset, Recipe>());
        }

        internal static IModifier[] CloneModifierList(IModifier[] source)
        {
            return NewCloner().CloneList(source);
        }
    }
}
