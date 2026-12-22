using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// Names further contacts inside a target a shot goes through (ADR-072). Set on
    /// <see cref="IProjectileWorld.InnerContacts"/>. Called while a hit resolves: do not call the world from it.
    /// </summary>
    public interface IInnerContactSource
    {
        /// <summary>
        /// The next contact inside the target, or false for none. Asked after <see cref="IProjectileWorld.Hit"/> for the
        /// surface hit and again after each contact, so the answer can follow from what the handler just did.
        /// </summary>
        bool TryNext(in InnerContactQuery query, out InnerContact contact);
    }

    /// <summary>The question <see cref="IInnerContactSource.TryNext"/> answers.</summary>
    public readonly struct InnerContactQuery
    {
        internal InnerContactQuery(in HitInfo last, Vector3 direction, float radius, int index, bool redraw)
        {
            Last = last;
            Direction = direction;
            Radius = radius;
            Index = index;
            Redraw = redraw;
        }

        /// <summary>
        /// The contact before this one: the surface hit when <see cref="Index"/> is 0. The shot's line runs from
        /// <see cref="HitInfo.Point"/> along <see cref="Direction"/>. Names the instance and the target.
        /// </summary>
        public HitInfo Last { get; }

        /// <summary>Unit travel direction through the target.</summary>
        public Vector3 Direction { get; }

        /// <summary>The shot's radius.</summary>
        public float Radius { get; }

        /// <summary>Contacts already made since the surface hit. 0 starts a new pass through a target.</summary>
        public int Index { get; }

        /// <summary>
        /// True for the <c>AimBeam</c> redraw between pulses, which raises nothing and spends nothing. Answer as for a
        /// pulse, or the drawn Beam ends elsewhere than the pulse does.
        /// </summary>
        public bool Redraw { get; }
    }

    /// <summary>One contact inside a target.</summary>
    public struct InnerContact
    {
        /// <summary>
        /// World point of the contact. The package moves it to the nearest point of the shot's line, never behind
        /// <see cref="InnerContactQuery.Last"/>. A point that is not finite is no contact.
        /// </summary>
        public Vector3 Point;

        /// <summary>Copied to <see cref="HitInfo.Normal"/>. Zero gives the reverse of the travel direction.</summary>
        public Vector3 Normal;

        /// <summary>The game's own number for it, copied to <see cref="HitInfo.InnerId"/>.</summary>
        public int Id;
    }
}
