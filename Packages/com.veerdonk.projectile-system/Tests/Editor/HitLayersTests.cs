using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class HitLayersTests
    {
        const float Step = 1f / 60f;
        const int DebrisLayer = 2;
        const int EverythingButDebris = ~(1 << DebrisLayer);
        readonly List<HitInfo> hits = new List<HitInfo>();
        PhysicsTestScene scene;
        ProjectileWorld world;

        [SetUp]
        public void SetUp()
        {
            scene = new PhysicsTestScene();
            hits.Clear();
            world = scene.World();
            world.Hit += hits.Add;
        }

        [TearDown]
        public void TearDown()
        {
            scene.Dispose();
            world = null;
        }

        [Test]
        public void Default_IsEveryLayer_AndHitsAColliderOnAnyLayer()
        {
            Cube(new Vector3(0f, 0f, 3f), DebrisLayer);
            Recipe recipe = Shot("layers-default");
            PhysicsTestScene.Settle();

            Assert.AreEqual(~0, world.HitLayers.value);
            Fire(recipe);
            TickUntilHit();

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(HitKind.World, hits[0].Kind);
            Assert.AreEqual(2.5f, hits[0].Point.z, 0.05f);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void StraightShot_PassesAColliderOutsideTheMask_AndHitsTheNextOne()
        {
            Cube(new Vector3(0f, 0f, 3f), DebrisLayer);
            Cube(new Vector3(0f, 0f, 8f), 0);
            Recipe recipe = Shot("layers-straight");
            PhysicsTestScene.Settle();

            world.HitLayers = EverythingButDebris;
            Assert.AreEqual(EverythingButDebris, world.HitLayers.value);
            Fire(recipe);
            TickUntilHit();

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(HitKind.World, hits[0].Kind);
            Assert.AreEqual(7.5f, hits[0].Point.z, 0.05f);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ShotSpawnedInsideAColliderOutsideTheMask_IsNotStopped()
        {
            Cube(new Vector3(0f, 0f, 0f), DebrisLayer);
            Cube(new Vector3(0f, 0f, 8f), 0);
            Recipe recipe = Shot("layers-inside");
            PhysicsTestScene.Settle();

            world.HitLayers = EverythingButDebris;
            Fire(recipe);
            TickUntilHit();

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(7.5f, hits[0].Point.z, 0.05f);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void MaskSetWhileAShotFlies_AppliesToThatShot()
        {
            Cube(new Vector3(0f, 0f, 6f), DebrisLayer);
            Cube(new Vector3(0f, 0f, 12f), 0);
            Recipe recipe = Shot("layers-live");
            PhysicsTestScene.Settle();

            Fire(recipe);
            world.Tick(Step);
            world.HitLayers = EverythingButDebris;
            TickUntilHit();

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(11.5f, hits[0].Point.z, 0.05f);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Pierce_SkipsCollidersOutsideTheMask()
        {
            Cube(new Vector3(0f, 0f, 3f), DebrisLayer);
            Dummy(new Vector3(0f, 0f, 6f), 0, 1);
            Cube(new Vector3(0f, 0f, 9f), DebrisLayer);
            Dummy(new Vector3(0f, 0f, 12f), 0, 2);
            Recipe recipe = Shot("layers-pierce");
            recipe.OnHit = new IModifier[] { new Pierce(1) };
            world.Prewarm(recipe, 1);
            PhysicsTestScene.Settle();

            world.HitLayers = EverythingButDebris;
            Fire(recipe);
            for (int i = 0; i < 120; i++)
                world.Tick(Step);

            Assert.AreEqual(2, hits.Count);
            Assert.AreEqual(new TargetId(1), hits[0].TargetId);
            Assert.AreEqual(new TargetId(2), hits[1].TargetId);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Bounce_SkipsCollidersOutsideTheMask()
        {
            Cube(new Vector3(0f, 0f, 3f), DebrisLayer);
            Cube(new Vector3(0f, 0f, 8f), 0);
            Cube(new Vector3(0f, 0f, -4f), DebrisLayer);
            Cube(new Vector3(0f, 0f, -8f), 0);
            Recipe recipe = Shot("layers-bounce");
            recipe.OnHit = new IModifier[] { new Bounce(1) };
            world.Prewarm(recipe, 1);
            PhysicsTestScene.Settle();

            world.HitLayers = EverythingButDebris;
            Fire(recipe);
            for (int i = 0; i < 120; i++)
                world.Tick(Step);

            Assert.AreEqual(2, hits.Count);
            Assert.AreEqual(HitKind.World, hits[0].Kind);
            Assert.AreEqual(7.5f, hits[0].Point.z, 0.05f);
            Assert.AreEqual(HitKind.World, hits[1].Kind);
            Assert.AreEqual(-7.5f, hits[1].Point.z, 0.05f);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Hitscan_PassesAColliderOutsideTheMask()
        {
            Cube(new Vector3(0f, 0f, 3f), DebrisLayer);
            Dummy(new Vector3(0f, 0f, 8f), 0, 7);
            Recipe recipe = Shot("layers-hitscan");
            recipe.Delivery = Delivery.Hitscan;
            recipe.MaxRange = 30f;
            world.Prewarm(recipe, 1);
            PhysicsTestScene.Settle();

            world.HitLayers = EverythingButDebris;
            Fire(recipe);

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(new TargetId(7), hits[0].TargetId);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Beam_PassesAColliderOutsideTheMask()
        {
            Cube(new Vector3(0f, 0f, 3f), DebrisLayer);
            Dummy(new Vector3(0f, 0f, 8f), 0, 7);
            Recipe recipe = Shot("layers-beam");
            recipe.Delivery = Delivery.Beam;
            recipe.MaxRange = 30f;
            recipe.LifetimeSeconds = 1f;
            world.Prewarm(recipe, 1);
            PhysicsTestScene.Settle();

            world.HitLayers = EverythingButDebris;
            ProjectileId id = Fire(recipe);

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(new TargetId(7), hits[0].TargetId);
            world.Despawn(id);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AreaBurst_SkipsTargetsOutsideTheMask()
        {
            Dummy(new Vector3(1.5f, 0f, 0f), DebrisLayer, 1);
            Dummy(new Vector3(-1.5f, 0f, 0f), 0, 2);
            Recipe recipe = Shot("layers-area");
            recipe.Speed = 0f;
            recipe.EffectRadius = 3f;
            recipe.OnExpire = new IModifier[] { new AreaEffect(3f) };
            world.Prewarm(recipe, 1);
            PhysicsTestScene.Settle();

            world.Despawn(Fire(recipe));
            CollectionAssert.AreEquivalent(new[] { new TargetId(1), new TargetId(2) }, AreaTargets());

            hits.Clear();
            world.HitLayers = EverythingButDebris;
            world.Despawn(Fire(recipe));

            CollectionAssert.AreEquivalent(new[] { new TargetId(2) }, AreaTargets());
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Occupancy_RaisesExit_WhenTheTargetsLayerIsMaskedOut()
        {
            Dummy(new Vector3(1.5f, 0f, 0f), DebrisLayer, 1);
            Recipe recipe = Shot("layers-occupancy");
            recipe.Speed = 0f;
            recipe.EffectRadius = 3f;
            recipe.OnTick = new IModifier[] { new AreaEffect(3f, occupancy: true) };
            world.Prewarm(recipe, 1);
            PhysicsTestScene.Settle();

            Fire(recipe);
            world.Tick(Step);
            world.Tick(Step);
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(HitSource.OccupancyEnter, hits[0].Source);

            world.HitLayers = EverythingButDebris;
            world.Tick(Step);

            Assert.AreEqual(2, hits.Count);
            Assert.AreEqual(HitSource.OccupancyExit, hits[1].Source);
            Assert.AreEqual(new TargetId(1), hits[1].TargetId);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void GroundFieldPulse_SkipsTargetsOutsideTheMask_FromTheNextPulse()
        {
            Dummy(new Vector3(1.5f, 0.5f, 0f), DebrisLayer, 1);
            Dummy(new Vector3(-1.5f, 0.5f, 0f), 0, 2);
            Recipe recipe = Shot("layers-ground");
            recipe.Speed = 0f;
            recipe.OnExpire = new IModifier[] { new GroundField(3f, 5f, 1f, intervalSeconds: 0.5f) };
            world.Prewarm(recipe, 1);
            PhysicsTestScene.Settle();

            world.Despawn(Fire(recipe));
            CollectionAssert.AreEquivalent(new[] { new TargetId(1), new TargetId(2) }, AreaTargets());

            hits.Clear();
            world.HitLayers = EverythingButDebris;
            for (int i = 0; i < 40; i++)
                world.Tick(Step);

            CollectionAssert.AreEquivalent(new[] { new TargetId(2) }, AreaTargets());
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void PredictPath_PassesAColliderOutsideTheMask()
        {
            Cube(new Vector3(0f, 0f, 3f), DebrisLayer);
            Cube(new Vector3(0f, 0f, 8f), 0);
            Recipe recipe = Shot("layers-predict");
            PhysicsTestScene.Settle();
            var request = new SpawnRequest { Recipe = recipe, Position = Vector3.zero, Direction = Vector3.forward };
            var settings = new PathPrediction { StepSeconds = Step };
            var points = new List<Vector3>();

            Assert.IsTrue(world.PredictPath(request, settings, points, out PathHit blocked));
            Assert.AreEqual(2.5f, blocked.Point.z, 0.05f);

            world.HitLayers = EverythingButDebris;
            Assert.IsTrue(world.PredictPath(request, settings, points, out PathHit passed));
            Assert.AreEqual(7.5f, passed.Point.z, 0.05f);
            Assert.AreEqual(0, hits.Count);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void EmptyMask_StillHitsPublishedTargets_ButNoCollider()
        {
            Cube(new Vector3(0f, 0f, 3f), 0);
            world.SetHitTarget(new TargetId(9), new Vector3(0f, 0f, 8f), 0.5f);
            Recipe recipe = Shot("layers-published");
            PhysicsTestScene.Settle();

            world.HitLayers = 0;
            Fire(recipe);
            TickUntilHit();

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(new TargetId(9), hits[0].TargetId);
            LogAssert.NoUnexpectedReceived();
        }

        Recipe Shot(string id)
        {
            var recipe = new Recipe
            {
                Id = id,
                Speed = 20f,
                Radius = 0.2f,
                LifetimeSeconds = 5f,
                PresentationId = "sphere"
            };
            world.Prewarm(recipe, 1);
            return recipe;
        }

        ProjectileId Fire(Recipe recipe)
        {
            return world.Spawn(new SpawnRequest { Recipe = recipe, Position = Vector3.zero, Direction = Vector3.forward });
        }

        void TickUntilHit()
        {
            for (int i = 0; i < 600 && hits.Count == 0; i++)
                world.Tick(Step);
        }

        List<TargetId> AreaTargets()
        {
            var ids = new List<TargetId>();
            for (int i = 0; i < hits.Count; i++)
            {
                if (hits[i].Source == HitSource.Area && !ids.Contains(hits[i].TargetId))
                    ids.Add(hits[i].TargetId);
            }

            return ids;
        }

        GameObject Cube(Vector3 position, int layer)
        {
            GameObject cube = scene.Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            cube.transform.position = position;
            cube.layer = layer;
            return cube;
        }

        void Dummy(Vector3 position, int layer, int targetId)
        {
            Cube(position, layer).AddComponent<TestDamageable>().TargetId = new TargetId(targetId);
        }
    }
}
