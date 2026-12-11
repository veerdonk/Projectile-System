using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class HitArbitrationTests
    {
        const float Speed = 20f;
        const float Step = 0.1f;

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

        Recipe Shot(string id, float radius, IModifier[] onHit = null)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(id, speed: Speed, lifetime: 5f, radius: radius, onHit: onHit);
            world.Prewarm(recipe, 1);
            return recipe;
        }

        void Fire(Recipe recipe, int ticks)
        {
            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });

            for (int i = 0; i < ticks && world.ActiveCount > 0; i++)
                world.Tick(Step);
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
