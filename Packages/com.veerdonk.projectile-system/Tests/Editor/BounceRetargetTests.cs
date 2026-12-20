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
        public void TargetHitEarlier_CanBePickedAgain()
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
