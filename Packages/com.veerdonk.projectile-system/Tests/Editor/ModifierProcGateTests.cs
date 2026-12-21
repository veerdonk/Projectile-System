using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class ModifierProcGateTests
    {
        sealed class ScriptedGate : IModifierProcGate
        {
            public readonly List<ModifierProc> Asked = new List<ModifierProc>();
            public Func<ModifierProc, int> Answer = _ => 1;

            public int Procs(in ModifierProc proc)
            {
                Asked.Add(proc);
                return Answer(proc);
            }
        }

        sealed class CountingGate : IModifierProcGate
        {
            public int Asked;

            public int Procs(in ModifierProc proc)
            {
                Asked++;
                return 2;
            }
        }

        static ProjectileId Fire(ProjectileWorld world, Recipe recipe, Vector3 direction = default)
        {
            return world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = direction == default ? Vector3.forward : direction
            });
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        public void AreaEffect_OnHit_BurstsOncePerProc(int answer, int bursts)
        {
            var area = new AreaEffect(5f, 2f);
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-area", speed: 20f, onHit: new IModifier[] { area });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => answer };
                world.ProcGate = gate;
                var burstsSeen = new List<AreaBurstInfo>();
                var areaHits = new List<HitInfo>();
                var direct = new List<HitInfo>();
                world.AreaBurst += burstsSeen.Add;
                world.Hit += info => (info.Source == HitSource.Area ? areaHits : direct).Add(info);
                hits.AddOverlapTarget(new TargetId(7), new Vector3(1f, 0f, 2f));

                ProjectileId id = Fire(world, recipe);
                hits.Queue(HitKind.Target, new Vector3(0f, 0f, 2f), Vector3.back, new TargetId(1));
                world.Tick(0.1f);

                Assert.AreEqual(bursts, burstsSeen.Count);
                Assert.AreEqual(bursts, areaHits.Count);
                Assert.AreEqual(1, direct.Count);
                Assert.AreEqual(1, gate.Asked.Count);
                ModifierProc asked = gate.Asked[0];
                Assert.AreEqual(id, asked.InstanceId);
                Assert.AreSame(area, asked.Modifier);
                Assert.AreEqual(RecipeStage.OnHit, asked.Stage);
                Assert.IsTrue(asked.HasHit);
                Assert.AreEqual(new TargetId(1), asked.Hit.TargetId);
                Assert.AreEqual(0, asked.MultiplyDepth);
            }
        }

        [Test]
        public void NoGate_AppliesEveryModifierOnce()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "gate-none",
                speed: 20f,
                onHit: new IModifier[] { new AreaEffect(5f, 2f), new ApplyStatus(new DummyStatusEffect()) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                Assert.IsNull(world.ProcGate);
                int bursts = 0;
                int statuses = 0;
                world.AreaBurst += _ => bursts++;
                world.StatusApplied += _ => statuses++;

                Fire(world, recipe);
                hits.Queue(HitKind.Target, new Vector3(0f, 0f, 2f), Vector3.back, new TargetId(1));
                world.Tick(0.1f);

                Assert.AreEqual(1, bursts);
                Assert.AreEqual(1, statuses);
            }
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        public void GroundField_OnHit_PlantsOncePerProc(int answer, int fields)
        {
            var ground = new GroundField(2f, 1f, 3f, intervalSeconds: 0.5f);
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-ground", speed: 20f, onHit: new IModifier[] { ground });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => answer };
                world.ProcGate = gate;
                var planted = new List<GroundFieldInfo>();
                world.GroundFieldPlanted += planted.Add;

                Fire(world, recipe);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(fields, planted.Count);
                Assert.AreEqual(1, gate.Asked.Count);
                Assert.AreSame(ground, gate.Asked[0].Modifier);
                Assert.AreEqual(HitKind.World, gate.Asked[0].Hit.Kind);
            }
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        public void ApplyStatus_OnHit_RequestsOncePerProc(int answer, int statuses)
        {
            var status = new ApplyStatus(new DummyStatusEffect());
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-status", speed: 20f, onHit: new IModifier[] { status });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => answer };
                world.ProcGate = gate;
                var applied = new List<StatusInfo>();
                world.StatusApplied += applied.Add;

                Fire(world, recipe);
                hits.Queue(HitKind.Target, new Vector3(0f, 0f, 2f), Vector3.back, new TargetId(3));
                world.Tick(0.1f);

                Assert.AreEqual(statuses, applied.Count);
                for (int i = 0; i < applied.Count; i++)
                    Assert.AreEqual(new TargetId(3), applied[i].TargetId);
                Assert.AreEqual(1, gate.Asked.Count);
            }
        }

        [TestCase(0, 0)]
        [TestCase(1, 2)]
        [TestCase(2, 4)]
        public void Multiply_OnHit_SpawnsCountChildrenPerProc(int answer, int children)
        {
            Recipe child = SimulationTestHelper.CreateRecipe("gate-multiply-child", speed: 8f, lifetime: 2f);
            var multiply = new Multiply(2, child);
            Recipe parent = SimulationTestHelper.CreateRecipe("gate-multiply", speed: 20f, onHit: new IModifier[] { multiply });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(parent);
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => answer };
                world.ProcGate = gate;
                int spawnedChildren = 0;
                world.Spawned += info =>
                {
                    if (info.Cause == SpawnCause.Multiply)
                        spawnedChildren++;
                };

                Fire(world, parent);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(children, spawnedChildren);
                Assert.AreEqual(children, world.ActiveCount);
                Assert.AreEqual(1, gate.Asked.Count);
            }
        }

        [Test]
        public void Multiply_WithSpentGenerations_IsNotAsked()
        {
            Recipe child = SimulationTestHelper.CreateRecipe("gate-spent-child", speed: 8f, lifetime: 2f);
            Recipe parent = SimulationTestHelper.CreateRecipe("gate-spent", speed: 20f);
            parent.OnHit = new IModifier[] { new Multiply(1, parent) };
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(parent);
            using (world)
            {
                var gate = new ScriptedGate();
                world.ProcGate = gate;
                ProjectileId childId = default;
                world.Spawned += info =>
                {
                    if (info.Cause == SpawnCause.Multiply)
                        childId = info.InstanceId;
                };

                Fire(world, parent);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);
                Assert.AreEqual(1, gate.Asked.Count);

                hits.QueueFor(childId, HitKind.World, new Vector3(0f, 0f, 1f), Vector3.forward);
                world.Tick(0.1f);

                Assert.AreEqual(1, gate.Asked.Count);
                Assert.AreEqual(0, world.ActiveCount);
            }
        }

        static List<SpawnInfo> SplitOnWorldHit(Multiply multiply, int? answer, Action<ProjectileWorld> setup = null)
        {
            Recipe parent = SimulationTestHelper.CreateRecipe("gate-split", speed: 20f, onHit: new IModifier[] { multiply });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(parent);
            using (world)
            {
                if (answer.HasValue)
                    world.ProcGate = new ScriptedGate { Answer = _ => answer.Value };
                setup?.Invoke(world);
                var children = new List<SpawnInfo>();
                world.Spawned += info =>
                {
                    if (info.Cause == SpawnCause.Multiply)
                        children.Add(info);
                };

                Fire(world, parent);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);
                return children;
            }
        }

        static void AssertSameLayout(List<SpawnInfo> expected, List<SpawnInfo> actual)
        {
            Assert.AreEqual(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.Less((expected[i].Position - actual[i].Position).magnitude, 1e-5f, "position of child " + i);
                Assert.Less((expected[i].Direction - actual[i].Direction).magnitude, 1e-5f, "direction of child " + i);
            }
        }

        static void AssertDistinctPositions(List<SpawnInfo> children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                for (int j = i + 1; j < children.Count; j++)
                    Assert.Greater((children[i].Position - children[j].Position).magnitude, 1e-3f, "children " + i + " and " + j);
            }
        }

        static GridMultiplyPattern FiveCellGrid()
        {
            var grid = new GridMultiplyPattern();
            grid.AssignLayout(3, 2f, new[] { 0, 2, 0, 5, 1, 3, 0, 4, 0 });
            return grid;
        }

        [TestCase("square")]
        [TestCase("circle")]
        public void Multiply_TwoProcs_LaysOutTwiceTheCountInOnePattern(string patternName)
        {
            Recipe child = SimulationTestHelper.CreateRecipe("gate-layout-child", speed: 8f, lifetime: 2f);
            Func<IMultiplyPattern> pattern = () => patternName == "square" ? (IMultiplyPattern)new SquarePattern() : new CirclePattern();

            List<SpawnInfo> procced = SplitOnWorldHit(new Multiply(3, child, 1f, pattern()), 2);
            List<SpawnInfo> larger = SplitOnWorldHit(new Multiply(6, child, 1f, pattern()), null);

            Assert.AreEqual(6, procced.Count);
            AssertDistinctPositions(procced);
            AssertSameLayout(larger, procced);
        }

        [Test]
        public void Multiply_TwoProcs_RandomCircle_PlacesEveryChildApart()
        {
            Recipe child = SimulationTestHelper.CreateRecipe("gate-random-child", speed: 8f, lifetime: 2f);

            List<SpawnInfo> procced = SplitOnWorldHit(new Multiply(3, child, 3f, new RandomCirclePattern()), 2);

            Assert.AreEqual(6, procced.Count);
            AssertDistinctPositions(procced);
        }

        [Test]
        public void Multiply_Procs_OnAGrid_TakeTheNextNumberedCellsThenStop()
        {
            Recipe child = SimulationTestHelper.CreateRecipe("gate-grid-child", speed: 8f, lifetime: 2f);

            List<SpawnInfo> twice = SplitOnWorldHit(new Multiply(2, child, 20f, FiveCellGrid()), 2);
            List<SpawnInfo> fourCells = SplitOnWorldHit(new Multiply(4, child, 20f, FiveCellGrid()), null);
            List<SpawnInfo> thrice = SplitOnWorldHit(new Multiply(2, child, 20f, FiveCellGrid()), 3);
            List<SpawnInfo> fiveCells = SplitOnWorldHit(new Multiply(5, child, 20f, FiveCellGrid()), null);

            Assert.AreEqual(4, twice.Count);
            AssertDistinctPositions(twice);
            AssertSameLayout(fourCells, twice);
            Assert.AreEqual(5, thrice.Count);
            AssertSameLayout(fiveCells, thrice);
        }

        [TestCase("square")]
        [TestCase("grid")]
        public void Multiply_OneProc_KeepsTheUngatedLayout(string patternName)
        {
            Recipe child = SimulationTestHelper.CreateRecipe("gate-one-child", speed: 8f, lifetime: 2f);
            Func<IMultiplyPattern> pattern = () => patternName == "square" ? (IMultiplyPattern)new SquarePattern() : FiveCellGrid();

            List<SpawnInfo> gated = SplitOnWorldHit(new Multiply(3, child, 1f, pattern()), 1);
            List<SpawnInfo> ungated = SplitOnWorldHit(new Multiply(3, child, 1f, pattern()), null);

            Assert.AreEqual(3, gated.Count);
            AssertSameLayout(ungated, gated);
        }

        [Test]
        public void Multiply_ZeroProcs_SpawnsNoChildren()
        {
            Recipe child = SimulationTestHelper.CreateRecipe("gate-zero-child", speed: 8f, lifetime: 2f);

            Assert.AreEqual(0, SplitOnWorldHit(new Multiply(3, child, 1f), 0).Count);
        }

        [Test]
        public void Multiply_TwoProcs_LocksRotateOverEveryChild()
        {
            Recipe child = SimulationTestHelper.CreateRecipe("gate-lock-child", speed: 8f, lifetime: 2f);
            var multiply = new Multiply(2, child, 1f, null, MultiplyDirection.Surface, 10f);
            var locks = new List<TargetId>();

            List<SpawnInfo> children = SplitOnWorldHit(multiply, 2, w =>
            {
                for (int i = 1; i <= 4; i++)
                    w.SetHomingCandidate(new TargetId(i), new Vector3(i, 0f, 2f));
                w.HomingLocked += info => locks.Add(info.TargetId);
            });

            Assert.AreEqual(4, children.Count);
            CollectionAssert.AreEqual(new[] { new TargetId(1), new TargetId(2), new TargetId(3), new TargetId(4) }, locks);
        }

        [TestCase(0, HitOutcome.Ended, 0, 2)]
        [TestCase(1, HitOutcome.Pierced, 1, 1)]
        [TestCase(2, HitOutcome.Pierced, 1, 2)]
        public void Pierce_TargetHit_EndsSpendsOrKeepsCharge(int answer, HitOutcome outcome, int active, int pierceLeft)
        {
            var pierce = new Pierce(2);
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-pierce", speed: 20f, onHit: new IModifier[] { pierce });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => answer };
                world.ProcGate = gate;
                var seen = new List<HitInfo>();
                world.Hit += seen.Add;

                ProjectileId id = Fire(world, recipe);
                hits.Queue(HitKind.Target, new Vector3(0f, 0f, 2f), Vector3.back, new TargetId(1));
                world.Tick(0.1f);

                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(outcome, seen[0].Outcome);
                Assert.AreEqual(active, world.ActiveCount);
                if (active > 0)
                {
                    Assert.IsTrue(world.TryGetRemaining(id, out int pierceNow, out _));
                    Assert.AreEqual(pierceLeft, pierceNow);
                }

                Assert.AreEqual(1, gate.Asked.Count);
                Assert.AreSame(pierce, gate.Asked[0].Modifier);
            }
        }

        [Test]
        public void Pierce_WorldHit_IsNotAsked()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-pierce-world", speed: 20f, onHit: new IModifier[] { new Pierce(2) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate();
                world.ProcGate = gate;

                Fire(world, recipe);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(0, gate.Asked.Count);
                Assert.AreEqual(0, world.ActiveCount);
            }
        }

        [Test]
        public void Pierce_NoChargeLeft_IsNotAsked()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-pierce-spent", speed: 20f, onHit: new IModifier[] { new Pierce(1) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate();
                world.ProcGate = gate;

                Fire(world, recipe);
                hits.Queue(HitKind.Target, new Vector3(0f, 0f, 2f), Vector3.back, new TargetId(1));
                world.Tick(0.1f);
                hits.Queue(HitKind.Target, new Vector3(0f, 0f, 4f), Vector3.back, new TargetId(2));
                world.Tick(0.1f);

                Assert.AreEqual(1, gate.Asked.Count);
                Assert.AreEqual(0, world.ActiveCount);
            }
        }

        [TestCase(0, HitOutcome.Ended, 0, 2)]
        [TestCase(1, HitOutcome.Bounced, 1, 1)]
        [TestCase(2, HitOutcome.Bounced, 1, 2)]
        public void Bounce_Hit_EndsSpendsOrKeepsCharge(int answer, HitOutcome outcome, int active, int bounceLeft)
        {
            var bounce = new Bounce(2);
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-bounce", speed: 20f, onHit: new IModifier[] { bounce });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => answer };
                world.ProcGate = gate;
                var seen = new List<HitInfo>();
                world.Hit += seen.Add;

                ProjectileId id = Fire(world, recipe);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(outcome, seen[0].Outcome);
                Assert.AreEqual(active, world.ActiveCount);
                if (active > 0)
                {
                    Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounceNow));
                    Assert.AreEqual(bounceLeft, bounceNow);
                    List<(ProjectileId id, Vector3 position, Vector3 velocity, Recipe recipe)> live =
                        SimulationTestHelper.CollectActive(world);
                    Assert.Less(live[0].velocity.z, 0f);
                }

                Assert.AreEqual(1, gate.Asked.Count);
                Assert.AreSame(bounce, gate.Asked[0].Modifier);
            }
        }

        [TestCase(3, 0, 2)]
        [TestCase(3, 1, 3)]
        [TestCase(3, 2, 4)]
        [TestCase(2, 0, 1)]
        [TestCase(1, 2, 2)]
        [TestCase(0, 0, 1)]
        public void Multicast_OnSpawn_ChangesExtrasByProcs(int count, int answer, int total)
        {
            Recipe extra = SimulationTestHelper.CreateRecipe("gate-multicast-extra", speed: 12f, lifetime: 2f);
            var multicast = new Multicast(count, extra);
            Recipe parent = SimulationTestHelper.CreateRecipe("gate-multicast", speed: 20f, onSpawn: new IModifier[] { multicast });
            ProjectileWorld world = SimulationTestHelper.CreateWorld(parent).world;
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => answer };
                world.ProcGate = gate;

                ProjectileId original = Fire(world, parent);

                Assert.AreEqual(total, world.ActiveCount);
                Assert.IsTrue(world.TryGetRemaining(original, out _, out _));
                Assert.AreEqual(1, gate.Asked.Count);
                Assert.AreSame(multicast, gate.Asked[0].Modifier);
                Assert.AreEqual(RecipeStage.OnSpawn, gate.Asked[0].Stage);
                Assert.IsFalse(gate.Asked[0].HasHit);
            }
        }

        [Test]
        public void MultiplyDepth_IsTwoForAChildOfAChild()
        {
            Recipe grandchild = SimulationTestHelper.CreateRecipe(
                "gate-depth-grandchild",
                speed: 8f,
                onHit: new IModifier[] { new AreaEffect(1f, 1f) });
            Recipe child = SimulationTestHelper.CreateRecipe(
                "gate-depth-child",
                speed: 8f,
                onHit: new IModifier[] { new Multiply(1, grandchild) });
            Recipe parent = SimulationTestHelper.CreateRecipe(
                "gate-depth",
                speed: 20f,
                onHit: new IModifier[] { new Multiply(1, child) });
            parent.MultiplyGenerations = 2;
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(parent);
            using (world)
            {
                var gate = new ScriptedGate();
                world.ProcGate = gate;
                var children = new List<ProjectileId>();
                world.Spawned += info =>
                {
                    if (info.Cause == SpawnCause.Multiply)
                        children.Add(info.InstanceId);
                };

                ProjectileId first = Fire(world, parent);
                hits.QueueFor(first, HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);
                Assert.AreEqual(1, children.Count);

                hits.QueueFor(children[0], HitKind.World, new Vector3(0f, 0f, 1f), Vector3.forward);
                world.Tick(0.1f);
                Assert.AreEqual(2, children.Count);

                hits.QueueFor(children[1], HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(3, gate.Asked.Count);
                Assert.AreEqual(first, gate.Asked[0].InstanceId);
                Assert.AreEqual(0, gate.Asked[0].MultiplyDepth);
                Assert.AreEqual(children[0], gate.Asked[1].InstanceId);
                Assert.AreEqual(1, gate.Asked[1].MultiplyDepth);
                Assert.AreEqual(children[1], gate.Asked[2].InstanceId);
                Assert.AreEqual(2, gate.Asked[2].MultiplyDepth);
                Assert.IsInstanceOf<AreaEffect>(gate.Asked[2].Modifier);
            }
        }

        [Test]
        public void MulticastExtraOfAChild_KeepsTheChildsDepth()
        {
            Recipe extra = SimulationTestHelper.CreateRecipe(
                "gate-depth-extra",
                speed: 8f,
                onHit: new IModifier[] { new AreaEffect(1f, 1f) });
            Recipe child = SimulationTestHelper.CreateRecipe(
                "gate-depth-caster",
                speed: 8f,
                onSpawn: new IModifier[] { new Multicast(2, extra) });
            Recipe parent = SimulationTestHelper.CreateRecipe(
                "gate-depth-root",
                speed: 20f,
                onHit: new IModifier[] { new Multiply(1, child) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(parent);
            using (world)
            {
                var gate = new ScriptedGate();
                world.ProcGate = gate;
                ProjectileId extraId = default;
                world.Spawned += info =>
                {
                    if (info.Cause == SpawnCause.Multicast)
                        extraId = info.InstanceId;
                };

                ProjectileId first = Fire(world, parent);
                hits.QueueFor(first, HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);
                hits.QueueFor(extraId, HitKind.World, new Vector3(0f, 0f, 1f), Vector3.forward);
                world.Tick(0.1f);

                Assert.AreEqual(3, gate.Asked.Count);
                Assert.IsInstanceOf<Multicast>(gate.Asked[1].Modifier);
                Assert.AreEqual(1, gate.Asked[1].MultiplyDepth);
                Assert.AreEqual(extraId, gate.Asked[2].InstanceId);
                Assert.AreEqual(1, gate.Asked[2].MultiplyDepth);
            }
        }

        [Test]
        public void HomingAndNumberModifiers_AreNeverAsked()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "gate-never",
                speed: 20f,
                onSpawn: new IModifier[]
                {
                    new Speed(1.5f),
                    new Damage(2f),
                    new Critical(2f),
                    new Mana(2f),
                    new Spread(2f),
                    new EffectRadius(2f),
                    new Size(1.5f),
                    new Gravity(2f),
                    new Interval(0.1f)
                },
                onTick: new IModifier[] { new Homing(90f) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate();
                world.ProcGate = gate;
                world.SetHomingCandidate(new TargetId(5), new Vector3(3f, 0f, 10f));

                Fire(world, recipe);
                world.Tick(0.1f);
                world.Tick(0.1f);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(0, gate.Asked.Count);
            }
        }

        [Test]
        public void AreaEffect_OnEveryStage_IsAskedWithThatStage()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "gate-stages",
                speed: 20f,
                lifetime: 0.25f,
                onSpawn: new IModifier[] { new Interval(0.1f) },
                onTravel: new IModifier[] { new AreaEffect(1f, 1f) },
                onTick: new IModifier[] { new AreaEffect(1f, 1f) },
                onInterval: new IModifier[] { new AreaEffect(1f, 1f) },
                onExpire: new IModifier[] { new AreaEffect(1f, 1f) });
            ProjectileWorld world = SimulationTestHelper.CreateWorld(recipe).world;
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => 0 };
                world.ProcGate = gate;
                int bursts = 0;
                world.AreaBurst += _ => bursts++;

                Fire(world, recipe);
                for (int i = 0; i < 4; i++)
                    world.Tick(0.1f);

                Assert.AreEqual(0, bursts);
                var stages = new HashSet<RecipeStage>();
                for (int i = 0; i < gate.Asked.Count; i++)
                    stages.Add(gate.Asked[i].Stage);
                CollectionAssert.AreEquivalent(
                    new[] { RecipeStage.OnTravel, RecipeStage.OnTick, RecipeStage.OnInterval, RecipeStage.OnExpire },
                    stages);
            }
        }

        [Test]
        public void NegativeAnswer_IsZero()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-negative", speed: 20f, onHit: new IModifier[] { new AreaEffect(5f, 2f) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.ProcGate = new ScriptedGate { Answer = _ => -3 };
                int bursts = 0;
                world.AreaBurst += _ => bursts++;

                Fire(world, recipe);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(0, bursts);
            }
        }

        [Test]
        public void Beam_AsksEachPulse_AndNotOnAimBeamRedraw()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "gate-beam",
                speed: 20f,
                lifetime: 10f,
                onHit: new IModifier[] { new AreaEffect(5f, 2f) });
            recipe.Delivery = Delivery.Beam;
            recipe.BeamPulseSeconds = 0.5f;
            recipe.MaxRange = 20f;
            ProjectileWorld world = SimulationTestHelper.CreateWorld(recipe).world;
            using (world)
            {
                world.SetHitTarget(new TargetId(9), new Vector3(0f, 0f, 5f), 0.5f);
                int pulse = 0;
                var gate = new ScriptedGate
                {
                    Answer = _ => pulse++ % 2
                };
                world.ProcGate = gate;
                int bursts = 0;
                world.AreaBurst += _ => bursts++;

                ProjectileId id = Fire(world, recipe);
                Assert.AreEqual(1, gate.Asked.Count);
                Assert.AreEqual(0, bursts);

                world.AimBeam(id, Vector3.zero, Vector3.forward);
                Assert.AreEqual(1, gate.Asked.Count);

                world.Tick(0.5f);
                Assert.AreEqual(2, gate.Asked.Count);
                Assert.AreEqual(1, bursts);
                for (int i = 0; i < gate.Asked.Count; i++)
                {
                    Assert.AreEqual(RecipeStage.OnHit, gate.Asked[i].Stage);
                    Assert.AreEqual(new TargetId(9), gate.Asked[i].Hit.TargetId);
                }
            }
        }

        [Test]
        public void OccupancyArea_KeepsItsOwnInsideSetWhenAnEarlierAreaIsSkipped()
        {
            var first = new AreaEffect(10f, 5f, occupancy: true);
            var second = new AreaEffect(20f, 5f, occupancy: true);
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "gate-occupancy",
                speed: 1f,
                onTick: new IModifier[] { first, second });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                hits.AddOverlapTarget(new TargetId(4), Vector3.zero);
                int tick = 0;
                world.ProcGate = new ScriptedGate
                {
                    Answer = proc => proc.Modifier == first && tick == 0 ? 0 : 1
                };
                var enters = new List<float>();
                world.Hit += info =>
                {
                    if (info.Source == HitSource.OccupancyEnter)
                        enters.Add(info.Damage);
                };

                Fire(world, recipe);
                world.Tick(0.1f);
                tick++;
                world.Tick(0.1f);
                world.Tick(0.1f);

                CollectionAssert.AreEqual(new[] { 20f, 10f }, enters);
            }
        }

        sealed class GameModifier : IModifier
        {
            public int Applied;

            public void Apply(ModifierContext context)
            {
                Applied++;
            }
        }

        [Test]
        public void OccupancyArea_SecondProcThatDoesNotRecur_RaisesItsExit()
        {
            var area = new AreaEffect(10f, 5f, occupancy: true);
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-occupancy-orphan", speed: 1f, onTick: new IModifier[] { area });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                hits.AddOverlapTarget(new TargetId(4), Vector3.zero);
                int tick = 0;
                world.ProcGate = new ScriptedGate { Answer = _ => tick == 0 ? 2 : 1 };
                int enters = 0;
                int exits = 0;
                world.Hit += info =>
                {
                    if (info.Source == HitSource.OccupancyEnter)
                        enters++;
                    else if (info.Source == HitSource.OccupancyExit)
                        exits++;
                };

                Fire(world, recipe);
                world.Tick(0.1f);
                Assert.AreEqual(2, enters);
                tick++;
                world.Tick(0.1f);
                world.Tick(0.1f);

                Assert.AreEqual(2, enters);
                Assert.AreEqual(1, exits);
            }
        }

        [Test]
        public void OccupancyArea_SkippedTick_ExitsThenEntersAgain()
        {
            var area = new AreaEffect(10f, 5f, occupancy: true);
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-occupancy-skip", speed: 1f, onTick: new IModifier[] { area });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                hits.AddOverlapTarget(new TargetId(4), Vector3.zero);
                int tick = 0;
                world.ProcGate = new ScriptedGate { Answer = _ => tick == 1 ? 0 : 1 };
                var sources = new List<HitSource>();
                world.Hit += info => sources.Add(info.Source);

                Fire(world, recipe);
                for (; tick < 3; tick++)
                    world.Tick(0.1f);

                CollectionAssert.AreEqual(
                    new[] { HitSource.OccupancyEnter, HitSource.OccupancyExit, HitSource.OccupancyEnter },
                    sources);
            }
        }

        [Test]
        public void ModifiersThatCannotAct_AreNotAsked()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "gate-cannot-act",
                speed: 20f,
                onHit: new IModifier[] { new ApplyStatus(new DummyStatusEffect()), new AreaEffect(1f, 0f), new Multiply(0, SimulationTestHelper.CreateRecipe("gate-none-child")) },
                onExpire: new IModifier[] { new AreaEffect(1f, 2f), new GroundField(0f, 1f, 1f) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate();
                world.ProcGate = gate;

                Fire(world, recipe);
                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(0, world.ActiveCount);
                Assert.AreEqual(0, gate.Asked.Count);
            }
        }

        [Test]
        public void GameModifier_IsNeverAsked_AndAppliesOnce()
        {
            var custom = new GameModifier();
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-game-modifier", speed: 20f, onHit: new IModifier[] { custom });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new ScriptedGate { Answer = _ => 0 };
                world.ProcGate = gate;

                Fire(world, recipe);
                hits.Queue(HitKind.Target, new Vector3(0f, 0f, 2f), Vector3.back, new TargetId(1));
                world.Tick(0.1f);

                Assert.AreEqual(0, gate.Asked.Count);
                Assert.AreEqual(1, custom.Applied);
            }
        }

        [Test]
        public void OnInterval_FiringThreeTimesInOneTick_AsksThreeTimes()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "gate-interval",
                speed: 1f,
                onSpawn: new IModifier[] { new Interval(0.1f) },
                onInterval: new IModifier[] { new AreaEffect(1f, 1f) });
            ProjectileWorld world = SimulationTestHelper.CreateWorld(recipe).world;
            using (world)
            {
                var gate = new ScriptedGate();
                world.ProcGate = gate;
                int bursts = 0;
                world.AreaBurst += _ => bursts++;

                Fire(world, recipe);
                world.Tick(0.35f);

                Assert.AreEqual(3, gate.Asked.Count);
                Assert.AreEqual(3, bursts);
                for (int i = 0; i < gate.Asked.Count; i++)
                    Assert.AreEqual(RecipeStage.OnInterval, gate.Asked[i].Stage);
            }
        }

        [TestCase(2, 2, HitOutcome.Pierced)]
        [TestCase(1, 1, HitOutcome.Ended)]
        public void Hitscan_PierceKeepingCharge_PassesEveryTarget(int answer, int asked, HitOutcome lastOutcome)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-hitscan", speed: 20f, onHit: new IModifier[] { new Pierce(1) });
            recipe.Delivery = Delivery.Hitscan;
            recipe.MaxRange = 20f;
            ProjectileWorld world = SimulationTestHelper.CreateWorld(recipe).world;
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(0f, 0f, 5f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(0f, 0f, 10f), 0.5f);
                var gate = new ScriptedGate { Answer = _ => answer };
                world.ProcGate = gate;
                var seen = new List<HitInfo>();
                world.Hit += seen.Add;

                Fire(world, recipe);

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitOutcome.Pierced, seen[0].Outcome);
                Assert.AreEqual(lastOutcome, seen[1].Outcome);
                Assert.AreEqual(asked, gate.Asked.Count);
            }
        }

        [Test]
        public void SpawnFromHitHandler_KeepsTheKeptChargeAndContinuation()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe("gate-nested", speed: 20f, onHit: new IModifier[] { new Pierce(1) });
            Recipe other = SimulationTestHelper.CreateRecipe("gate-nested-other", speed: 5f, onSpawn: new IModifier[] { new Multicast(2, SimulationTestHelper.CreateRecipe("gate-nested-extra")) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.ProcGate = new ScriptedGate { Answer = proc => proc.Modifier is Pierce ? 2 : 0 };
                ProjectileId id = default;
                var outcomes = new List<HitOutcome>();
                world.Hit += info =>
                {
                    outcomes.Add(info.Outcome);
                    if (info.InstanceId == id)
                        world.Spawn(new SpawnRequest { Recipe = other, Position = Vector3.up, Direction = Vector3.forward });
                };

                id = Fire(world, recipe);
                hits.QueueFor(id, HitKind.Target, new Vector3(0f, 0f, 2f), Vector3.back, new TargetId(1));
                world.Tick(0.1f);

                CollectionAssert.AreEqual(new[] { HitOutcome.Pierced }, outcomes);
                Assert.IsTrue(world.TryGetRemaining(id, out int pierce, out _));
                Assert.AreEqual(1, pierce);
                Assert.AreEqual(2, world.ActiveCount);
            }
        }

        [Test]
        public void GatedTick_DoesNotAllocate()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "gate-alloc",
                speed: 1f,
                lifetime: 100f,
                onTick: new IModifier[] { new AreaEffect(1f, 2f), new ApplyStatus(new DummyStatusEffect()) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var gate = new CountingGate();
                world.ProcGate = gate;
                hits.AddOverlapTarget(new TargetId(1), Vector3.zero);
                Fire(world, recipe);
                for (int i = 0; i < 4; i++)
                    world.Tick(0.01f);

                Assert.That(() =>
                {
                    world.Tick(0.01f);
                    world.Tick(0.01f);
                }, Is.Not.AllocatingGCMemory());
                Assert.Greater(gate.Asked, 0);
            }
        }
    }
}
