using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class NestedSpawnQueueTests
    {
        sealed class Queue : IModifier
        {
            readonly Recipe child;
            readonly int count;

            public Queue(Recipe child, int count)
            {
                this.child = child;
                this.count = count;
            }

            public void Apply(ModifierContext context)
            {
                for (int i = 0; i < count; i++)
                    context.RequestSpawn(child, context.Position, Vector3.forward);
            }
        }

        sealed class Scene
        {
            public readonly List<string> Order = new List<string>();
            public readonly Dictionary<ProjectileId, int> Children = new Dictionary<ProjectileId, int>();
            public readonly Dictionary<ProjectileId, string> Labels = new Dictionary<ProjectileId, string>();
            public ProjectileId Bystander;
            public bool ShooterKeptInsideNested;
            public ProjectileWorld World;

            public int Count(string label)
            {
                int count = 0;
                for (int i = 0; i < Order.Count; i++)
                {
                    if (Order[i] == label)
                        count++;
                }
                return count;
            }
        }

        [Test]
        public void DespawnFromAHandlerInsideANestedSpawn_SpawnsEveryRequestOnce()
        {
            Scene scene = Run(depth: 1, check: AssertTree);
            CollectionAssert.AreEqual(
                new[] { "root", "a", "b", "bc", "bc", "g", "g", "g", "g", "g", "g", "a" },
                scene.Order);
        }

        [Test]
        public void DespawnFromAHandlerTwoNestedSpawnsDeep_SpawnsEveryRequestOnce()
        {
            Scene scene = Run(depth: 2, check: AssertTree);
            Assert.AreEqual(1, scene.Count("outer-b"));
            Assert.AreEqual("a", scene.Order[scene.Order.Count - 1]);
            Assert.AreEqual(1, scene.Count("root"));
            Assert.AreEqual(2, scene.Count("a"));
            Assert.AreEqual(1, scene.Count("b"));
            Assert.AreEqual(4, scene.Count("bc"));
            Assert.AreEqual(12, scene.Count("g"));
        }

        [Test]
        public void ShotRetiredInsideANestedSpawn_IsReleasedAtTheOuterFlush()
        {
            Run(depth: 1, check: scene =>
            {
                AssertTree(scene);
                Assert.IsTrue(scene.ShooterKeptInsideNested);
                Assert.IsFalse(((IDictionary)Catalog(scene.World, "shooters")).Contains(scene.Bystander));
                SimulationBridge bridge = (SimulationBridge)typeof(ProjectileWorld)
                    .GetField("bridge", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(scene.World);
                Assert.AreEqual(0, bridge.RetiredIds.Count);
            });
        }

        static void AssertTree(Scene scene)
        {
            Assert.AreEqual(1, scene.Count("root"));
            Assert.AreEqual(2, scene.Count("a"));
            foreach (KeyValuePair<ProjectileId, string> entry in scene.Labels)
            {
                scene.Children.TryGetValue(entry.Key, out int children);
                switch (entry.Value)
                {
                    case "root":
                    case "b":
                    case "outer-b":
                        Assert.AreEqual(2, children, entry.Value);
                        break;
                    case "bc":
                        Assert.AreEqual(3, children, entry.Value);
                        break;
                    default:
                        Assert.AreEqual(0, children, entry.Value);
                        break;
                }
            }
        }

        static Scene Run(int depth, System.Action<Scene> check)
        {
            Recipe grand = SimulationTestHelper.CreateRecipe("nested-queue-g", lifetime: 5f);
            Recipe bc = SimulationTestHelper.CreateRecipe("nested-queue-bc", lifetime: 5f, onSpawn: new IModifier[] { new Queue(grand, 3) });
            Recipe b = SimulationTestHelper.CreateRecipe("nested-queue-b", lifetime: 5f, onSpawn: new IModifier[] { new Queue(bc, 2) });
            Recipe outerB = SimulationTestHelper.CreateRecipe("nested-queue-outer-b", lifetime: 5f, onSpawn: new IModifier[] { new Queue(bc, 2) });
            Recipe a = SimulationTestHelper.CreateRecipe("nested-queue-a", lifetime: 5f);
            Recipe root = SimulationTestHelper.CreateRecipe("nested-queue-root", lifetime: 5f, onSpawn: new IModifier[] { new Queue(a, 2) });
            Recipe bystander = SimulationTestHelper.CreateRecipe("nested-queue-bystander", lifetime: 5f);
            var labels = new Dictionary<Recipe, string>
            {
                { grand, "g" }, { bc, "bc" }, { b, "b" }, { outerB, "outer-b" }, { a, "a" }, { root, "root" }
            };

            var scene = new Scene();
            (ProjectileWorld world, ScriptedHitQuery _) = SimulationTestHelper.CreateWorld(root);
            scene.World = world;
            using (world)
            {
                scene.Bystander = world.Spawn(new SpawnRequest
                {
                    Recipe = bystander,
                    Position = new Vector3(50f, 0f, 0f),
                    Direction = Vector3.right,
                    IgnoreTargetSet = true,
                    IgnoreTarget = new TargetId(7)
                });

                bool spawnedFromA = false;
                bool spawnedFromOuterB = false;
                bool despawned = false;
                world.Spawned += info =>
                {
                    if (!labels.TryGetValue(info.Recipe, out string label))
                        return;
                    scene.Order.Add(label);
                    scene.Labels[info.InstanceId] = label;
                    scene.Children.TryGetValue(info.ParentId, out int count);
                    scene.Children[info.ParentId] = count + 1;

                    if (label == "a" && !spawnedFromA)
                    {
                        spawnedFromA = true;
                        Fire(world, depth == 1 ? b : outerB);
                    }
                    else if (label == "outer-b" && !spawnedFromOuterB)
                    {
                        spawnedFromOuterB = true;
                        Fire(world, b);
                    }
                    else if (label == "bc" && !despawned)
                    {
                        despawned = true;
                        world.Despawn(scene.Bystander);
                        scene.ShooterKeptInsideNested = ((IDictionary)Catalog(world, "shooters")).Contains(scene.Bystander);
                    }
                };

                Fire(world, root);

                Assert.IsTrue(despawned);
                Assert.IsFalse(world.TryGetState(scene.Bystander, out _, out _, out _));
                check(scene);
                return scene;
            }
        }

        static void Fire(ProjectileWorld world, Recipe recipe)
        {
            world.Spawn(new SpawnRequest { Recipe = recipe, Position = Vector3.zero, Direction = Vector3.forward });
        }

        static object Catalog(ProjectileWorld world, string name)
        {
            object catalog = typeof(ProjectileWorld).GetField("hitTargets", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(world);
            FieldInfo field = catalog.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, name);
            return field.GetValue(catalog);
        }
    }
}
