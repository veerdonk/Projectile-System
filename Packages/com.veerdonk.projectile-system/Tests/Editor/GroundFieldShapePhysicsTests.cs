using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class GroundFieldShapePhysicsTests
    {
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
        public void Rectangle_HitsColliders_InsideTheRectangleOnly()
        {
            Dummy(new Vector3(5f, 0.5f, 0.5f), 1);
            Dummy(new Vector3(7f, 0.5f, 0f), 2);
            Dummy(new Vector3(3f, 0.5f, 2f), 3);
            Dummy(new Vector3(-1.5f, 0.5f, 0f), 4);
            Recipe recipe = Carrier(new GroundField(0f, 2f, 3f, intervalSeconds: 0.5f)
            {
                Shape = GroundFieldShape.Rectangle,
                Length = 6f,
                Width = 2f
            });
            PhysicsTestScene.Settle();

            Plant(recipe, Vector3.right);

            CollectionAssert.AreEquivalent(new[] { new TargetId(1) }, AreaTargets());
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Sector_HitsColliders_InsideTheConeOnly()
        {
            Dummy(Quaternion.AngleAxis(20f, Vector3.up) * Vector3.forward * 4f + Vector3.up * 0.5f, 1);
            Dummy(Quaternion.AngleAxis(50f, Vector3.up) * Vector3.forward * 4f + Vector3.up * 0.5f, 2);
            Dummy(new Vector3(0f, 0.5f, 6f), 3);
            Recipe recipe = Carrier(new GroundField(0f, 2f, 3f, intervalSeconds: 0.5f)
            {
                Shape = GroundFieldShape.Sector,
                Length = 5f,
                AngleDegrees = 60f
            });
            PhysicsTestScene.Settle();

            Plant(recipe, Vector3.forward);

            CollectionAssert.AreEquivalent(new[] { new TargetId(1) }, AreaTargets());
            LogAssert.NoUnexpectedReceived();
        }

        Recipe Carrier(GroundField field)
        {
            var recipe = new Recipe
            {
                Id = "ground-shape-play",
                Speed = 0f,
                Radius = 0.25f,
                LifetimeSeconds = 5f,
                PresentationId = "sphere",
                OnExpire = new IModifier[] { field }
            };
            world.Prewarm(recipe, 1);
            return recipe;
        }

        void Plant(Recipe recipe, Vector3 direction)
        {
            ProjectileId id = world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = new Vector3(0f, 0.5f, 0f),
                Direction = direction
            });
            world.Despawn(id);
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

        void Dummy(Vector3 position, int targetId)
        {
            GameObject dummy = scene.Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            dummy.transform.position = position;
            dummy.AddComponent<TestDamageable>().TargetId = new TargetId(targetId);
        }
    }
}
