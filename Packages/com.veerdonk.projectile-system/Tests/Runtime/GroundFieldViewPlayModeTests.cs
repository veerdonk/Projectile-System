using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Veerdonk.ProjectileSystem.Tests
{
    public sealed class GroundFieldViewPlayModeTests
    {
        PlayModeScene scene;

        [SetUp]
        public void SetUp()
        {
            scene = new PlayModeScene();
        }

        [TearDown]
        public void TearDown()
        {
            scene.Dispose();
        }

        [UnityTest]
        public IEnumerator PrefabFactory_RentsAuthoredMesh_AndReusesView()
        {
            Transform poolRoot = scene.PoolRoot();
            GameObject prefab = scene.Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            prefab.name = "ground-field-prefab";
            prefab.transform.localScale = new Vector3(3f, 0.05f, 3f);
            prefab.SetActive(false);

            var factory = new PrefabGroundFieldViewFactory(new Dictionary<string, GameObject>
            {
                ["puddle"] = prefab
            });
            ProjectileWorld world = scene.Track(new ProjectileWorld(poolRoot, viewFactory: null, factory));
            Recipe recipe = new Recipe
            {
                Id = "ground-prefab",
                Speed = 20f,
                Radius = 0.25f,
                LifetimeSeconds = 5f,
                PresentationId = "sphere",
                OnTravel = new IModifier[]
                {
                    new GroundField(2f, 0.25f, 3f, intervalSeconds: 0.5f, presentationId: "puddle")
                }
            };
            world.Prewarm(recipe, 1);

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.forward
            });
            yield return PlayModeScene.Settle();

            ProjectileView first = PlayModeScene.ActiveView(poolRoot, "GroundField");
            Assert.IsNotNull(first);
            Assert.IsFalse(first.ScaleToRadius);
            Assert.AreEqual(new Vector3(3f, 0.05f, 3f), first.transform.localScale);
            var filter = first.GetComponent<MeshFilter>();
            Assert.IsNotNull(filter);
            Assert.AreEqual("Cube", filter.sharedMesh.name);
            GameObject rented = first.gameObject;

            PlayModeScene.Tick(world, 0.5f);
            Assert.IsFalse(rented.activeSelf);

            world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = new Vector3(1f, 0f, 0f),
                Direction = Vector3.forward
            });
            yield return PlayModeScene.Settle();

            ProjectileView second = PlayModeScene.ActiveView(poolRoot, "GroundField");
            Assert.IsNotNull(second);
            Assert.AreSame(rented, second.gameObject);
            Assert.AreEqual(new Vector3(3f, 0.05f, 3f), second.transform.localScale);
        }
    }
}
