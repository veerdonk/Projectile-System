using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class BounceTests
    {
        [Test]
        public void Bounce1_ReflectsVelocity_ThenTargetHitDespawns()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "bounce",
                speed: 20f,
                lifetime: 5f,
                onHit: new IModifier[] { new Bounce(1) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe, prewarm: 4);
            using (world)
            {
                int availableBefore = world.AvailableCount;
                var seen = new System.Collections.Generic.List<HitInfo>();
                world.Hit += info => seen.Add(info);
                ExpireInfo? expired = null;
                world.Expired += info => expired = info;

                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });

                Assert.IsTrue(world.TryGetRemaining(id, out int pierce, out int bounce));
                Assert.AreEqual(0, pierce);
                Assert.AreEqual(1, bounce);

                Vector3 point = new Vector3(0f, 0f, 2f);
                Vector3 normal = Vector3.back;
                hits.Queue(HitKind.World, point, normal);
                world.Tick(0.1f);

                Assert.AreEqual(1, world.ActiveCount);
                Assert.IsTrue(world.TryGetRemaining(id, out pierce, out bounce));
                Assert.AreEqual(0, pierce);
                Assert.AreEqual(0, bounce);
                Assert.IsTrue(world.TryGetState(id, out _, out Vector3 velocity, out _));
                Vector3 expected = Vector3.Reflect(Vector3.forward * recipe.Speed, normal.normalized);
                Assert.AreEqual(expected.x, velocity.x, 0.0001f);
                Assert.AreEqual(expected.y, velocity.y, 0.0001f);
                Assert.AreEqual(expected.z, velocity.z, 0.0001f);

                hits.Queue(HitKind.Target, new Vector3(0f, 0f, 1f), Vector3.forward, new TargetId(9));
                world.Tick(0.1f);

                Assert.AreEqual(0, world.ActiveCount);
                Assert.AreEqual(availableBefore, world.AvailableCount);
                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitKind.World, seen[0].Kind);
                Assert.AreEqual(HitKind.Target, seen[1].Kind);
                Assert.IsTrue(expired.HasValue);
                Assert.AreEqual(id, expired.Value.InstanceId);
            }
        }

        [Test]
        public void Bounce_SecondWorldHitDespawns()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "bounce-twice",
                speed: 20f,
                lifetime: 5f,
                onHit: new IModifier[] { new Bounce(1) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });

                hits.Queue(HitKind.World, new Vector3(0f, 0f, 2f), Vector3.back);
                world.Tick(0.1f);
                Assert.AreEqual(1, world.ActiveCount);

                hits.Queue(HitKind.World, new Vector3(0f, 0f, 0f), Vector3.forward);
                world.Tick(0.1f);
                Assert.AreEqual(0, world.ActiveCount);
            }
        }

        [Test]
        public void Bounce0_WorldHitDespawns()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "bounce-zero",
                speed: 20f,
                lifetime: 5f,
                onHit: new IModifier[] { new Bounce(0) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe, prewarm: 4);
            using (world)
            {
                int availableBefore = world.AvailableCount;
                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });

                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(0, bounce);

                hits.Queue(HitKind.World, new Vector3(0f, 0f, 1f), Vector3.back);
                world.Tick(0.1f);

                Assert.AreEqual(0, world.ActiveCount);
                Assert.AreEqual(availableBefore, world.AvailableCount);
            }
        }

        [Test]
        public void Bounce1_TargetHit_Reflects_RaisesHit_AndStaysLive()
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "bounce-target",
                speed: 20f,
                lifetime: 5f,
                onHit: new IModifier[] { new Bounce(1) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var seen = new System.Collections.Generic.List<HitInfo>();
                world.Hit += info => seen.Add(info);

                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });

                Vector3 point = new Vector3(0f, 0f, 1f);
                Vector3 normal = Vector3.back;
                hits.Queue(HitKind.Target, point, normal, new TargetId(1));
                world.Tick(0.1f);

                Assert.AreEqual(1, world.ActiveCount);
                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(HitKind.Target, seen[0].Kind);
                Assert.AreEqual(new TargetId(1), seen[0].TargetId);
                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(0, bounce);
                Assert.IsTrue(world.TryGetState(id, out _, out Vector3 velocity, out _));
                Vector3 expected = Vector3.Reflect(Vector3.forward * recipe.Speed, normal.normalized);
                Assert.AreEqual(expected.x, velocity.x, 0.0001f);
                Assert.AreEqual(expected.y, velocity.y, 0.0001f);
                Assert.AreEqual(expected.z, velocity.z, 0.0001f);
            }
        }

        const float FloorY = 400f;
        const float BodyRadius = 0.25f;
        const float ShotSpeed = 20f;
        const float Dt = 1f / 60f;

        public enum FloorKind
        {
            /// <summary>A box with a flat collider 0.1 m under its top, as the game's tiles have.</summary>
            BoxOverPlane,
            MeshOverPlane,
            /// <summary>Two boxes whose tops are level, with the seam 0.1 m past the point the shot lands on.</summary>
            TwoTiles
        }

        // The shots land on (0, FloorY, 0) and fly on along x.
        static void Floor(PhysicsTestScene scene, FloorKind kind)
        {
            if (kind == FloorKind.TwoTiles)
            {
                Box(scene, new Vector3(-29.9f, FloorY - 0.05f, -10f), new Vector3(0.1f, FloorY, 10f));
                Box(scene, new Vector3(0.1f, FloorY - 0.05f, -10f), new Vector3(30.1f, FloorY, 10f));
                return;
            }

            GameObject floor = Box(scene, new Vector3(-30f, FloorY - 0.05f, -10f), new Vector3(30f, FloorY, 10f));
            if (kind == FloorKind.MeshOverPlane)
            {
                Object.DestroyImmediate(floor.GetComponent<Collider>());
                floor.AddComponent<MeshCollider>().sharedMesh = floor.GetComponent<MeshFilter>().sharedMesh;
            }

            GameObject plane = scene.Track(GameObject.CreatePrimitive(PrimitiveType.Plane));
            plane.transform.position = new Vector3(0f, FloorY - 0.1f, 0f);
            plane.transform.localScale = Vector3.one * 6f;
        }

        static GameObject Box(PhysicsTestScene scene, Vector3 min, Vector3 max)
        {
            GameObject box = scene.Cube((min + max) * 0.5f);
            box.transform.localScale = max - min;
            return box;
        }

        static void Wall(PhysicsTestScene scene, float x)
        {
            Box(scene, new Vector3(x, FloorY - 1f, -10f), new Vector3(x + 1f, FloorY + 20f, 10f));
        }

        static Recipe FloorShot(Delivery delivery, params IModifier[] onHit)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "floor-bounce",
                speed: ShotSpeed,
                lifetime: 5f,
                radius: BodyRadius,
                gravity: delivery == Delivery.Arc ? 1f : 0f,
                onHit: onHit);
            recipe.Delivery = delivery;
            recipe.MaxRange = 60f;
            recipe.BeamPulseSeconds = 1f;
            return recipe;
        }

        static Vector3 Down(float degrees)
        {
            return Quaternion.AngleAxis(-degrees, Vector3.forward) * Vector3.right;
        }

        static ProjectileId ShootTheFloor(ProjectileWorld world, Recipe recipe, float degreesDown)
        {
            Vector3 direction = Down(degreesDown);
            return world.Spawn(new SpawnRequest
            {
                Recipe = recipe,
                Position = new Vector3(0f, FloorY + BodyRadius, 0f) - direction * 3f,
                Direction = direction
            });
        }

        static void AssertVector(Vector3 expected, Vector3 actual, float tolerance)
        {
            Assert.Less((expected - actual).magnitude, tolerance, $"expected {expected:F4}, got {actual:F4}");
        }

        [Test]
        public void PhysX_AShallowFloorHit_SpendsOneBounce_AndFliesOn(
            [Values] FloorKind floor,
            [Values(15f, 30f, 50f)] float degreesDown)
        {
            using (var scene = new PhysicsTestScene())
            {
                Floor(scene, floor);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);

                ProjectileId id = ShootTheFloor(world, FloorShot(Delivery.Straight, new Bounce(1)), degreesDown);
                Vector3 position = default;
                Vector3 velocity = default;
                for (int i = 0; i < 120 && position.x < 5f; i++)
                {
                    world.Tick(Dt);
                    Assert.IsTrue(world.TryGetState(id, out position, out velocity, out _), $"ended after {seen.Count} hits");
                }

                Assert.GreaterOrEqual(position.x, 5f);
                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(HitKind.World, seen[0].Kind);
                Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome);
                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(0, bounce);
                AssertVector(Down(-degreesDown) * ShotSpeed, velocity, 0.01f);
                float rise = Mathf.Tan(degreesDown * Mathf.Deg2Rad) * position.x;
                Assert.AreEqual(FloorY + BodyRadius + 0.005f + rise, position.y, 0.01f);
            }
        }

        [Test]
        public void PhysX_AShallowFloorHit_MeetsTheWallBehindWithItsNextHit(
            [Values(Delivery.Straight, Delivery.Arc, Delivery.Hitscan, Delivery.Beam)] Delivery delivery,
            [Values] FloorKind floor,
            [Values(15f, 30f)] float degreesDown)
        {
            using (var scene = new PhysicsTestScene())
            {
                Floor(scene, floor);
                Wall(scene, 8f);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);

                ShootTheFloor(world, FloorShot(delivery, new Bounce(1)), degreesDown);
                for (int i = 0; i < 50 && seen.Count < 2 && world.ActiveCount > 0; i++)
                    world.Tick(Dt);

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome);
                Assert.AreEqual(HitOutcome.Ended, seen[1].Outcome);
                float rise = Mathf.Tan(degreesDown * Mathf.Deg2Rad) * (8f - BodyRadius);
                var onTheWall = new Vector3(8f, FloorY + BodyRadius + 0.005f + rise, 0f);
                AssertVector(onTheWall, seen[1].Point, delivery == Delivery.Arc ? 0.3f : 0.02f);
            }
        }

        [Test]
        public void PhysX_ALevelShotTouchingTheFloor_BouncesClearOfIt(
            [Values(FloorKind.BoxOverPlane, FloorKind.TwoTiles)] FloorKind floor)
        {
            using (var scene = new PhysicsTestScene())
            {
                Floor(scene, floor);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);

                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = FloorShot(Delivery.Straight, new Bounce(1)),
                    Position = new Vector3(-1f, FloorY + 0.2f, 0f),
                    Direction = Vector3.right
                });
                Vector3 position = default;
                for (int i = 0; i < 120 && position.x < 5f; i++)
                {
                    world.Tick(Dt);
                    Assert.IsTrue(world.TryGetState(id, out position, out _, out _), $"ended after {seen.Count} hits");
                }

                Assert.GreaterOrEqual(position.x, 5f);
                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(FloorY + BodyRadius + 0.005f, position.y, 0.001f);
            }
        }

        [Test]
        public void PhysX_AShallowFloorHit_WithoutBounce_EndsAtTheFloor([Values] FloorKind floor)
        {
            using (var scene = new PhysicsTestScene())
            {
                Floor(scene, floor);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);

                ShootTheFloor(world, FloorShot(Delivery.Straight), 15f);
                for (int i = 0; i < 60; i++)
                    world.Tick(Dt);

                Assert.AreEqual(1, seen.Count);
                Assert.AreEqual(HitOutcome.Ended, seen[0].Outcome);
                Assert.AreEqual(0, world.ActiveCount);
            }
        }

        [TestCase(1)]
        [TestCase(2)]
        public void PhysX_AWallCloseBehindTheFloorHit_StillSpendsABounce(int bounces)
        {
            using (var scene = new PhysicsTestScene())
            {
                Floor(scene, FloorKind.BoxOverPlane);
                Wall(scene, 0.6f);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);

                ProjectileId id = ShootTheFloor(world, FloorShot(Delivery.Straight, new Bounce(bounces)), 15f);
                for (int i = 0; i < 40; i++)
                    world.Tick(Dt);

                Assert.AreEqual(2, seen.Count);
                Assert.AreEqual(HitOutcome.Bounced, seen[0].Outcome);
                Assert.AreEqual(0.6f, seen[1].Point.x, 0.01f);
                if (bounces == 1)
                {
                    Assert.AreEqual(HitOutcome.Ended, seen[1].Outcome);
                    Assert.AreEqual(0, world.ActiveCount);
                    return;
                }

                Assert.AreEqual(HitOutcome.Bounced, seen[1].Outcome);
                Assert.IsTrue(world.TryGetRemaining(id, out _, out int bounce));
                Assert.AreEqual(0, bounce);
                Assert.IsTrue(world.TryGetState(id, out _, out Vector3 velocity, out _));
                Assert.Less(velocity.x, 0f);
                Assert.Greater(velocity.y, 0f);
            }
        }

        [Test]
        public void PhysX_BeamRedraw_DrawsTheFloorBounceToTheWall()
        {
            using (var scene = new PhysicsTestScene())
            {
                Floor(scene, FloorKind.BoxOverPlane);
                Wall(scene, 8f);
                PhysicsTestScene.Settle();
                GameObject pool = scene.Track(new GameObject("floor-beam-pool"));
                ProjectileWorld world = scene.Track(new ProjectileWorld(pool.transform));
                ProjectileId id = ShootTheFloor(world, FloorShot(Delivery.Beam, new Bounce(1)), 15f);

                Vector3 direction = Down(15f);
                world.AimBeam(id, new Vector3(0f, FloorY + BodyRadius, 0f) - direction * 3f, direction);

                float farthest = float.NegativeInfinity;
                foreach (Transform segment in pool.GetComponentsInChildren<Transform>(true))
                {
                    if (segment.name == "BeamSegment" && segment.gameObject.activeInHierarchy)
                        farthest = Mathf.Max(farthest, (segment.position + segment.TransformVector(Vector3.up)).x);
                }

                Assert.AreEqual(8f, farthest, 0.05f);
            }
        }

        static readonly Vector3[] Normals = { Vector3.up, Vector3.back, Vector3.down };

        // Along x, 15 degrees into a surface with that normal.
        static Vector3 Into(Vector3 normal)
        {
            return Vector3.right * Mathf.Cos(15f * Mathf.Deg2Rad) - normal * Mathf.Sin(15f * Mathf.Deg2Rad);
        }

        [Test]
        public void AReflectedShot_LeavesTheWorldAlongItsNormal_AndATargetAlongItsTravel(
            [Values(HitKind.World, HitKind.Target)] HitKind kind,
            [Values(0f, 10f)] float retargetRadius,
            [ValueSource(nameof(Normals))] Vector3 normal)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "bounce-start",
                speed: ShotSpeed,
                radius: BodyRadius,
                onHit: new IModifier[] { new Bounce(1, retargetRadius) });
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                ProjectileId id = world.Spawn(new SpawnRequest { Recipe = recipe, Position = normal, Direction = Into(normal) });
                var point = new Vector3(1f, 0f, 0f);
                hits.Queue(kind, point, normal, kind == HitKind.Target ? new TargetId(1) : default);
                world.Tick(Dt);

                Vector3 reflected = Into(-normal);
                Vector3 start = kind == HitKind.World
                    ? point + normal * (BodyRadius + 0.005f)
                    : SimulationTestHelper.OffSurface(point, reflected, BodyRadius);
                Assert.IsTrue(world.TryGetState(id, out Vector3 position, out Vector3 velocity, out _));
                AssertVector(start, position, 1e-4f);
                AssertVector(reflected * ShotSpeed, velocity, 1e-3f);
            }
        }

        // The start is clear of the surface for the body the shot leaves with; one that shrank after the Bounce keeps the larger one.
        [TestCase(false, 2f, 0.505f)]
        [TestCase(true, 2f, 0.505f)]
        [TestCase(false, 0.5f, 0.255f)]
        [TestCase(true, 0.5f, 0.13f)]
        public void ABounceOffTheWorld_StartsClearWithTheSizeTheShotLeavesWith(bool sizeFirst, float scale, float height)
        {
            foreach (bool turned in new[] { false, true })
            {
                var bounce = new Bounce(1, 10f);
                var size = new Size(scale);
                Recipe recipe = SimulationTestHelper.CreateRecipe(
                    "bounce-size",
                    speed: ShotSpeed,
                    radius: BodyRadius,
                    onHit: sizeFirst ? new IModifier[] { size, bounce } : new IModifier[] { bounce, size });
                (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
                using (world)
                {
                    if (turned)
                        world.SetHitTarget(new TargetId(1), new Vector3(1f, 2f, 5f), 0.5f);
                    ProjectileId id = world.Spawn(new SpawnRequest { Recipe = recipe, Position = Vector3.up, Direction = Down(60f) });
                    hits.Queue(HitKind.World, Vector3.right, Vector3.up);
                    world.Tick(Dt);

                    Assert.IsTrue(world.TryGetState(id, out Vector3 position, out Vector3 velocity, out _));
                    AssertVector(Vector3.right + Vector3.up * height, position, 1e-4f);
                    Assert.AreEqual(turned, velocity.z > 1f);
                }
            }
        }

        [Test]
        public void PhysX_AShotThatGrowsAsItBounces_FliesOn()
        {
            using (var scene = new PhysicsTestScene())
            {
                Floor(scene, FloorKind.BoxOverPlane);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                int hits = 0;
                world.Hit += _ => hits++;

                ProjectileId id = ShootTheFloor(world, FloorShot(Delivery.Straight, new Bounce(1), new Size(2f)), 15f);
                Vector3 position = default;
                for (int i = 0; i < 120 && position.x < 5f; i++)
                {
                    world.Tick(Dt);
                    Assert.IsTrue(world.TryGetState(id, out position, out _, out _), $"ended after {hits} hits");
                }

                Assert.AreEqual(1, hits);
                Assert.AreEqual(FloorY + 0.505f + Mathf.Tan(15f * Mathf.Deg2Rad) * position.x, position.y, 0.01f);
            }
        }

        sealed class NoBounceOffTargets : IModifierProcGate
        {
            public int Procs(in ModifierProc proc) => proc.Modifier is Bounce && proc.Hit.Kind == HitKind.Target ? 0 : 1;
        }

        [Test]
        public void PhysX_AShotReflectedByAWall_HitsTheTargetItPiercedAgain(
            [Values(Delivery.Straight, Delivery.Hitscan)] Delivery delivery)
        {
            using (var scene = new PhysicsTestScene())
            {
                Wall(scene, 6f);
                PhysicsTestScene.Settle();
                ProjectileWorld world = scene.World();
                world.ProcGate = new NoBounceOffTargets();
                var target = new TargetId(1);
                world.SetHitTarget(target, new Vector3(3f, FloorY + 5f, 0f), 0.5f);
                var seen = new List<HitInfo>();
                world.Hit += info => seen.Add(info);

                world.Spawn(new SpawnRequest
                {
                    Recipe = FloorShot(delivery, new Pierce(1), new Bounce(1)),
                    Position = new Vector3(0f, FloorY + 5f, 0f),
                    Direction = Vector3.right
                });
                for (int i = 0; i < 60 && world.ActiveCount > 0; i++)
                    world.Tick(Dt);

                Assert.AreEqual(3, seen.Count);
                Assert.AreEqual(target, seen[0].TargetId);
                Assert.AreEqual(HitKind.World, seen[1].Kind);
                Assert.AreEqual(target, seen[2].TargetId);
            }
        }
    }
}
