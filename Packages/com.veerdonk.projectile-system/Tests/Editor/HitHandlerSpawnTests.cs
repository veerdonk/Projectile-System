using System.Collections.Generic;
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

        [Test]
        public void PierceShot_WhoseHitHandlerSpawns_KeepsOutcomeStatusFieldAndSecondHit()
        {
            CollectionAssert.AreEqual(PierceEvents, PierceScene(spawnInHandler: true));
        }

        [Test]
        public void PierceShot_WithoutSpawningHandler_RaisesTheSameEvents()
        {
            CollectionAssert.AreEqual(PierceEvents, PierceScene(spawnInHandler: false));
        }

        [Test]
        public void AreaHits_WhoseHandlerSpawnsABurstingHitscan_AllRaise()
        {
            CollectionAssert.AreEqual(AreaEvents, AreaScene(spawnInHandler: true, out bool hitBeforeReturn));
            Assert.IsTrue(hitBeforeReturn);
        }

        [Test]
        public void AreaHits_WithoutSpawningHandler_RaiseTheSameEvents()
        {
            CollectionAssert.AreEqual(AreaEvents, AreaScene(spawnInHandler: false, out _));
        }

        static List<string> PierceScene(bool spawnInHandler)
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
            Recipe other = SimulationTestHelper.CreateRecipe("handler-spawn-other", speed: 1f, lifetime: 5f);
            (ProjectileWorld world, ScriptedHitQuery _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(0f, 0f, 3f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(0f, 0f, 6f), 0.5f);
                var order = new List<string>();
                ProjectileId shot = default;
                bool spawned = false;
                world.Hit += info =>
                {
                    if (info.InstanceId != shot)
                        return;
                    order.Add("hit:" + info.TargetId + ":" + info.Source + ":" + info.Outcome);
                    if (!spawnInHandler || spawned)
                        return;
                    spawned = true;
                    Assert.IsTrue(world.Spawn(new SpawnRequest
                    {
                        Recipe = other,
                        Position = new Vector3(50f, 0f, 0f),
                        Direction = Vector3.right
                    }) != default(ProjectileId));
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

                Assert.AreEqual(spawnInHandler, spawned);
                return order;
            }
        }

        static List<string> AreaScene(bool spawnInHandler, out bool hitBeforeReturn)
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
                var order = new List<string>();
                var otherHits = new List<HitInfo>();
                ProjectileId shot = default;
                bool spawned = false;
                bool before = false;
                world.Hit += info =>
                {
                    if (info.InstanceId != shot)
                    {
                        otherHits.Add(info);
                        return;
                    }

                    order.Add("hit:" + info.TargetId + ":" + info.Source + ":" + info.Outcome);
                    if (!spawnInHandler || spawned || info.Source != HitSource.Area)
                        return;
                    spawned = true;
                    ProjectileId picked = world.Spawn(new SpawnRequest
                    {
                        Recipe = hitscan,
                        Position = new Vector3(25f, 0f, 0f),
                        Direction = Vector3.right
                    });
                    for (int i = 0; i < otherHits.Count; i++)
                    {
                        if (otherHits[i].InstanceId == picked && otherHits[i].Source == HitSource.Direct
                            && otherHits[i].TargetId == new TargetId(9))
                            before = true;
                    }
                };
                world.AreaBurst += info =>
                {
                    if (info.InstanceId == shot)
                        order.Add("burst");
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
                hits.QueueFor(shot, HitKind.World, new Vector3(0f, 0f, 3f), Vector3.back);
                for (int step = 0; step < 20 && world.TryGetState(shot, out _, out _, out _); step++)
                    world.Tick(0.1f);

                Assert.AreEqual(spawnInHandler, spawned);
                hitBeforeReturn = before;
                return order;
            }
        }
    }
}
