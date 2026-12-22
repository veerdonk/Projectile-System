using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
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

                AssertVector(Vector3.right * Speed, VelocityOf(world, id));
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
                Vector3 expected = (new Vector3(4f, 0f, 3f) - seen[0].Point).normalized * Speed;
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
                Vector3 expected = (new Vector3(0f, 0f, 3f) - seen[1].Point).normalized * Speed;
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

                AssertVector(Vector3.left * Speed, VelocityOf(world, id));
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

                AssertVector(Vector3.left * Speed, VelocityOf(world, id));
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

                AssertVector(Vector3.left * Speed, VelocityOf(world, id));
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

                AssertVector(new Vector3(0f, 0.5f, -4.5f).normalized * Speed, VelocityOf(world, id));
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

                AssertVector(Vector3.right * Speed, VelocityOf(world, id));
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
                Vector3 expected = (new Vector3(4f, 0f, 3f) - seen[0].Point).normalized * Speed;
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

                AssertVector(Vector3.right * Speed, VelocityOf(world, id));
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
                AssertVector(Vector3.right * contact.magnitude, turned);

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
                        ? (targetPosition - seen[0].Point).normalized * Speed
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
                    AssertVector((picked - wall).normalized * Speed, VelocityOf(world, id));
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

            Assert.AreEqual(0, catalog.HitRank(child, A));
            Assert.AreEqual(1, catalog.HitRank(child, B));
            Assert.AreEqual(-1, catalog.HitRank(parent, B));

            catalog.Release(parent);
            Assert.AreEqual(-1, catalog.HitRank(parent, A));
            Assert.AreEqual(0, catalog.HitRank(child, A));
            catalog.ClearIgnore(child);
            Assert.AreEqual(-1, catalog.HitRank(child, A));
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
            float retargetRadius = 30f)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "floor",
                speed: Speed,
                lifetime: 5f,
                radius: radius,
                onHit: new IModifier[] { new Bounce(1, retargetRadius) });
            recipe.Delivery = delivery;
            recipe.MaxRange = 60f;
            recipe.BeamPulseSeconds = 1f;
            var seen = new List<HitInfo>();
            world.Hit += info => seen.Add(info);
            Vector3 direction = new Vector3(0f, -0.5f, 1f).normalized;
            world.Spawn(new SpawnRequest { Recipe = recipe, Position = land - direction * 4f, Direction = direction });
            for (int i = 0; i < 180 && seen.Count < 2; i++)
                world.Tick(1f / 60f);
            return seen;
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
            foreach (Delivery delivery in new[] { Delivery.Straight, Delivery.Arc, Delivery.Hitscan, Delivery.Beam })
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
        public void PhysX_FloorPass_EndsWhereTheTargetWas()
        {
            const float y = 400f;
            using (var scene = new PhysicsTestScene())
            {
                TiledFloor(scene, y);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                SetEnemy(world, new Vector3(8f, y + 0.095f, 1f), 0.1f);
                world.Hit += _ => world.RemoveHitTarget(A);

                List<HitInfo> seen = ShootTheFloor(world, Delivery.Straight, new Vector3(0.5f, y + 0.095f, 1f));

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.World, seen[1].Kind);
                Assert.Greater(seen[1].Point.x, 7f);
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
                AssertVector(Vector3.left * Speed, VelocityOf(world, id));
            }
        }
    }
}
