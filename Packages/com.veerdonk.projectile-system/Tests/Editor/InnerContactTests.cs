using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class InnerContactTests
    {
        static readonly TargetId A = new TargetId(1);
        static readonly Vector3 Center = new Vector3(0f, 0f, 6f);

        sealed class Depths : IInnerContactSource
        {
            readonly float[] depths;
            public readonly List<InnerContactQuery> Asked = new List<InnerContactQuery>();

            public Depths(params float[] depths)
            {
                this.depths = depths;
            }

            public bool TryNext(in InnerContactQuery query, out InnerContact contact)
            {
                Asked.Add(query);
                contact = default;
                if (query.Index >= depths.Length)
                    return false;

                contact.Point = new Vector3(0f, 0f, depths[query.Index]);
                contact.Id = 10 + query.Index;
                return true;
            }
        }

        sealed class Answering : IInnerContactSource
        {
            public Func<InnerContactQuery, InnerContact?> Answer;

            public bool TryNext(in InnerContactQuery query, out InnerContact contact)
            {
                InnerContact? answer = Answer(query);
                contact = answer ?? default;
                return answer.HasValue;
            }
        }

        sealed class TwoPerPass : IInnerContactSource
        {
            public int Asked;

            public bool TryNext(in InnerContactQuery query, out InnerContact contact)
            {
                Asked++;
                contact = new InnerContact { Point = query.Last.Point + query.Direction * 0.1f, Id = query.Index };
                return query.Index < 2;
            }
        }

        sealed class FixedGate : IModifierProcGate
        {
            public Func<ModifierProc, int> Answer;
            public int Procs(in ModifierProc proc) => Answer(proc);
        }

        sealed class Shot : IDisposable
        {
            public readonly ProjectileWorld World;
            public readonly List<HitInfo> Hits = new List<HitInfo>();
            public readonly List<ExpireInfo> Ends = new List<ExpireInfo>();
            public ProjectileId Id;

            public Shot(Recipe recipe, IInnerContactSource source)
            {
                (World, _) = SimulationTestHelper.CreateWorld(recipe);
                World.InnerContacts = source;
                World.SetHitTarget(A, Center, 1f);
                World.Hit += info => Hits.Add(info);
                World.Expired += info => Ends.Add(info);
            }

            public Shot Fire(Recipe recipe, float seconds = 1.5f)
            {
                Id = World.Spawn(new SpawnRequest { Recipe = recipe, Position = Vector3.zero, Direction = Vector3.forward });
                for (float t = 0f; t < seconds; t += 0.05f)
                    World.Tick(0.05f);
                return this;
            }

            public void Dispose() => World.Dispose();
        }

        static Recipe Bolt(params IModifier[] onHit)
        {
            return SimulationTestHelper.CreateRecipe("inner", onHit: onHit);
        }

        static Recipe Line(Delivery delivery, params IModifier[] onHit)
        {
            Recipe recipe = SimulationTestHelper.CreateRecipe("inner-line", radius: 0.1f, onHit: onHit);
            recipe.Delivery = delivery;
            if (delivery == Delivery.Beam)
                recipe.BeamPulseSeconds = 100f;
            return recipe;
        }

        [Test]
        public void Pierce2_ThreeContacts_RaisesTwo_AndEndsAtTheSecond()
        {
            Recipe recipe = Bolt(new Pierce(2));
            using Shot shot = new Shot(recipe, new Depths(5.5f, 6f, 6.5f)).Fire(recipe);

            Assert.AreEqual(3, shot.Hits.Count);
            Assert.IsFalse(shot.Hits[0].Inner);
            Assert.AreEqual(HitOutcome.Pierced, shot.Hits[0].Outcome);
            AssertInner(shot.Hits[1], 5.5f, 10, HitOutcome.Pierced);
            AssertInner(shot.Hits[2], 6f, 11, HitOutcome.Ended);
            Assert.AreEqual(1, shot.Ends.Count);
            Assert.AreEqual(ExpireReason.Hit, shot.Ends[0].Reason);
            Assert.AreEqual(6f, shot.Ends[0].Position.z, 1e-4f);
        }

        [Test]
        public void ContactsWithChargesLeft_ShotFliesOn()
        {
            Recipe recipe = Bolt(new Pierce(3));
            using Shot shot = new Shot(recipe, new Depths(5.5f, 6f)).Fire(recipe);

            Assert.AreEqual(3, shot.Hits.Count);
            AssertInner(shot.Hits[2], 6f, 11, HitOutcome.Pierced);
            Assert.AreEqual(0, shot.Ends.Count);
            Assert.AreEqual(1, shot.World.ActiveCount);
        }

        [Test]
        public void None_LeavesTheCharges_ForTheNextTarget()
        {
            Recipe recipe = Bolt(new Pierce(2));
            var source = new Depths();
            using var shot = new Shot(recipe, source);
            shot.World.SetHitTarget(new TargetId(2), new Vector3(0f, 0f, 9f), 0.5f);
            shot.World.SetHitTarget(new TargetId(3), new Vector3(0f, 0f, 12f), 0.5f);
            shot.Fire(recipe);

            Assert.AreEqual(3, shot.Hits.Count);
            Assert.AreEqual(HitOutcome.Pierced, shot.Hits[1].Outcome);
            Assert.AreEqual(HitOutcome.Ended, shot.Hits[2].Outcome);
            Assert.AreEqual(2, source.Asked.Count);
        }

        [Test]
        public void Null_ChangesNothing()
        {
            Recipe recipe = Bolt(new Pierce(1));
            using Shot shot = new Shot(recipe, null).Fire(recipe);
            Assert.AreEqual(1, shot.Hits.Count);
            Assert.AreEqual(1, shot.World.ActiveCount);
        }

        [Test]
        public void AskedAfterEachHit_WithTheLastContact()
        {
            Recipe recipe = Bolt(new Pierce(5));
            var hitsWhenAsked = new List<int>();
            var queries = new List<InnerContactQuery>();
            var source = new Answering();
            using var shot = new Shot(recipe, source);
            source.Answer = query =>
            {
                hitsWhenAsked.Add(shot.Hits.Count);
                queries.Add(query);
                return query.Index == 0 ? new InnerContact { Point = Center, Id = 7 } : (InnerContact?)null;
            };
            shot.Fire(recipe);

            CollectionAssert.AreEqual(new[] { 1, 2 }, hitsWhenAsked);
            Assert.AreEqual(shot.Id, queries[0].Last.InstanceId);
            Assert.AreEqual(A, queries[0].Last.TargetId);
            Assert.IsFalse(queries[0].Last.Inner);
            Assert.AreEqual(HitOutcome.Pierced, queries[0].Last.Outcome);
            Assert.AreEqual(1f, queries[0].Direction.z, 1e-4f);
            Assert.AreEqual(0.25f, queries[0].Radius, 1e-5f);
            Assert.IsFalse(queries[0].Redraw);
            Assert.AreEqual(1, queries[1].Index);
            Assert.AreEqual(7, queries[1].Last.InnerId);
        }

        [TestCase(0, 2, HitOutcome.Ended)]
        [TestCase(1, 3, HitOutcome.Ended)]
        [TestCase(2, 4, HitOutcome.Pierced)]
        public void Gate_IsAskedPerContact(int procs, int expectedHits, HitOutcome last)
        {
            Recipe recipe = Bolt(new Pierce(2));
            var asked = new List<ModifierProc>();
            using var shot = new Shot(recipe, new Depths(5.5f, 6f, 6.5f));
            shot.World.ProcGate = new FixedGate
            {
                Answer = proc =>
                {
                    asked.Add(proc);
                    return proc.Hit.Inner ? procs : 1;
                }
            };
            shot.Fire(recipe);

            Assert.AreEqual(expectedHits, shot.Hits.Count);
            Assert.AreEqual(last, shot.Hits[shot.Hits.Count - 1].Outcome);
            Assert.IsInstanceOf<Pierce>(asked[1].Modifier);
            Assert.AreEqual(RecipeStage.OnHit, asked[1].Stage);
            Assert.AreEqual(10, asked[1].Hit.InnerId);
        }

        [Test]
        public void OnlyPierceRunsForAContact()
        {
            Recipe recipe = Bolt(new Pierce(3), new Damage(2f));
            using Shot shot = new Shot(recipe, new Depths(5.5f, 6f)).Fire(recipe);
            Assert.AreEqual(1f, shot.Hits[0].Damage, 1e-5f);
            Assert.AreEqual(2f, shot.Hits[1].Damage, 1e-5f);
            Assert.AreEqual(2f, shot.Hits[2].Damage, 1e-5f);
        }

        [Test]
        public void EndedOrBouncedHit_AsksNothing()
        {
            foreach (IModifier[] onHit in new[]
            {
                Array.Empty<IModifier>(),
                new IModifier[] { new Bounce(3) },
                new IModifier[] { new Pierce(3), new Bounce(3) }
            })
            {
                Recipe recipe = Bolt(onHit);
                var source = new Depths(5.5f);
                using Shot shot = new Shot(recipe, source).Fire(recipe);
                Assert.AreEqual(1, shot.Hits.Count);
                Assert.AreEqual(0, source.Asked.Count);
            }
        }

        [Test]
        public void WorldHit_AsksNothing()
        {
            Recipe recipe = Bolt(new Pierce(3));
            var source = new Depths(5.5f);
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                world.InnerContacts = source;
                world.Spawn(new SpawnRequest { Recipe = recipe, Position = Vector3.zero, Direction = Vector3.forward });
                hits.Queue(HitKind.World, Vector3.forward, Vector3.back, protection: ProtectionLevel.Basic);
                world.Tick(0.1f);
            }

            Assert.AreEqual(0, source.Asked.Count);
        }

        [Test]
        public void ExplosionReplacingTheDirectHit_StillMakesContacts()
        {
            Recipe recipe = Bolt(new Pierce(1), new AreaEffect(3f, includeDirectHit: false));
            recipe.EffectRadius = 1f;
            var source = new Depths(6f);
            using Shot shot = new Shot(recipe, source).Fire(recipe);
            Assert.AreEqual(2, shot.Hits.Count);
            Assert.AreEqual(HitSource.Area, shot.Hits[0].Source);
            Assert.AreEqual(1, source.Asked.Count);
            HitInfo last = shot.Hits[shot.Hits.Count - 1];
            AssertInner(last, 6f, 10, HitOutcome.Ended);
            Assert.AreEqual(1, shot.Ends.Count);
        }

        [TestCase(1, 1)]
        [TestCase(3, 0)]
        public void OnExpireChildren_SpawnAtTheContact(int pierce, int contactProcs)
        {
            Recipe child = SimulationTestHelper.CreateRecipe("inner-child", speed: 0f, radius: 0.1f);
            Recipe recipe = SimulationTestHelper.CreateRecipe(
                "inner-parent",
                onHit: new IModifier[] { new Pierce(pierce) },
                onExpire: new IModifier[] { new Multiply(1, child) });
            using var shot = new Shot(recipe, new Depths(5.5f));
            shot.World.ProcGate = new FixedGate { Answer = proc => proc.Hit.Inner && proc.Modifier is Pierce ? contactProcs : 1 };
            var spawns = new List<SpawnInfo>();
            shot.World.Spawned += info => spawns.Add(info);
            shot.Fire(recipe);

            Assert.AreEqual(5.5f, shot.Ends[0].Position.z, 1e-3f);
            Assert.AreEqual(2, spawns.Count);
            Assert.AreEqual(5.5f, spawns[1].Position.z, 0.3f);
        }

        [Test]
        public void RedrawInsideAnotherShotsHit_LeavesThatShotAlone()
        {
            Recipe beam = Line(Delivery.Beam, new Pierce(2));
            Recipe bolt = Bolt(new Pierce(3), new AreaEffect(3f));
            bolt.EffectRadius = 1f;
            var source = new Answering
            {
                Answer = query => query.Index == 0 && query.Direction.x > 0.5f
                    ? new InnerContact { Point = query.Last.Point + query.Direction }
                    : (InnerContact?)null
            };
            using var shot = new Shot(bolt, source);
            shot.World.SetHitTarget(new TargetId(2), new Vector3(6f, 0f, 0f), 1f);
            ProjectileId beamId = shot.World.Spawn(new SpawnRequest { Recipe = beam, Position = Vector3.zero, Direction = Vector3.right });
            shot.Hits.Clear();
            shot.World.Hit += info =>
            {
                if (info.Source == HitSource.Direct && info.TargetId.Equals(A))
                    shot.World.AimBeam(beamId, Vector3.zero, Vector3.right);
            };
            shot.Fire(bolt);

            Assert.AreEqual(2, shot.Hits.Count);
            Assert.AreEqual(HitSource.Area, shot.Hits[1].Source);
            Assert.AreEqual(0, shot.Ends.Count);
        }

        [Test]
        public void HandlerDespawningTheShot_StopsTheContacts()
        {
            Recipe recipe = Bolt(new Pierce(5));
            var source = new Depths(5.5f, 6f, 6.5f);
            using var shot = new Shot(recipe, source);
            shot.World.Hit += info =>
            {
                if (info.Inner)
                    shot.World.Despawn(info.InstanceId);
            };
            shot.Fire(recipe);

            Assert.AreEqual(2, shot.Hits.Count);
            Assert.AreEqual(1, source.Asked.Count);
            Assert.AreEqual(1, shot.Ends.Count);
            Assert.AreEqual(ExpireReason.Despawned, shot.Ends[0].Reason);
        }

        [Test]
        public void HandlerSpawningAPiercingShot_KeepsTheContacts()
        {
            Recipe recipe = Line(Delivery.Hitscan, new Pierce(2));
            using var shot = new Shot(recipe, new Depths(5.5f, 6f, 6.5f));
            bool nested = false;
            shot.World.Hit += info =>
            {
                if (nested || !info.Inner)
                    return;
                nested = true;
                shot.World.Spawn(new SpawnRequest { Recipe = recipe, Position = Vector3.zero, Direction = Vector3.forward });
            };
            shot.Fire(recipe, 0f);

            Assert.AreEqual(6, shot.Hits.Count);
            Assert.AreEqual(3, shot.Hits.FindAll(info => info.InstanceId == shot.Id).Count);
            Assert.AreEqual(2, shot.Ends.Count);
            Assert.AreEqual(6f, shot.Ends[1].Position.z, 1e-3f);
        }

        [Test]
        public void Points_AreMovedToTheLine_AndNeverBack()
        {
            Recipe recipe = Bolt(new Pierce(5));
            var source = new Answering
            {
                Answer = query => query.Index switch
                {
                    0 => new InnerContact { Point = new Vector3(0.4f, 0.2f, 6f) },
                    1 => new InnerContact { Point = new Vector3(0f, 0f, 5.2f), Normal = Vector3.up },
                    _ => null
                }
            };
            using Shot shot = new Shot(recipe, source).Fire(recipe);

            AssertInner(shot.Hits[1], 6f, 0, HitOutcome.Pierced);
            Assert.AreEqual(0f, shot.Hits[1].Point.x, 1e-4f);
            Assert.AreEqual(-1f, shot.Hits[1].Normal.z, 1e-4f);
            AssertInner(shot.Hits[2], 6f, 0, HitOutcome.Pierced);
            Assert.AreEqual(1f, shot.Hits[2].Normal.y, 1e-4f);
        }

        [Test]
        public void NonFinitePoint_IsNoContact()
        {
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Recipe recipe = Bolt(new Pierce(1));
                using Shot shot = new Shot(recipe, new Depths(bad)).Fire(recipe);
                Assert.AreEqual(1, shot.Hits.Count);
                Assert.AreEqual(1, shot.World.ActiveCount);
            }
        }

        [Test]
        public void EndlessAnswers_StopAtTheCap()
        {
            Recipe recipe = Bolt(new Pierce(1000));
            using Shot shot = new Shot(recipe, new Answering { Answer = _ => new InnerContact { Point = Center } }).Fire(recipe);
            Assert.AreEqual(65, shot.Hits.Count);
            Assert.AreEqual(1, shot.World.ActiveCount);
        }

        [Test]
        public void Hitscan_EndsAtTheContact()
        {
            Recipe recipe = Line(Delivery.Hitscan, new Pierce(1));
            using Shot shot = new Shot(recipe, new Depths(6f)).Fire(recipe, 0f);
            AssertInner(shot.Hits[1], 6f, 10, HitOutcome.Ended);
            Assert.AreEqual(6f, shot.Ends[0].Position.z, 1e-3f);
            Assert.AreEqual(ExpireReason.Hit, shot.Ends[0].Reason);
        }

        [Test]
        public void ContactPastMaxRange_IsNotMade()
        {
            Recipe recipe = Line(Delivery.Hitscan, new Pierce(5));
            recipe.MaxRange = 5.8f;
            using Shot shot = new Shot(recipe, new Depths(5.5f, 6.2f)).Fire(recipe, 0f);
            Assert.AreEqual(2, shot.Hits.Count);
            AssertInner(shot.Hits[1], 5.5f, 10, HitOutcome.Pierced);
        }

        [Test]
        public void ContactPastAShield_IsNotMade()
        {
            Recipe recipe = Bolt(new Pierce(5));
            using var shot = new Shot(recipe, new Depths(5.5f, 6.5f));
            shot.World.AddShieldSphere(new Vector3(0f, 0f, 8f), 2f);
            shot.Fire(recipe);
            Assert.AreEqual(2, shot.Hits.Count);
            Assert.AreEqual(ExpireReason.Blocked, shot.Ends[0].Reason);
            Assert.AreEqual(6f, shot.Ends[0].Position.z, 1e-2f);
        }

        [Test]
        public void Beam_PulseAndRedraw_EndAtTheSameContact()
        {
            Recipe recipe = Line(Delivery.Beam, new Pierce(1));
            var source = new Depths(6f);
            using var shot = new Shot(recipe, source);
            shot.World.SetHitTarget(new TargetId(2), new Vector3(0f, 0f, 9f), 0.5f);
            shot.Fire(recipe, 0f);

            Assert.AreEqual(2, shot.Hits.Count);
            AssertInner(shot.Hits[1], 6f, 10, HitOutcome.Ended);
            Assert.AreEqual(0, shot.Ends.Count);
            Assert.AreEqual(6f, DrawnEnd(shot.World).z, 1e-3f);

            int asked = source.Asked.Count;
            shot.World.AimBeam(shot.Id, Vector3.zero, Vector3.forward);
            Assert.AreEqual(2, shot.Hits.Count);
            Assert.AreEqual(asked + 1, source.Asked.Count);
            Assert.IsFalse(source.Asked[0].Redraw);
            Assert.IsTrue(source.Asked[asked].Redraw);
            Assert.AreEqual(6f, DrawnEnd(shot.World).z, 1e-3f);
        }

        [Test]
        public void Beam_EveryPulseAsksAnew_WithFullCharges()
        {
            Recipe recipe = Line(Delivery.Beam, new Pierce(1));
            recipe.BeamPulseSeconds = 0.1f;
            using Shot shot = new Shot(recipe, new Depths(6f)).Fire(recipe, 0.3f);
            Assert.GreaterOrEqual(shot.Hits.Count, 6);
            Assert.AreEqual(0, shot.Hits.Count % 2);
            for (int i = 0; i < shot.Hits.Count; i++)
                Assert.AreEqual(i % 2 == 1, shot.Hits[i].Inner);
        }

        [Test]
        public void PredictPath_AsksNothing()
        {
            Recipe recipe = Bolt(new Pierce(2));
            var source = new Depths(6f);
            using var shot = new Shot(recipe, source);
            shot.World.PredictPath(
                new SpawnRequest { Recipe = recipe, Position = Vector3.zero, Direction = Vector3.forward },
                new PathPrediction { StepSeconds = 0.05f, MaxSteps = 40 },
                new List<Vector3>(),
                out _);
            Assert.AreEqual(0, source.Asked.Count);
        }

        [Test]
        public void Contacts_DoNotAllocate()
        {
            Recipe recipe = Line(Delivery.Beam, new Pierce(100));
            recipe.BeamPulseSeconds = 0.05f;
            (ProjectileWorld world, _) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var source = new TwoPerPass();
                world.InnerContacts = source;
                world.SetHitTarget(A, Center, 1f);
                world.Spawn(new SpawnRequest { Recipe = recipe, Position = Vector3.zero, Direction = Vector3.forward });
                for (int i = 0; i < 5; i++)
                    world.Tick(0.05f);

                int before = source.Asked;
                Assert.That(() => world.Tick(0.05f), Is.Not.AllocatingGCMemory());
                Assert.Greater(source.Asked, before);
            }
        }

        static Vector3 DrawnEnd(ProjectileWorld world)
        {
            IReadOnlyList<Vector3> points = world.LastBeamPoints;
            return points[points.Count - 1];
        }

        static void AssertInner(in HitInfo hit, float z, int id, HitOutcome outcome)
        {
            Assert.IsTrue(hit.Inner);
            Assert.AreEqual(HitSource.Direct, hit.Source);
            Assert.AreEqual(HitKind.Target, hit.Kind);
            Assert.AreEqual(A, hit.TargetId);
            Assert.AreEqual(z, hit.Point.z, 1e-3f);
            Assert.AreEqual(id, hit.InnerId);
            Assert.AreEqual(outcome, hit.Outcome);
        }
    }
}
