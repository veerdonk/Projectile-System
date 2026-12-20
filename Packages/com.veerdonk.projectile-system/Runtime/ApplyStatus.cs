using System;
using System.Runtime.Serialization;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// <see cref="HitKind.Target"/> hits request <see cref="Effect"/>. World hits do nothing.
    /// The world raises <see cref="IProjectileWorld.StatusApplied"/> for each request after this OnHit list,
    /// unless an <see cref="AreaEffect"/> suppressed the Direct status flush.
    /// </summary>
    [Serializable]
    [ModifierStage(RecipeStage.OnHit)]
    public sealed class ApplyStatus : IModifier, IDeserializationCallback
    {
        [SerializeReference] IStatusEffect effect;

        public ApplyStatus()
        {
            effect = new DummyStatusEffect();
        }

        public ApplyStatus(IStatusEffect effect)
        {
            this.effect = effect ?? throw new ArgumentNullException(nameof(effect));
        }

        /// <summary>Status requested on Target hits. Default constructor uses <see cref="DummyStatusEffect"/>.</summary>
        public IStatusEffect Effect => effect;

        void IDeserializationCallback.OnDeserialization(object sender)
        {
            if (effect == null)
                effect = new DummyStatusEffect();
        }

        /// <inheritdoc />
        public void Apply(ModifierContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));
            if (!context.HasHit || context.Hit.Kind != HitKind.Target)
                return;

            context.RequestStatus(Effect);
        }

        /// <summary>True on a Target hit the status flush delivers to (not Basic or Strong).</summary>
        internal static bool WouldAct(ModifierContext context)
        {
            return context.HasHit && context.Hit.Kind == HitKind.Target && context.Hit.Protection == ProtectionLevel.None;
        }
    }
}
