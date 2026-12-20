using System;
using System.Runtime.Serialization;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// OnSpawn: total instances is <see cref="Count"/> — the original plus <see cref="Count"/> - 1 extras of an explicit
    /// sibling Recipe. <see cref="Pattern"/> aims all of them, the original included. An <see cref="IMulticastOffsetPattern"/>
    /// also offsets where each starts, the original included. Extras never multicast again.
    /// </summary>
    [Serializable]
    [ModifierStage(RecipeStage.OnSpawn)]
    public sealed class Multicast : IModifier, IDeserializationCallback
    {
        [SerializeField] int count;
        [SerializeField] RecipeAsset extraAsset;

        [SerializeReference] IMulticastPattern pattern;

        Recipe extraRecipe;

        public Multicast()
        {
            pattern = new RandomConePattern();
        }

        public Multicast(int count, Recipe extraRecipe, IMulticastPattern pattern = null)
        {
            this.count = count;
            this.extraRecipe = extraRecipe ?? throw new ArgumentNullException(nameof(extraRecipe));
            this.pattern = pattern ?? new RandomConePattern();
        }

        public Multicast(int count, RecipeAsset extraAsset, IMulticastPattern pattern = null)
            : this(count, new Recipe(), pattern)
        {
            this.extraAsset = extraAsset ?? throw new ArgumentNullException(nameof(extraAsset));
            extraRecipe = null;
        }

        /// <summary>Total instances including the original. 1 or less is a no-op.</summary>
        public int Count
        {
            get => count;
            set => count = value;
        }

        /// <summary>Runtime sibling used by tests and <see cref="RecipeAsset.ToRecipe"/>.</summary>
        public Recipe ExtraRecipe => extraRecipe;

        /// <summary>Authored extra asset. Resolved by <see cref="RecipeAsset.ToRecipe"/>.</summary>
        public RecipeAsset ExtraAsset => extraAsset;

        internal void BindExtra(Recipe resolved)
        {
            extraRecipe = resolved ?? throw new ArgumentNullException(nameof(resolved));
            extraAsset = null;
        }

        /// <summary>
        /// Aims every instance, including the original. Null, or missing on an older asset, is a
        /// <see cref="RandomConePattern"/> of <see cref="RandomConePattern.DefaultHalfAngleDegrees"/>.
        /// </summary>
        public IMulticastPattern Pattern
        {
            get
            {
                if (pattern == null)
                    pattern = new RandomConePattern();
                return pattern;
            }
            set => pattern = value ?? new RandomConePattern();
        }

        void IDeserializationCallback.OnDeserialization(object sender)
        {
            if (pattern == null)
                pattern = new RandomConePattern();
        }

        /// <inheritdoc />
        public void Apply(ModifierContext context)
        {
            Apply(context, Count);
        }

        /// <summary>Fires <paramref name="total"/> instances, the original included. 1 or less is a no-op.</summary>
        internal void Apply(ModifierContext context, int total)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            if (total <= 1)
                return;

            Vector3 forward = context.Velocity;
            float speed = forward.magnitude;
            if (speed > 1e-6f)
                forward /= speed;
            else
            {
                forward = Vector3.forward;
                speed = context.Speed;
            }

            IMulticastPattern aim = Pattern;
            var place = aim as IMulticastOffsetPattern;
            Vector3 origin = context.Position;
            Vector3 originalDirection = forward;
            Vector3 originalPosition = origin;
            for (int i = 0; i < total; i++)
            {
                Vector3 direction = Aim(aim.GetDirection(context, forward, i, total), forward);
                Vector3 offset = place != null ? place.GetOffset(context, forward, i, total) : Vector3.zero;
                Vector3 position = origin + offset;
                if (i == 0)
                {
                    originalDirection = direction;
                    originalPosition = position;
                }
                else if (place != null && context.HomingAcquirePointSet)
                {
                    context.RequestMulticastExtra(
                        ExtraRecipe,
                        position,
                        direction,
                        context.HomingAcquirePoint + offset,
                        Quaternion.FromToRotation(forward, direction));
                }
                else
                    context.RequestMulticastExtra(ExtraRecipe, position, direction);
            }

            context.Velocity = originalDirection * speed;
            if (place != null)
                context.MoveTo(originalPosition);
        }

        static Vector3 Aim(Vector3 direction, Vector3 fallback)
        {
            return direction.sqrMagnitude > 1e-12f ? direction.normalized : fallback;
        }
    }
}
