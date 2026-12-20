using System;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// <see cref="HitKind.Target"/> hits and <see cref="ProtectionLevel.Basic"/> hits consume remaining pierce.
    /// Basic still consumes when <see cref="HitInfo.Kind"/> is World. Despawn is cancelled while remaining is greater than 0.
    /// </summary>
    [Serializable]
    [ModifierStage(RecipeStage.OnHit)]
    public sealed class Pierce : IModifier
    {
        [SerializeField] int count;

        public Pierce()
        {
        }

        public Pierce(int count)
        {
            this.count = count;
        }

        /// <summary>Target / Basic hits this instance can still absorb.</summary>
        public int Count
        {
            get => count;
            set => count = value;
        }

        /// <inheritdoc />
        public void Apply(ModifierContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));
            if (!WouldSpend(context))
                return;

            context.RemainingPierce--;
            context.CancelDespawn = true;
        }

        internal static bool WouldSpend(ModifierContext context)
        {
            return context.HasHit
                && (context.Hit.Kind == HitKind.Target || context.Hit.Protection == ProtectionLevel.Basic)
                && context.RemainingPierce > 0;
        }

        internal static void PassKeepingCharge(ModifierContext context)
        {
            context.CancelDespawn = true;
            context.PiercedKeepingCharge = true;
        }
    }
}
