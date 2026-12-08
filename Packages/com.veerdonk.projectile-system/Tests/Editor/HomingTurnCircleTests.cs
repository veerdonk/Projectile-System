using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class HomingTurnCircleTests
    {
        const float Speed = 20f;
        const float TurnRate = 360f;
        const float Dt = 1f / 60f;
        static readonly TargetId Target = new TargetId(1);

        [Test]
        public void TargetInsideTheTurnCircle_BesideTravel_KeepsTheLock_AndDoesNotTurn()
        {
            Vector3 velocity = VelocityAfterOneTick(new Vector3(3f, -1.5f, 0f), out HomingTarget locked);

            Assert.Less(Vector3.Angle(Vector3.up, velocity), 0.01f);
            Assert.IsTrue(locked.IsAssigned);
            Assert.AreEqual(Target, locked.Id);
        }

        [Test]
        public void TargetOutsideTheTurnCircle_TurnsAtTheFullRate()
        {
            Vector3 velocity = VelocityAfterOneTick(new Vector3(8f, 0f, 0f), out _);

            Assert.AreEqual(TurnRate * Dt, Vector3.Angle(Vector3.up, velocity), 0.05f);
        }

        [Test]
        public void TargetInsideTheTurnCircle_InFrontOfTravel_TurnsAtTheFullRate()
        {
            Vector3 velocity = VelocityAfterOneTick(new Vector3(2f, 1f, 0f), out _);

            Assert.AreEqual(TurnRate * Dt, Vector3.Angle(Vector3.up, velocity), 0.05f);
        }

        [Test]
        public void TargetInsideTheTurnCircle_InFrontOfTravel_IsReachedAfterPassingIt()
        {
            Assert.Less(ClosestApproach(new Vector3(2f, 1f, 0f), 3f), 0.25f);
        }

        [Test]
        public void TargetBehindTravel_TurnsAtTheFullRate()
        {
            Vector3 velocity = VelocityAfterOneTick(new Vector3(0.001f, -4f, 0f), out _);

            Assert.AreEqual(TurnRate * Dt, Vector3.Angle(Vector3.up, velocity), 0.05f);
        }

        [Test]
        public void TargetInsideTheTurnCircle_IsReachedAfterFlyingOn()
        {
            var targetPosition = new Vector3(3f, -1.5f, 0f);

            Assert.Less(ClosestApproach(targetPosition, 3f), 0.25f);
        }

        [Test]
        public void TargetInsideTheTurnCircle_IsReachedAtACoarserTick()
        {
            Assert.Less(ClosestApproach(new Vector3(3f, -1.5f, 0f), 3f, 0.02f), 0.3f);
        }

        [Test]
        public void Hitscan_TargetBesideTheMuzzleInsideTheTurnCircle_StillKinksOntoIt()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "turn-circle-hitscan",
                speed: Speed,
                lifetime: 5f,
                onTick: new IModifier[] { new Homing(120f) });
            recipe.Delivery = Delivery.Hitscan;
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);
                world.SetHitTarget(Target, new Vector3(3f, 0f, -0.1f), 0.5f);
                world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward,
                    HomingTarget = HomingTarget.Assigned(Target)
                });

                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(Target, seen[0].TargetId);
            }
        }

        [Test]
        public void TargetOutsideTheTurnCircle_IsReached()
        {
            Assert.Less(ClosestApproach(new Vector3(8f, 0f, 0f), 3f), 0.25f);
        }

        [Test]
        public void InsideTurnCircle_IsFalseWithNoTurnRadius()
        {
            Assert.AreEqual(0f, Homing.TurnRadius(Speed, 0f));
            Assert.AreEqual(0f, Homing.TurnRadius(0f, TurnRate));
            Assert.IsFalse(Homing.InsideTurnCircle(new Vector3(1f, 0f, 0f), Vector3.up, 0f));
            Assert.IsTrue(Homing.InsideTurnCircle(new Vector3(1f, 0f, 0f), Vector3.up, 1f));
            Assert.IsFalse(Homing.InsideTurnCircle(new Vector3(3f, 0f, 0f), Vector3.up, 1f));
        }

        static Vector3 VelocityAfterOneTick(Vector3 targetPosition, out HomingTarget locked)
        {
            Recipe recipe = HomingRecipe("turn-circle-tick");
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                ProjectileId id = Spawn(world, recipe, targetPosition);
                world.Tick(Dt);

                Assert.IsTrue(world.TryGetState(id, out _, out Vector3 velocity, out _));
                Assert.IsTrue(world.TryGetHomingTarget(id, out locked));
                return velocity;
            }
        }

        static float ClosestApproach(Vector3 targetPosition, float seconds, float dt = Dt)
        {
            Recipe recipe = HomingRecipe("turn-circle-reach");
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                ProjectileId id = Spawn(world, recipe, targetPosition);
                float closest = float.MaxValue;
                for (float t = 0f; t < seconds; t += dt)
                {
                    world.Tick(dt);
                    Assert.IsTrue(world.TryGetState(id, out Vector3 position, out _, out _));
                    closest = Mathf.Min(closest, Vector3.Distance(position, targetPosition));
                }

                return closest;
            }
        }

        static ProjectileId Spawn(ProjectileWorld world, Recipe recipe, Vector3 targetPosition)
        {
            world.SetHomingCandidate(Target, targetPosition);
            return world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Vector3.zero,
                Direction = Vector3.up,
                HomingTarget = HomingTarget.Assigned(Target)
            });
        }

        static Recipe HomingRecipe(string id)
        {
            return SimulationTestHelper.CreateRecipe(
                id,
                speed: Speed,
                lifetime: 10f,
                onTick: new IModifier[] { new Homing(TurnRate) });
        }
    }
}
