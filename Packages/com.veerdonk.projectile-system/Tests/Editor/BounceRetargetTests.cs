using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Object = UnityEngine.Object;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class BounceRetargetTests
    {
        const float Speed = 20f;
        static readonly Vector3 WallPoint = new Vector3(0f, 0f, 2f);

        sealed class FixedGate : IModifierProcGate
        {
            public int Answer = 2;

            public int Procs(in ModifierProc proc) => Answer;
        }

        static Recipe StraightRecipe(params IModifier[] onHit)
        {
            return SimulationTestHelper.CreateRecipe("retarget", speed: Speed, lifetime: 5f, onHit: onHit);
        }

        static ProjectileId Fire(ProjectileWorld world, Recipe recipe, Vector3 origin = default)
        {
            return world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = origin,
                Direction = Vector3.forward
            });
        }

        static Vector3 VelocityOf(ProjectileWorld world, ProjectileId id)
        {
            Assert.IsTrue(world.TryGetState(id, out _, out Vector3 velocity, out _));
            return velocity;
        }

        /// <summary>The velocity of a shot turned toward <paramref name="aim"/>: its body leaves 5 mm off the surface it hit.</summary>
        static Vector3 Toward(Vector3 aim, Vector3 point, Vector3 normal)
        {
            return (aim - (point + normal * 0.255f)).normalized * Speed;
        }

        static void AssertVector(Vector3 expected, Vector3 actual, float tolerance = 1e-3f)
        {
            Assert.Less((expected - actual).magnitude, tolerance, $"expected {expected}, got {actual}");
        }

        [Test]
        public void WorldHit_TurnsTowardNearestTargetInRange_AtItsSpeed_AndSpendsTheCharge()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                world.SetHitTarget(new TargetId(1), new Vector3(-6f, 0f, 2f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(3f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Toward(new Vector3(3f, 0f, 2f), WallPoint, Vector3.back), VelocityOf(world, id));
                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(0, bounce);
                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome);
            }
        }

        [Test]
        public void RadiusZero_Reflects()
        {
            Recipe recipe = StraightRecipe(new Bounce(1));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(2), new Vector3(3f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Vector3.back * Speed, VelocityOf(world, id));
            }
        }

        [Test]
        public void NoTargetInRange_Reflects()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(2), new Vector3(10.5f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Vector3.back * Speed, VelocityOf(world, id));
                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(0, bounce);
            }
        }

        [Test]
        public void TargetHit_SkipsTheTargetJustHit()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var hit = new TargetId(1);
                var next = new TargetId(2);
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                world.SetHitTarget(hit, new Vector3(0f, 0f, 3f), 0.5f);
                world.SetHitTarget(next, new Vector3(4f, 0f, 3f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                world.Tick(0.15f);

                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(hit, seen[0].TargetId);
                Vector3 expected = Toward(new Vector3(4f, 0f, 3f), seen[0].Point, seen[0].Normal);
                AssertVector(expected, VelocityOf(world, id));
            }
        }

        [Test]
        public void TargetHit_WithOnlyTheTargetJustHitInRange_Reflects()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                world.SetHitTarget(new TargetId(1), new Vector3(0f, 0f, 3f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                world.Tick(0.15f);

                Assert.AreEqual(1, seen.Count);
                AssertVector(Vector3.Reflect(Vector3.forward * Speed, seen[0].Normal), VelocityOf(world, id));
            }
        }

        [Test]
        public void TargetHitEarlier_IsPickedAgain_WithNoOtherInRange()
        {
            Recipe recipe = StraightRecipe(new Bounce(2, 10f));
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var first = new TargetId(1);
                var second = new TargetId(2);
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                world.SetHitTarget(first, new Vector3(0f, 0f, 3f), 0.5f);
                world.SetHitTarget(second, new Vector3(4f, 0f, 3f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                world.Tick(0.15f);
                Assert.AreEqual(first, seen[0].TargetId);
                for (int i = 0; i < 20 && seen.Count < 2; i++)
                    world.Tick(0.02f);

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(second, seen[1].TargetId);
                Vector3 expected = Toward(new Vector3(0f, 0f, 3f), seen[1].Point, seen[1].Normal);
                AssertVector(expected, VelocityOf(world, id));
            }
        }

        [Test]
        public void NearestTargetOutOfSight_TurnsTowardTheNextInSight()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(-6f, 0f, 2f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(3f, 0f, 2f), 0.5f);
                hits.AddSightBlocker(new Vector3(1.5f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Toward(new Vector3(-6f, 0f, 2f), WallPoint, Vector3.back), VelocityOf(world, id));
                Assert.AreEqual(2, hits.SightTests);
            }
        }

        [Test]
        public void EveryTargetOutOfSight_Reflects()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(-6f, 0f, 2f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(3f, 0f, 2f), 0.5f);
                hits.AddSightBlocker(new Vector3(1.5f, 0f, 2f), 0.5f);
                hits.AddSightBlocker(new Vector3(-3f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Vector3.back * Speed, VelocityOf(world, id));
                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(0, bounce);
            }
        }

        [Test]
        public void EqualDistances_TakeTheFirstPublished()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(-3f, 0f, 2f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(3f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Toward(new Vector3(-3f, 0f, 2f), WallPoint, Vector3.back), VelocityOf(world, id));
            }
        }

        [Test]
        public void ShooterIsNeverPicked()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var shooter = new TargetId(2);
                world.SetHitTarget(new TargetId(1), new Vector3(-6f, 0f, 2f), 0.5f);
                world.SetHitTarget(shooter, new Vector3(3f, 0f, 2f), 0.5f);
                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward,
                    IgnoreTargetSet = true,
                    IgnoreTarget = shooter
                });

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Toward(new Vector3(-6f, 0f, 2f), WallPoint, Vector3.back), VelocityOf(world, id));
            }
        }

        [Test]
        public void DistanceIsMeasuredIn3D_ToTheAimPoint()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 5f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(0f, 6f, 2f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(0f, 0.5f, -2.5f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Toward(new Vector3(0f, 0.5f, -2.5f), WallPoint, Vector3.back), VelocityOf(world, id));
            }
        }

        [Test]
        public void CapsuleTarget_IsAimedAtItsHomingHeight()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(3f, -1.5f, 2f), 0.5f, 2f, 1.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Toward(new Vector3(3f, 0f, 2f), WallPoint, Vector3.back), VelocityOf(world, id));
            }
        }

        [Test]
        public void NonFiniteAimPoints_AreNeverCandidates()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(1), new Vector3(1f, -1f, 2f), 0.5f, 2f, float.NaN);
                world.SetHitTarget(new TargetId(2), new Vector3(float.NaN, 0f, 2f), 0.5f);
                world.SetHitTarget(new TargetId(3), new Vector3(3f, 0f, 2f), 0.5f);
                hits.AddSightBlocker(new Vector3(1.5f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Vector3.back * Speed, VelocityOf(world, id));
                Assert.AreEqual(1, hits.SightTests);
            }
        }

        [Test]
        public void PierceAndBounce_BothSpend_AndTheShotLeavesTowardTheNextTarget()
        {
            Recipe recipe = StraightRecipe(new Pierce(1), new Bounce(1, 10f));
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                world.SetHitTarget(new TargetId(1), new Vector3(0f, 0f, 3f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(4f, 0f, 3f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                world.Tick(0.15f);

                Assert.IsTrue(world.TryGetRemaining(id, out int pierce, out int bounce));
                Assert.AreEqual(0, pierce);
                Assert.AreEqual(0, bounce);
                Vector3 expected = Toward(new Vector3(4f, 0f, 3f), seen[0].Point, seen[0].Normal);
                AssertVector(expected, VelocityOf(world, id));
            }
        }

        [Test]
        public void GateAnswerTwo_RetargetsKeepingTheCharge()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.ProcGate = new FixedGate();
                world.SetHitTarget(new TargetId(2), new Vector3(3f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                AssertVector(Toward(new Vector3(3f, 0f, 2f), WallPoint, Vector3.back), VelocityOf(world, id));
                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(1, bounce);
            }
        }

        [Test]
        public void Arc_TurnsWithoutBallisticSolve_AndKeepsItsGravity()
        {
            const float gravity = 10f;
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "retarget-arc",
                speed: Speed,
                lifetime: 5f,
                gravity: gravity,
                onHit: new IModifier[] { new Bounce(1, 10f) });
            recipe.Delivery = Delivery.Arc;
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(new TargetId(2), new Vector3(3f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                hits.Queue(HitKind.World, WallPoint, Vector3.back);
                world.Tick(0.05f);

                Vector3 turned = VelocityOf(world, id);
                Vector3 contact = new Vector3(0f, -gravity * 0.05f, Speed);
                AssertVector(Toward(new Vector3(3f, 0f, 2f), WallPoint, Vector3.back) / Speed * contact.magnitude, turned);

                world.Tick(0.05f);

                AssertVector(turned + Vector3.down * gravity * 0.05f, VelocityOf(world, id));
            }
        }

        [Test]
        public void Hitscan_NextSegmentStartsTowardThePickedTarget()
        {
            var target = new TargetId(5);
            foreach (float radius in new[] { 0f, 10f })
            {
                Recipe recipe = SimulationTestHelper.CreateRecipe(
                    "retarget-hitscan",
                    speed: Speed,
                    lifetime: 5f,
                    onHit: new IModifier[] { new Bounce(1, radius) });
                recipe.Delivery = Delivery.Hitscan;
                (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
                using (world)
                {
                    var seen = new List<HitInfo>();
                    world.Hit += info => seen.Add(info);
                    world.SetHitTarget(target, new Vector3(4f, 0f, 2f), 0.5f);
                    hits.Queue(HitKind.World, new Vector3(0f, 0f, 4f), Vector3.back);
                    Fire(world, recipe);

                    if (radius > 0f)
                    {
                        Assert.AreEqual(2, seen.Count);
                        Assert.AreEqual(HitKind.World, seen[0].Kind);
                        Assert.AreEqual(target, seen[1].TargetId);
                    }
                    else
                    {
                        Assert.AreEqual(1, seen.Count);
                    }
                }
            }
        }

        [Test]
        public void Beam_PulseAndAimPreview_FollowTheRetarget()
        {
            using (var scene = new PhysicsTestScene())
            {
                GameObject wall = scene.Cube(new Vector3(0f, 200f, 4f));
                wall.transform.localScale = new Vector3(6f, 6f, 0.4f);
                PhysicsTestScene.Settle();

                Recipe recipe = SimulationTestHelper.CreateRecipe(
                    "retarget-beam",
                    speed: Speed,
                    lifetime: 5f,
                    onHit: new IModifier[] { new Bounce(1, 10f) });
                recipe.Delivery = Delivery.Beam;
                recipe.BeamPulseSeconds = 0.1f;
                var pool = scene.Track(new GameObject("retarget-beam-pool"));
                ProjectileWorld world = scene.Track(new ProjectileWorld(pool.transform));
                var target = new TargetId(3);
                var targetPosition = new Vector3(4f, 200f, 1f);
                world.SetHitTarget(target, targetPosition, 0.5f);
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);

                var origin = new Vector3(0f, 200f, 0f);
                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = origin,
                    Direction = Vector3.forward
                });

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.World, seen[0].Kind);
                Assert.AreEqual(target, seen[1].TargetId);

                world.AimBeam(id, origin, Vector3.forward);
                Assert.AreEqual(2, seen.Count);
                bool nearTarget = false;
                bool reflected = false;
                Transform[] transforms = pool.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    Transform segment = transforms[i];
                    if (segment.name != "BeamSegment" || !segment.gameObject.activeInHierarchy)
                        continue;

                    Vector3 half = segment.TransformVector(Vector3.up);
                    foreach (Vector3 end in new[] { segment.position - half, segment.position + half })
                    {
                        nearTarget |= (end - targetPosition).magnitude < 1f;
                        reflected |= end.z < -0.5f;
                    }
                }

                Assert.IsTrue(nearTarget);
                Assert.IsFalse(reflected);
            }
        }

        [Test]
        public void PhysX_WallBetween_BlocksTheRetarget_ATargetColliderDoesNot()
        {
            foreach (bool damageable in new[] { false, true })
            {
                using (var scene = new PhysicsTestScene())
                {
                    var y = 300f;
                    scene.Cube(new Vector3(0f, y, 5f));
                    GameObject between = damageable
                        ? scene.Dummy(new Vector3(2.5f, y, 4f), new TargetId(9))
                        : scene.Cube(new Vector3(2.5f, y, 4f));
                    PhysicsTestScene.Settle();

                    ProjectileWorld world = scene.World();
                    Recipe recipe = StraightRecipe(new Bounce(1, 10f));
                    var targetPosition = new Vector3(5f, y, 4f);
                    world.SetHitTarget(new TargetId(1), targetPosition, 0.5f);
                    var seen = new List<HitInfo>();
                    world.Hit += info => seen.Add(info);
                    ProjectileId id = Fire(world, recipe, new Vector3(0f, y, 0f));

                    world.Tick(0.25f);

                    Assert.AreEqual(1, seen.Count, between.name);
                    Assert.AreEqual(HitKind.World, seen[0].Kind);
                    Vector3 expected = damageable
                        ? Toward(targetPosition, seen[0].Point, seen[0].Normal)
                        : Vector3.Reflect(Vector3.forward * Speed, seen[0].Normal);
                    AssertVector(expected, VelocityOf(world, id), 1e-2f);
                }
            }
        }

        [Test]
        public void PhysX_TargetBehindTheWallJustHit_IsOutOfSight()
        {
            using (var scene = new PhysicsTestScene())
            {
                var y = 300f;
                scene.Cube(new Vector3(0f, y, 5f));
                PhysicsTestScene.Settle();

                ProjectileWorld world = scene.World();
                Recipe recipe = StraightRecipe(new Bounce(1, 10f));
                world.SetHitTarget(new TargetId(1), new Vector3(0.2f, y, 7f), 0.5f);
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                ProjectileId id = Fire(world, recipe, new Vector3(0f, y, 0f));

                world.Tick(0.25f);

                Assert.AreEqual(1, seen.Count);
                AssertVector(Vector3.Reflect(Vector3.forward * Speed, seen[0].Normal), VelocityOf(world, id), 1e-2f);
            }
        }

        static readonly TargetId A = new TargetId(1);
        static readonly TargetId B = new TargetId(2);
        static readonly TargetId C = new TargetId(3);

        /// <summary>A and B stand close together ahead of the shot, C farther off; all within the retarget radius.</summary>
        static void SetTriangle(ProjectileWorld world, float y = 0f)
        {
            world.SetHitTarget(A, new Vector3(0f, y, 4f), 0.5f);
            world.SetHitTarget(B, new Vector3(3f, y, 4f), 0.5f);
            world.SetHitTarget(C, new Vector3(1f, y, 12f), 0.5f);
        }

        static List<TargetId> TargetsHit(Recipe recipe, int ticks, System.Action<ProjectileWorld> targets)
        {
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var order = new List<TargetId>();
                world.Hit += info => order.Add(info.TargetId);
                targets(world);
                Fire(world, recipe);
                for (int i = 0; i < ticks; i++)
                    world.Tick(0.02f);
                return order;
            }
        }

        [Test]
        public void TwoBounces_VisitTheThirdTarget_InsteadOfReturningToTheNearerFirst()
        {
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Arc, Delivery.Hitscan })
            {
                Recipe recipe = StraightRecipe(new Bounce(2, 30f));
                recipe.Delivery = delivery;

                List<TargetId> order = TargetsHit(recipe, 120, world => SetTriangle(world));

                CollectionAssert.AreEqual(new[] { A, B, C }, order, delivery.ToString());
            }
        }

        [Test]
        public void WhenEveryTargetWasHit_TheOneHitTheLongestAgoIsNext()
        {
            Recipe recipe = StraightRecipe(new Bounce(5, 30f));

            List<TargetId> order = TargetsHit(recipe, 240, world => SetTriangle(world));

            CollectionAssert.AreEqual(new[] { A, B, C, A, B, C }, order);
        }

        [Test]
        public void AnUnhitTargetOutOfRangeOrSight_DoesNotHoldBackOneHitBefore()
        {
            foreach (bool blocked in new[] { false, true })
            {
                Recipe recipe = StraightRecipe(new Bounce(2, 10f));
                (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
                using (world)
                {
                    var order = new List<TargetId>();
                    world.Hit += info => order.Add(info.TargetId);
                    world.SetHitTarget(A, new Vector3(0f, 0f, 4f), 0.5f);
                    world.SetHitTarget(B, new Vector3(3f, 0f, 4f), 0.5f);
                    world.SetHitTarget(C, new Vector3(3f, 0f, blocked ? 12f : 20f), 0.5f);
                    if (blocked)
                        hits.AddSightBlocker(new Vector3(3f, 0f, 9f), 2f);
                    Fire(world, recipe);
                    for (int i = 0; i < 60; i++)
                        world.Tick(0.02f);

                    CollectionAssert.AreEqual(new[] { A, B, A }, order, $"blocked {blocked}");
                }
            }
        }

        sealed class BounceSwitch : IModifierProcGate
        {
            public bool Bounces;

            public int Procs(in ModifierProc proc) => proc.Modifier is Bounce && !Bounces ? 0 : 1;
        }

        [Test]
        public void APiercedTarget_CountsAsHit_AreaDamageDoesNot()
        {
            foreach (bool pierce in new[] { true, false })
            {
                Recipe recipe = pierce
                    ? StraightRecipe(new Pierce(1), new Bounce(1, 30f))
                    : StraightRecipe(new Bounce(1, 30f));
                if (!pierce)
                {
                    recipe.OnTick = new IModifier[] { new AreaEffect() };
                    recipe.EffectRadius = 2f;
                }

                (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
                using (world)
                {
                    var gate = new BounceSwitch();
                    world.ProcGate = gate;
                    int hitsOnA = 0;
                    world.Hit += info => hitsOnA += info.TargetId == A ? 1 : 0;
                    var nearer = new Vector3(pierce ? 0f : 1.5f, 0f, 2f);
                    var farther = new Vector3(6f, 0f, -6f);
                    world.SetHitTarget(A, nearer, 0.5f);
                    world.SetHitTarget(B, farther, 0.5f);
                    ProjectileId id = Fire(world, recipe);
                    for (int i = 0; i < 10; i++)
                        world.Tick(0.02f);
                    Assert.Greater(hitsOnA, 0);

                    gate.Bounces = true;
                    var wall = new Vector3(0f, 0f, 5f);
                    hits.Queue(HitKind.World, wall, Vector3.back);
                    world.Tick(0.02f);

                    Vector3 picked = pierce ? farther : nearer;
                    AssertVector(Toward(picked, wall, Vector3.back), VelocityOf(world, id));
                }
            }
        }

        [Test]
        public void ASpawnedChild_StartsWithWhatItsParentHit_AndKeepsItsOwnOrder()
        {
            var catalog = new HitTargetCatalog();
            var parent = new ProjectileId(1);
            var child = new ProjectileId(2);
            catalog.RememberHit(parent, A);
            catalog.CopyIgnore(parent, child);
            catalog.RememberHit(child, B);

            CollectionAssert.AreEqual(new[] { A, B }, catalog.HitsOf(child));
            CollectionAssert.AreEqual(new[] { A }, catalog.HitsOf(parent));

            catalog.Release(parent);
            Assert.IsNull(catalog.HitsOf(parent));
            CollectionAssert.AreEqual(new[] { A, B }, catalog.HitsOf(child));
            catalog.ClearIgnore(child);
            Assert.IsNull(catalog.HitsOf(child));
        }

        [Test]
        public void AMultiplyChild_BouncesPastTheTargetItsParentHit()
        {
            Recipe child = StraightRecipe(new Bounce(1, 30f));
            child.Id = "retarget-child";
            Recipe parent = StraightRecipe(new Multiply(1, child));
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(parent);
            using (world)
            {
                var order = new List<TargetId>();
                world.Hit += info => order.Add(info.TargetId);
                // The child leaves A along the hit normal, back toward B.
                world.SetHitTarget(A, new Vector3(0f, 0f, 4f), 0.5f);
                world.SetHitTarget(B, new Vector3(0f, 0f, -5f), 0.5f);
                world.SetHitTarget(C, new Vector3(8f, 0f, -10f), 0.5f);
                Fire(world, parent);
                for (int i = 0; i < 80; i++)
                    world.Tick(0.02f);

                CollectionAssert.AreEqual(new[] { A, B, C }, order);
            }
        }

        [Test]
        public void ANewShot_DoesNotKnowWhatTheLastOneHit()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 30f));
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe, prewarm: 1);
            using (world)
            {
                var order = new List<TargetId>();
                world.Hit += info => order.Add(info.TargetId);
                SetTriangle(world);
                for (int shot = 0; shot < 2; shot++)
                {
                    Fire(world, recipe);
                    for (int i = 0; i < 60; i++)
                        world.Tick(0.02f);
                    Assert.AreEqual(0, world.ActiveCount);
                }

                CollectionAssert.AreEqual(new[] { A, B, A, B }, order);
            }
        }

        [Test]
        public void EachBeamPulse_StartsAfresh_AndTheAimPreviewDrawsThePulsesPath()
        {
            using (var scene = new PhysicsTestScene())
            {
                const float y = 200f;
                Recipe recipe = StraightRecipe(new Bounce(2, 30f));
                recipe.Delivery = Delivery.Beam;
                recipe.BeamPulseSeconds = 0.1f;
                var pool = scene.Track(new GameObject("beam-order-pool"));
                ProjectileWorld world = scene.Track(new ProjectileWorld(pool.transform));
                var order = new List<TargetId>();
                world.Hit += info => order.Add(info.TargetId);
                SetTriangle(world, y);
                var origin = new Vector3(0f, y, 0f);
                ProjectileId id = Fire(world, recipe, origin);
                CollectionAssert.AreEqual(new[] { A, B, C }, order);
                List<Vector3> pulse = BeamEnds(pool);

                world.AimBeam(id, origin, Vector3.forward);

                Assert.AreEqual(3, order.Count);
                List<Vector3> preview = BeamEnds(pool);
                Assert.AreEqual(pulse.Count, preview.Count);
                for (int i = 0; i < pulse.Count; i++)
                    AssertVector(pulse[i], preview[i]);

                world.Tick(0.1f);

                CollectionAssert.AreEqual(new[] { A, B, C, A, B, C }, order);
            }
        }

        static List<Vector3> BeamEnds(GameObject pool)
        {
            var ends = new List<Vector3>();
            foreach (Transform segment in pool.GetComponentsInChildren<Transform>(true))
            {
                if (segment.name == "BeamSegment" && segment.gameObject.activeInHierarchy)
                    ends.Add(segment.position + segment.TransformVector(Vector3.up));
            }

            Assert.IsNotEmpty(ends);
            return ends;
        }

        // The game's floor: 5 m tiles whose tops lie 0.095 above a ground plane that runs on under and past them.
        static void TiledFloor(PhysicsTestScene scene, float y, float tilesFromX = -10f)
        {
            GameObject plane = scene.Track(GameObject.CreatePrimitive(PrimitiveType.Plane));
            plane.name = "Ground";
            plane.transform.position = new Vector3(0f, y, 0f);
            plane.transform.localScale = Vector3.one * 10f;
            for (float x = tilesFromX; x < 20f; x += 5f)
            {
                for (float z = -10f; z < 20f; z += 5f)
                {
                    GameObject tile = scene.Cube(new Vector3(x + 2.5f, y + 0.0459f, z + 2.5f), name: "Tile");
                    tile.transform.localScale = new Vector3(5f, 0.0979f, 5f);
                }
            }
        }

        static List<HitInfo> ShootTheFloor(
            ProjectileWorld world,
            Delivery delivery,
            Vector3 land,
            float radius = 0.25f,
            float speed = Speed,
            float gravity = 0f,
            System.Action<ProjectileWorld> eachTick = null,
            params IModifier[] more)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "floor",
                speed: speed,
                lifetime: 5f,
                radius: radius,
                gravity: gravity,
                onHit: new IModifier[] { new Bounce(1, 30f) });
            foreach (IModifier modifier in more)
            {
                if (modifier is Homing)
                    recipe.OnTick = new[] { modifier };
                else
                    recipe.OnHit = new[] { modifier, recipe.OnHit[0] };
            }

            recipe.Delivery = delivery;
            recipe.MaxRange = 60f;
            recipe.BeamPulseSeconds = 1f;
            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);
            Vector3 direction = new Vector3(0f, -0.5f, 1f).normalized;
            world.Spawn(new SpawnRequest { Recipe = recipe, Position = land - direction * 4f, Direction = direction });
            for (int i = 0; i < 180 && seen.Count < 2 && world.ActiveCount > 0; i++)
            {
                world.Tick(1f / 60f);
                eachTick?.Invoke(world);
            }

            return seen;
        }

        /// <summary>A step 0.08 m over the tiles, 1 m along x, across the shot's way.</summary>
        static void Kerb(PhysicsTestScene scene, float x, float y)
        {
            GameObject kerb = scene.Cube(new Vector3(x, y + 0.0875f, 1f), name: "Kerb");
            kerb.transform.localScale = new Vector3(1f, 0.175f, 4f);
        }

        // The slime's capsule: it reaches a little under the ground and its aim point is low.
        static void SetEnemy(ProjectileWorld world, Vector3 ground, float aim)
        {
            world.SetHitTarget(A, ground + Vector3.down * 0.2f, 0.5f, 1.6f, aim + 0.2f);
        }

        [Test]
        public void PhysX_FloorHit_ReachesAnEnemyOnTheSameFloor_AcrossTilesOverAPlane()
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan, Delivery.Beam })
            {
                foreach (float aim in new[] { 0.3f, 1f })
                {
                    foreach (float distance in new[] { 3f, 14f })
                    {
                        using (var scene = new PhysicsTestScene())
                        {
                            TiledFloor(scene, y);
                            PhysicsTestScene.Settle();
                            ProjectileWorld world = scene.World();
                            SetEnemy(world, new Vector3(0.5f + distance, y + 0.095f, 1f), aim);

                            List<HitInfo> seen = ShootTheFloor(world, delivery, new Vector3(0.5f, y + 0.095f, 1f));

                            string label = $"{delivery} aim {aim} distance {distance}";
                            Assert.AreEqual(HitKind.World, seen[0].Kind, label);
                            Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome, label);
                            Assert.AreEqual(2, seen.Count, label);
                            Assert.AreEqual(HitKind.Target, seen[1].Kind, label);
                        }
                    }
                }
            }
        }

        [Test]
        public void PhysX_ASeamAnywhereOnTheWay_DoesNotEndATurnedShot(
            [Values(0.5f, 1f, 1.5f, 2f, 3f)] float toSeam,
            [Values(0.25f, 0.5f)] float radius)
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan })
            {
                foreach (float aim in new[] { 0.3f, 1f })
                {
                    using (var scene = new PhysicsTestScene())
                    {
                        TiledFloor(scene, y);
                        PhysicsTestScene.Settle();
                        ProjectileWorld world = scene.World();
                        var land = new Vector3(5f - toSeam, y + 0.095f, 1f);
                        SetEnemy(world, land + Vector3.right * 14f, aim);

                        List<HitInfo> seen = ShootTheFloor(world, delivery, land, radius);

                        Assert.AreEqual(2, seen.Count, $"{delivery} aim {aim}");
                        Assert.AreEqual(HitKind.Target, seen[1].Kind, $"{delivery} aim {aim}");
                    }
                }

                using (var scene = new PhysicsTestScene())
                {
                    Hill(scene, pieces: true, concave: false);
                    PhysicsTestScene.Settle();

                    List<HitInfo> seen = ShootTheHill(scene.World(), delivery, radius, Vector3.right, toSeam);

                    Assert.AreEqual(2, seen.Count, $"{delivery} uphill");
                    Assert.AreEqual(HitKind.Target, seen[1].Kind, $"{delivery} uphill");
                }
            }
        }

        [Test]
        public void PhysX_UnevenGroundOfOneMesh_DoesNotEndATurnedShot([Values(0.25f, 0.5f)] float radius)
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan, Delivery.Beam })
            {
                using (var scene = new PhysicsTestScene())
                {
                    // A swell of 6 cm on the way, and a hill behind the enemy that the line runs into.
                    var profile = new[]
                    {
                        new Vector2(-20f, 0f), new Vector2(1.5f, 0f), new Vector2(2.5f, 0.06f), new Vector2(3.5f, 0f),
                        new Vector2(14f, 0f), new Vector2(24f, 8f)
                    };
                    var vertices = new List<Vector3>();
                    var triangles = new List<int>();
                    foreach (Vector2 point in profile)
                    {
                        int next = vertices.Count;
                        vertices.Add(new Vector3(point.x, y + point.y, -20f));
                        vertices.Add(new Vector3(point.x, y + point.y, 20f));
                        if (next > 0)
                            triangles.AddRange(new[] { next - 2, next - 1, next + 1, next - 2, next + 1, next });
                    }

                    var mesh = scene.Track(new Mesh());
                    mesh.SetVertices(vertices);
                    mesh.SetTriangles(triangles, 0);
                    scene.Track(new GameObject("Uneven")).AddComponent<MeshCollider>().sharedMesh = mesh;
                    PhysicsTestScene.Settle();
                    ProjectileWorld world = scene.World();
                    var land = new Vector3(0.5f, y, 1f);
                    SetEnemy(world, land + Vector3.right * 9.5f, 0.3f);

                    List<HitInfo> seen = ShootTheFloor(world, delivery, land, radius);

                    Assert.AreEqual(2, seen.Count, delivery.ToString());
                    Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome, delivery.ToString());
                    Assert.AreEqual(HitKind.Target, seen[1].Kind, delivery.ToString());
                }
            }
        }

        [Test]
        public void ATargetTheBodyIsAlreadyAt_IsSkipped()
        {
            foreach (float beside in new[] { 0f, 0.0005f, 0.2f })
            {
                Recipe recipe = StraightRecipe(new Bounce(1, 10f));
                (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
                using (world)
                {
                    // In front of the wall point by less than the body's radius: raised, it is where the body leaves.
                    ProjectileId id = Fire(world, recipe);
                    hits.Queue(HitKind.World, WallPoint, Vector3.back);
                    world.SetHitTarget(A, WallPoint + new Vector3(beside, 0f, -0.125f), 0.01f);
                    world.Tick(0.05f);

                    AssertVector(Vector3.back * Speed, VelocityOf(world, id));
                    Assert.AreEqual(0, hits.SightTests);
                }
            }
        }

        [TestCase(0f)]
        [TestCase(0.0005f)]
        [TestCase(0.05f)]
        public void PhysX_AShotDownThroughAnEnemy_ReflectsOffTheFloorAtItsFeet(float offAxis)
        {
            const float y = 400f;
            foreach (bool other in new[] { false, true })
            {
                using (var scene = new PhysicsTestScene())
                {
                    TiledFloor(scene, y);
                    PhysicsTestScene.Settle();
                    ProjectileWorld world = scene.World();
                    var feet = new Vector3(1f, y + 0.095f, 1f);
                    SetEnemy(world, feet + Vector3.right * offAxis, 0.3f);
                    if (other)
                        world.SetHitTarget(B, feet + new Vector3(8f, 1f, 0f), 0.5f);
                    Recipe recipe = StraightRecipe(new Pierce(1), new Bounce(1, 30f));
                    recipe.Radius = 0.5f;
                    var gate = new BounceSwitch();
                    world.ProcGate = gate;
                    var seen = new List<HitInfo>();
                    world.Hit += info =>
                    {
                        seen.Add(info);
                        gate.Bounces = true;
                    };
                    ProjectileId id = world.Spawn(new SpawnRequest { Recipe = recipe, Position = feet + Vector3.up * 4f, Direction = Vector3.down });
                    for (int i = 0; i < 60 && seen.Count < 2; i++)
                        world.Tick(1f / 60f);

                    Assert.AreEqual(2, seen.Count);
                    Assert.AreEqual(A, seen[0].TargetId);
                    Assert.AreEqual(HitKind.World, seen[1].Kind);
                    Vector3 velocity = VelocityOf(world, id);
                    if (other)
                        Assert.Greater(velocity.x, 0.9f * Speed);
                    else
                        AssertVector(Vector3.up * Speed, velocity, 1e-2f);
                }
            }
        }

        [Test]
        public void PhysX_AFloorAndWallOfOneMesh_TurnsTheShotFromTheFloorItTouched()
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan, Delivery.Beam })
            {
                foreach (bool pastTheWall in new[] { false, true })
                {
                    using (var scene = new PhysicsTestScene())
                    {
                        GroundAndWall(scene, y, wall: true);
                        PhysicsTestScene.Settle();
                        ProjectileWorld world = scene.World();
                        // The body touches the floor at x 5; the centre's line meets the wall at x 6 first.
                        Vector3 direction = new Vector3(1f, -0.2f, 0f).normalized;
                        Vector3 touch = new Vector3(5f, y + 0.5f, 0f);
                        Vector3 aim = pastTheWall ? new Vector3(9f, y + 6f, 0f) : new Vector3(5f, y + 0.3f, 9f);
                        world.SetHitTarget(A, aim, 0.5f);
                        Recipe recipe = StraightRecipe(new Bounce(1, 30f));
                        recipe.Radius = 0.5f;
                        recipe.Delivery = delivery;
                        recipe.MaxRange = 60f;
                        recipe.BeamPulseSeconds = 1f;
                        var seen = new List<HitInfo>();
                        world.Hit += info => seen.Add(info);
                        ProjectileId id = world.Spawn(new SpawnRequest { Recipe = recipe, Position = touch - direction * 3f, Direction = direction });
                        for (int i = 0; i < 120 && seen.Count < 2 && world.ActiveCount > 0; i++)
                        {
                            world.Tick(1f / 60f);
                            if (!pastTheWall && seen.Count == 1 && world.TryGetState(id, out Vector3 position, out _, out _))
                                Assert.Greater(position.y, y + 0.5f, delivery.ToString());
                        }

                        Assert.AreEqual(5f, seen[0].Point.x, 0.05f, delivery.ToString());
                        Assert.Less(seen[0].Normal.x, -0.9f, delivery.ToString());
                        if (pastTheWall)
                        {
                            Assert.IsFalse(seen.Exists(info => info.Kind == HitKind.Target), delivery.ToString());
                            continue;
                        }

                        Assert.AreEqual(2, seen.Count, delivery.ToString());
                        Assert.AreEqual(A, seen[1].TargetId, delivery.ToString());
                    }
                }
            }
        }

        [Test]
        public void PhysX_AWallOfTheMeshJustHit_StopsATurnedShotWhoseTargetIsGone([Values(0f, 5.5f)] float landX)
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan, Delivery.Beam })
            {
                using (var scene = new PhysicsTestScene())
                {
                    GroundAndWall(scene, y, wall: true);
                    PhysicsTestScene.Settle();
                    ProjectileWorld world = scene.World();
                    world.SetHitTarget(A, new Vector3(landX + 0.35f, y + 0.2f, 0f), 0.01f);
                    world.Hit += _ => world.RemoveHitTarget(A);

                    List<HitInfo> seen = ShootTheFloor(world, delivery, new Vector3(landX, y, 0.5f));

                    Assert.AreEqual(2, seen.Count, delivery.ToString());
                    Assert.AreEqual(HitKind.World, seen[1].Kind, delivery.ToString());
                    Assert.AreEqual(6f, seen[1].Point.x, 0.1f, delivery.ToString());
                }
            }
        }

        [Test]
        public void PhysX_AShieldThatReflectsATurnedShot_LetsItMeetAWallOfTheMeshItLeft()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                GroundAndWall(scene, y, wall: true);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                SetEnemy(world, new Vector3(-9f, y, 0f), 0.1f);
                world.AddShieldSphere(new Vector3(-9f, y + 0.255f, 0f), 4f);
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                world.Spawn(new SpawnRequest
                {
                    Recipe = StraightRecipe(new Bounce(1, 30f)),
                    Position = new Vector3(0f, y + 3f, 0f),
                    Direction = Vector3.down,
                    ShieldResponse = ShieldResponse.Bounce
                });
                for (int i = 0; i < 200 && seen.Count < 2 && world.ActiveCount > 0; i++)
                    world.Tick(1f / 60f);

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(6f, seen[1].Point.x, 0.1f);
            }
        }

        [Test]
        public void PhysX_ATargetJustHit_IsNotHitAgainByATurnedShotInTinySteps([Values] bool collider, [Values] bool grazing)
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                var first = new Vector3(0f, y, 2f);
                ProjectileWorld world = scene.World();
                if (collider)
                {
                    GameObject dummy = scene.Track(GameObject.CreatePrimitive(PrimitiveType.Sphere));
                    dummy.transform.position = first;
                    dummy.AddComponent<TestDamageable>().TargetId = A;
                }
                else
                {
                    world.SetHitTarget(A, first, 0.5f);
                }

                PhysicsTestScene.Settle();
                world.SetHitTarget(B, first + (grazing ? new Vector3(4f, 0f, -0.2f) : new Vector3(0f, 0f, 4f)), 0.5f);
                Recipe recipe = StraightRecipe(new Bounce(2, 10f));
                var order = new List<TargetId>();
                world.Hit += info => order.Add(info.TargetId);
                ProjectileId id = Fire(world, recipe, new Vector3(0f, y, 0.5f));
                for (int i = 0; i < 3000 && order.Count < 2; i++)
                    world.Tick(0.005f / Speed);

                CollectionAssert.AreEqual(new[] { A, B }, order);
                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(0, bounce);
            }
        }

        [Test]
        public void PhysX_AWallEndTheShotScraped_DoesNotStopItTurningPastIt([Values(0.02f, 0.12f, 0.2f)] float beside)
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan, Delivery.Beam })
            {
                foreach (bool mesh in new[] { false, true })
                {
                    foreach (float step in new[] { 1f / 144f, 1f / 60f, 1f / 30f })
                    {
                        using (var scene = new PhysicsTestScene())
                        {
                            // The wall's end lies along z at x 0; the shot passes it at x 0.12 and touches its corner.
                            GameObject wall = scene.Cube(new Vector3(-2f, y, 4f), name: "Wall");
                            wall.transform.localScale = new Vector3(4f, 4f, 0.6f);
                            if (mesh)
                                MakeConcave(wall);
                            PhysicsTestScene.Settle();
                            ProjectileWorld world = scene.World();
                            world.SetHitTarget(A, new Vector3(beside, y, 9f), 0.5f);
                            Recipe recipe = StraightRecipe(new Bounce(1, 30f));
                            recipe.Delivery = delivery;
                            recipe.MaxRange = 60f;
                            recipe.BeamPulseSeconds = 1f;
                            var seen = new List<HitInfo>();
                            world.Hit += info => seen.Add(info);
                            Fire(world, recipe, new Vector3(0.12f, y, 1f));
                            for (int i = 0; i < 200 && seen.Count < 2 && world.ActiveCount > 0; i++)
                                world.Tick(step);

                            string label = $"{delivery} mesh {mesh} step {step}";
                            Assert.AreEqual(2, seen.Count, label);
                            Assert.AreEqual(HitKind.World, seen[0].Kind, label);
                            Assert.AreEqual(A, seen[1].TargetId, label);
                        }
                    }
                }
            }
        }

        [Test]
        public void PhysX_ASteepRockBesideTheLine_StopsATurnedShot()
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan })
            {
                using (var scene = new PhysicsTestScene())
                {
                    TiledFloor(scene, y);
                    // The body touches down a metre before the point its centre is shot at, so at z 1.
                    // A side of 70 degrees whose foot is 0.13 m beside the line, from x 4 to x 6.
                    Vector3 side = Quaternion.Euler(20f, 0f, 0f) * Vector3.back;
                    GameObject rock = scene.Cube(new Vector3(5f, y + 0.095f, 1.13f) - side, name: "Rock");
                    rock.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
                    rock.transform.localScale = new Vector3(2f, 4f, 2f);
                    PhysicsTestScene.Settle();
                    Assert.Greater(side.y, 0.3f);
                    ProjectileWorld world = scene.World();
                    var land = new Vector3(0.5f, y + 0.095f, 1f);
                    SetEnemy(world, land + Vector3.right * 9.5f, 1f);

                    List<HitInfo> seen = ShootTheFloor(world, delivery, land + Vector3.forward, radius: 0.5f);

                    Assert.AreEqual(2, seen.Count, delivery.ToString());
                    Assert.AreEqual(HitKind.World, seen[1].Kind, delivery.ToString());
                    Assert.AreEqual(4f, seen[1].Point.x, 0.4f);
                }
            }
        }

        [TestCase(5f, true)]
        [TestCase(14f, false)]
        public void PhysX_FloorHit_AnArcReachesANearEnemy_AndFallsShortOfAFarOne(float distance, bool reaches)
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                SetEnemy(world, new Vector3(0.5f + distance, y + 0.095f, 1f), 1f);

                List<HitInfo> seen = ShootTheFloor(
                    world,
                    Delivery.Arc,
                    new Vector3(0.5f, y + 0.095f, 1f),
                    radius: 0.5f,
                    speed: 15f,
                    gravity: 9.81f);

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome);
                Assert.AreEqual(reaches ? HitKind.Target : HitKind.World, seen[1].Kind);
                Assert.Greater(seen[1].Point.x, 3.5f);
            }
        }

        [Test]
        public void PhysX_FloorHit_StopsAtALowPropBesideTheCentreLine()
        {
            const float y = 400f;
            foreach (bool mesh in new[] { false, true })
            {
                using (var scene = new PhysicsTestScene())
                {
                    TiledFloor(scene, y);
                    // The shot lands at x 0.5 and flies along x; the prop is 0.4 m ahead with its side 0.1 m beside the line.
                    const float line = 0.45f;
                    GameObject prop = scene.Cube(new Vector3(1.4f, y + 0.345f, line + 0.6f), name: "Prop");
                    prop.transform.localScale = new Vector3(1f, 0.5f, 1f);
                    if (mesh)
                        MakeConcave(prop);
                    PhysicsTestScene.Settle();
                    ProjectileWorld world = scene.World();
                    SetEnemy(world, new Vector3(10f, y + 0.095f, line), 1f);
                    var seen = new List<HitInfo>();
                    world.Hit += info => seen.Add(info);
                    Recipe recipe = SimulationTestHelper.CreateRecipe(
                        "prop",
                        speed: Speed,
                        lifetime: 5f,
                        radius: 0.5f,
                        onHit: new IModifier[] { new Bounce(1, 30f) });
                    Vector3 down = new Vector3(0.1f, -1f, 0f).normalized;
                    world.Spawn(new SpawnRequest { Recipe = recipe, Position = new Vector3(0.1f, y + 3f, line), Direction = down });
                    for (int i = 0; i < 120 && seen.Count < 2; i++)
                        world.Tick(1f / 60f);

                    Assert.AreEqual(2, seen.Count, $"mesh {mesh}");
                    Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome);
                    Assert.AreEqual(HitKind.World, seen[1].Kind, $"mesh {mesh}");
                    Assert.Less(seen[1].Point.x, 2f);
                }
            }
        }

        static readonly Quaternion Slope = Quaternion.Euler(0f, 0f, 25f);
        static readonly Vector3 SlopeOrigin = new Vector3(0f, 400f, 0f);

        /// <summary>A 25 degree slope rising along x: flush 4 m pieces, or one ramp with a second block 0.03 m under its face.</summary>
        static void Hill(PhysicsTestScene scene, bool pieces, bool concave)
        {
            if (!pieces)
            {
                Slab(scene, new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f), concave);
                Slab(scene, new Vector3(0f, -0.53f, 0f), new Vector3(60f, 1f, 60f), concave);
                return;
            }

            for (int i = -5; i <= 5; i++)
            {
                for (int k = -5; k <= 5; k++)
                    Slab(scene, new Vector3(4f * i, -0.5f, 4f * k), new Vector3(4f, 1f, 4f), concave);
            }
        }

        static void Slab(PhysicsTestScene scene, Vector3 onSlope, Vector3 size, bool concave)
        {
            GameObject slab = scene.Cube(SlopeOrigin + Slope * onSlope, name: "Slab");
            slab.transform.rotation = Slope;
            slab.transform.localScale = size;
            if (concave)
                MakeConcave(slab);
        }

        // Lands below the seam between two pieces.
        static List<HitInfo> ShootTheHill(ProjectileWorld world, Delivery delivery, float radius, Vector3 along, float toSeam = 0.1f)
        {
            var onSlope = new Vector3(2f - toSeam, 0f, 0.3f);
            Vector3 land = SlopeOrigin + Slope * onSlope;
            SetEnemy(world, SlopeOrigin + Slope * (onSlope + along * 10f), 1f);
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "hill",
                speed: Speed,
                lifetime: 3f,
                radius: radius,
                onHit: new IModifier[] { new Bounce(1, 30f) });
            recipe.Delivery = delivery;
            recipe.MaxRange = 40f;
            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);
            Vector3 into = Slope * Vector3.down;
            world.Spawn(new SpawnRequest { Recipe = recipe, Position = land - into * 2f, Direction = into });
            for (int i = 0; i < 120 && seen.Count < 2 && world.ActiveCount > 0; i++)
                world.Tick(1f / 60f);
            return seen;
        }

        [Test]
        public void PhysX_AHillOfSeveralColliders_LetsATurnedShotLeave_UphillDownhillAndAcross(
            [Values] bool pieces,
            [Values] bool concave,
            [Values(0.25f, 0.5f)] float radius)
        {
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan })
            {
                foreach (Vector3 along in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                {
                    using (var scene = new PhysicsTestScene())
                    {
                        Hill(scene, pieces, concave);
                        PhysicsTestScene.Settle();

                        List<HitInfo> seen = ShootTheHill(scene.World(), delivery, radius, along);

                        string label = $"{delivery} {along}";
                        Assert.AreEqual(2, seen.Count, label);
                        Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome, label);
                        Assert.AreEqual(HitKind.Target, seen[1].Kind, label);
                    }
                }
            }
        }

        [Test]
        public void PhysX_AHillThatRisesOverTheCentreLine_StopsATurnedShot([Values(0.25f, 0.5f)] float radius)
        {
            using (var scene = new PhysicsTestScene())
            {
                Hill(scene, pieces: true, concave: false);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                bool raised = false;
                world.Hit += _ =>
                {
                    if (raised)
                        return;
                    raised = true;
                    GameObject steeper = scene.Cube(SlopeOrigin + Slope * new Vector3(7f, 0f, 0.3f), name: "Steeper");
                    steeper.transform.rotation = Quaternion.Euler(0f, 0f, 55f);
                    steeper.transform.localScale = new Vector3(4f, 1f, 6f);
                    PhysicsTestScene.Settle();
                };

                List<HitInfo> seen = ShootTheHill(world, Delivery.Straight, radius, Vector3.right);

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.World, seen[1].Kind);
                Assert.Greater((seen[1].Point - seen[0].Point).magnitude, 2f);
            }
        }

        static void MakeConcave(GameObject cube)
        {
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.AddComponent<MeshCollider>().sharedMesh = cube.GetComponent<MeshFilter>().sharedMesh;
        }

        [Test]
        public void PhysX_ALongCast_StopsAtAWallOfTheGroundItPassesOver()
        {
            const float y = 400f;
            foreach (bool wall in new[] { true, false })
            {
                using (var scene = new PhysicsTestScene())
                {
                    GameObject tile = scene.Cube(new Vector3(0f, y + 0.0459f, 0f), name: "Tile");
                    tile.transform.localScale = new Vector3(5f, 0.0979f, 5f);
                    GroundAndWall(scene, y, wall);
                    PhysicsTestScene.Settle();

                    var query = new PhysicsHitQuery { HitTargets = new HitTargetCatalog() };
                    var id = new ProjectileId(1);
                    var from = new Vector3(0f, y + 0.105f, 0f);
                    // The bounce saw its target clear along z; Homing then bent the next segment toward the wall.
                    query.SetIgnore(id, tile.GetComponent<Collider>());
                    query.PassOverGround(id, from, 60f);
                    Vector3 bent = new Vector3(1f, 0.02f, 0f).normalized;

                    bool hit = query.TryCast(id, from + bent * 0.26f, bent, 18f, 0.25f, out HitInfo info);

                    Assert.AreEqual(wall, hit);
                    if (wall)
                    {
                        Assert.AreEqual(HitKind.World, info.Kind);
                        Assert.AreEqual(6f, info.Point.x, 0.6f);
                    }
                }
            }
        }

        [Test]
        public void PhysX_AHitscanBentByHoming_StopsAtAWallOfTheGroundItPassesOver()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                GameObject tile = scene.Cube(new Vector3(0f, y + 0.0459f, 0f), name: "Tile");
                tile.transform.localScale = new Vector3(5f, 0.0979f, 5f);
                GroundAndWall(scene, y, wall: true);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                // The bounce picks A in front of the wall; the lock on B behind it then bends the segment 60 degrees.
                SetEnemy(world, new Vector3(3f, y, 8f), 1f);
                world.SetHitTarget(B, new Vector3(12f, y, 0f), 0.5f, 1.6f, 1f);
                Recipe recipe = StraightRecipe(new Bounce(1, 30f));
                recipe.Delivery = Delivery.Hitscan;
                recipe.MaxRange = 60f;
                recipe.OnTick = new IModifier[] { new Homing(60f) };
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);

                world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = new Vector3(0f, y + 1f, 0f),
                    Direction = Vector3.down,
                    HomingTarget = HomingTarget.Assigned(B)
                });

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome);
                Assert.AreEqual(HitKind.World, seen[1].Kind);
                Assert.AreEqual(6f, seen[1].Point.x, 0.7f);
            }
        }

        static void GroundAndWall(PhysicsTestScene scene, float y, bool wall)
        {
            var mesh = scene.Track(new Mesh());
            mesh.vertices = new[]
            {
                new Vector3(-20f, y, -20f), new Vector3(-20f, y, 20f), new Vector3(20f, y, 20f), new Vector3(20f, y, -20f),
                new Vector3(6f, y, -20f), new Vector3(6f, y, 20f), new Vector3(6f, y + 5f, 20f), new Vector3(6f, y + 5f, -20f)
            };
            mesh.triangles = wall
                ? new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6, 4, 5, 6, 4, 6, 7 }
                : new[] { 0, 1, 2, 0, 2, 3 };
            GameObject ground = scene.Track(new GameObject("GroundAndWall"));
            ground.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        [Test]
        public void PhysX_FloorHit_ReachesAnEnemyRunningAway()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                var ground = new Vector3(6f, y + 0.095f, 0.5f);
                SetEnemy(world, ground, 0.3f);

                List<HitInfo> seen = ShootTheFloor(
                    world,
                    Delivery.Straight,
                    new Vector3(0.5f, y + 0.095f, 0.75f),
                    radius: 0.5f,
                    eachTick: w =>
                    {
                        ground += Vector3.right * (0.4f * Speed / 60f);
                        SetEnemy(w, ground, 0.3f);
                    });

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.Target, seen[1].Kind);
                Assert.Greater(seen[1].Point.x, 8f);
            }
        }

        [Test]
        public void PhysX_FloorHit_PiercesAnEnemyOnTheWay_AndStillReachesThePickedOne()
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan })
            {
                using (var scene = new PhysicsTestScene())
                {
                    TiledFloor(scene, y);
                    PhysicsTestScene.Settle();
                    ProjectileWorld world = scene.World();
                    // B's aim point is out of sight behind a block over the line, so the bounce picks A beyond it.
                    world.SetHitTarget(B, new Vector3(4f, y - 0.105f, 0.75f), 0.5f, 4f, 3.9f);
                    GameObject block = scene.Cube(new Vector3(2.5f, y + 2.2f, 0.75f), name: "Block");
                    block.transform.localScale = new Vector3(1f, 1.5f, 3f);
                    PhysicsTestScene.Settle();
                    SetEnemy(world, new Vector3(12f, y + 0.095f, 0.75f), 0.5f);
                    var seen = new List<HitInfo>();
                    world.Hit += info => seen.Add(info);

                    ShootTheFloor(world, delivery, new Vector3(0.5f, y + 0.095f, 1f), more: new Pierce(1));
                    for (int i = 0; i < 120; i++)
                        world.Tick(1f / 60f);

                    Assert.AreEqual(3, seen.Count, delivery.ToString());
                    Assert.AreEqual(HitKind.World, seen[0].Kind);
                    Assert.AreEqual(B, seen[1].TargetId);
                    Assert.AreEqual(HitOutcome.Pierced, seen[1].Outcome);
                    Assert.AreEqual(A, seen[2].TargetId);
                }
            }
        }

        [Test]
        public void PhysX_ATileStepOfAFewMillimetres_DoesNotEndATurnedShot()
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan })
            {
                using (var scene = new PhysicsTestScene())
                {
                    TiledFloor(scene, y);
                    GameObject step = scene.Cube(new Vector3(6f, y + 0.0509f, 0f), name: "Step");
                    step.transform.localScale = new Vector3(10f, 0.0979f, 10f);
                    PhysicsTestScene.Settle();
                    ProjectileWorld world = scene.World();
                    SetEnemy(world, new Vector3(20f, y + 0.095f, 0.5f), 0.2f);

                    List<HitInfo> seen = ShootTheFloor(world, delivery, new Vector3(0.8f, y + 0.095f, 1f));

                    Assert.AreEqual(2, seen.Count, delivery.ToString());
                    Assert.AreEqual(HitKind.Target, seen[1].Kind, delivery.ToString());
                }
            }
        }

        [Test]
        public void PhysX_AShieldThatReflectsATurnedShot_EndsTheGroundPass()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                Kerb(scene, 3f, y);
                PhysicsTestScene.Settle();
                // The low aim point keeps the shot level, and the shield's centre is at its height: it comes back level.
                SetEnemy(world, new Vector3(10f, y + 0.095f, 1f), 0.1f);
                world.AddShieldSphere(new Vector3(10f, y + 0.35f, 1f), 4f);
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                int blocks = 0;
                world.ShieldBlocked += _ => blocks++;
                Vector3 direction = new Vector3(0.2f, -1f, 0f).normalized;
                world.Spawn(new SpawnRequest
                {
                    Recipe = StraightRecipe(new Bounce(1, 30f)),
                    Position = new Vector3(0.5f, y, 1f) - direction * 3f,
                    Direction = direction,
                    ShieldResponse = ShieldResponse.Bounce
                });
                for (int i = 0; i < 200 && seen.Count < 2 && world.ActiveCount > 0; i++)
                    world.Tick(1f / 60f);

                Assert.AreEqual(1, blocks);
                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.World, seen[1].Kind);
                Assert.AreEqual(3.5f, seen[1].Point.x, 0.3f);
            }
        }

        [Test]
        public void PhysX_TargetHitLowOverTheFloor_ReachesTheNextTarget()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                world.SetHitTarget(A, new Vector3(0.5f, y + 0.1f, 1f), 0.5f);
                world.SetHitTarget(B, new Vector3(9f, y - 0.1f, 1f), 0.5f, 1.6f, 0.6f);
                Recipe recipe = StraightRecipe(new Bounce(1, 30f));
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                Vector3 direction = new Vector3(0f, -0.2f, 1f).normalized;
                world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = new Vector3(0.5f, y + 0.36f, 0.24f) - direction * 3f,
                    Direction = direction
                });
                for (int i = 0; i < 120 && seen.Count < 2; i++)
                    world.Tick(1f / 60f);

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(A, seen[0].TargetId);
                Assert.Less(seen[0].Point.y, y + 0.095f + recipe.Radius);
                Assert.AreEqual(B, seen[1].TargetId);
            }
        }

        [Test]
        public void PhysX_FloorHitBesideRaisedTiles_ClimbsOverTheirEdge()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y, tilesFromX: 5f);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                SetEnemy(world, new Vector3(12f, y + 0.095f, 1f), 1f);

                List<HitInfo> seen = ShootTheFloor(world, Delivery.Straight, new Vector3(3f, y, 1f));

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.Target, seen[1].Kind);
            }
        }

        [Test]
        public void PhysX_FloorHit_StillStopsAtAWallItsBodyTouches()
        {
            const float y = 400f;
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Hitscan })
            {
                using (var scene = new PhysicsTestScene())
                {
                    TiledFloor(scene, y);
                    GameObject wall = scene.Cube(new Vector3(5f, y + 1.5f, 1.9f), name: "Wall");
                    wall.transform.localScale = new Vector3(1f, 3f, 2f);
                    PhysicsTestScene.Settle();
                    ProjectileWorld world = scene.World();
                    SetEnemy(world, new Vector3(10f, y + 0.095f, 1f), 1f);

                    List<HitInfo> seen = ShootTheFloor(world, delivery, new Vector3(0.5f, y + 0.095f, 1f));

                    Assert.AreEqual(2, seen.Count);
                    Assert.AreEqual(HitKind.World, seen[1].Kind);
                    Assert.AreEqual(4.5f, seen[1].Point.x, 0.3f);
                }
            }
        }

        [Test]
        public void PhysX_FloorHit_StopsAtAWallRaisedInItsWayAfterTheBounce()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                SetEnemy(world, new Vector3(12f, y + 0.095f, 1f), 1f);
                bool raised = false;
                world.Hit += _ =>
                {
                    if (raised)
                        return;
                    raised = true;
                    GameObject low = scene.Cube(new Vector3(6f, y + 0.4f, 1f), name: "LowWall");
                    low.transform.localScale = new Vector3(0.5f, 0.8f, 6f);
                    PhysicsTestScene.Settle();
                };

                List<HitInfo> seen = ShootTheFloor(world, Delivery.Straight, new Vector3(0.5f, y + 0.095f, 1f));

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.World, seen[1].Kind);
                Assert.AreEqual(5.75f, seen[1].Point.x, 0.3f);
            }
        }

        [Test]
        public void PhysX_FloorPass_EndsAtTwiceTheDistanceToTheTargetPicked()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                Kerb(scene, 13f, y);
                Kerb(scene, 18f, y);
                PhysicsTestScene.Settle();
                SetEnemy(world, new Vector3(8f, y + 0.095f, 1f), 0.1f);
                world.Hit += _ => world.RemoveHitTarget(A);

                List<HitInfo> seen = ShootTheFloor(world, Delivery.Straight, new Vector3(0.5f, y + 0.095f, 1f));

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.World, seen[1].Kind);
                Assert.AreEqual(17.5f, seen[1].Point.x, 0.3f);
            }
        }

        [Test]
        public void PhysX_RetargetedFloorHit_DoesNotAllocate()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                world.ProcGate = new FixedGate();
                SetEnemy(world, new Vector3(4f, y + 0.095f, 1f), 1f);
                world.SetHitTarget(B, new Vector3(-4f, y + 0.6f, 1f), 0.5f);
                Recipe recipe = StraightRecipe(new Bounce(1, 30f));
                recipe.LifetimeSeconds = 60f;
                int hits = 0;
                world.Hit += _ => hits++;
                Vector3 land = new Vector3(0.5f, y + 0.095f, 1f);
                world.Spawn(new SpawnRequest { Recipe = recipe, Position = land + Vector3.up * 2f, Direction = Vector3.down });
                for (int i = 0; i < 120; i++)
                    world.Tick(1f / 60f);

                int before = hits;
                Assert.That(() =>
                {
                    for (int i = 0; i < 120; i++)
                        world.Tick(1f / 60f);
                }, Is.Not.AllocatingGCMemory());
                Assert.Greater(hits, before + 2);
            }
        }

        [Test]
        public void Lookup_UsesTheBroadPhase_AndMatchesTheLinearScan()
        {
            var broad = new HitTargetCatalog();
            var linear = new HitTargetCatalog(broadPhase: false);
            for (int i = 0; i < 400; i++)
            {
                var position = new Vector3((i % 20) * 3f, (i % 3) * 0.5f, (i / 20) * 3f);
                broad.Set(new TargetId(i), position, 0.5f);
                linear.Set(new TargetId(i), position, 0.5f);
            }

            var centers = new[] { new Vector3(10f, 0f, 10f), new Vector3(30f, 1f, 45f), new Vector3(-2f, 0f, -2f) };
            foreach (Vector3 center in centers)
            {
                int before = broad.NarrowPhaseTests;
                int count = broad.GatherWithin(center, 5f);
                Assert.Less(broad.NarrowPhaseTests - before, 100);
                var found = new List<(TargetId, float)>();
                for (int i = 0; i < count; i++)
                {
                    broad.WithinAt(i, out TargetId id, out _, out float sqrDistance);
                    found.Add((id, sqrDistance));
                }

                int expected = linear.GatherWithin(center, 5f);
                Assert.AreEqual(expected, count);
                for (int i = 0; i < expected; i++)
                {
                    linear.WithinAt(i, out TargetId id, out _, out float sqrDistance);
                    Assert.AreEqual(id, found[i].Item1);
                    Assert.AreEqual(sqrDistance, found[i].Item2);
                }
            }
        }

        [Test]
        public void RetargetedBounce_DoesNotAllocate()
        {
            Recipe recipe = StraightRecipe(new Bounce(1, 10f));
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.ProcGate = new FixedGate();
                for (int i = 0; i < 200; i++)
                    world.SetHitTarget(new TargetId(i), new Vector3((i % 20) * 3f - 30f, 0f, (i / 20) * 3f + 8f), 0.5f);
                world.SetHitTarget(new TargetId(500), new Vector3(3f, 0f, 2f), 0.5f);
                world.SetHitTarget(new TargetId(501), new Vector3(-4f, 0f, 2f), 0.5f);
                hits.AddSightBlocker(new Vector3(1.5f, 0f, 2f), 0.5f);
                ProjectileId id = Fire(world, recipe);

                void Step()
                {
                    hits.Queue(HitKind.World, WallPoint, Vector3.back);
                    world.Tick(0.001f);
                }

                for (int i = 0; i < 4; i++)
                    Step();

                int sightTests = hits.SightTests;
                Assert.That(() =>
                {
                    for (int i = 0; i < 8; i++)
                        Step();
                }, Is.Not.AllocatingGCMemory());
                Assert.AreEqual(sightTests + 16, hits.SightTests);
                AssertVector(Toward(new Vector3(-4f, 0f, 2f), WallPoint, Vector3.back), VelocityOf(world, id));
            }
        }
    }
}
