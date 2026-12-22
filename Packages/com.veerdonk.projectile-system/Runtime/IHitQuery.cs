using System.Collections.Generic;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// PhysX (or scripted) queries for one world. The pool never calls this; the simulation does.
    /// </summary>
    interface IHitQuery
    {
        HitTargetCatalog HitTargets { get; set; }

        /// <summary>SphereCast along a move segment. False means no hit.</summary>
        bool TryCast(ProjectileId instanceId, Vector3 origin, Vector3 direction, float distance, float radius, out HitInfo hit);

        /// <summary>
        /// Far surface of the body this instance just hit, along <paramref name="travel"/>.
        /// False when that hit has no collider and no published volume.
        /// </summary>
        bool TryPierceExit(ProjectileId instanceId, Vector3 travel, out Vector3 surface);

        /// <summary>
        /// True when no world collider lies on the segment <paramref name="from"/> to <paramref name="to"/> (Bounce
        /// retarget, ADR-070). Targets, triggers, views, the instance's ignore set, published volumes, and shield
        /// spheres do not block. Colliders outside the hit layers do not either.
        /// </summary>
        bool InSight(ProjectileId instanceId, Vector3 from, Vector3 to);

        /// <summary>
        /// Until the instance is <paramref name="distance"/> from <paramref name="from"/>, <see cref="TryCast"/> skips
        /// world colliders its body touches with its lower half while its centre's line clears them (ADR-073). A hit it pierces
        /// does not end that; <see cref="EndGroundPass"/> does.
        /// </summary>
        void PassOverGround(ProjectileId instanceId, Vector3 from, float distance);

        /// <summary>
        /// For a shot that turned some other way: it meets the ground again. Unless <paramref name="keepIgnore"/>, for a shot
        /// that turned off the collider it just hit, that includes the ground the pass started on.
        /// </summary>
        void EndGroundPass(ProjectileId instanceId, bool keepIgnore);

        /// <summary>Sphere overlap of Targets for AreaEffect. Ignores World and other projectiles. Skips Strong.</summary>
        void Overlap(ProjectileId instanceId, Vector3 center, float radius, List<HitInfo> results);

        /// <summary>
        /// Disk of Targets for GroundField, in the plane of <paramref name="disk"/> (see <see cref="GroundDisk.Contains"/>).
        /// Skips the set owned by <paramref name="ignoreSetOwner"/>. Ignores World and other projectiles. Skips Strong.
        /// </summary>
        void OverlapDisk(ProjectileId instanceId, ProjectileId ignoreSetOwner, in GroundDisk disk, List<HitInfo> results);

        /// <summary>
        /// Child instances ignore the same collider the parent already overlapped, copy its ignore set
        /// (<see cref="CopyIgnoreSet"/>), copy its shooter hit-target skip as it stands (a skip the parent already cleared
        /// starts cleared), and copy the order of the targets it hit (ADR-073).
        /// </summary>
        void CopyIgnore(ProjectileId from, ProjectileId to);

        /// <summary>
        /// Direct overlap and sweep skip this collider until the instance body no longer overlaps it.
        /// Same one slot as <see cref="CopyIgnore"/>. Null does nothing.
        /// </summary>
        void SetIgnore(ProjectileId instanceId, Collider collider);

        /// <summary>
        /// Copies <paramref name="colliders"/> into a pooled set the instance skips for its whole life
        /// (Direct, area, and ground queries). Null or empty does nothing.
        /// </summary>
        void SetIgnoreSet(ProjectileId instanceId, IReadOnlyList<Collider> colliders);

        /// <summary>Copies only the ignore set of <paramref name="from"/> into its own pooled list for <paramref name="to"/>.</summary>
        void CopyIgnoreSet(ProjectileId from, ProjectileId to);

        /// <summary>Returns the instance's ignore set to the pool. Not part of <see cref="ClearIgnore"/>.</summary>
        void ReleaseIgnoreSet(ProjectileId instanceId);

        /// <summary>
        /// Drops the one-slot collider skip, the post-hit published-target skip, the ground pass, and the order of the targets
        /// hit for this instance, and arms the shooter
        /// hit-target skip again (<see cref="SpawnRequest.IgnoreTarget"/>). Beam calls this at the start of every pulse.
        /// </summary>
        void ClearIgnore(ProjectileId instanceId);

        /// <summary>
        /// Drops every per-instance entry (collider skip, pierce contact, concave exit, hold, ground pass) once the instance has retired.
        /// Unlike <see cref="ClearIgnore"/>, it leaves the hit-target catalog and the ignore set alone.
        /// </summary>
        void ReleaseInstance(ProjectileId instanceId);

        /// <summary>
        /// The next cast keeps the current skip even if the body has left the surface.
        /// Used so a Beam, or a shot a Bounce turned toward a target, does not immediately hit the same wall or dummy again.
        /// </summary>
        void HoldIgnore(ProjectileId instanceId);
    }
}
