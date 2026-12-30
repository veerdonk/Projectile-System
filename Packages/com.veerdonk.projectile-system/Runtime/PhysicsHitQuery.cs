using System;
using System.Collections.Generic;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    sealed class PhysicsHitQuery : IHitQuery
    {
        const int BufferSize = 16;
        const int MaxBufferSize = 1024;
        const float Skin = 0.01f;
        // The contact normal's upward part. Below it (a side steeper than 60 degrees) the body leans on a wall.
        const float MinGroundNormalY = 0.5f;

        Collider[] overlapBuffer = new Collider[BufferSize];
        Collider[] skinBuffer = new Collider[BufferSize * 4];
        RaycastHit[] castBuffer = new RaycastHit[BufferSize];
        RaycastHit[] sightBuffer = new RaycastHit[BufferSize];
        RaycastHit[] groundBuffer = new RaycastHit[BufferSize];
        readonly Dictionary<ProjectileId, GroundPass> groundPassByInstance = new Dictionary<ProjectileId, GroundPass>();
        readonly Dictionary<ProjectileId, Collider> ignoreColliderByInstance = new Dictionary<ProjectileId, Collider>();
        readonly Dictionary<ProjectileId, PierceContact> pierceContactByInstance = new Dictionary<ProjectileId, PierceContact>();
        readonly Dictionary<ProjectileId, PierceContact> concaveExitByInstance = new Dictionary<ProjectileId, PierceContact>();
        readonly HashSet<ProjectileId> holdIgnore = new HashSet<ProjectileId>();
        readonly Dictionary<ProjectileId, List<Collider>> ignoreSetByInstance = new Dictionary<ProjectileId, List<Collider>>();
        readonly Stack<List<Collider>> ignoreSetPool = new Stack<List<Collider>>();

        public HitTargetCatalog HitTargets { get; set; }

        public int Layers { get; set; } = ~0;

        public bool TryCast(ProjectileId instanceId, Vector3 origin, Vector3 direction, float distance, float radius, out HitInfo hit)
        {
            float pass = GroundPassLeft(instanceId, origin);
            if (pass < 0f || distance <= 2f * radius || direction.sqrMagnitude <= 1e-12f)
                return TryCastLeg(instanceId, origin, direction, distance, radius, pass, out hit);

            // A cast reports a collider once, at its first contact. So a long cast stops where the centre's line runs into
            // the world and where the pass ends, and looks again from there: the ground passed over may rise farther on.
            Vector3 along = direction.normalized;
            float clear = CentreClear(instanceId, origin, along, Mathf.Min(pass, distance)) - radius - Skin;
            float done = 0f;
            if (clear > radius && clear < distance)
            {
                if (TryCastLeg(instanceId, origin, direction, clear, radius, pass, out hit))
                    return true;
                done = clear;
            }

            if (pass > done && pass < distance)
            {
                if (TryCastLeg(instanceId, origin + along * done, direction, pass - done, radius, pass - done, out hit))
                    return true;
                done = pass;
            }

            float left = pass - done;
            if (left <= 0f)
                DropGroundIgnore(instanceId);
            return TryCastLeg(instanceId, origin + along * done, direction, distance - done, radius, left > 0f ? left : -1f, out hit);
        }

        // Distance to the first world collider on the ray, or reach when there is none.
        float CentreClear(ProjectileId instanceId, Vector3 origin, Vector3 direction, float reach)
        {
            int count = Raycast(origin, direction, reach);
            ignoreSetByInstance.TryGetValue(instanceId, out List<Collider> ignoreSet);
            float clear = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (sightBuffer[i].distance < clear && BlocksSight(sightBuffer[i].collider, ignoreSet))
                    clear = sightBuffer[i].distance;
            }

            return clear;
        }

        bool TryCastLeg(
            ProjectileId instanceId,
            Vector3 origin,
            Vector3 direction,
            float distance,
            float radius,
            float passGround,
            out HitInfo hit)
        {
            bool hold = holdIgnore.Remove(instanceId);
            HitTargets?.ReleaseIfSeparated(instanceId, origin, radius);
            if (!hold
                && ignoreColliderByInstance.TryGetValue(instanceId, out Collider stored)
                && (stored == null || !stored.enabled || !StillTouching(instanceId, stored, origin, direction, radius)))
                ignoreColliderByInstance.Remove(instanceId);

            ignoreColliderByInstance.TryGetValue(instanceId, out Collider ignore);
            ignoreSetByInstance.TryGetValue(instanceId, out List<Collider> ignoreSet);

            int overlapCount = OverlapSphere(origin, radius, Layers, ref overlapBuffer);

            Vector3 incoming = direction.sqrMagnitude > 1e-12f ? direction.normalized : Vector3.forward;
            if (passGround >= 0f
                && ignore != null
                && IsPlainWorld(ignore)
                && ignore.Raycast(new Ray(origin, incoming), out _, Mathf.Min(passGround, distance + radius)))
                ignore = null;

            HitInfo publishedHit = default;
            float publishedTravel = 0f;
            float publishedClose = 0f;
            bool published = HitTargets != null && HitTargets.TrySweep(
                instanceId,
                origin,
                incoming,
                distance,
                radius,
                out publishedHit,
                out publishedTravel,
                out publishedClose);

            if (TryPickOverlap(instanceId, origin, incoming, radius, overlapCount, ignore, ignoreSet, passGround, distance, out hit, out Collider hitCollider, out float overlapClose)
                && (!published || TouchedColliderWins(overlapClose, publishedTravel, publishedClose)))
            {
                ignoreColliderByInstance[instanceId] = hitCollider;
                RememberPierceContact(instanceId, hitCollider, hit.Point, incoming);
                return true;
            }

            if (distance <= 1e-8f || direction.sqrMagnitude <= 1e-12f)
                return TakePublishedOrMiss(instanceId, origin, direction, radius, ignore, castCount: 0, published, publishedHit, ref hit);

            int castCount = SphereCast(origin, radius, incoming, distance);

            if (TryPickCast(instanceId, origin, incoming, radius, castCount, overlapCount, ignore, ignoreSet, passGround, distance, out hit, out hitCollider, out float castTravel, out float castClose)
                && (!published || (castTravel > 0f ? castTravel <= publishedTravel : TouchedColliderWins(castClose, publishedTravel, publishedClose))))
            {
                ignoreColliderByInstance[instanceId] = hitCollider;
                RememberPierceContact(instanceId, hitCollider, hit.Point, incoming);
                return true;
            }

            return TakePublishedOrMiss(instanceId, origin, direction, radius, ignore, castCount, published, publishedHit, ref hit);
        }

        public bool TryPierceExit(ProjectileId instanceId, Vector3 travel, out Vector3 surface)
        {
            if (pierceContactByInstance.TryGetValue(instanceId, out PierceContact contact))
            {
                bool found = TryExitSurface(contact, out surface);
                if (found && !SupportsClosestPoint(contact.Collider))
                    concaveExitByInstance[instanceId] = new PierceContact(contact.Collider, surface, contact.Incoming);
                else
                    concaveExitByInstance.Remove(instanceId);
                return found;
            }

            if (HitTargets != null && HitTargets.TryPierceExit(instanceId, travel, out surface))
                return true;

            surface = default;
            return false;
        }

        public bool InSight(ProjectileId instanceId, Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (!float.IsFinite(distance))
                return false;
            if (distance <= 1e-6f)
                return true;

            int count = Raycast(from, delta / distance, distance);
            ignoreSetByInstance.TryGetValue(instanceId, out List<Collider> ignoreSet);
            for (int i = 0; i < count; i++)
            {
                if (BlocksSight(sightBuffer[i].collider, ignoreSet))
                    return false;
            }

            return true;
        }

        int Raycast(Vector3 from, Vector3 direction, float distance)
        {
            int count;
            while ((count = Physics.RaycastNonAlloc(from, direction, sightBuffer, distance, Layers, QueryTriggerInteraction.Ignore)) == sightBuffer.Length
                   && Grow(ref sightBuffer))
            {
            }

            return count;
        }

        static bool BlocksSight(Collider collider, List<Collider> ignoreSet)
        {
            return collider != null
                && collider.enabled
                && !InSet(ignoreSet, collider)
                && !IsPresentation(collider)
                && collider.GetComponentInParent<IDamageable>() == null;
        }

        public void PassOverGround(ProjectileId instanceId, Vector3 from, float distance)
        {
            groundPassByInstance[instanceId] = new GroundPass(from, distance);
        }

        public void EndGroundPass(ProjectileId instanceId, bool keepIgnore)
        {
            if (groundPassByInstance.Remove(instanceId) && !keepIgnore)
                DropGroundIgnore(instanceId);
        }

        // A level shot never stops touching the ground it left, and a wall may be part of the same collider.
        void DropGroundIgnore(ProjectileId instanceId)
        {
            if (ignoreColliderByInstance.TryGetValue(instanceId, out Collider ignore) && ignore != null && IsPlainWorld(ignore))
                ignoreColliderByInstance.Remove(instanceId);
        }

        // How far the instance still passes over ground, or -1 when it does not.
        float GroundPassLeft(ProjectileId instanceId, Vector3 origin)
        {
            if (!groundPassByInstance.TryGetValue(instanceId, out GroundPass pass))
                return -1f;

            float left = pass.Distance - Vector3.Distance(pass.From, origin);
            if (left > 0f)
                return left;

            EndGroundPass(instanceId, keepIgnore: false);
            return -1f;
        }

        // The body touches the collider, or already overlaps it, with its lower half and on a face that is no wall, and the
        // centre's line does not run into it.
        bool PassesOver(Collider collider, Vector3 origin, Vector3 incoming, float radius, float centreReach)
        {
            return IsClearedGround(collider, origin, incoming, centreReach) && RestsOn(collider, origin, radius);
        }

        static bool PassesOver(in RaycastHit touch, Vector3 origin, Vector3 incoming, float radius, float centreReach)
        {
            float centre = origin.y + incoming.y * touch.distance;
            return centre - touch.point.y > MinGroundNormalY * radius
                && IsClearedGround(touch.collider, origin, incoming, centreReach);
        }

        static bool IsClearedGround(Collider collider, Vector3 origin, Vector3 incoming, float centreReach)
        {
            return !collider.Raycast(new Ray(origin, incoming), out _, centreReach) && IsPlainWorld(collider);
        }

        static bool IsPlainWorld(Collider collider)
        {
            return ReadProtection(collider) == ProtectionLevel.None && collider.GetComponentInParent<IDamageable>() == null;
        }

        // An overlap has no contact point, so the body is lowered onto the collider from above.
        bool RestsOn(Collider collider, Vector3 body, float radius)
        {
            float lift = 2f * radius + Skin;
            int mask = 1 << collider.gameObject.layer;
            int count;
            while ((count = Physics.SphereCastNonAlloc(body + Vector3.up * lift, radius, Vector3.down, groundBuffer, lift + Skin, mask, QueryTriggerInteraction.Ignore)) == groundBuffer.Length
                   && Grow(ref groundBuffer))
            {
            }

            for (int i = 0; i < count; i++)
            {
                RaycastHit ground = groundBuffer[i];
                if (ground.collider == collider)
                    return ground.distance > 0f && ground.normal.y > MinGroundNormalY && ground.point.y < body.y;
            }

            return false;
        }

        public void CopyIgnore(ProjectileId from, ProjectileId to)
        {
            HitTargets?.CopyIgnore(from, to);
            CopyIgnoreSet(from, to);
            if (from == to)
                return;
            if (!ignoreColliderByInstance.TryGetValue(from, out Collider collider) || collider == null)
                return;
            ignoreColliderByInstance[to] = collider;
        }

        public void SetIgnoreSet(ProjectileId instanceId, IReadOnlyList<Collider> colliders)
        {
            if (colliders == null || colliders.Count == 0)
                return;

            List<Collider> set = RentSet(instanceId);
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider collider = colliders[i];
                if (collider != null)
                    set.Add(collider);
            }
        }

        public void CopyIgnoreSet(ProjectileId from, ProjectileId to)
        {
            if (from == to || !ignoreSetByInstance.TryGetValue(from, out List<Collider> source) || source.Count == 0)
                return;

            List<Collider> set = RentSet(to);
            for (int i = 0; i < source.Count; i++)
                set.Add(source[i]);
        }

        public void ReleaseIgnoreSet(ProjectileId instanceId)
        {
            if (!ignoreSetByInstance.TryGetValue(instanceId, out List<Collider> set))
                return;

            ignoreSetByInstance.Remove(instanceId);
            set.Clear();
            ignoreSetPool.Push(set);
        }

        public void SetIgnore(ProjectileId instanceId, Collider collider)
        {
            if (collider == null)
                return;
            ignoreColliderByInstance[instanceId] = collider;
        }

        public void ClearIgnore(ProjectileId instanceId)
        {
            ReleaseInstance(instanceId);
            HitTargets?.ClearIgnore(instanceId);
        }

        public void ReleaseInstance(ProjectileId instanceId)
        {
            ignoreColliderByInstance.Remove(instanceId);
            pierceContactByInstance.Remove(instanceId);
            concaveExitByInstance.Remove(instanceId);
            holdIgnore.Remove(instanceId);
            groundPassByInstance.Remove(instanceId);
        }

        public void HoldIgnore(ProjectileId instanceId)
        {
            holdIgnore.Add(instanceId);
            HitTargets?.HoldIgnore(instanceId);
        }

        public void Overlap(ProjectileId instanceId, Vector3 center, float radius, List<HitInfo> results)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));

            results.Clear();
            if (!PulseClock.IsUsableRadius(radius))
                return;

            int count = OverlapSphere(center, radius, Layers, ref overlapBuffer);

            ignoreSetByInstance.TryGetValue(instanceId, out List<Collider> ignoreSet);
            for (int i = 0; i < count; i++)
            {
                Collider collider = overlapBuffer[i];
                if (collider == null || !collider.enabled || InSet(ignoreSet, collider))
                    continue;

                var damageable = collider.GetComponentInParent<IDamageable>();
                if (damageable == null)
                    continue;

                ProtectionLevel protection = ReadProtection(collider);
                if (protection == ProtectionLevel.Strong)
                    continue;

                Vector3 point = AreaPoint(collider, center);
                Vector3 delta = point - center;
                Vector3 normal = delta.sqrMagnitude > 1e-10f ? delta.normalized : Vector3.up;
                results.Add(new HitInfo
                {
                    InstanceId = instanceId,
                    Kind = HitKind.Target,
                    Protection = protection,
                    TargetId = damageable.TargetId,
                    Point = point,
                    Normal = normal
                });
            }

            HitTargets?.AppendSphere(instanceId, center, radius, results);
        }

        public void OverlapDisk(ProjectileId instanceId, ProjectileId ignoreSetOwner, in GroundDisk disk, List<HitInfo> results)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));

            results.Clear();
            float radius = disk.Radius;
            if (!PulseClock.IsUsableRadius(radius))
                return;

            Vector3 center = disk.Center;
            float cos = disk.Normal.y;
            float sin = Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos));
            float halfHeight = 1f + radius * sin + disk.HeightMargin / cos;
            Vector3 point0 = center + Vector3.up * halfHeight;
            Vector3 point1 = center - Vector3.up * halfHeight;
            int count = OverlapCapsule(point0, point1, radius);

            ignoreSetByInstance.TryGetValue(ignoreSetOwner, out List<Collider> ignoreSet);
            for (int i = 0; i < count; i++)
            {
                Collider collider = overlapBuffer[i];
                if (collider == null || !collider.enabled || InSet(ignoreSet, collider))
                    continue;

                var damageable = collider.GetComponentInParent<IDamageable>();
                if (damageable == null)
                    continue;

                ProtectionLevel protection = ReadProtection(collider);
                if (protection == ProtectionLevel.Strong)
                    continue;

                Vector3 sample = ((Component)damageable).transform.position;
                if (!disk.Contains(sample, Foot(collider), 0f, out _))
                    continue;

                Vector3 point = AreaPoint(collider, center);
                Vector3 delta = point - center;
                Vector3 normal = delta.sqrMagnitude > 1e-10f ? delta.normalized : disk.Normal;
                results.Add(new HitInfo
                {
                    InstanceId = instanceId,
                    Kind = HitKind.Target,
                    Protection = protection,
                    TargetId = damageable.TargetId,
                    Point = point,
                    Normal = normal
                });
            }

            HitTargets?.AppendDisk(instanceId, disk, results);
        }

        static Vector3 Foot(Collider collider)
        {
            Bounds bounds = collider.bounds;
            Vector3 foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            if (collider is CapsuleCollider || collider is CharacterController)
                foot.y += Mathf.Min(Mathf.Min(bounds.extents.x, bounds.extents.z), bounds.extents.y);
            return foot;
        }

        bool TakePublishedOrMiss(
            ProjectileId instanceId,
            Vector3 origin,
            Vector3 direction,
            float radius,
            Collider ignore,
            int castCount,
            bool published,
            HitInfo publishedHit,
            ref HitInfo hit)
        {
            if (!published)
            {
                pierceContactByInstance.Remove(instanceId);
                RememberOrClearIgnore(instanceId, ignore, origin, direction, radius, castCount);
                hit = default;
                return false;
            }

            HitTargets.NoteHit(instanceId, publishedHit.TargetId, publishedHit.Point);
            pierceContactByInstance.Remove(instanceId);
            RememberOrClearIgnore(instanceId, ignore, origin, direction, radius, castCount);
            hit = publishedHit;
            return true;
        }

        // For a collider the body touches at the start of the leg. A volume at travel 0 is touched too, and both closenesses are
        // then squared distances from the centre to the surface; one ahead is farther than anything touched.
        static bool TouchedColliderWins(float closeness, float publishedTravel, float publishedClose)
        {
            return publishedTravel > 0f || closeness <= publishedClose;
        }

        bool TryPickOverlap(
            ProjectileId instanceId,
            Vector3 origin,
            Vector3 incoming,
            float radius,
            int count,
            Collider ignore,
            List<Collider> ignoreSet,
            float passGround,
            float distance,
            out HitInfo hit,
            out Collider hitCollider,
            out float closeness)
        {
            hit = default;
            hitCollider = null;
            closeness = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                Collider collider = overlapBuffer[i];
                if (collider == null || !collider.enabled || collider == ignore || InSet(ignoreSet, collider) || IsPresentation(collider))
                    continue;

                TouchedSurface(collider, origin, incoming, radius, out Vector3 point, out Vector3 reported, out float distSq, out bool ground);
                if (distSq >= closeness)
                    continue;
                if (passGround >= 0f && PassesOver(collider, origin, incoming, radius, Mathf.Min(passGround, distance + radius)))
                    continue;

                closeness = distSq;
                hit = BuildHit(instanceId, collider, origin, incoming, radius, point, reported);
                hit.ContactNormal = reported.normalized;
                if (ground)
                    hit.Normal = reported;
                hitCollider = collider;
                found = true;
            }

            return found;
        }

        // ground: the point is on a floor under the body, whose normal faces the body also when the floor falls away ahead.
        static void TouchedSurface(
            Collider collider,
            Vector3 origin,
            Vector3 incoming,
            float radius,
            out Vector3 point,
            out Vector3 reported,
            out float distSq,
            out bool ground)
        {
            ground = false;
            if (SupportsClosestPoint(collider))
            {
                point = collider.ClosestPoint(origin);
                reported = origin - point;
                distSq = (point - origin).sqrMagnitude;
            }
            else if (TryBackedUpRay(collider, origin, incoming, radius, out RaycastHit surface))
            {
                point = surface.point;
                reported = surface.normal;
                distSq = FaceDistanceSq(origin, surface);
            }
            else if (IsPlainWorld(collider) && collider.Raycast(new Ray(origin, Vector3.down), out surface, radius + Skin))
            {
                point = surface.point;
                reported = surface.normal;
                distSq = FaceDistanceSq(origin, surface);
                ground = true;
            }
            else
            {
                point = origin;
                reported = Vector3.zero;
                distSq = radius * radius;
            }
        }

        // A ray meets a face at a slant, so its length is longer than the way to the face.
        static float FaceDistanceSq(Vector3 origin, in RaycastHit face)
        {
            float distance = Vector3.Dot(origin - face.point, face.normal);
            return distance * distance;
        }

        // A cast reports a collider the body already touches at distance 0 with the point (0, 0, 0). TryPickOverlap has judged
        // those; one that rounding kept out of the overlap is placed the same way here.
        bool TryPickCast(
            ProjectileId instanceId,
            Vector3 origin,
            Vector3 incoming,
            float radius,
            int count,
            int overlapCount,
            Collider ignore,
            List<Collider> ignoreSet,
            float passGround,
            float distance,
            out HitInfo hit,
            out Collider hitCollider,
            out float travel,
            out float closeness)
        {
            hit = default;
            hitCollider = null;
            travel = float.PositiveInfinity;
            closeness = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit rayHit = castBuffer[i];
                Collider collider = rayHit.collider;
                if (collider == null || !collider.enabled || collider == ignore || InSet(ignoreSet, collider) || IsPresentation(collider))
                    continue;

                bool touched = rayHit.distance <= 0f;
                if (rayHit.distance >= travel || (touched && InOverlap(overlapCount, collider)))
                    continue;
                if (rayHit.distance <= passGround
                    && (!touched
                        ? PassesOver(rayHit, origin, incoming, radius, Mathf.Min(passGround, distance + radius))
                        : PassesOver(collider, origin, incoming, radius, Mathf.Min(passGround, distance + radius))))
                    continue;

                Vector3 point = rayHit.point;
                Vector3 reported = rayHit.normal;
                bool ground = false;
                if (touched)
                    TouchedSurface(collider, origin, incoming, radius, out point, out reported, out closeness, out ground);

                travel = rayHit.distance;
                hit = BuildHit(instanceId, collider, origin, incoming, radius, point, reported);
                hit.ContactNormal = (touched ? reported : origin + incoming * rayHit.distance - point).normalized;
                if (ground)
                    hit.Normal = reported;
                hitCollider = collider;
                found = true;
            }

            return found;
        }

        void RememberPierceContact(ProjectileId instanceId, Collider collider, Vector3 point, Vector3 incoming)
        {
            if (collider == null)
            {
                pierceContactByInstance.Remove(instanceId);
                return;
            }

            pierceContactByInstance[instanceId] = new PierceContact(collider, point, incoming);
        }

        static bool TryExitSurface(PierceContact contact, out Vector3 surface)
        {
            Collider collider = contact.Collider;
            surface = default;
            if (collider == null || collider is TerrainCollider)
                return false;

            Vector3 dir = contact.Incoming.sqrMagnitude > 1e-12f ? contact.Incoming.normalized : Vector3.forward;
            Bounds bounds = collider.bounds;
            if (!SupportsClosestPoint(collider))
            {
                float far = Vector3.Distance(contact.Point, bounds.center) + bounds.extents.magnitude + 1f;
                var back = new Ray(contact.Point + dir * far, -dir);
                if (!collider.Raycast(back, out RaycastHit exit, far + Skin))
                    return false;

                surface = exit.point;
                return true;
            }

            float reach = bounds.extents.magnitude + 1f;
            Vector3 probe = bounds.center + dir * reach;
            surface = collider.ClosestPoint(probe);
            if ((surface - probe).sqrMagnitude < 1e-8f)
            {
                probe = bounds.center + dir * (reach + bounds.size.magnitude + 1f);
                surface = collider.ClosestPoint(probe);
            }

            return true;
        }

        void RememberOrClearIgnore(ProjectileId instanceId, Collider ignore, Vector3 origin, Vector3 direction, float radius, int castCount)
        {
            if (ignore == null)
            {
                ignoreColliderByInstance.Remove(instanceId);
                return;
            }

            if (StillTouching(instanceId, ignore, origin, direction, radius) || CastIncludes(castCount, ignore))
            {
                ignoreColliderByInstance[instanceId] = ignore;
                return;
            }

            ignoreColliderByInstance.Remove(instanceId);
        }

        bool InOverlap(int count, Collider collider)
        {
            for (int i = 0; i < count; i++)
            {
                if (overlapBuffer[i] == collider)
                    return true;
            }

            return false;
        }

        bool CastIncludes(int count, Collider ignore)
        {
            for (int i = 0; i < count; i++)
            {
                if (castBuffer[i].collider == ignore)
                    return true;
            }

            return false;
        }

        List<Collider> RentSet(ProjectileId instanceId)
        {
            if (ignoreSetByInstance.TryGetValue(instanceId, out List<Collider> existing))
            {
                existing.Clear();
                return existing;
            }

            List<Collider> set = ignoreSetPool.Count > 0 ? ignoreSetPool.Pop() : new List<Collider>();
            ignoreSetByInstance[instanceId] = set;
            return set;
        }

        static bool InSet(List<Collider> set, Collider collider)
        {
            if (set == null)
                return false;

            for (int i = 0; i < set.Count; i++)
            {
                if (set[i] == collider)
                    return true;
            }

            return false;
        }

        static bool IsPresentation(Collider collider)
        {
            return collider.GetComponentInParent<ProjectileView>() != null;
        }

        bool StillTouching(ProjectileId instanceId, Collider collider, Vector3 origin, Vector3 direction, float radius)
        {
            return Overlaps(collider, origin, radius) || InsideConcavePierce(instanceId, collider, origin, direction, radius);
        }

        bool InsideConcavePierce(ProjectileId instanceId, Collider collider, Vector3 origin, Vector3 direction, float radius)
        {
            if (!concaveExitByInstance.TryGetValue(instanceId, out PierceContact exit))
                return false;

            float skin = radius + Skin;
            Vector3 dir = exit.Incoming.sqrMagnitude > 1e-12f ? exit.Incoming.normalized : Vector3.forward;
            bool headingOut = direction.sqrMagnitude <= 1e-12f || Vector3.Dot(direction, dir) > 0f;
            Bounds bounds = collider.bounds;
            bounds.Expand(skin * 2f);
            if (exit.Collider == collider
                && headingOut
                && Vector3.Dot(origin - exit.Point, dir) < skin
                && bounds.Contains(origin))
                return true;

            concaveExitByInstance.Remove(instanceId);
            return false;
        }

        bool Overlaps(Collider collider, Vector3 origin, float radius)
        {
            if (collider == null || !collider.enabled)
                return false;

            float skin = radius + Skin;
            if (SupportsClosestPoint(collider))
            {
                Vector3 closest = collider.ClosestPoint(origin);
                return (closest - origin).sqrMagnitude <= skin * skin;
            }

            int count = OverlapSphere(origin, skin, 1 << collider.gameObject.layer, ref skinBuffer);
            for (int i = 0; i < count; i++)
            {
                if (skinBuffer[i] == collider)
                    return true;
            }

            return false;
        }

        static int OverlapSphere(Vector3 center, float radius, int mask, ref Collider[] buffer)
        {
            int count;
            while ((count = Physics.OverlapSphereNonAlloc(center, radius, buffer, mask, QueryTriggerInteraction.Ignore)) == buffer.Length
                   && Grow(ref buffer))
            {
            }

            return count;
        }

        int OverlapCapsule(Vector3 point0, Vector3 point1, float radius)
        {
            int count;
            while ((count = Physics.OverlapCapsuleNonAlloc(point0, point1, radius, overlapBuffer, Layers, QueryTriggerInteraction.Ignore)) == overlapBuffer.Length
                   && Grow(ref overlapBuffer))
            {
            }

            return count;
        }

        int SphereCast(Vector3 origin, float radius, Vector3 direction, float distance)
        {
            int count;
            while ((count = Physics.SphereCastNonAlloc(origin, radius, direction, castBuffer, distance, Layers, QueryTriggerInteraction.Ignore)) == castBuffer.Length
                   && Grow(ref castBuffer))
            {
            }

            return count;
        }

        static bool Grow<T>(ref T[] buffer)
        {
            if (buffer.Length >= MaxBufferSize)
                return false;
            Array.Resize(ref buffer, Math.Min(buffer.Length * 2, MaxBufferSize));
            return true;
        }

        static bool SupportsClosestPoint(Collider collider)
        {
            if (collider is TerrainCollider)
                return false;
            return !(collider is MeshCollider mesh) || mesh.convex;
        }

        static bool TryBackedUpRay(Collider collider, Vector3 origin, Vector3 incoming, float radius, out RaycastHit surface)
        {
            Vector3 dir = incoming.sqrMagnitude > 1e-12f ? incoming.normalized : Vector3.forward;
            float backup = radius + Skin;
            return collider.Raycast(new Ray(origin - dir * backup, dir), out surface, backup * 2f);
        }

        static Vector3 AreaPoint(Collider collider, Vector3 center)
        {
            return SupportsClosestPoint(collider) ? collider.ClosestPoint(center) : collider.bounds.ClosestPoint(center);
        }

        static HitInfo BuildHit(
            ProjectileId instanceId,
            Collider collider,
            Vector3 origin,
            Vector3 incoming,
            float radius,
            Vector3 point,
            Vector3 reportedNormal)
        {
            var info = new HitInfo
            {
                InstanceId = instanceId,
                Point = point,
                Normal = SurfaceNormal(collider, origin, incoming, radius, point, reportedNormal)
            };

            var damageable = collider.GetComponentInParent<IDamageable>();
            if (damageable != null)
            {
                info.Kind = HitKind.Target;
                info.TargetId = damageable.TargetId;
            }
            else
            {
                info.Kind = HitKind.World;
            }

            info.Protection = ReadProtection(collider);
            return info;
        }

        static ProtectionLevel ReadProtection(Collider collider)
        {
            var protection = collider.GetComponentInParent<IProjectileProtection>();
            return protection != null ? protection.Level : ProtectionLevel.None;
        }

        static Vector3 SurfaceNormal(
            Collider collider,
            Vector3 origin,
            Vector3 incoming,
            float radius,
            Vector3 point,
            Vector3 reported)
        {
            Vector3 incomingDir = incoming.sqrMagnitude > 1e-12f ? incoming.normalized : Vector3.forward;
            float rayLength = Vector3.Distance(origin, point) + 1f;
            if (collider != null && collider.Raycast(new Ray(origin, incomingDir), out RaycastHit surface, rayLength))
                return surface.normal;

            Vector3 normal = reported;
            if (normal.sqrMagnitude < 1e-10f && collider != null)
            {
                if (SupportsClosestPoint(collider))
                {
                    Vector3 fromSurface = origin - collider.ClosestPoint(origin);
                    if (fromSurface.sqrMagnitude > 1e-10f)
                        normal = fromSurface;
                }
                else if (TryBackedUpRay(collider, origin, incomingDir, radius, out RaycastHit backed))
                {
                    normal = backed.normal;
                }
            }

            if (normal.sqrMagnitude < 1e-10f)
                normal = -incomingDir;

            normal.Normalize();
            if (Vector3.Dot(normal, incomingDir) > 0f)
                normal = -normal;
            return normal;
        }

        readonly struct GroundPass
        {
            public GroundPass(Vector3 from, float distance)
            {
                From = from;
                Distance = distance;
            }

            public Vector3 From { get; }
            public float Distance { get; }
        }

        readonly struct PierceContact
        {
            public PierceContact(Collider collider, Vector3 point, Vector3 incoming)
            {
                Collider = collider;
                Point = point;
                Incoming = incoming;
            }

            public Collider Collider { get; }
            public Vector3 Point { get; }
            public Vector3 Incoming { get; }
        }
    }
}
