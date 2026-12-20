namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// Decides how many times a stage modifier applies (ADR-069). Set on <see cref="IProjectileWorld.ProcGate"/>.
    /// Asked for <see cref="AreaEffect"/>, <see cref="GroundField"/>, <see cref="Multiply"/>, <see cref="ApplyStatus"/>,
    /// <see cref="Pierce"/>, <see cref="Bounce"/>, and <see cref="Multicast"/>; never for other modifiers.
    /// Called inside the stage: do not call the world from it.
    /// </summary>
    public interface IModifierProcGate
    {
        /// <summary>
        /// Procs for this trigger; below 0 is 0. <see cref="AreaEffect"/>, <see cref="GroundField"/>, <see cref="Multiply"/>,
        /// <see cref="ApplyStatus"/>: 0 skips it, n applies it n times. <see cref="Pierce"/>, <see cref="Bounce"/> (asked only
        /// when the hit would spend a charge): 0 as if no charge were left, 1 spends one, 2 or more passes without spending.
        /// <see cref="Multicast"/> (asked once per spawn): fires <c>max(Count, 1) + n - 1</c> shots in all, the original always.
        /// </summary>
        int Procs(in ModifierProc proc);
    }

    /// <summary>The question <see cref="IModifierProcGate.Procs"/> answers.</summary>
    public readonly struct ModifierProc
    {
        internal ModifierProc(
            ProjectileId instanceId,
            IModifier modifier,
            RecipeStage stage,
            bool hasHit,
            in HitInfo hit,
            int multiplyDepth)
        {
            InstanceId = instanceId;
            Modifier = modifier;
            Stage = stage;
            HasHit = hasHit;
            Hit = hit;
            MultiplyDepth = multiplyDepth;
        }

        /// <summary>Live instance running the stage.</summary>
        public ProjectileId InstanceId { get; }

        /// <summary>The modifier on the instance's Recipe, the same object the Recipe holds.</summary>
        public IModifier Modifier { get; }

        /// <summary>Stage list being run.</summary>
        public RecipeStage Stage { get; }

        /// <summary>True on OnHit, and on OnExpire after a hit.</summary>
        public bool HasHit { get; }

        /// <summary>The contact. Only meaningful when <see cref="HasHit"/> is true.</summary>
        public HitInfo Hit { get; }

        /// <summary>
        /// 0 for a shot from <see cref="IProjectileWorld.Spawn"/>, 1 for its <see cref="Multiply"/> children, 2 for theirs.
        /// Multicast extras and other package-made spawns keep their parent's depth.
        /// </summary>
        public int MultiplyDepth { get; }
    }
}
