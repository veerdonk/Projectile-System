using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class HitHandlerSpawnTests
    {
        static readonly string[] PierceEvents =
        {
            "hit:1:Direct:Pierced",
            "status:1",
            "field",
            "hit:2:Direct:Ended",
            "status:2",
            "field",
            "expired:Hit"
        };

        static readonly string[] AreaEvents =
        {
            "hit:0:Direct:Ended",
            "burst",
            "hit:11:Area:None",
            "hit:12:Area:None",
            "hit:13:Area:None",
            "expired:Hit"
        };

        enum SpawnFrom
        {
            Nowhere,
            ParentHit,
            ParentExpired
        }

        [Test]
        public void PierceShot_WhoseHitHandlerSpawns_KeepsOutcomeStatusFieldAndSecondHit()
        {
            CollectionAssert.AreEqual(PierceEvents, PierceScene(depth: 1));
        }

        [Test]
        public void PierceShot_WhoseHandlerSpawnsTwoDeep_KeepsItsEvents()
        {
            CollectionAssert.AreEqual(PierceEvents, PierceScene(depth: 2));
        }

        [Test]
        public void PierceShot_WithoutSpawningHandler_RaisesTheSameEvents()
        {
            CollectionAssert.AreEqual(PierceEvents, PierceScene(depth: 0));
        }

        [Test]
        public void AreaHits_WhoseHandlerSpawnsABurstingHitscan_AllRaise()
        {
            AreaResult result = AreaScene(spawnInHandler: true);
            CollectionAssert.AreEqual(AreaEvents, result.Order);
            Assert.IsTrue(result.HitBeforeReturn);
            Assert.AreEqual(1, result.SpawnedBursts);
            Assert.AreEqual(1, result.SpawnedAreaHits);
        }

        [Test]
        public void AreaHits_WithoutSpawningHandler_RaiseTheSameEvents()
        {
            CollectionAssert.AreEqual(AreaEvents, AreaScene(spawnInHandler: false).Order);
        }

        [Test]
        public void MultiplyChildren_OfAShotWhoseHitHandlerSpawns_SpawnAfterItsOwnEvents()
        {
            List<string> baseline = MultiplyScene(SpawnFrom.Nowhere);
            CollectionAssert.AreEqual(baseline, MultiplyScene(SpawnFrom.ParentHit));
        }

        [Test]
        public void MultiplyChildren_OfAShotWhoseExpiredHandlerSpawns_StillSkipTheParentsTarget()
        {
            List<string> baseline = MultiplyScene(SpawnFrom.Nowhere);
            Assert.AreEqual(3, Count(baseline, "spawned:child"));
            Assert.AreEqual(3, Count(baseline, "expired:child:Lifetime"));
            Assert.AreEqual(0, Count(baseline, "hit:child:1:Direct:Ended"));
            CollectionAssert.AreEqual(baseline, MultiplyScene(SpawnFrom.ParentExpired));
        }

        [Test]
        public void HandlerThatThrowsInsideANestedSpawn_LeavesTheWorldUsable()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe("handler-throw-outer", speed: 10f, lifetime: 5f);
            recipe.Delivery = Delivery.Hitscan;
            Recipe hitscan = SimulationTestHelper.CreateRecipe("handler-throw-hitscan", speed: 10f, lifetime: 5f);
            hitscan.Delivery = Delivery.Hitscan;
            var status = new DummyStatusEffect();
            Recipe later = SimulationTestHelper.CreateRecipe(
                "handler-throw-later",
                speed: 10f,
                lifetime: 5f,
                onHit: new IModifier[] { new ApplyStatus(status) });
            (ProjectileWorld world, ScriptedHitQuery _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(0f, 0f, 3f), 0.5f);
                world.SetHitTarget(new TargetId(9), new Vector3(30f, 0f, 0f), 0.5f);
                world.SetHitTarget(new TargetId(5), new Vector3(0f, 0f, -3f), 0.5f);
                bool armed = true;
                world.Hit += info =>
                {
                    if (!armed)
                        return;
                    if (info.TargetId == new TargetId(1))
                    {
                        world.Spawn(new SpawnRequest
                        {
                            Recipe = hitscan,
                            Position = new Vector3(25f, 0f, 0f),
                            Direction = Vector3.right
                        });
                        return;
                    }

                    if (info.TargetId == new TargetId(9))
                        throw new InvalidOperationException("handler");
                };

                Assert.Throws<InvalidOperationException>(() => world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                }));
                armed = false;

                Assert.AreEqual(0, Field<int>(world, "raising"));
                Assert.AreEqual(0, Field<int>(Field<object>(world, "simulation"), "nestedDepth"));
                Assert.AreEqual(0, Field<int>(Field<object>(world, "groundFields"), "nestedDepth"));
                Assert.AreSame(Field<ModifierContext>(world, "modifierContext"), Field<SimulationBridge>(world, "bridge").ModifierContext);

                var events = new List<string>();
                ProjectileId next = default;
                world.Hit += info =>
                {
                    if (info.InstanceId == next)
                        events.Add("hit:" + info.TargetId + ":" + info.Outcome);
                };
                world.StatusApplied += info =>
                {
                    if (info.InstanceId == next)
                        events.Add("status:" + info.TargetId);
                };
                world.Expired += info =>
                {
                    if (info.InstanceId == next)
                        events.Add("expired:" + info.Reason);
                };
                next = world.Spawn(new SpawnRequest
                {
                    Recipe = later,
                    Position = Vector3.zero,
                    Direction = Vector3.back
                });
                for (int step = 0; step < 20 && world.TryGetState(next, out _, out _, out _); step++)
                    world.Tick(0.1f);

                CollectionAssert.AreEqual(new[] { "hit:5:Ended", "status:5", "expired:Hit" }, events);
            }
        }

        static List<string> PierceScene(int depth)
        {
            var status = new DummyStatusEffect();
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "handler-spawn-pierce",
                speed: 10f,
                lifetime: 5f,
                onHit: new IModifier[]
                {
                    new Pierce(1),
                    new ApplyStatus(status),
                    new GroundField(1f, 2f, 1f)
                });
            Recipe hitscan = SimulationTestHelper.CreateRecipe(
                "handler-spawn-pierce-hitscan",
                speed: 10f,
                lifetime: 5f,
                onHit: new IModifier[] { new AreaEffect(1f, 1f) });
            hitscan.Delivery = Delivery.Hitscan;
            (ProjectileWorld world, ScriptedHitQuery _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(0f, 0f, 3f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(0f, 0f, 6f), 0.5f);
                world.SetHitTarget(new TargetId(9), new Vector3(30f, 0f, 0f), 0.5f);
                var order = new List<string>();
                var hitscans = new HashSet<ProjectileId>();
                ProjectileId shot = default;
                int spawned = 0;
                int hitscanHits = 0;
                world.Spawned += info =>
                {
                    if (info.Recipe == hitscan)
                        hitscans.Add(info.InstanceId);
                };
                world.Hit += info =>
                {
                    if (hitscans.Contains(info.InstanceId))
                    {
                        if (info.Source != HitSource.Direct)
                            return;
                        hitscanHits++;
                        if (spawned < depth)
                            SpawnHitscan();
                        return;
                    }

                    if (info.InstanceId != shot)
                        return;
                    order.Add("hit:" + info.TargetId + ":" + info.Source + ":" + info.Outcome);
                    if (spawned == 0 && depth > 0)
                        SpawnHitscan();
                };
                world.StatusApplied += info =>
                {
                    if (info.InstanceId == shot)
                    {
                        Assert.AreSame(status, info.Effect);
                        order.Add("status:" + info.TargetId);
                    }
                };
                world.GroundFieldPlanted += info =>
                {
                    if (info.SourceId == shot)
                        order.Add("field");
                };
                world.Expired += info =>
                {
                    if (info.InstanceId == shot)
                        order.Add("expired:" + info.Reason);
                };

                shot = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });
                for (int step = 0; step < 20 && world.TryGetState(shot, out _, out _, out _); step++)
                    world.Tick(0.1f);

                Assert.AreEqual(depth, spawned);
                Assert.AreEqual(depth, hitscanHits);
                return order;

                void SpawnHitscan()
                {
                    spawned++;
                    Assert.IsTrue(world.Spawn(new SpawnRequest
                    {
                        Recipe = hitscan,
                        Position = new Vector3(25f, 0f, 0f),
                        Direction = Vector3.right
                    }) != default(ProjectileId));
                }
            }
        }

        sealed class AreaResult
        {
            public List<string> Order;
            public bool HitBeforeReturn;
            public int SpawnedBursts;
            public int SpawnedAreaHits;
        }

        static AreaResult AreaScene(bool spawnInHandler)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "handler-spawn-area",
                speed: 10f,
                lifetime: 5f,
                onHit: new IModifier[] { new AreaEffect(2f, 3f) });
            Recipe hitscan = SimulationTestHelper.CreateRecipe(
                "handler-spawn-hitscan",
                speed: 10f,
                lifetime: 5f,
                onHit: new IModifier[] { new AreaEffect(1f, 1f) });
            hitscan.Delivery = Delivery.Hitscan;
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                hits.AddOverlapTarget(new TargetId(11), new Vector3(0f, 0f, 3f));
                hits.AddOverlapTarget(new TargetId(12), new Vector3(1f, 0f, 3f));
                hits.AddOverlapTarget(new TargetId(13), new Vector3(-1f, 0f, 3f));
                world.SetHitTarget(new TargetId(9), new Vector3(30f, 0f, 0f), 0.5f);
                var result = new AreaResult { Order = new List<string>() };
                var otherHits = new List<HitInfo>();
                var otherBursts = new List<AreaBurstInfo>();
                ProjectileId shot = default;
                ProjectileId picked = default;
                bool spawned = false;
                world.Hit += info =>
                {
                    if (info.InstanceId != shot)
                    {
                        otherHits.Add(info);
                        return;
                    }

                    result.Order.Add("hit:" + info.TargetId + ":" + info.Source + ":" + info.Outcome);
                    if (!spawnInHandler || spawned || info.Source != HitSource.Area)
                        return;
                    spawned = true;
                    picked = world.Spawn(new SpawnRequest
                    {
                        Recipe = hitscan,
                        Position = new Vector3(25f, 0f, 0f),
                        Direction = Vector3.right
                    });
                    for (int i = 0; i < otherHits.Count; i++)
                    {
                        if (otherHits[i].InstanceId == picked && otherHits[i].Source == HitSource.Direct
                            && otherHits[i].TargetId == new TargetId(9))
                            result.HitBeforeReturn = true;
                    }
                };
                world.AreaBurst += info =>
                {
                    if (info.InstanceId == shot)
                        result.Order.Add("burst");
                    else
                        otherBursts.Add(info);
                };
                world.Expired += info =>
                {
                    if (info.InstanceId == shot)
                        result.Order.Add("expired:" + info.Reason);
                };

                shot = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });
                hits.QueueFor(shot, HitKind.World, new Vector3(0f, 0f, 3f), Vector3.back);
                for (int step = 0; step < 20 && world.TryGetState(shot, out _, out _, out _); step++)
                    world.Tick(0.1f);

                Assert.AreEqual(spawnInHandler, spawned);
                for (int i = 0; i < otherBursts.Count; i++)
                {
                    if (otherBursts[i].InstanceId == picked)
                        result.SpawnedBursts++;
                }
                for (int i = 0; i < otherHits.Count; i++)
                {
                    if (otherHits[i].InstanceId == picked && otherHits[i].Source == HitSource.Area
                        && otherHits[i].TargetId == new TargetId(9))
                        result.SpawnedAreaHits++;
                }
                return result;
            }
        }

        static List<string> MultiplyScene(SpawnFrom spawnFrom)
        {
            var status = new DummyStatusEffect();
            Recipe child = SimulationTestHelper.CreateRecipe("handler-spawn-child", speed: 10f, lifetime: 0.3f);
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "handler-spawn-multiply",
                speed: 10f,
                lifetime: 5f,
                onHit: new IModifier[] { new Multiply(3, child), new ApplyStatus(status) });
            Recipe other = SimulationTestHelper.CreateRecipe("handler-spawn-bystander", speed: 1f, lifetime: 5f);
            (ProjectileWorld world, ScriptedHitQuery _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(0f, 0f, 3f), 0.5f);
                var order = new List<string>();
                var labels = new Dictionary<ProjectileId, string>();
                ProjectileId shot = default;
                bool spawned = false;
                world.Spawned += info =>
                {
                    if (info.Recipe == other)
                        return;
                    string label = info.Recipe == child ? "child" : "parent";
                    labels[info.InstanceId] = label;
                    order.Add("spawned:" + label);
                };
                world.Hit += info =>
                {
                    if (!labels.TryGetValue(info.InstanceId, out string label))
                        return;
                    order.Add("hit:" + label + ":" + info.TargetId + ":" + info.Source + ":" + info.Outcome);
                    if (spawnFrom == SpawnFrom.ParentHit && info.InstanceId == shot)
                        SpawnBystander();
                };
                world.StatusApplied += info =>
                {
                    if (labels.TryGetValue(info.InstanceId, out string label))
                        order.Add("status:" + label + ":" + info.TargetId);
                };
                world.Expired += info =>
                {
                    if (!labels.TryGetValue(info.InstanceId, out string label))
                        return;
                    order.Add("expired:" + label + ":" + info.Reason);
                    if (spawnFrom == SpawnFrom.ParentExpired && info.InstanceId == shot)
                        SpawnBystander();
                };

                shot = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });
                for (int step = 0; step < 30; step++)
                    world.Tick(0.1f);

                Assert.AreEqual(spawnFrom != SpawnFrom.Nowhere, spawned);
                return order;

                void SpawnBystander()
                {
                    if (spawned)
                        return;
                    spawned = true;
                    world.Spawn(new SpawnRequest
                    {
                        Recipe = other,
                        Position = new Vector3(50f, 0f, 0f),
                        Direction = Vector3.right
                    });
                }
            }
        }

        static int Count(List<string> events, string value)
        {
            int count = 0;
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i] == value)
                    count++;
            }
            return count;
        }

        static T Field<T>(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, name);
            return (T)field.GetValue(owner);
        }
    }
}
