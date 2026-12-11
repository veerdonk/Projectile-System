using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class HitQueryReleaseTests
    {
        static readonly string[] PerInstance =
        {
            "ignoreColliderByInstance",
            "pierceContactByInstance",
            "concaveExitByInstance",
            "holdIgnore"
        };

        readonly List<GameObject> created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < created.Count; i++)
            {
                if (created[i] != null)
                    Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        [Test]
        public void RetiredWallShots_LeaveNoPerInstanceEntries()
        {
            Collider shooter = Cube("shooter", Vector3.zero, Vector3.one);
            Cube("wall", new Vector3(0f, 0f, 10f), new Vector3(6f, 6f, 1f));
            Physics.SyncTransforms();

            using (var world = new ProjectileWorld(Root()))
            {
                Recipe recipe = SimulationTestHelper.CreateRecipe("release-wall", speed: 20f, lifetime: 5f);
                var expired = new List<ExpireInfo>();
                world.Expired += info => expired.Add(info);

                for (int i = 0; i < 200; i++)
                {
                    world.Spawn(new SpawnRequest
                    {
                        Recipe = recipe,
                        Position = Vector3.zero,
                        Direction = Vector3.forward,
                        IgnoreCollider = shooter
                    });
                }

                PhysicsHitQuery query = Query(world);
                Assert.AreEqual(200, Count(query, "ignoreColliderByInstance"));

                for (int step = 0; step < 100 && world.ActiveCount > 0; step++)
                    world.Tick(0.05f);

                Assert.AreEqual(0, world.ActiveCount);
                Assert.AreEqual(200, expired.Count);
                for (int i = 0; i < expired.Count; i++)
                    Assert.AreEqual(ExpireReason.Hit, expired[i].Reason);
                for (int i = 0; i < PerInstance.Length; i++)
                    Assert.AreEqual(0, Count(query, PerInstance[i]), PerInstance[i]);
            }
        }

        [Test]
        public void ShotRetiredInsideShooter_DropsItsSpawnSkip()
        {
            Collider shooter = Cube("shooter", Vector3.zero, Vector3.one * 4f);
            Physics.SyncTransforms();

            using (var world = new ProjectileWorld(Root()))
            {
                Recipe recipe = SimulationTestHelper.CreateRecipe("release-short", speed: 1f, lifetime: 0.01f);
                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward,
                    IgnoreCollider = shooter
                });

                PhysicsHitQuery query = Query(world);
                Assert.IsTrue(Holds(query, "ignoreColliderByInstance", id));

                world.Tick(0.05f);

                Assert.AreEqual(0, world.ActiveCount);
                for (int i = 0; i < PerInstance.Length; i++)
                    Assert.IsFalse(Holds(query, PerInstance[i], id), PerInstance[i]);
            }
        }

        [Test]
        public void LivePierceShotInsideWall_KeepsItsPierceContact()
        {
            Cube("target-wall", new Vector3(0f, 0f, 10f), new Vector3(6f, 6f, 4f)).gameObject
                .AddComponent<BeamLineDummy>().Id = new TargetId(3);
            Physics.SyncTransforms();

            using (var world = new ProjectileWorld(Root()))
            {
                Recipe piercing = SimulationTestHelper.CreateRecipe(
                    "release-pierce",
                    speed: 20f,
                    lifetime: 5f,
                    onHit: new IModifier[] { new Pierce(1) });
                Recipe plain = SimulationTestHelper.CreateRecipe("release-plain", speed: 20f, lifetime: 5f);
                var hits = new List<HitInfo>();
                var expired = new List<ExpireInfo>();
                world.Hit += info => hits.Add(info);
                world.Expired += info => expired.Add(info);

                ProjectileId pierceId = world.Spawn(new SpawnRequest
                {
                    Recipe = piercing,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });
                ProjectileId plainId = world.Spawn(new SpawnRequest
                {
                    Recipe = plain,
                    Position = new Vector3(1f, 0f, 0f),
                    Direction = Vector3.forward
                });

                for (int step = 0; step < 40 && expired.Count == 0; step++)
                    world.Tick(0.05f);

                Assert.AreEqual(1, expired.Count);
                Assert.AreEqual(plainId, expired[0].InstanceId);
                Assert.AreEqual(2, hits.Count);
                Assert.AreEqual(HitOutcome.Pierced, Find(hits, pierceId).Outcome);
                Assert.IsTrue(world.TryGetState(pierceId, out Vector3 position, out _, out _));
                Assert.Greater(position.z, 8f);
                Assert.Less(position.z, 12f);

                PhysicsHitQuery query = Query(world);
                Assert.IsTrue(Holds(query, "pierceContactByInstance", pierceId));
                Assert.IsTrue(Holds(query, "ignoreColliderByInstance", pierceId));
                for (int i = 0; i < PerInstance.Length; i++)
                    Assert.IsFalse(Holds(query, PerInstance[i], plainId), PerInstance[i]);
            }
        }

        [Test]
        public void LiveBeam_KeepsItsSkipBetweenPulses()
        {
            Cube("beam-dummy", new Vector3(0f, 0f, 8f), Vector3.one).gameObject
                .AddComponent<BeamLineDummy>().Id = new TargetId(5);
            Collider shooter = Cube("shooter", new Vector3(20f, 0f, 0f), Vector3.one * 4f);
            Physics.SyncTransforms();

            using (var world = new ProjectileWorld(Root()))
            {
                Recipe beam = SimulationTestHelper.CreateRecipe("release-beam", speed: 20f, lifetime: 5f);
                beam.Delivery = Delivery.Beam;
                beam.BeamPulseSeconds = 0.1f;
                Recipe brief = SimulationTestHelper.CreateRecipe("release-brief", speed: 1f, lifetime: 0.01f);
                var hits = new List<HitInfo>();
                var expired = new List<ExpireInfo>();
                world.Hit += info => hits.Add(info);
                world.Expired += info => expired.Add(info);

                ProjectileId beamId = world.Spawn(new SpawnRequest
                {
                    Recipe = beam,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });
                ProjectileId briefId = world.Spawn(new SpawnRequest
                {
                    Recipe = brief,
                    Position = new Vector3(20f, 0f, 0f),
                    Direction = Vector3.forward,
                    IgnoreCollider = shooter
                });
                Assert.AreEqual(1, hits.Count);

                world.Tick(0.05f);

                Assert.AreEqual(1, expired.Count);
                Assert.AreEqual(briefId, expired[0].InstanceId);
                Assert.AreEqual(1, hits.Count);
                PhysicsHitQuery query = Query(world);
                Assert.IsTrue(Holds(query, "ignoreColliderByInstance", beamId));
                Assert.IsTrue(Holds(query, "pierceContactByInstance", beamId));
                for (int i = 0; i < PerInstance.Length; i++)
                    Assert.IsFalse(Holds(query, PerInstance[i], briefId), PerInstance[i]);

                world.Tick(0.06f);

                Assert.AreEqual(2, hits.Count);
                Assert.AreEqual(beamId, hits[1].InstanceId);
                Assert.AreEqual(new TargetId(5), hits[1].TargetId);
            }
        }

        [Test]
        public void HitscanRetiredInsideAHandlerSpawn_IsReleasedAtTheOuterFlush()
        {
            Cube("target-wall", new Vector3(0f, 0f, 8f), new Vector3(6f, 6f, 1f)).gameObject
                .AddComponent<BeamLineDummy>().Id = new TargetId(3);
            Collider shooter = Cube("shooter", new Vector3(20f, 0f, 0f), Vector3.one * 2f);
            Cube("far-wall", new Vector3(30f, 0f, 0f), new Vector3(1f, 6f, 6f));
            Physics.SyncTransforms();

            using (var world = new ProjectileWorld(Root()))
            {
                world.SetHitTarget(new TargetId(7), new Vector3(20f, 0f, 0f), 0.5f);
                Recipe recipe = SimulationTestHelper.CreateRecipe("release-outer", speed: 20f, lifetime: 5f);
                Recipe hitscan = SimulationTestHelper.CreateRecipe("release-nested-hitscan", speed: 20f, lifetime: 5f);
                hitscan.Delivery = Delivery.Hitscan;
                PhysicsHitQuery query = Query(world);
                ProjectileId outer = default;
                ProjectileId nested = default;
                var expired = new List<ExpireInfo>();
                world.Expired += info => expired.Add(info);
                world.Hit += info =>
                {
                    if (info.InstanceId != outer || nested != default(ProjectileId))
                        return;
                    nested = world.Spawn(new SpawnRequest
                    {
                        Recipe = hitscan,
                        Position = new Vector3(20f, 0f, 0f),
                        Direction = Vector3.right,
                        IgnoreCollider = shooter,
                        IgnoreColliders = new[] { shooter },
                        IgnoreTargetSet = true,
                        IgnoreTarget = new TargetId(7)
                    });

                    Assert.IsTrue(expired.Exists(e => e.InstanceId == nested));
                    Assert.IsTrue(Holds(query, "ignoreColliderByInstance", nested));
                    Assert.IsTrue(((IDictionary)Collection(query, "ignoreSetByInstance")).Contains(nested));
                    Assert.IsTrue(((IDictionary)Catalog(world, "shooters")).Contains(nested));
                };

                outer = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });
                for (int step = 0; step < 40 && nested == default(ProjectileId); step++)
                    world.Tick(0.05f);

                Assert.AreNotEqual(default(ProjectileId), nested);
                for (int i = 0; i < PerInstance.Length; i++)
                    Assert.IsFalse(Holds(query, PerInstance[i], nested), PerInstance[i]);
                Assert.IsFalse(((IDictionary)Collection(query, "ignoreSetByInstance")).Contains(nested));
                Assert.IsFalse(((IDictionary)Catalog(world, "shooters")).Contains(nested));
                Assert.IsFalse(((IDictionary)Catalog(world, "ignored")).Contains(nested));
            }
        }

        static object Catalog(ProjectileWorld world, string name)
        {
            object catalog = typeof(ProjectileWorld).GetField("hitTargets", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(world);
            FieldInfo field = catalog.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, name);
            return field.GetValue(catalog);
        }

        [Test]
        public void DespawnedPierceShot_DropsItsConcaveExitAndHold()
        {
            Collider wall = Cube("concave-wall", new Vector3(0f, 0f, 10f), new Vector3(6f, 6f, 4f));
            GameObject body = wall.gameObject;
            Object.DestroyImmediate(wall);
            var mesh = body.AddComponent<MeshCollider>();
            mesh.sharedMesh = body.GetComponent<MeshFilter>().sharedMesh;
            mesh.convex = false;
            body.AddComponent<BeamLineDummy>().Id = new TargetId(4);
            Physics.SyncTransforms();

            using (var world = new ProjectileWorld(Root()))
            {
                Recipe recipe = SimulationTestHelper.CreateRecipe(
                    "release-concave",
                    speed: 20f,
                    lifetime: 5f,
                    onHit: new IModifier[] { new Pierce(2) });
                var hits = new List<HitInfo>();
                world.Hit += info => hits.Add(info);

                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });
                for (int step = 0; step < 40 && hits.Count == 0; step++)
                    world.Tick(0.05f);

                Assert.AreEqual(1, hits.Count);
                Assert.AreEqual(HitOutcome.Pierced, hits[0].Outcome);
                PhysicsHitQuery query = Query(world);
                Assert.IsTrue(Holds(query, "concaveExitByInstance", id));
                query.HoldIgnore(id);
                Assert.IsTrue(Holds(query, "holdIgnore", id));

                world.Despawn(id);

                Assert.AreEqual(0, world.ActiveCount);
                for (int i = 0; i < PerInstance.Length; i++)
                    Assert.IsFalse(Holds(query, PerInstance[i], id), PerInstance[i]);
            }
        }

        Transform Root()
        {
            var root = new GameObject("hit-query-release");
            created.Add(root);
            return root.transform;
        }

        Collider Cube(string name, Vector3 position, Vector3 scale)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.position = position;
            cube.transform.localScale = scale;
            created.Add(cube);
            return cube.GetComponent<Collider>();
        }

        static HitInfo Find(List<HitInfo> hits, ProjectileId id)
        {
            for (int i = 0; i < hits.Count; i++)
            {
                if (hits[i].InstanceId == id)
                    return hits[i];
            }

            Assert.Fail("No hit for " + id);
            return default;
        }

        static PhysicsHitQuery Query(ProjectileWorld world)
        {
            FieldInfo field = typeof(ProjectileWorld).GetField("hitQuery", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field);
            return (PhysicsHitQuery)field.GetValue(world);
        }

        static object Collection(PhysicsHitQuery query, string name)
        {
            FieldInfo field = typeof(PhysicsHitQuery).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, name);
            return field.GetValue(query);
        }

        static int Count(PhysicsHitQuery query, string name)
        {
            object collection = Collection(query, name);
            return collection is ICollection list ? list.Count : ((HashSet<ProjectileId>)collection).Count;
        }

        static bool Holds(PhysicsHitQuery query, string name, ProjectileId id)
        {
            object collection = Collection(query, name);
            return collection is IDictionary map ? map.Contains(id) : ((HashSet<ProjectileId>)collection).Contains(id);
        }
    }
}
