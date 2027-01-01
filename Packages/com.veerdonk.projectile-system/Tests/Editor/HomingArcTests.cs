using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class HomingArcTests
    {
        const float Speed = 15f;
        const float G = 9.81f;
        const float ShotRadius = 0.2f;
        const float TargetRadius = 1f;
        const float Dt = 1f / 60f;

        // Vector3.RotateTowards leaves a direction alone within about 0.256 degrees, so a turn owed shows up late.
        const float RotateTowardsDeadZone = 0.26f;
        static readonly Vector3 Muzzle = new Vector3(0f, 1.5f, 0f);
        static readonly TargetId Target = new TargetId(1);

        [Test]
        public void AimedArc_HitsAStandingTarget_AtEveryDistanceItReaches(
            [Values(10f, 30f, 90f, 360f)] float turnRate,
            [Values(false, true)] bool lob,
            [Values(1f / 30f, 1f / 60f, 1f / 144f)] float dt)
        {
            var missed = new List<float>();
            int reached = 0;
            for (float distance = 4f; distance < 30f; distance += 0.5f)
            {
                Vector3 target = Standing(distance);
                if (!TryAim(target, lob, out Vector3 direction) || !Hits(Arc(), target, direction, dt))
                    continue;

                reached++;
                if (!Hits(Arc(new Homing(turnRate)), target, direction, dt))
                    missed.Add(distance);
            }

            Assert.Greater(reached, 35);
            Assert.IsEmpty(missed, "Distances the unsteered shot hits and the homing one misses");
        }

        [Test]
        public void ArcAimedAtTheFootOfALowTarget_HitsIt([Values(16f, 20f, 24f)] float distance)
        {
            var foot = new Vector3(0f, 0f, distance);
            Assert.IsTrue(TryAim(foot, lob: false, out Vector3 direction));
            Recipe recipe = Arc(new Homing(30f));
            bool hit = false;
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.Hit += _ => hit = true;
                world.SetHitTarget(Target, new Vector3(0f, -1.3f, distance), 1.1f, 2.2f, 1.8f);
                ProjectileId id = world.Spawn(new SpawnRequest { Recipe = recipe, Position = Muzzle, Direction = direction });
                while (world.TryGetState(id, out Vector3 position, out _, out _) && position.y > ShotRadius)
                    world.Tick(Dt);
            }

            Assert.IsTrue(hit);
        }

        [Test]
        public void AimedLob_StaysALob([Values(30f, 360f)] float turnRate)
        {
            Vector3 target = Standing(16f);
            Assert.IsTrue(TryAim(target, lob: true, out Vector3 direction));
            List<Vector3> unsteered = Fly(Arc(), target, direction, out _);
            List<Vector3> steered = Fly(Arc(new Homing(turnRate)), target, direction, out bool hit);

            Assert.IsTrue(hit);
            Assert.Greater(Highest(unsteered), 8f);
            Assert.AreEqual(Highest(unsteered), Highest(steered), 0.25f);
        }

        [Test]
        public void AimedArc_IsNeverTurnedMoreInATickThanGravityTurnsIt(
            [Values(30f, 360f)] float turnRate,
            [Values(false, true)] bool lob,
            [Values(1f / 30f, 1f / 60f, 1f / 144f)] float dt)
        {
            int flown = 0;
            for (float distance = 4f; distance < 30f; distance += 0.2f)
            {
                Vector3 target = Standing(distance);
                if (!TryAim(target, lob, out Vector3 direction))
                    continue;

                flown++;
                float gravityTurn = Mathf.Atan(G * dt / (direction.z * Speed)) * Mathf.Rad2Deg;
                Assert.LessOrEqual(LargestHomingTurn(Arc(new Homing(turnRate)), target, direction, dt), gravityTurn + RotateTowardsDeadZone, $"{distance} m");
            }

            Assert.Greater(flown, 90);
        }

        [Test]
        public void LobThatWouldOutliveTheShot_TakesTheFlatArc()
        {
            Vector3 target = Muzzle + Vector3.forward * 8f;
            Vector3 travel = Quaternion.AngleAxis(-60f, Vector3.right) * Vector3.forward;
            Recipe brief = Arc(new Homing(360f));
            brief.LifetimeSeconds = 2f;

            Assert.IsTrue(Hits(brief, target, travel, Dt), "2 s, flat arc");
            List<Vector3> lob = Fly(Arc(new Homing(360f)), target, travel, out bool hit);
            Assert.IsTrue(hit, "8 s, lob");
            Assert.Greater(Highest(lob), 10f);
        }

        [TestCase(1e-3f)]
        [TestCase(1e-7f)]
        [TestCase(1e-12f)]
        [TestCase(1e-19f)]
        [TestCase(1e-30f)]
        [TestCase(float.Epsilon)]
        public void AlmostNoGravity_TurnsStraightAtItsTarget(float gravity)
        {
            Vector3 target = Muzzle + new Vector3(10f, 0f, 17f);
            Vector3 travel = new Vector3(0f, 1f, 1f).normalized;
            Vector3 expected = Vector3.RotateTowards(travel, (target - Muzzle).normalized, 360f * Dt * Mathf.Deg2Rad, 0f) * Speed;
            AssertClose(expected, VelocityAfterOneTick(Shot(Delivery.Arc, gravity, new Homing(360f)), target, travel));
        }

        [Test]
        public void TargetLessThanAMillisecondAhead_IsTurnedStraightAt()
        {
            Vector3 target = Muzzle + new Vector3(0.007f, 0f, 0.007f);
            Vector3 expected = Vector3.RotateTowards(Vector3.forward, (target - Muzzle).normalized, 360f * Dt * Mathf.Deg2Rad, 0f) * Speed
                + Vector3.down * (G * Dt);
            AssertClose(expected, VelocityAfterOneTick(Arc(new Homing(360f)), target, Vector3.forward));
        }

        [TestCase(6f, 1f)]
        [TestCase(20f, 1f)]
        [TestCase(-6f, -1f)]
        [TestCase(-20f, -1f)]
        public void TargetStraightAboveOrBelow_IsTurnedStraightAt(float height, float side)
        {
            Vector3 expected = Vector3.RotateTowards(Vector3.forward, Vector3.up * side, 360f * Dt * Mathf.Deg2Rad, 0f) * Speed
                + Vector3.down * (G * Dt);
            AssertClose(expected, VelocityAfterOneTick(Arc(new Homing(360f)), Muzzle + Vector3.up * height, Vector3.forward));
        }

        [Test]
        public void AfterAPierce_FallsOntoTheNextTarget()
        {
            Vector3 second = Standing(23f);
            Assert.IsTrue(TryAim(second, lob: false, out Vector3 direction));
            var next = new TargetId(2);
            Recipe recipe = Arc(new Homing(30f));
            recipe.OnHit = new IModifier[] { new Pierce(1) };
            var hits = new List<TargetId>();
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.Hit += info => hits.Add(info.TargetId);
                world.SetHitTarget(Target, Muzzle + direction * 3f, 0.5f);
                world.SetHitTarget(next, second, TargetRadius);
                ProjectileId id = world.Spawn(new SpawnRequest { Recipe = recipe, Position = Muzzle, Direction = direction });
                while (world.TryGetState(id, out Vector3 position, out _, out _) && position.y > ShotRadius)
                    world.Tick(Dt);
            }

            CollectionAssert.AreEqual(new[] { Target, next }, hits);
        }

        [Test]
        public void AfterABounce_FallsOntoItsTarget()
        {
            Vector3 target = Standing(24f);
            Recipe recipe = Arc(new Homing(30f));
            recipe.OnHit = new IModifier[] { new Bounce(1) };
            var hits = new List<HitInfo>();
            (ProjectileWorld world, ScriptedHitQuery query) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.Hit += info => hits.Add(info);
                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Muzzle,
                    Direction = new Vector3(0f, -1f, 1f).normalized
                });
                while (world.TryGetState(id, out Vector3 position, out Vector3 velocity, out _) && (position.y > ShotRadius || velocity.y > 0f))
                {
                    if (hits.Count == 0 && position.y < 0.5f)
                    {
                        query.Queue(HitKind.World, new Vector3(0f, 0f, position.z), Vector3.up);
                        world.SetHitTarget(Target, target, TargetRadius);
                    }

                    world.Tick(Dt);
                }
            }

            Assert.AreEqual(2, hits.Count);
            Assert.AreEqual(HitKind.World, hits[0].Kind);
            Assert.AreEqual(Target, hits[1].TargetId);
        }

        [Test]
        public void MultiplyChildOnAnArc_FallsOntoItsTarget()
        {
            Vector3 target = Standing(23f);
            Assert.IsTrue(TryAim(target, lob: false, out Vector3 direction));
            Recipe child = Arc(new Homing(30f));
            child.Id = "homing-arc-child";
            Recipe parent = Arc();
            parent.LifetimeSeconds = 0.1f;
            parent.OnExpire = new IModifier[] { new Multiply(1, child) };
            int hits = 0;
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(parent);
            using (world)
            {
                world.Hit += info => hits += info.TargetId.Equals(Target) ? 1 : 0;
                world.SetHitTarget(Target, target, TargetRadius);
                world.Spawn(new SpawnRequest { Recipe = parent, Position = Muzzle, Direction = direction });
                while (world.TryGetActiveAt(0, out _, out Vector3 position, out _, out _) && position.y > ShotRadius)
                    world.Tick(Dt);
            }

            Assert.AreEqual(1, hits);
        }

        [TestCase(-10f, 0f, 30f)]
        [TestCase(10f, 0f, 30f)]
        [TestCase(-5f, 15f, 30f)]
        [TestCase(-10f, 15f, 60f)]
        [TestCase(10f, -15f, 60f)]
        public void ArcAimedOff_TurnsOntoItsTarget(float pitch, float yaw, float turnRate)
        {
            for (float distance = 14f; distance <= 20f; distance += 2f)
            {
                Vector3 target = Standing(distance);
                Assert.IsTrue(TryAim(target, lob: false, out Vector3 aimed));
                Vector3 direction = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, Vector3.right) * aimed;

                Assert.IsFalse(Hits(Arc(), target, direction, Dt), $"{distance} m, unsteered");
                Assert.IsTrue(Hits(Arc(new Homing(turnRate)), target, direction, Dt), $"{distance} m, homing");
            }
        }

        [Test]
        public void TargetWithinReach_TurnsTowardTheDirectionWhoseFallPassesThroughIt()
        {
            Vector3 target = Standing(20f);
            Assert.IsTrue(TryAim(target, lob: false, out Vector3 solved));
            Vector3 travel = Quaternion.AngleAxis(10f, Vector3.right) * solved;

            Vector3 expected = Vector3.RotateTowards(travel, solved, 30f * Dt * Mathf.Deg2Rad, 0f) * Speed + Vector3.down * (G * Dt);
            AssertClose(expected, VelocityAfterOneTick(Arc(new Homing(30f)), target, travel));
        }

        [Test]
        public void TargetOutOfReach_IsTurnedStraightAt()
        {
            Vector3 target = Standing(60f);
            Assert.IsFalse(TryAim(target, lob: false, out _));
            Vector3 travel = new Vector3(0f, 1f, 1f).normalized;

            Vector3 line = (target - Muzzle).normalized;
            Vector3 expected = Vector3.RotateTowards(travel, line, 30f * Dt * Mathf.Deg2Rad, 0f) * Speed + Vector3.down * (G * Dt);
            AssertClose(expected, VelocityAfterOneTick(Arc(new Homing(30f)), target, travel));
        }

        [Test]
        public void TargetInsideTheTurnCircle_BesideTravel_IsNotTurnedToward()
        {
            Vector3 target = Muzzle + new Vector3(0f, -0.5f, 3f);
            Vector3 expected = Vector3.up * Speed + Vector3.down * (G * Dt);
            AssertClose(expected, VelocityAfterOneTick(Arc(new Homing(90f)), target, Vector3.up));
        }

        [Test]
        public void TheFallIsThatOfTheInstance_NotOfTheRecipe()
        {
            const float scale = 0.5f;
            Vector3 target = Standing(38f);
            Assert.IsTrue(BallisticAim.TrySolve(Muzzle, target, Speed, G * scale, out Vector3 direction));
            Recipe recipe = Arc(new Homing(30f));
            recipe.OnTravel = new IModifier[] { new Gravity(scale) };

            Assert.IsTrue(Hits(recipe, target, direction, Dt));
        }

        [Test]
        public void StraightShot_TurnsStraightAtItsTarget_WhateverItsRecipeGravity([Values(0f, G)] float gravity)
        {
            Recipe recipe = Shot(Delivery.Straight, gravity, new Homing(30f));
            AssertFliesAsTurnedStraightAt(recipe, 0f);
        }

        [Test]
        public void ArcWithoutGravity_TurnsStraightAtItsTarget()
        {
            AssertFliesAsTurnedStraightAt(Shot(Delivery.Arc, 0f, new Homing(30f)), 0f);
        }

        [Test]
        public void ArcWithoutHoming_FallsAsBefore()
        {
            AssertFliesAsTurnedStraightAt(Shot(Delivery.Arc, G), G, turnRate: 0f);
        }

        [Test]
        public void HitscanAndBeam_BendTheSameWithAndWithoutRecipeGravity([Values(Delivery.Hitscan, Delivery.Beam)] Delivery delivery)
        {
            List<HitInfo> level = LineHits(delivery, 0f);
            List<HitInfo> withGravity = LineHits(delivery, G);

            Assert.AreEqual(2, level.Count);
            Assert.AreEqual(level.Count, withGravity.Count);
            for (int i = 0; i < level.Count; i++)
            {
                Assert.AreEqual(level[i].TargetId, withGravity[i].TargetId);
                Assert.AreEqual(level[i].Point, withGravity[i].Point);
                Assert.AreEqual(level[i].Normal, withGravity[i].Normal);
            }
        }

        [Test]
        public void HomingArc_AllocatesNothingPerTick()
        {
            Recipe recipe = Arc(new Homing(30f));
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                Vector3 target = Standing(22f);
                Assert.IsTrue(TryAim(target, lob: true, out Vector3 direction));
                ProjectileId id = Spawn(world, recipe, target, direction);
                for (int i = 0; i < 20; i++)
                    world.Tick(Dt);

                Assert.That(() =>
                {
                    for (int i = 0; i < 20; i++)
                        world.Tick(Dt);
                }, Is.Not.AllocatingGCMemory());
                Assert.IsTrue(world.TryGetState(id, out _, out _, out _));
            }
        }

        static void AssertFliesAsTurnedStraightAt(Recipe recipe, float fall, float turnRate = 30f)
        {
            Vector3 target = Standing(20f) + Vector3.right * 6f;
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                Vector3 position = Muzzle;
                Vector3 velocity = new Vector3(0f, 0.3f, 1f).normalized * Speed;
                ProjectileId id = Spawn(world, recipe, target, velocity);
                for (int i = 0; i < 60; i++)
                {
                    float speed = velocity.magnitude;
                    Vector3 turned = Vector3.RotateTowards(velocity / speed, (target - position).normalized, turnRate * Dt * Mathf.Deg2Rad, 0f);
                    velocity = turned * speed + Vector3.down * (fall * Dt);
                    position += velocity * Dt;
                    world.Tick(Dt);

                    Assert.IsTrue(world.TryGetState(id, out Vector3 flown, out _, out _));
                    Assert.Less(Vector3.Distance(position, flown), 1e-3f, $"Tick {i}");
                }
            }
        }

        static List<HitInfo> LineHits(Delivery delivery, float gravity)
        {
            Recipe recipe = Shot(delivery, gravity, new Homing(120f));
            recipe.OnHit = new IModifier[] { new Pierce(1) };
            recipe.BeamPulseSeconds = 1f;
            var hits = new List<HitInfo>();
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.Hit += info => hits.Add(info);
                world.SetHitTarget(Target, new Vector3(0f, 1.5f, 5f), 0.5f);
                world.SetHitTarget(new TargetId(2), new Vector3(3f, 2.5f, 14f), 0.5f);
                world.Spawn(new SpawnRequest { Recipe = recipe, Position = Muzzle, Direction = Vector3.forward });
            }

            return hits;
        }

        static Vector3 VelocityAfterOneTick(Recipe recipe, Vector3 target, Vector3 direction)
        {
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                ProjectileId id = Spawn(world, recipe, target, direction);
                world.Tick(Dt);
                Assert.IsTrue(world.TryGetState(id, out _, out Vector3 velocity, out _));
                return velocity;
            }
        }

        static float LargestHomingTurn(Recipe recipe, Vector3 target, Vector3 direction, float dt)
        {
            float largest = 0f;
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.SetHitTarget(Target, target, TargetRadius);
                ProjectileId id = Spawn(world, recipe, target, direction);
                while (world.TryGetState(id, out Vector3 position, out Vector3 before, out _) && position.y > ShotRadius)
                {
                    world.Tick(dt);
                    if (world.TryGetState(id, out _, out Vector3 after, out _))
                        largest = Mathf.Max(largest, Vector3.Angle(before, after + Vector3.up * (G * dt)));
                }
            }

            return largest;
        }

        static bool Hits(Recipe recipe, Vector3 target, Vector3 direction, float dt)
        {
            Fly(recipe, target, direction, out bool hit, dt);
            return hit;
        }

        static List<Vector3> Fly(Recipe recipe, Vector3 target, Vector3 direction, out bool hit, float dt = Dt)
        {
            var path = new List<Vector3>();
            bool struck = false;
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.Hit += info => struck |= info.TargetId.Equals(Target);
                world.SetHitTarget(Target, target, TargetRadius);
                ProjectileId id = Spawn(world, recipe, target, direction);
                while (world.TryGetState(id, out Vector3 position, out _, out _) && position.y > ShotRadius)
                {
                    path.Add(position);
                    world.Tick(dt);
                }
            }

            hit = struck;
            return path;
        }

        static ProjectileId Spawn(ProjectileWorld world, Recipe recipe, Vector3 target, Vector3 direction)
        {
            world.SetHomingCandidate(Target, target);
            return world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = Muzzle,
                Direction = direction,
                HomingTarget = HomingTarget.Assigned(Target)
            });
        }

        static bool TryAim(Vector3 target, bool lob, out Vector3 direction)
        {
            direction = default;
            Vector3 offset = target - Muzzle;
            float squared = Speed * Speed;
            float root = squared * squared - G * (G * offset.z * offset.z + 2f * offset.y * squared);
            if (root < 0f)
                return false;

            float climb = Mathf.Atan2(squared + (lob ? 1f : -1f) * Mathf.Sqrt(root), G * offset.z);
            direction = new Vector3(0f, Mathf.Sin(climb), Mathf.Cos(climb));
            return true;
        }

        static void AssertClose(Vector3 expected, Vector3 actual)
        {
            Assert.IsTrue(Vector3.Distance(expected, actual) < 1e-3f, $"Expected {expected:F4}, got {actual:F4}");
        }

        static float Highest(List<Vector3> path)
        {
            float highest = float.MinValue;
            for (int i = 0; i < path.Count; i++)
                highest = Mathf.Max(highest, path[i].y);
            return highest;
        }

        static Vector3 Standing(float distance) => new Vector3(0f, TargetRadius, distance);

        static Recipe Arc(params IModifier[] onTick) => Shot(Delivery.Arc, G, onTick);

        static Recipe Shot(Delivery delivery, float gravity, params IModifier[] onTick)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "homing-arc",
                speed: Speed,
                lifetime: 8f,
                radius: ShotRadius,
                gravity: gravity,
                onTick: onTick);
            recipe.Delivery = delivery;
            return recipe;
        }
    }
}
