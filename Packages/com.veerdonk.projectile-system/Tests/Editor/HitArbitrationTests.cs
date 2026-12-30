using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class HitArbitrationTests
    {
        const float Speed = 20f;
        const float Step = 0.1f;
        const float FloorDrop = 0.2f;

        // Well away from the world origin, where a hit at Unity's zero point would go unseen.
        static readonly Vector3 Away = new Vector3(40f, 3f, -25f);

        readonly List<GameObject> walls = new List<GameObject>();
        readonly List<HitInfo> seen = new List<HitInfo>();
        ProjectileWorld world;

        [SetUp]
        public void SetUp()
        {
            world = new ProjectileWorld(new PhysicsHitQuery(), createViews: false);
            world.Hit += info => seen.Add(info);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            world = null;
            seen.Clear();
            for (int i = 0; i < walls.Count; i++)
            {
                if (walls[i] != null)
                    Object.DestroyImmediate(walls[i]);
            }

            walls.Clear();
        }

        [Test]
        public void WallNearerThanAPublishedVolume_TheWallWins()
        {
            Wall(frontZ: 1f, depth: 0.2f);
            world.SetHitTarget(new TargetId(1), new Vector3(0f, 0f, 1.8f), 0.3f);

            Fire(Shot("wall-nearer", radius: 0.25f), ticks: 1);

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            Assert.AreEqual(1f, seen[0].Point.z, 0.01f);
        }

        [Test]
        public void PublishedVolumeNearerThanAWall_TheVolumeWins()
        {
            Wall(frontZ: 1.5f, depth: 1f);
            world.SetHitTarget(new TargetId(2), new Vector3(0f, 0f, 1f), 0.3f);

            Fire(Shot("volume-nearer", radius: 0.25f), ticks: 1);

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.Target, seen[0].Kind);
            Assert.AreEqual(new TargetId(2), seen[0].TargetId);
        }

        [Test]
        public void WallAndPublishedVolume_AtEqualTravel_TheWallWins()
        {
            // The cast meets the wall face at 1.5 after 1.25 m; the volume's surface meets the shot after the same 1.25 m.
            Wall(frontZ: 1.5f, depth: 1f);
            world.SetHitTarget(new TargetId(3), new Vector3(0f, 0f, 2f), 0.5f);
            Assert.IsTrue(Physics.SphereCast(Vector3.zero, 0.25f, Vector3.forward, out RaycastHit cast, 2f));
            Assert.AreEqual(1.25f, cast.distance, "The tie needs the cast to stop exactly where the volume's sweep does.");

            Fire(Shot("equal-travel", radius: 0.25f), ticks: 1);

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
        }

        [Test]
        public void ShotSpawnedInsideAWall_WithAVolumeJustAhead_TheWallWins()
        {
            // The shot's sphere is sunk into the wall up to 0.45 m from its centre; the volume is 0.1 m of travel ahead.
            Wall(frontZ: -0.45f, depth: -2f);
            world.SetHitTarget(new TargetId(4), new Vector3(0f, 0f, 0.9f), 0.3f);

            Fire(Shot("spawned-inside", radius: 0.5f), ticks: 1);

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            Assert.AreEqual(-0.45f, seen[0].Point.z, 0.01f);
        }

        [Test]
        public void PierceShot_ThroughAVolume_IntoAWall_HitsTheVolumeThenTheWall()
        {
            world.SetHitTarget(new TargetId(6), new Vector3(0f, 0f, 1f), 0.3f);
            Wall(frontZ: 3f, depth: 1f);

            Fire(Shot("pierce-into-wall", radius: 0.25f, onHit: new IModifier[] { new Pierce(1) }), ticks: 5);

            Assert.AreEqual(2, seen.Count);
            Assert.AreEqual(HitKind.Target, seen[0].Kind);
            Assert.AreEqual(new TargetId(6), seen[0].TargetId);
            Assert.AreEqual(HitKind.World, seen[1].Kind);
            Assert.AreEqual(3f, seen[1].Point.z, 0.01f);
            Assert.AreEqual(0, world.ActiveCount);
        }

        [Test]
        public void TouchingAFloorAndANearerVolume_TheVolumeWins([Values] Delivery delivery)
        {
            Floor();
            world.SetHitTarget(new TargetId(7), Away + Vector3.right * 0.4f, 0.3f);

            FireLevel(Shot("touch-volume-nearer", radius: 0.25f, delivery: delivery));

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.Target, seen[0].Kind);
            Assert.AreEqual(new TargetId(7), seen[0].TargetId);
            AssertPoint(Away + Vector3.right * 0.1f, seen[0].Point);
        }

        [Test]
        public void TouchingANearerFloorAndAVolume_TheFloorWins([Values] Delivery delivery)
        {
            Floor();
            world.SetHitTarget(new TargetId(8), Away + Vector3.right * 0.53f, 0.3f);

            FireLevel(Shot("touch-floor-nearer", radius: 0.25f, delivery: delivery));

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            AssertPoint(Away + Vector3.down * FloorDrop, seen[0].Point);
        }

        [Test]
        public void TouchingAFloorAlone_HitsItsOwnPoint([Values] Delivery delivery)
        {
            Floor();

            FireLevel(Shot("touch-floor-alone", radius: 0.25f, delivery: delivery));

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            AssertPoint(Away + Vector3.down * FloorDrop, seen[0].Point);
        }

        [Test]
        public void TouchingAConcaveFloorAndANearerVolume_TheVolumeWins()
        {
            ConcaveFloor();
            world.SetHitTarget(new TargetId(9), Away + Vector3.right * 0.4f, 0.3f);

            Fire(Shot("touch-concave", radius: 0.25f), Away, new Vector3(0f, -0.2f, 1f).normalized, ticks: 1);

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.Target, seen[0].Kind);
            AssertPoint(Away + Vector3.right * 0.1f, seen[0].Point);
        }

        [Test]
        public void TouchingANearerConcaveFloorAndAVolume_TheFloorWinsAtItsPoint([Values(0f, -0.2f)] float slope)
        {
            ConcaveFloor();
            world.SetHitTarget(new TargetId(13), Away + Vector3.right * 0.53f, 0.3f);

            Fire(Shot("touch-concave-nearer", radius: 0.25f), Away, new Vector3(0f, slope, 1f).normalized, ticks: 1);

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            AssertPoint(Away + Vector3.down * FloorDrop, seen[0].Point);
            Assert.Greater(seen[0].Normal.y, 0.99f);
        }

        [Test]
        public void TouchingANearerConcaveSlopeAndAVolume_TheSlopeWinsWithItsNormalUp([Values(-30f, -5f, 5f, 30f)] float downhill)
        {
            Vector3 up = ConcaveFloor(downhill);
            world.SetHitTarget(new TargetId(15), Away + Vector3.right * 0.52f, 0.3f);

            FireLevel(Shot("touch-concave-slope", radius: 0.25f));

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            Assert.AreEqual(0f, Vector3.Dot(seen[0].Point - (Away - up * FloorDrop), up), 0.01f);
            Assert.Greater(Vector3.Dot(seen[0].Normal, up), 0.99f);
        }

        [Test]
        public void DescendingShot_TouchingANearerConcaveFloorAndAVolume_TheFloorWins()
        {
            // Along the travel the floor is 0.224 away, straight down 0.2; the volume's surface is 0.21 away.
            ConcaveFloor();
            world.SetHitTarget(new TargetId(16), Away + Vector3.right * 0.51f, 0.3f);

            Fire(Shot("touch-concave-descending", radius: 0.25f), Away, new Vector3(0f, -2f, 1f).normalized, ticks: 1);

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            AssertPoint(Away + new Vector3(0f, -FloorDrop, 0.1f), seen[0].Point);
        }

        [Test]
        public void TouchingAConcaveFloorAlone_HitsItsOwnPoint()
        {
            ConcaveFloor();

            FireLevel(Shot("touch-concave-alone", radius: 0.25f));

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(HitKind.World, seen[0].Kind);
            AssertPoint(Away + Vector3.down * FloorDrop, seen[0].Point);
        }

        [Test]
        public void TouchingAFloor_WithAVolumeAHairAhead_TheFloorWins()
        {
            Floor();
            var query = new PhysicsHitQuery { HitTargets = new HitTargetCatalog() };
            query.HitTargets.Set(new TargetId(14), Away + Vector3.forward * 0.55005f, 0.3f);
            Assert.IsTrue(query.HitTargets.TrySweep(new ProjectileId(1), Away, Vector3.forward, 1f, 0.25f, out _, out float travel, out _));
            Assert.That(travel, Is.GreaterThan(0f).And.LessThan(1e-4f));

            Assert.IsTrue(query.TryCast(new ProjectileId(1), Away, Vector3.forward, 1f, 0.25f, out HitInfo hit));

            Assert.AreEqual(HitKind.World, hit.Kind);
            AssertPoint(Away + Vector3.down * FloorDrop, hit.Point);
        }

        [Test]
        public void TouchingAFloorAndANearerVolume_TheExplosionIsAtTheVolume()
        {
            Floor();
            world.SetHitTarget(new TargetId(10), Away + Vector3.right * 0.4f, 0.3f);
            var bursts = new List<Vector3>();
            world.AreaBurst += info => bursts.Add(info.Center);

            FireLevel(Shot("touch-explosion", radius: 0.25f, onHit: new IModifier[] { new AreaEffect(1f, 2f) }));

            Assert.AreEqual(1, bursts.Count);
            AssertPoint(Away + Vector3.right * 0.1f, bursts[0]);
        }

        [Test]
        public void PierceShot_TouchingAFloorAndANearerVolume_HitsTheVolumeThenTheFloorAtItsPoint()
        {
            Floor();
            world.SetHitTarget(new TargetId(11), Away + Vector3.right * 0.4f, 0.3f);

            FireLevel(Shot("touch-pierce", radius: 0.25f, onHit: new IModifier[] { new Pierce(1) }), ticks: 5);

            Assert.AreEqual(2, seen.Count);
            Assert.AreEqual(HitKind.Target, seen[0].Kind);
            Assert.AreEqual(HitKind.World, seen[1].Kind);
            // A pierced shot goes on from the point it hit, a radius and 1 cm along its travel.
            AssertPoint(Away + new Vector3(0.1f, -FloorDrop, 0.26f), seen[1].Point);
        }

        [Test]
        public void TouchSeenByTheCastOnly_IsPlacedOnTheCollider([Values] bool volumeNearer)
        {
            // Rounding on a tilted box lets the cast start in it where the overlap test does not touch it.
            GameObject box = Floor();
            box.transform.rotation = Quaternion.Euler(17f, 31f, 23f);
            Physics.SyncTransforms();
            Vector3 up = box.transform.up;
            Vector3 surface = box.transform.position + up * 0.5f;
            var query = new PhysicsHitQuery { HitTargets = new HitTargetCatalog() };
            Vector3 beside = box.transform.right;
            if (volumeNearer)
                query.HitTargets.Set(new TargetId(12), surface + up * 0.25f + beside * 0.4f, 0.3f);
            int castOnly = 0;

            for (int i = -300; i <= 300; i++)
            {
                Vector3 origin = surface + up * (0.25f + i * 1e-7f);
                if (Physics.CheckSphere(origin, 0.25f) || !StartsInACollider(origin, -up))
                    continue;

                castOnly++;
                Assert.IsTrue(query.TryCast(new ProjectileId(i + 1000), origin, -up, 2f, 0.25f, out HitInfo hit));
                Assert.AreEqual(volumeNearer ? HitKind.Target : HitKind.World, hit.Kind);
                AssertPoint(volumeNearer ? origin + beside * 0.1f : surface, hit.Point);
            }

            Assert.Greater(castOnly, 0, "No offset showed the rounding this test is about.");
        }

        static bool StartsInACollider(Vector3 origin, Vector3 direction)
        {
            RaycastHit[] hits = Physics.SphereCastAll(origin, 0.25f, direction, 1f);
            return hits.Length > 0 && hits[0].distance <= 0f;
        }

        static void AssertPoint(Vector3 expected, Vector3 actual)
        {
            Assert.Less(Vector3.Distance(expected, actual), 0.01f, $"Expected {expected:F3}, was {actual:F3}.");
        }

        Recipe Shot(string id, float radius, IModifier[] onHit = null, Delivery delivery = Delivery.Straight)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(id, speed: Speed, lifetime: 5f, radius: radius, gravity: delivery == Delivery.Arc ? 9.81f : 0f, onHit: onHit);
            recipe.Delivery = delivery;
            recipe.BeamPulseSeconds = 10f;
            world.Prewarm(recipe, 1);
            return recipe;
        }

        void Fire(Recipe recipe, int ticks)
        {
            Fire(recipe, Vector3.zero, Vector3.forward, ticks);
        }

        void FireLevel(Recipe recipe, int ticks = 1)
        {
            Fire(recipe, Away, Vector3.forward, ticks);
        }

        void Fire(Recipe recipe, Vector3 position, Vector3 direction, int ticks)
        {
            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = position,
                Direction = direction
            });

            for (int i = 0; i < ticks && world.ActiveCount > 0; i++)
                world.Tick(Step);
        }

        // Its top is FloorDrop under Away, so a shot of radius 0.25 there touches it.
        GameObject Floor()
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "ArbitrationFloor";
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            floor.transform.position = Away + Vector3.down * (FloorDrop + 0.5f);
            walls.Add(floor);
            Physics.SyncTransforms();
            return floor;
        }

        Vector3 ConcaveFloor(float downhill = 0f)
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "ArbitrationConcaveFloor";
            floor.transform.rotation = Quaternion.Euler(downhill, 0f, 0f);
            floor.transform.position = Away - floor.transform.up * FloorDrop;
            Assert.IsFalse(floor.GetComponent<MeshCollider>().convex);
            walls.Add(floor);
            Physics.SyncTransforms();
            return floor.transform.up;
        }

        // A wide slab whose face toward the shot is at frontZ; a negative depth puts the slab behind that face.
        GameObject Wall(float frontZ, float depth)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "ArbitrationWall";
            wall.transform.localScale = new Vector3(6f, 6f, Mathf.Abs(depth));
            wall.transform.position = new Vector3(0f, 0f, frontZ + depth * 0.5f);
            walls.Add(wall);
            Physics.SyncTransforms();
            return wall;
        }
    }
}
