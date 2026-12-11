using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Veerdonk.ProjectileSystem.Tests
{
    public sealed class ViewFactoryPlayModeTests
    {
        PlayModeScene scene;
        Transform poolRoot;
        ProjectileWorld world;

        [SetUp]
        public void SetUp()
        {
            scene = new PlayModeScene();
            poolRoot = scene.PoolRoot();
            var factory = new PrefabViewFactory(new Dictionary<string, GameObject>
            {
                ["cube"] = PrefabTemplate(PrimitiveType.Cube, "cube-prefab"),
                ["sphere"] = PrefabTemplate(PrimitiveType.Sphere, "sphere-prefab")
            });
            world = scene.Track(new ProjectileWorld(poolRoot, factory));
        }

        [TearDown]
        public void TearDown()
        {
            scene.Dispose();
            world = null;
        }

        [UnityTest]
        public IEnumerator CubePresentation_RentsCubeView_HitsTarget()
        {
            yield return AssertPresentationHits("cube", "Cube");
        }

        [UnityTest]
        public IEnumerator SpherePresentation_RentsSphereView_HitsTarget()
        {
            yield return AssertPresentationHits("sphere", "Sphere");
        }

        [UnityTest]
        public IEnumerator ReturnToPool_ReusesSameViewGameObject()
        {
            scene.Dummy(new Vector3(0f, 0f, 4f), new TargetId(3));
            Recipe recipe = CreateRecipe("cube-reuse", "cube");
            world.Prewarm(recipe, 1);
            int availableBefore = world.AvailableCount;

            Spawn(recipe);
            yield return PlayModeScene.Settle();

            ProjectileView first = PlayModeScene.ActiveView(poolRoot);
            Assert.IsNotNull(first);
            GameObject rented = first.gameObject;

            TickUntilIdle(1f);
            Assert.AreEqual(0, world.ActiveCount);
            Assert.AreEqual(availableBefore, world.AvailableCount);
            Assert.IsFalse(rented.activeSelf);

            Spawn(recipe);
            yield return PlayModeScene.Settle();

            ProjectileView second = PlayModeScene.ActiveView(poolRoot);
            Assert.IsNotNull(second);
            Assert.AreSame(rented, second.gameObject);
        }

        [UnityTest]
        public IEnumerator UnknownPresentationId_FallsBackToSphere()
        {
            scene.Dummy(new Vector3(0f, 0f, 4f), new TargetId(4));
            Recipe recipe = CreateRecipe("missing-view", "missing");
            world.Prewarm(recipe, 1);

            Spawn(recipe);
            yield return PlayModeScene.Settle();

            ProjectileView view = PlayModeScene.ActiveView(poolRoot);
            Assert.IsNotNull(view);
            AssertMeshName(view, "Sphere");
        }

        IEnumerator AssertPresentationHits(string presentationId, string expectedMesh)
        {
            scene.Dummy(new Vector3(0f, 0f, 4f), new TargetId(7));
            Recipe recipe = CreateRecipe(presentationId + "-shot", presentationId);
            world.Prewarm(recipe, 4);

            HitInfo? seen = null;
            world.Hit += info => seen = info;

            Spawn(recipe);
            yield return PlayModeScene.Settle();

            ProjectileView view = PlayModeScene.ActiveView(poolRoot);
            Assert.IsNotNull(view);
            AssertMeshName(view, expectedMesh);

            TickUntilIdle(1f);

            Assert.IsTrue(seen.HasValue);
            Assert.AreEqual(HitKind.Target, seen.Value.Kind);
            Assert.AreEqual(new TargetId(7), seen.Value.TargetId);
        }

        void Spawn(Recipe recipe)
        {
            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });
        }

        void TickUntilIdle(float maxSeconds)
        {
            float elapsed = 0f;
            const float dt = 0.05f;
            while (elapsed < maxSeconds && world.ActiveCount > 0)
            {
                world.Tick(dt);
                elapsed += dt;
            }
        }

        GameObject PrefabTemplate(PrimitiveType primitive, string name)
        {
            GameObject prefab = scene.Track(GameObject.CreatePrimitive(primitive));
            prefab.name = name;
            prefab.transform.localScale = Vector3.one * 0.5f;
            prefab.SetActive(false);
            return prefab;
        }

        static Recipe CreateRecipe(string id, string presentationId)
        {
            return new Recipe
            {
                Id = id,
                Speed = 20f,
                Radius = 0.25f,
                LifetimeSeconds = 5f,
                PresentationId = presentationId
            };
        }

        static void AssertMeshName(ProjectileView view, string expected)
        {
            var filter = view.GetComponent<MeshFilter>();
            Assert.IsNotNull(filter);
            Assert.IsNotNull(filter.sharedMesh);
            Assert.AreEqual(expected, filter.sharedMesh.name);
        }
    }
}
