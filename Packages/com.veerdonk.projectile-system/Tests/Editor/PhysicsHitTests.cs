using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using static Veerdonk.ProjectileSystem.Editor.Tests.PhysicsTestScene;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class PhysicsHitTests
    {
        PhysicsTestScene scene;

        [SetUp]
        public void SetUp()
        {
            scene = new PhysicsTestScene();
        }

        [TearDown]
        public void TearDown()
        {
            scene.Dispose();
        }

        [Test]
        public void StraightShot_HitsTarget_ReturnsToPool()
        {
            scene.Dummy(new Vector3(0f, 0f, 4f), new TargetId(7));
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("straight", speed: 20f, lifetime: 5f);
            world.Prewarm(recipe, 4);
            int availableBefore = world.AvailableCount;

            HitInfo? seen = null;
            world.Hit += info => seen = info;

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Physics.SyncTransforms();

            TickUntilIdle(world, 1f);

            Assert.IsTrue(seen.HasValue);
            Assert.AreEqual(HitKind.Target, seen.Value.Kind);
            Assert.AreEqual(new TargetId(7), seen.Value.TargetId);
            Assert.AreEqual(0, world.ActiveCount);
            Assert.AreEqual(availableBefore, world.AvailableCount);
        }

        [Test]
        public void OnHitSpawn_CreatesChildAfterTargetHit()
        {
            scene.Dummy(new Vector3(0f, 0f, 4f), new TargetId(1));
            ProjectileWorld world = scene.World();

            Recipe child = CreateRecipe("child", speed: 8f, lifetime: 2f);
            Recipe parent = CreateRecipe("parent", speed: 20f, lifetime: 5f);
            parent.OnHit = new IModifier[] { new Multiply(1, child) };
            world.Prewarm(parent, 4);
            world.Prewarm(child, 4);

            HitInfo? seen = null;
            int hitCount = 0;
            world.Hit += info =>
            {
                seen = info;
                hitCount++;
            };

            world.Spawn(new SpawnRequest
            {
                Recipe = parent,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Physics.SyncTransforms();

            TickUntil(world, 1f, w => seen.HasValue && w.ActiveCount == 1);

            Assert.AreEqual(1, world.ActiveCount);
            Assert.AreEqual(1, hitCount);
            Assert.IsTrue(seen.HasValue);
            Assert.Greater(Vector3.Dot(seen.Value.Normal.normalized, Vector3.back), 0.9f);
            Assert.IsTrue(world.TryGetActiveAt(0, out _, out _, out Vector3 velocity, out Recipe recipe));
            Assert.AreEqual(child.Id, recipe.Id);
            Vector3 childDir = velocity.normalized;
            Assert.Greater(Vector3.Dot(childDir, seen.Value.Normal.normalized), 0.9f);
            Assert.Less(Vector3.Dot(childDir, Vector3.forward), 0f);

            for (int i = 0; i < 12; i++)
                world.Tick(1f / 60f);

            Assert.AreEqual(1, world.ActiveCount);
            Assert.AreEqual(1, hitCount);
        }

        [Test]
        public void OnHitMultiply3_DoesNotRehitSameTarget()
        {
            scene.Dummy(new Vector3(0f, 0f, 4f), new TargetId(1), scale: 2f);
            ProjectileWorld world = scene.World();

            Recipe child = CreateRecipe("child-3", speed: 8f, lifetime: 2f);
            Recipe parent = CreateRecipe("parent-3", speed: 20f, lifetime: 5f);
            parent.OnHit = new IModifier[] { new Multiply(3, child) };
            world.Prewarm(parent, 4);
            world.Prewarm(child, 8);

            int hitCount = 0;
            world.Hit += _ => hitCount++;

            world.Spawn(new SpawnRequest
            {
                Recipe = parent,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Physics.SyncTransforms();

            TickUntil(world, 1f, w => hitCount > 0 && w.ActiveCount == 3);

            Assert.AreEqual(3, world.ActiveCount);
            Assert.AreEqual(1, hitCount);

            for (int i = 0; i < 12; i++)
                world.Tick(1f / 60f);

            Assert.AreEqual(3, world.ActiveCount);
            Assert.AreEqual(1, hitCount);
        }

        [Test]
        public void Pierce1_Multiply_SpawnsChildPastDummyAlongTravel()
        {
            Vector3 center = new Vector3(0f, 0f, 4f);
            scene.Dummy(center, new TargetId(1));
            ProjectileWorld world = scene.World();

            Recipe child = CreateRecipe("pierce-child", speed: 8f, lifetime: 2f);
            Recipe parent = CreateRecipe("pierce-parent", speed: 20f, lifetime: 5f);
            parent.OnHit = new IModifier[] { new Pierce(1), new Multiply(1, child) };
            world.Prewarm(parent, 4);
            world.Prewarm(child, 4);

            int hitCount = 0;
            world.Hit += _ => hitCount++;

            world.Spawn(new SpawnRequest
            {
                Recipe = parent,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Physics.SyncTransforms();

            TickUntil(world, 1f, w => hitCount > 0 && w.ActiveCount == 2);

            Assert.AreEqual(2, world.ActiveCount);
            Assert.AreEqual(1, hitCount);
            Assert.IsTrue(TryFindRecipe(world, child.Id, out Vector3 position, out Vector3 velocity));
            Vector3 exit = center + Vector3.forward * 0.5f;
            Vector3 expected = exit + Vector3.forward * (child.Radius + 0.01f);
            Assert.AreEqual(expected.x, position.x, 0.05f);
            Assert.AreEqual(expected.y, position.y, 0.05f);
            Assert.AreEqual(expected.z, position.z, 0.05f);
            Assert.Greater(Vector3.Dot(velocity.normalized, Vector3.forward), 0.9f);

            for (int i = 0; i < 12; i++)
                world.Tick(1f / 60f);

            Assert.AreEqual(1, hitCount);
        }

        [Test]
        public void LifetimeOnly_ExpiresWithoutChild()
        {
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("lifetime", speed: 4f, lifetime: 3f);
            world.Prewarm(recipe, 4);
            int availableBefore = world.AvailableCount;
            int hitCount = 0;
            world.Hit += _ => hitCount++;

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            world.Tick(3f);

            Assert.AreEqual(0, world.ActiveCount);
            Assert.AreEqual(availableBefore, world.AvailableCount);
            Assert.AreEqual(0, hitCount);
        }

        [Test]
        public void Pierce2_HitsThreeTargets_ThenReturnsToPool()
        {
            scene.Dummy(new Vector3(0f, 0f, 4f), new TargetId(1));
            scene.Dummy(new Vector3(0f, 0f, 8f), new TargetId(2));
            scene.Dummy(new Vector3(0f, 0f, 12f), new TargetId(3));
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("pierce", speed: 20f, lifetime: 5f);
            recipe.OnHit = new IModifier[] { new Pierce(2) };
            world.Prewarm(recipe, 4);
            int availableBefore = world.AvailableCount;
            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Physics.SyncTransforms();

            TickUntilIdle(world, 2f);

            Assert.AreEqual(3, seen.Count);
            Assert.AreEqual(new TargetId(1), seen[0].TargetId);
            Assert.AreEqual(new TargetId(2), seen[1].TargetId);
            Assert.AreEqual(new TargetId(3), seen[2].TargetId);
            Assert.AreEqual(0, world.ActiveCount);
            Assert.AreEqual(availableBefore, world.AvailableCount);
        }

        [Test]
        public void Pierce2_LargeCubesSmallDt_DoesNotSpendAllPierceOnFirstTarget()
        {
            scene.Dummy(new Vector3(0f, 0f, 8f), new TargetId(1), scale: 2f);
            scene.Dummy(new Vector3(0f, 0f, 14f), new TargetId(2), scale: 2f);
            scene.Dummy(new Vector3(0f, 0f, 20f), new TargetId(3), scale: 2f);
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("pierce-sandbox", speed: 20f, lifetime: 5f);
            recipe.OnHit = new IModifier[] { new Pierce(2) };
            world.Prewarm(recipe, 4);
            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Physics.SyncTransforms();

            TickUntil(world, 3f, w => w.ActiveCount == 0, dt: 1f / 60f);

            Assert.AreEqual(3, seen.Count);
            Assert.AreEqual(new TargetId(1), seen[0].TargetId);
            Assert.AreEqual(new TargetId(2), seen[1].TargetId);
            Assert.AreEqual(new TargetId(3), seen[2].TargetId);
        }

        [Test]
        public void Bounce1_ReflectsOffWall_ThenHitsTarget()
        {
            GameObject wall = scene.Cube(new Vector3(8f, 0f, 8f), name: "TestWall");
            wall.transform.localScale = new Vector3(0.5f, 4f, 16f);
            scene.Dummy(new Vector3(4f, 0f, 12f), new TargetId(9));
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("bounce", speed: 20f, lifetime: 5f);
            recipe.OnHit = new IModifier[] { new Bounce(1) };
            world.Prewarm(recipe, 4);
            int availableBefore = world.AvailableCount;
            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = new Vector3(1f, 0f, 1f)
            });

            Physics.SyncTransforms();

            TickUntilIdle(world, 3f);

            Assert.AreEqual(2, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            Assert.AreEqual(HitKind.Target, seen[1].Kind);
            Assert.AreEqual(new TargetId(9), seen[1].TargetId);
            Assert.AreEqual(0, world.ActiveCount);
            Assert.AreEqual(availableBefore, world.AvailableCount);
        }

        [Test]
        public void OnTravel_AreaOverlap_HitsDamageable_IgnoresWorld()
        {
            scene.Dummy(new Vector3(2f, 0f, 0f), new TargetId(7));
            scene.Cube(new Vector3(-2f, 0f, 0f));
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("area-travel", speed: 20f, lifetime: 5f);
            recipe.EffectRadius = 3f;
            recipe.OnTravel = new IModifier[] { new AreaEffect(3f) };
            world.Prewarm(recipe, 4);

            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);

            Physics.SyncTransforms();

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitSource.Area, seen[0].Source);
            Assert.AreEqual(HitKind.Target, seen[0].Kind);
            Assert.AreEqual(new TargetId(7), seen[0].TargetId);
            Assert.AreEqual(3f, seen[0].Damage, 1e-4f);
        }

        [Test]
        public void OnHit_AreaOverlap_IncludesContactedDummy()
        {
            scene.Dummy(new Vector3(0f, 0f, 4f), new TargetId(1));
            scene.Dummy(new Vector3(2f, 0f, 4f), new TargetId(2));
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("area-onhit", speed: 20f, lifetime: 5f);
            recipe.EffectRadius = 3f;
            recipe.OnHit = new IModifier[] { new AreaEffect(3f) };
            world.Prewarm(recipe, 4);

            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);

            Physics.SyncTransforms();

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            TickUntilIdle(world, 1f);

            HitInfo? direct = null;
            HitInfo? areaContact = null;
            HitInfo? areaNearby = null;
            for (int i = 0; i < seen.Count; i++)
            {
                HitInfo hit = seen[i];
                if (hit.Source == HitSource.Direct && hit.TargetId.Equals(new TargetId(1)))
                    direct = hit;
                else if (hit.Source == HitSource.Area && hit.TargetId.Equals(new TargetId(1)))
                    areaContact = hit;
                else if (hit.Source == HitSource.Area && hit.TargetId.Equals(new TargetId(2)))
                    areaNearby = hit;
            }

            Assert.IsTrue(direct.HasValue);
            Assert.AreEqual(1f, direct.Value.Damage, 1e-4f);
            Assert.IsTrue(areaContact.HasValue);
            Assert.AreEqual(3f, areaContact.Value.Damage, 1e-4f);
            Assert.IsTrue(areaNearby.HasValue);
            Assert.AreEqual(3f, areaNearby.Value.Damage, 1e-4f);
        }

        [Test]
        public void OnTravel_GroundFieldDisk_HitsInsideXZ_IgnoresOutsideCircle()
        {
            scene.Dummy(new Vector3(1f, 0f, 0f), new TargetId(1));
            scene.Dummy(new Vector3(0.5f, 1f, 0f), new TargetId(2));
            scene.Dummy(new Vector3(2.5f, 0.5f, 0f), new TargetId(3));
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("ground-travel", speed: 20f, lifetime: 5f);
            recipe.OnTravel = new IModifier[] { new GroundField(2f, 2f, 3f, intervalSeconds: 0.5f) };
            world.Prewarm(recipe, 4);

            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);

            Physics.SyncTransforms();

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Assert.AreEqual(2, seen.Count);
            Assert.AreEqual(HitSource.Area, seen[0].Source);
            Assert.AreEqual(HitSource.Area, seen[1].Source);
            bool sawInside = false;
            bool sawStanding = false;
            bool sawBeside = false;
            for (int i = 0; i < seen.Count; i++)
            {
                Assert.AreEqual(3f, seen[i].Damage, 1e-4f);
                if (seen[i].TargetId == new TargetId(1))
                    sawInside = true;
                else if (seen[i].TargetId == new TargetId(2))
                    sawStanding = true;
                else if (seen[i].TargetId == new TargetId(3))
                    sawBeside = true;
            }

            Assert.IsTrue(sawInside);
            Assert.IsTrue(sawStanding);
            Assert.IsFalse(sawBeside);
        }

        sealed class TiltedGround : IGroundFieldSurface
        {
            public Vector3 Point;
            public Vector3 Normal;

            public bool TryGetGround(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal)
            {
                groundPoint = Point;
                groundNormal = Normal;
                return true;
            }
        }

        [Test]
        public void OnTravel_GroundFieldOnSlope_HitsCapsulesOnPlane_MissesOneBelow()
        {
            Vector3 ground = new Vector3(0f, 3f, 0f);
            Quaternion tilt = Quaternion.AngleAxis(30f, Vector3.right);
            Vector3 downhill = tilt * Vector3.forward;
            CreateCapsuleDummy(ground - downhill * 1.9f, new TargetId(1));
            CreateCapsuleDummy(ground + downhill * 1.9f, new TargetId(2));
            CreateCapsuleDummy(new Vector3(0.5f, ground.y - 2f, 0f), new TargetId(3));
            CreateCapsuleDummy(ground - downhill * 2.15f, new TargetId(4));
            ProjectileWorld world = scene.World();

            world.GroundFieldSurface = new TiltedGround { Point = ground, Normal = tilt * Vector3.up };
            Recipe recipe = CreateRecipe("ground-slope", speed: 20f, lifetime: 5f);
            recipe.OnTravel = new IModifier[] { new GroundField(2f, 2f, 3f, intervalSeconds: 0.5f, heightMargin: 1f) };
            world.Prewarm(recipe, 4);

            var seen = new List<TargetId>();
            world.Hit += info => seen.Add(info.TargetId);

            Physics.SyncTransforms();

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = new Vector3(0f, 10f, 0f),
                Direction = Vector3.up
            });

            CollectionAssert.AreEquivalent(new[] { new TargetId(1), new TargetId(2) }, seen);
        }

        GameObject CreateCapsuleDummy(Vector3 feet, TargetId targetId)
        {
            GameObject dummy = scene.Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            dummy.name = "TestCapsuleDummy";
            dummy.transform.position = feet + Vector3.up;
            dummy.transform.localScale = new Vector3(0.6f, 1f, 0.6f);
            var marker = dummy.AddComponent<TestDamageable>();
            marker.TargetId = targetId;
            return dummy;
        }

        [Test]
        public void IgnoreCollider_OverlappingWorld_FirstTickStaysLive()
        {
            GameObject wall = scene.Cube(Vector3.zero, 4f);
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("ignore-overlap", speed: 5f, lifetime: 5f);
            recipe.OnHit = new IModifier[] { new Pierce(1), new Bounce(1), new ApplyStatus(new DummyStatusEffect()) };
            world.Prewarm(recipe, 2);

            int hits = 0;
            int statuses = 0;
            world.Hit += _ => hits++;
            world.StatusApplied += _ => statuses++;

            ProjectileId id = world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward,
                IgnoreCollider = wall.GetComponent<Collider>()
            });

            Physics.SyncTransforms();

            world.Tick(1f / 60f);

            Assert.AreEqual(0, hits);
            Assert.AreEqual(0, statuses);
            Assert.AreEqual(1, world.ActiveCount);
            Assert.IsTrue(world.TryGetRemaining(id, out int pierce, out int bounce));
            Assert.AreEqual(1, pierce);
            Assert.AreEqual(1, bounce);
        }

        [Test]
        public void OverlappingWorld_WithoutIgnoreCollider_Despawns()
        {
            scene.Cube(Vector3.zero, 4f);
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("overlap-despawn", speed: 5f, lifetime: 5f);
            world.Prewarm(recipe, 2);

            HitInfo? seen = null;
            world.Hit += info => seen = info;

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            Physics.SyncTransforms();

            world.Tick(1f / 60f);

            Assert.IsTrue(seen.HasValue);
            Assert.AreEqual(HitKind.World, seen.Value.Kind);
            Assert.AreEqual(0, world.ActiveCount);
        }

        [Test]
        public void IgnoreCollider_AfterClear_Reoverlap_IsWorldHit()
        {
            GameObject wall = scene.Cube(Vector3.zero, 1f);
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("ignore-clear", speed: 20f, lifetime: 5f);
            world.Prewarm(recipe, 2);

            int hits = 0;
            HitInfo? seen = null;
            world.Hit += info =>
            {
                hits++;
                seen = info;
            };

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward,
                IgnoreCollider = wall.GetComponent<Collider>()
            });

            Physics.SyncTransforms();

            const float dt = 0.05f;
            for (int i = 0; i < 40 && world.ActiveCount > 0; i++)
            {
                world.Tick(dt);
                if (hits != 0)
                    break;
                if (world.TryGetActiveAt(0, out _, out Vector3 position, out _, out _) && position.z > 2f)
                    break;
            }

            Assert.AreEqual(0, hits);
            Assert.AreEqual(1, world.ActiveCount);
            Assert.IsTrue(world.TryGetActiveAt(0, out _, out Vector3 clear, out _, out _));
            Assert.Greater(clear.z, 2f);

            world.Tick(dt);
            Assert.AreEqual(0, hits);
            Assert.AreEqual(1, world.ActiveCount);
            Assert.IsTrue(world.TryGetActiveAt(0, out _, out clear, out _, out _));

            wall.transform.position = clear;
            Physics.SyncTransforms();
            world.Tick(dt);

            Assert.AreEqual(1, hits);
            Assert.IsTrue(seen.HasValue);
            Assert.AreEqual(HitKind.World, seen.Value.Kind);
            Assert.AreEqual(0, world.ActiveCount);
        }

        [Test]
        public void IgnoreCollider_MulticastExtras_SkipWhileOverlapping()
        {
            GameObject wall = scene.Cube(Vector3.zero, 8f);
            ProjectileWorld world = scene.World();

            Recipe extra = CreateRecipe("ignore-extra", speed: 2f, lifetime: 5f);
            Recipe recipe = CreateRecipe("ignore-multicast", speed: 2f, lifetime: 5f);
            recipe.OnSpawn = new IModifier[] { new Multicast(3, extra) };
            world.Prewarm(recipe, 2);
            world.Prewarm(extra, 4);

            int hits = 0;
            world.Hit += _ => hits++;

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward,
                IgnoreCollider = wall.GetComponent<Collider>()
            });

            Physics.SyncTransforms();

            Assert.AreEqual(3, world.ActiveCount);
            world.Tick(0.05f);

            Assert.AreEqual(0, hits);
            Assert.AreEqual(3, world.ActiveCount);
        }

        [Test]
        public void IgnoreCollider_HomingAndApplyStatus_StillHitDummy()
        {
            GameObject wall = scene.Cube(Vector3.zero, 1f);
            GameObject dummy = scene.Dummy(new Vector3(0f, 0f, 6f), new TargetId(4));
            ProjectileWorld world = scene.World();

            Recipe recipe = CreateRecipe("ignore-home", speed: 20f, lifetime: 5f);
            recipe.OnTick = new IModifier[] { new Homing(300f) };
            recipe.OnHit = new IModifier[] { new ApplyStatus(new DummyStatusEffect()) };
            world.Prewarm(recipe, 2);
            world.SetHomingCandidate(new TargetId(4), dummy.transform.position);

            HitInfo? seen = null;
            int worldHits = 0;
            StatusInfo? status = null;
            world.Hit += info =>
            {
                seen = info;
                if (info.Kind == HitKind.World)
                    worldHits++;
            };
            world.StatusApplied += info => status = info;

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward,
                IgnoreCollider = wall.GetComponent<Collider>()
            });

            Physics.SyncTransforms();

            TickUntil(world, 1f, w => seen.HasValue);

            Assert.AreEqual(0, worldHits);
            Assert.IsTrue(seen.HasValue);
            Assert.AreEqual(HitKind.Target, seen.Value.Kind);
            Assert.AreEqual(new TargetId(4), seen.Value.TargetId);
            Assert.IsTrue(status.HasValue);
            Assert.AreEqual(new TargetId(4), status.Value.TargetId);
            Assert.IsInstanceOf<DummyStatusEffect>(status.Value.Effect);
        }
    }
}
