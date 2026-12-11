using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Veerdonk.ProjectileSystem.Tests
{
    /// <summary>Objects and worlds one Play Mode view test creates; <see cref="Dispose"/> removes them all.</summary>
    sealed class PlayModeScene : IDisposable
    {
        readonly List<Object> objects = new List<Object>();
        readonly List<ProjectileWorld> worlds = new List<ProjectileWorld>();

        public T Track<T>(T obj) where T : Object
        {
            objects.Add(obj);
            return obj;
        }

        public ProjectileWorld Track(ProjectileWorld world)
        {
            worlds.Add(world);
            return world;
        }

        public Transform PoolRoot()
        {
            return Track(new GameObject("TestPool")).transform;
        }

        public GameObject Dummy(Vector3 position, TargetId targetId)
        {
            GameObject dummy = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            dummy.name = "TestDummy";
            dummy.transform.position = position;
            dummy.AddComponent<TestDamageable>().TargetId = targetId;
            return dummy;
        }

        public void Dispose()
        {
            for (int i = worlds.Count - 1; i >= 0; i--)
                worlds[i].Dispose();
            worlds.Clear();

            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] != null)
                    Object.Destroy(objects[i]);
            }

            objects.Clear();
        }

        public static IEnumerator Settle()
        {
            Physics.SyncTransforms();
            yield return null;
        }

        /// <summary>The first active view under <paramref name="poolRoot"/>, or the first active one named <paramref name="name"/>.</summary>
        public static ProjectileView ActiveView(Transform poolRoot, string name = null)
        {
            ProjectileView[] views = poolRoot.GetComponentsInChildren<ProjectileView>(true);
            for (int i = 0; i < views.Length; i++)
            {
                ProjectileView view = views[i];
                if (view != null && view.gameObject.activeSelf && (name == null || view.gameObject.name == name))
                    return view;
            }

            return null;
        }

        public static void Tick(ProjectileWorld world, float seconds)
        {
            float elapsed = 0f;
            const float dt = 0.05f;
            while (elapsed < seconds)
            {
                world.Tick(dt);
                elapsed += dt;
            }
        }
    }

    sealed class TestDamageable : MonoBehaviour, IDamageable
    {
        public TargetId TargetId { get; set; }
    }
}
