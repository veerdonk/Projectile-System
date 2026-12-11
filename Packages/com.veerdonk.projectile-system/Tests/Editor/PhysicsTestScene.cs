using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    /// <summary>Objects and worlds one real-physics test creates; <see cref="Dispose"/> removes them all.</summary>
    sealed class PhysicsTestScene : IDisposable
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

        /// <summary>A world with views, pooled under a new tracked root.</summary>
        public ProjectileWorld World(out Transform poolRoot)
        {
            poolRoot = Track(new GameObject("TestPool")).transform;
            return Track(new ProjectileWorld(poolRoot));
        }

        public ProjectileWorld World()
        {
            return World(out _);
        }

        public GameObject Cube(Vector3 position, float scale = 1f, string name = "TestWorld")
        {
            GameObject cube = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            cube.name = name;
            cube.transform.position = position;
            cube.transform.localScale = Vector3.one * scale;
            return cube;
        }

        public GameObject Dummy(Vector3 position, TargetId targetId, float scale = 1f)
        {
            GameObject dummy = Cube(position, scale, "TestDummy");
            dummy.AddComponent<TestDamageable>().TargetId = targetId;
            return dummy;
        }

        public void Dispose()
        {
            for (int i = worlds.Count - 1; i >= 0; i--)
                worlds[i].Dispose();
            worlds.Clear();

            for (int i = objects.Count - 1; i >= 0; i--)
            {
                if (objects[i] != null)
                    Object.DestroyImmediate(objects[i]);
            }

            objects.Clear();
        }

        public static void Settle()
        {
            Physics.SyncTransforms();
        }

        public static Recipe CreateRecipe(string id, float speed, float lifetime, float radius = 0.25f)
        {
            return new Recipe
            {
                Id = id,
                Speed = speed,
                Radius = radius,
                LifetimeSeconds = lifetime,
                PresentationId = "sphere"
            };
        }

        public static bool TryFindRecipe(ProjectileWorld world, string recipeId, out Vector3 position, out Vector3 velocity)
        {
            for (int i = 0; ; i++)
            {
                if (!world.TryGetActiveAt(i, out _, out Vector3 at, out Vector3 vel, out Recipe recipe))
                    break;
                if (recipe.Id != recipeId)
                    continue;

                position = at;
                velocity = vel;
                return true;
            }

            position = default;
            velocity = default;
            return false;
        }

        public static void TickUntilIdle(ProjectileWorld world, float maxSeconds)
        {
            TickUntil(world, maxSeconds, w => w.ActiveCount == 0);
        }

        public static void TickUntil(ProjectileWorld world, float maxSeconds, Predicate<ProjectileWorld> done, float dt = 0.05f)
        {
            float elapsed = 0f;
            while (elapsed < maxSeconds && !done(world))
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
