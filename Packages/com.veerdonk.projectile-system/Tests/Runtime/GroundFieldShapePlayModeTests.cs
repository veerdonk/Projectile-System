using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Veerdonk.ProjectileSystem.Tests
{
    public sealed class GroundFieldShapePlayModeTests
    {
        PlayModeScene scene;
        Transform poolRoot;
        ProjectileWorld world;

        [SetUp]
        public void SetUp()
        {
            scene = new PlayModeScene();
            poolRoot = scene.PoolRoot();
            world = scene.Track(new ProjectileWorld(poolRoot));
        }

        [TearDown]
        public void TearDown()
        {
            scene.Dispose();
            world = null;
        }

        [UnityTest]
        public IEnumerator PrimitiveViews_TakeTheShape_AndPoolPerShape()
        {
            Recipe rectangle = Carrier(new GroundField(0f, 0.25f, 3f, intervalSeconds: 0.5f)
            {
                Shape = GroundFieldShape.Rectangle,
                Length = 6f,
                Width = 2f
            });
            Recipe sector = Carrier(new GroundField(0f, 0.25f, 3f, intervalSeconds: 0.5f)
            {
                Shape = GroundFieldShape.Sector,
                Length = 5f,
                AngleDegrees = 90f
            });
            Recipe disk = Carrier(new GroundField(2f, 0.25f, 3f, intervalSeconds: 0.5f));
            yield return PlayModeScene.Settle();

            Plant(rectangle, Vector3.right);
            ProjectileView box = ActiveFieldView();
            Assert.IsNotNull(box);
            Assert.AreEqual(new Vector3(3f, 0f, 0f), box.transform.position);
            Assert.AreEqual(new Vector3(2f, PrimitiveGroundFieldViewFactory.DiskHalfHeight * 2f, 6f), box.transform.localScale);
            Assert.Less(Vector3.Angle(Vector3.right, box.transform.forward), 0.01f);
            Assert.AreEqual(24, box.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            GameObject boxObject = box.gameObject;
            TickFieldAway();

            Plant(disk, Vector3.right);
            ProjectileView diskView = ActiveFieldView();
            Assert.AreNotSame(boxObject, diskView.gameObject);
            Assert.AreEqual(new Vector3(4f, PrimitiveGroundFieldViewFactory.DiskHalfHeight, 4f), diskView.transform.localScale);
            TickFieldAway();

            Plant(sector, Vector3.forward);
            ProjectileView fan = ActiveFieldView();
            Assert.AreEqual(Vector3.zero, fan.transform.position);
            Assert.AreEqual(5f, fan.transform.localScale.x, 1e-5f);
            Mesh mesh = fan.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual("GroundFieldSector", mesh.name);
            Assert.AreEqual(1f, mesh.bounds.max.z, 1e-4f);
            Assert.AreEqual(Mathf.Sin(45f * Mathf.Deg2Rad), mesh.bounds.max.x, 1e-4f);
            TickFieldAway();

            Plant(rectangle, Vector3.forward);
            Assert.AreSame(boxObject, ActiveFieldView().gameObject);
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

        ProjectileView ActiveFieldView()
        {
            return PlayModeScene.ActiveView(poolRoot, "GroundField");
        }

        void TickFieldAway()
        {
            for (int i = 0; i < 10; i++)
                world.Tick(0.05f);
        }
    }
}
