using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using NUnit.Framework;
using UnityEngine;

namespace Veerdonk.ProjectileSystem.Editor.Tests
{
    public sealed class ModifierCloneTests
    {
        const float Tolerance = 1e-4f;

        readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();

        sealed class ShareStatus : IStatusEffect
        {
            [SerializeField] float share;

            public ShareStatus(float share)
            {
                this.share = share;
            }

            public string Id => "share";

            public float Share
            {
                get => share;
                set => share = value;
            }
        }

        [Serializable]
        sealed class TimedStatus : IStatusEffect
        {
            public float Seconds;
            public int[] Stacks;

            public string Id => "timed";
        }

        [Serializable]
        sealed class Tuning
        {
            public float Value;
            public List<int> Steps = new List<int>();
        }

        [Serializable]
        struct Band
        {
            public float Low;
            public int[] Marks;
        }

        [Serializable]
        sealed class GameModifier : IModifier
        {
            [SerializeField] float power;
            public int[] Numbers;
            public Tuning Tuning;
            public Band Band;
            public Band[] Bands;
            public AnimationCurve Curve;
            public RecipeAsset Asset;
            [SerializeReference] public IStatusEffect Status;
            [SerializeReference] public List<IStatusEffect> Statuses;
            [SerializeReference] public IModifier Inner;
            [NonSerialized] public List<int> Scratch;
            public readonly List<int> Fixed = new List<int>();

            public GameModifier(float power)
            {
                this.power = power;
            }

            public float Power
            {
                get => power;
                set => power = value;
            }

            public void Apply(ModifierContext context)
            {
            }
        }

        sealed class OffsetPattern : IMultiplyPattern
        {
            public float Step;

            public OffsetPattern(float step)
            {
                Step = step;
            }

            public Vector3 GetOffset(ModifierContext context, Vector3 forward, float spread, int index, int count)
            {
                return Vector3.right * (Step * index);
            }

            public Vector3 GetDirection(ModifierContext context, Vector3 forward, float spread, int index, int count)
            {
                return forward;
            }

            public int ResolveCount(int requested)
            {
                return requested;
            }
        }

        sealed class TiltPattern : IMulticastPattern
        {
            public float Degrees;

            public TiltPattern(float degrees)
            {
                Degrees = degrees;
            }

            public Vector3 GetDirection(ModifierContext context, Vector3 forward, int index, int count)
            {
                return forward;
            }
        }

        sealed class Counted : IModifier, IDeserializationCallback
        {
            public int Callbacks;

            public void Apply(ModifierContext context)
            {
            }

            void IDeserializationCallback.OnDeserialization(object sender)
            {
                Callbacks++;
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < created.Count; i++)
            {
                if (created[i] != null)
                    UnityEngine.Object.DestroyImmediate(created[i]);
            }

            created.Clear();
        }

        RecipeAsset Asset(string id, RecipeStage stage, params IModifier[] modifiers)
        {
            RecipeAsset asset = ScriptableObject.CreateInstance<RecipeAsset>();
            created.Add(asset);
            asset.Id = id;
            asset.LifetimeSeconds = 5f;
            switch (stage)
            {
                case RecipeStage.OnSpawn:
                    asset.OnSpawn = modifiers;
                    break;
                case RecipeStage.OnTick:
                    asset.OnTick = modifiers;
                    break;
                case RecipeStage.OnExpire:
                    asset.OnExpire = modifiers;
                    break;
                default:
                    asset.OnHit = modifiers;
                    break;
            }

            return asset;
        }

        ModifierKit Kit(RecipeStage stage, params IModifier[] modifiers)
        {
            ModifierKit kit = ScriptableObject.CreateInstance<ModifierKit>();
            created.Add(kit);
            kit.Layers = new[] { new ModifierKitLayer(stage, modifiers) };
            return kit;
        }

        static GroundField Sector()
        {
            return new GroundField(1.5f, 2f, 3f, intervalSeconds: 0.5f)
            {
                Shape = GroundFieldShape.Sector,
                Length = 6f,
                Width = 2f,
                AngleDegrees = 60f
            };
        }

        static void AssertSector(GroundField field)
        {
            Assert.AreEqual(GroundFieldShape.Sector, field.Shape);
            Assert.AreEqual(6f, field.Length);
            Assert.AreEqual(2f, field.Width);
            Assert.AreEqual(60f, field.AngleDegrees);
            Assert.AreEqual(1.5f, field.Radius);
            Assert.AreEqual(2f, field.LifetimeSeconds);
            Assert.AreEqual(3f, field.Damage);
            Assert.AreEqual(0.5f, field.IntervalSeconds);
        }

        static void AssertPlantsASector(Recipe recipe)
        {
            (ProjectileWorld world, ScriptedHitQuery hits) = SimulationTestHelper.CreateWorld(recipe);
            using (world)
            {
                var inside = new TargetId(1);
                var beside = new TargetId(2);
                hits.AddOverlapTarget(inside, new Vector3(0f, 0f, 5f));
                hits.AddOverlapTarget(beside, new Vector3(4f, 0f, 1f));
                var planted = new List<GroundFieldInfo>();
                var seen = new List<HitInfo>();
                world.GroundFieldPlanted += planted.Add;
                world.Hit += seen.Add;

                ProjectileId id = world.Spawn(new SpawnRequest
                {
                    Recipe = recipe,
                    Position = Vector3.zero,
                    Direction = Vector3.forward
                });
                world.Despawn(id);

                Assert.AreEqual(1, planted.Count);
                Assert.AreEqual(GroundFieldShape.Sector, planted[0].Shape);
                Assert.AreEqual(6f, planted[0].Length, Tolerance);
                Assert.AreEqual(60f, planted[0].AngleDegrees, Tolerance);

                var areaTargets = new List<TargetId>();
                for (int i = 0; i < seen.Count; i++)
                {
                    if (seen[i].Source == HitSource.Area)
                        areaTargets.Add(seen[i].TargetId);
                }

                CollectionAssert.AreEquivalent(new[] { inside }, areaTargets);
            }
        }

        [Test]
        public void SectorGroundField_OnARecipeAsset_KeepsItsShape_AndPlantsASector()
        {
            GroundField authored = Sector();
            Recipe recipe = Asset("sector-asset", RecipeStage.OnExpire, authored).ToRecipe();

            var copy = (GroundField)recipe.OnExpire[0];
            Assert.AreNotSame(authored, copy);
            AssertSector(copy);
            AssertPlantsASector(recipe);
        }

        [Test]
        public void SectorGroundField_OnAModifierKit_KeepsItsShape_AndPlantsASector()
        {
            GroundField authored = Sector();
            Recipe basis = SimulationTestHelper.CreateRecipe("basis", speed: 0f, lifetime: 5f);

            Recipe onHit = Recipe.Compose(basis, "sector-hit", Kit(RecipeStage.OnHit, authored));
            Recipe onExpire = Recipe.Compose(basis, "sector-expire", Kit(RecipeStage.OnExpire, authored));

            Assert.AreNotSame(authored, onHit.OnHit[0]);
            AssertSector((GroundField)onHit.OnHit[0]);
            AssertSector((GroundField)onExpire.OnExpire[0]);
            AssertSector((GroundField)onExpire.Clone().OnExpire[0]);
            AssertPlantsASector(onExpire);
        }

        [Test]
        public void RectangleGroundField_KeepsLengthAndWidth()
        {
            var authored = new GroundField(0f, 2f, 3f)
            {
                Shape = GroundFieldShape.Rectangle,
                Length = 4f,
                Width = 1.5f
            };

            var copy = (GroundField)Asset("rectangle", RecipeStage.OnHit, authored).ToRecipe().OnHit[0];

            Assert.AreEqual(GroundFieldShape.Rectangle, copy.Shape);
            Assert.AreEqual(4f, copy.Length);
            Assert.AreEqual(1.5f, copy.Width);
        }

        [Test]
        public void Statuses_KeepTheirValues_ThroughEveryCarrier_WithOrWithoutAParameterlessConstructor()
        {
            IStatusEffect[] statuses =
            {
                new ShareStatus(0.35f),
                new TimedStatus { Seconds = 4f, Stacks = new[] { 1, 2 } }
            };

            for (int i = 0; i < statuses.Length; i++)
            {
                IStatusEffect status = statuses[i];
                IModifier[] carriers =
                {
                    new ApplyStatus(status),
                    new AreaEffect(2f, 3f, status),
                    new GroundField(2f, 3f, 1f, status)
                };

                Recipe fromAsset = Asset("status-" + i, RecipeStage.OnHit, carriers).ToRecipe();
                Recipe fromClone = fromAsset.Clone();
                Recipe fromKit = Recipe.Compose(
                    SimulationTestHelper.CreateRecipe("basis"),
                    "status-kit-" + i,
                    Kit(RecipeStage.OnHit, carriers));

                foreach (Recipe recipe in new[] { fromAsset, fromClone, fromKit })
                {
                    Assert.AreSame(((ApplyStatus)recipe.OnHit[0]).Effect, ((AreaEffect)recipe.OnHit[1]).Status);
                    Assert.AreSame(((ApplyStatus)recipe.OnHit[0]).Effect, ((GroundField)recipe.OnHit[2]).Status);
                    AssertStatusCopy(status, ((ApplyStatus)recipe.OnHit[0]).Effect);
                    AssertStatusCopy(status, ((AreaEffect)recipe.OnHit[1]).Status);
                    AssertStatusCopy(status, ((GroundField)recipe.OnHit[2]).Status);
                }
            }
        }

        static void AssertStatusCopy(IStatusEffect source, IStatusEffect copy)
        {
            Assert.AreNotSame(source, copy);
            Assert.AreEqual(source.GetType(), copy.GetType());
            if (source is ShareStatus share)
            {
                Assert.AreEqual(share.Share, ((ShareStatus)copy).Share);
                return;
            }

            var timed = (TimedStatus)source;
            var timedCopy = (TimedStatus)copy;
            Assert.AreEqual(timed.Seconds, timedCopy.Seconds);
            Assert.AreNotSame(timed.Stacks, timedCopy.Stacks);
            CollectionAssert.AreEqual(timed.Stacks, timedCopy.Stacks);
        }

        [Test]
        public void ChangingAStatusOnTheClone_LeavesTheSourceUnchanged()
        {
            var share = new ShareStatus(0.35f);
            var timed = new TimedStatus { Seconds = 4f, Stacks = new[] { 1, 2 } };
            Recipe basis = SimulationTestHelper.CreateRecipe(
                "basis",
                onHit: new IModifier[] { new ApplyStatus(share), new AreaEffect(1f, timed) });

            Recipe copy = basis.Clone();
            ((ShareStatus)((ApplyStatus)copy.OnHit[0]).Effect).Share = 0.9f;
            var timedCopy = (TimedStatus)((AreaEffect)copy.OnHit[1]).Status;
            timedCopy.Seconds = 9f;
            timedCopy.Stacks[0] = 7;

            Assert.AreEqual(0.35f, share.Share);
            Assert.AreEqual(4f, timed.Seconds);
            Assert.AreEqual(1, timed.Stacks[0]);
        }

        [Test]
        public void ChangingAGroundFieldOnTheClone_LeavesTheSourceUnchanged()
        {
            GroundField authored = Sector();
            ModifierKit kit = Kit(RecipeStage.OnHit, authored);

            Recipe composed = Recipe.Compose(SimulationTestHelper.CreateRecipe("basis"), "field", kit);
            var copy = (GroundField)composed.OnHit[0];
            copy.Radius = 9f;
            copy.Length = 1f;
            copy.Shape = GroundFieldShape.Disk;

            Assert.AreEqual(1.5f, authored.Radius);
            AssertSector(authored);
        }

        [Test]
        public void AGameModifier_KeepsItsSerializedFields_OnANewInstance()
        {
            RecipeAsset reference = Asset("referenced", RecipeStage.OnHit);
            var status = new ShareStatus(0.5f);
            var scratch = new List<int> { 1 };
            var source = new GameModifier(7f)
            {
                Numbers = new[] { 1, 2, 3 },
                Tuning = new Tuning { Value = 2f, Steps = new List<int> { 4, 5 } },
                Band = new Band { Low = 1f, Marks = new[] { 6 } },
                Bands = new[] { new Band { Low = 2f, Marks = new[] { 7, 8 } } },
                Curve = AnimationCurve.Linear(0f, 0f, 1f, 2f),
                Asset = reference,
                Status = status,
                Statuses = new List<IStatusEffect> { status, new TimedStatus { Seconds = 1f } },
                Inner = new Pierce(3),
                Scratch = scratch
            };
            source.Fixed.Add(9);

            var copy = (GameModifier)SimulationTestHelper
                .CreateRecipe("game", onHit: new IModifier[] { source })
                .Clone()
                .OnHit[0];

            Assert.AreNotSame(source, copy);
            Assert.AreEqual(7f, copy.Power);
            Assert.AreNotSame(source.Numbers, copy.Numbers);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, copy.Numbers);
            Assert.AreNotSame(source.Tuning, copy.Tuning);
            Assert.AreEqual(2f, copy.Tuning.Value);
            Assert.AreNotSame(source.Tuning.Steps, copy.Tuning.Steps);
            CollectionAssert.AreEqual(new[] { 4, 5 }, copy.Tuning.Steps);
            Assert.AreEqual(1f, copy.Band.Low);
            Assert.AreNotSame(source.Band.Marks, copy.Band.Marks);
            CollectionAssert.AreEqual(new[] { 6 }, copy.Band.Marks);
            Assert.AreNotSame(source.Bands, copy.Bands);
            Assert.AreNotSame(source.Bands[0].Marks, copy.Bands[0].Marks);
            CollectionAssert.AreEqual(new[] { 7, 8 }, copy.Bands[0].Marks);
            Assert.AreNotSame(source.Curve, copy.Curve);
            Assert.AreEqual(2f, copy.Curve.Evaluate(1f), Tolerance);
            Assert.AreSame(reference, copy.Asset);
            Assert.AreNotSame(status, copy.Status);
            Assert.AreEqual(0.5f, ((ShareStatus)copy.Status).Share);
            Assert.AreNotSame(source.Statuses, copy.Statuses);
            Assert.AreSame(copy.Status, copy.Statuses[0]);
            Assert.AreEqual(1f, ((TimedStatus)copy.Statuses[1]).Seconds);
            Assert.AreNotSame(source.Inner, copy.Inner);
            Assert.AreEqual(3, ((Pierce)copy.Inner).Count);
            Assert.AreSame(scratch, copy.Scratch);
            Assert.AreSame(source.Fixed, copy.Fixed);

            copy.Power = 1f;
            copy.Numbers[0] = 99;
            copy.Tuning.Steps.Add(6);
            copy.Bands[0].Marks[0] = 99;
            copy.Curve.AddKey(2f, 5f);
            Assert.AreEqual(7f, source.Power);
            Assert.AreEqual(1, source.Numbers[0]);
            Assert.AreEqual(2, source.Tuning.Steps.Count);
            Assert.AreEqual(7, source.Bands[0].Marks[0]);
            Assert.AreEqual(2, source.Curve.length);
        }

        [Test]
        public void AGameModifierThatRefersToItself_IsCopiedOnce()
        {
            var source = new GameModifier(1f);
            source.Inner = source;

            IModifier[] copies = SimulationTestHelper
                .CreateRecipe("loop", onHit: new IModifier[] { source, source })
                .Clone()
                .OnHit;

            var copy = (GameModifier)copies[0];
            Assert.AreNotSame(source, copy);
            Assert.AreSame(copy, copy.Inner);
            Assert.AreSame(copy, copies[1]);
        }

        [Test]
        public void CustomPatterns_WithNoParameterlessConstructor_KeepTheirValues_OnNewInstances()
        {
            var offsets = new OffsetPattern(1.5f);
            var tilt = new TiltPattern(12f);
            Recipe child = SimulationTestHelper.CreateRecipe("child");
            Recipe basis = SimulationTestHelper.CreateRecipe(
                "patterns",
                onSpawn: new IModifier[] { new Multicast(3, child, tilt) },
                onHit: new IModifier[] { new Multiply(3, child, 1f, offsets) });

            Recipe copy = basis.Clone();
            var offsetsCopy = (OffsetPattern)((Multiply)copy.OnHit[0]).Pattern;
            var tiltCopy = (TiltPattern)((Multicast)copy.OnSpawn[0]).Pattern;

            Assert.AreNotSame(offsets, offsetsCopy);
            Assert.AreEqual(1.5f, offsetsCopy.Step);
            Assert.AreNotSame(tilt, tiltCopy);
            Assert.AreEqual(12f, tiltCopy.Degrees);

            offsetsCopy.Step = 3f;
            tiltCopy.Degrees = 30f;
            Assert.AreEqual(1.5f, offsets.Step);
            Assert.AreEqual(12f, tilt.Degrees);
        }

        [Test]
        public void AStatusSharedAcrossStageLists_IsOneCopy_PerClone()
        {
            var status = new ShareStatus(0.2f);
            Recipe basis = SimulationTestHelper.CreateRecipe(
                "shared",
                onHit: new IModifier[] { new ApplyStatus(status) },
                onExpire: new IModifier[] { new GroundField(1f, 1f, 1f, status) });

            Recipe first = basis.Clone();
            Recipe second = basis.Clone();

            IStatusEffect copy = ((ApplyStatus)first.OnHit[0]).Effect;
            Assert.AreNotSame(status, copy);
            Assert.AreSame(copy, ((GroundField)first.OnExpire[0]).Status);
            Assert.AreNotSame(copy, ((ApplyStatus)second.OnHit[0]).Effect);
        }

        [Test]
        public void RandomCirclePattern_CopyHasItsOwnPlacedList()
        {
            var pattern = new RandomCirclePattern();
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            System.Reflection.FieldInfo placed = typeof(RandomCirclePattern).GetField("placed", flags);
            Recipe basis = SimulationTestHelper.CreateRecipe(
                "random-circle",
                onHit: new IModifier[] { new Multiply(3, SimulationTestHelper.CreateRecipe("child"), 1f, pattern) });

            IMultiplyPattern copy = ((Multiply)basis.Clone().OnHit[0]).Pattern;

            Assert.IsInstanceOf<RandomCirclePattern>(copy);
            Assert.AreNotSame(pattern, copy);
            Assert.IsNotNull(placed.GetValue(copy));
            Assert.AreNotSame(placed.GetValue(pattern), placed.GetValue(copy));
        }

        [Test]
        public void ShippedPatterns_AreCopied_WithTheirValues()
        {
            var grid = new GridMultiplyPattern();
            grid.LeftClick(0, 0);
            grid.Spacing = 3f;
            var multicastGrid = new GridMulticastPattern(grid, 20f);
            Recipe child = SimulationTestHelper.CreateRecipe("child");
            Recipe basis = SimulationTestHelper.CreateRecipe(
                "shipped",
                onSpawn: new IModifier[]
                {
                    new Multicast(2, child, multicastGrid),
                    new Multicast(2, child, new RandomConePattern(25f))
                },
                onHit: new IModifier[]
                {
                    new Multiply(2, child, 1f, grid),
                    new Multiply(2, child, 1f, new CirclePattern())
                });

            Recipe copy = basis.Clone();

            var gridCopy = (GridMultiplyPattern)((Multiply)copy.OnHit[0]).Pattern;
            Assert.AreNotSame(grid, gridCopy);
            Assert.IsTrue(grid.HasSameLayout(gridCopy));
            Assert.AreEqual(3f, gridCopy.Spacing);
            Assert.IsInstanceOf<CirclePattern>(((Multiply)copy.OnHit[1]).Pattern);
            Assert.AreNotSame(((Multiply)basis.OnHit[1]).Pattern, ((Multiply)copy.OnHit[1]).Pattern);

            var multicastCopy = (GridMulticastPattern)((Multicast)copy.OnSpawn[0]).Pattern;
            Assert.AreNotSame(multicastGrid, multicastCopy);
            Assert.AreNotSame(multicastGrid.Grid, multicastCopy.Grid);
            Assert.IsTrue(multicastGrid.HasSameLayout(multicastCopy));
            Assert.AreEqual(20f, multicastCopy.Spread);
            Assert.AreEqual(25f, ((RandomConePattern)((Multicast)copy.OnSpawn[1]).Pattern).HalfAngleDegrees);

            gridCopy.LeftClick(1, 1);
            Assert.IsFalse(grid.HasSameLayout(gridCopy));
        }

        [Test]
        public void EveryShippedModifier_IsANewInstance_WithItsValues()
        {
            Recipe child = SimulationTestHelper.CreateRecipe("child");
            IModifier[] source =
            {
                new Pierce(2),
                new Bounce(3),
                new Interval(0.5f),
                new Speed(1.5f),
                new Damage(2f),
                new Critical(3f),
                new Mana(0.5f),
                new Spread(2f),
                new EffectRadius(4f),
                new Size(1.25f),
                new Gravity(0.75f),
                new Homing(90f, 45f),
                new ApplyStatus(new DummyStatusEffect()),
                new AreaEffect(2f, 3f, null, false, false, true),
                new GroundField(1f, 2f, 3f, null, 0.25f, "pool", true, 0.5f),
                new Multiply(4, child, 2f, new SquarePattern(), MultiplyDirection.Up, 6f),
                new Multicast(5, child)
            };

            IModifier[] copy = RecipeAsset.CloneModifierList(source);

            Assert.AreEqual(source.Length, copy.Length);
            for (int i = 0; i < source.Length; i++)
            {
                Assert.AreNotSame(source[i], copy[i], source[i].GetType().Name);
                Assert.AreEqual(source[i].GetType(), copy[i].GetType());
            }

            Assert.AreEqual(2, ((Pierce)copy[0]).Count);
            Assert.AreEqual(3, ((Bounce)copy[1]).Count);
            Assert.AreEqual(0.5f, ((Interval)copy[2]).Seconds);
            Assert.AreEqual(1.5f, ((Speed)copy[3]).Scale);
            Assert.AreEqual(2f, ((Damage)copy[4]).Scale);
            Assert.AreEqual(3f, ((Critical)copy[5]).Scale);
            Assert.AreEqual(0.5f, ((Mana)copy[6]).Scale);
            Assert.AreEqual(2f, ((Spread)copy[7]).Scale);
            Assert.AreEqual(4f, ((EffectRadius)copy[8]).Scale);
            Assert.AreEqual(1.25f, ((Size)copy[9]).Scale);
            Assert.AreEqual(0.75f, ((Gravity)copy[10]).Scale);
            Assert.AreEqual(90f, ((Homing)copy[11]).TurnRateDegreesPerSecond);
            Assert.AreEqual(45f, ((Homing)copy[11]).AcquireHalfAngleDegrees);
            Assert.AreNotSame(((ApplyStatus)source[12]).Effect, ((ApplyStatus)copy[12]).Effect);
            Assert.IsInstanceOf<DummyStatusEffect>(((ApplyStatus)copy[12]).Effect);

            var area = (AreaEffect)copy[13];
            Assert.AreEqual(2f, area.Damage);
            Assert.AreEqual(3f, area.Radius);
            Assert.IsNull(area.Status);
            Assert.IsFalse(area.IncludeDirectHit);
            Assert.IsFalse(area.IncludeDirectStatus);
            Assert.IsTrue(area.Occupancy);

            var field = (GroundField)copy[14];
            Assert.AreEqual(1f, field.Radius);
            Assert.AreEqual(2f, field.LifetimeSeconds);
            Assert.AreEqual(3f, field.Damage);
            Assert.AreEqual(0.25f, field.IntervalSeconds);
            Assert.AreEqual("pool", field.PresentationId);
            Assert.IsTrue(field.Occupancy);
            Assert.AreEqual(0.5f, field.HeightMargin);

            var multiply = (Multiply)copy[15];
            Assert.AreEqual(4, multiply.Count);
            Assert.AreSame(child, multiply.ChildRecipe);
            Assert.AreEqual(2f, multiply.Spread);
            Assert.AreEqual(MultiplyDirection.Up, multiply.Direction);
            Assert.AreEqual(6f, multiply.LockRange);
            Assert.AreNotSame(((Multiply)source[15]).Pattern, multiply.Pattern);

            var multicast = (Multicast)copy[16];
            Assert.AreEqual(5, multicast.Count);
            Assert.AreSame(child, multicast.ExtraRecipe);
            Assert.AreNotSame(((Multicast)source[16]).Pattern, multicast.Pattern);
        }

        [Test]
        public void Homing_KeepsItsAcquisition()
        {
            var acquisition = new ClosestToPointAcquisition();
            var homing = new Homing(120f, 30f, acquisition);

            var fromAsset = (Homing)Asset("homing", RecipeStage.OnTick, homing).ToRecipe().OnTick[0];
            var fromKit = (Homing)Recipe.Compose(
                    SimulationTestHelper.CreateRecipe("basis"),
                    "homing-kit",
                    Kit(RecipeStage.OnTick, homing))
                .OnTick[0];

            foreach (Homing copy in new[] { fromAsset, fromKit, (Homing)RecipeAsset.CloneModifierList(new IModifier[] { fromKit })[0] })
            {
                Assert.AreNotSame(homing, copy);
                Assert.AreSame(acquisition, copy.Acquisition);
                Assert.AreEqual(120f, copy.TurnRateDegreesPerSecond);
                Assert.AreEqual(30f, copy.AcquireHalfAngleDegrees);
            }
        }

        [Test]
        public void MultiplyAndMulticast_ResolveTheirChildAsset_ThroughTheVisitedMap()
        {
            RecipeAsset child = Asset("child", RecipeStage.OnHit, new Pierce(1));
            RecipeAsset parent = Asset("parent", RecipeStage.OnHit, new Multiply(2, child), new Multiply(3, child));
            parent.OnSpawn = new IModifier[] { new Multicast(2, parent) };

            Recipe recipe = parent.ToRecipe();
            var first = (Multiply)recipe.OnHit[0];
            var second = (Multiply)recipe.OnHit[1];
            var multicast = (Multicast)recipe.OnSpawn[0];

            Assert.AreEqual("child", first.ChildRecipe.Id);
            Assert.AreSame(first.ChildRecipe, second.ChildRecipe);
            Assert.IsNull(first.ChildAsset);
            Assert.AreSame(recipe, multicast.ExtraRecipe);
            Assert.IsNull(multicast.ExtraAsset);
            Assert.AreSame(child, ((Multiply)parent.OnHit[0]).ChildAsset);
            Assert.IsNull(((Multiply)parent.OnHit[0]).ChildRecipe);

            Recipe again = recipe.Clone();
            Assert.AreNotSame(first, again.OnHit[0]);
            Assert.AreSame(first.ChildRecipe, ((Multiply)again.OnHit[0]).ChildRecipe);
            Assert.AreSame(recipe, ((Multicast)again.OnSpawn[0]).ExtraRecipe);

            var fromKit = (Multiply)Recipe.Compose(
                    SimulationTestHelper.CreateRecipe("basis"),
                    "multiply-kit",
                    Kit(RecipeStage.OnHit, new Multiply(2, child)))
                .OnHit[0];
            Assert.AreEqual("child", fromKit.ChildRecipe.Id);
        }

        [Test]
        public void MissingDefaults_AreFilled_AndNullEntriesStayNull()
        {
            var multiply = new Multiply(2, new Recipe());
            typeof(Multiply)
                .GetField("pattern", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(multiply, null);
            var apply = new ApplyStatus();
            typeof(ApplyStatus)
                .GetField("effect", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(apply, null);
            var counted = new Counted();

            IModifier[] copy = RecipeAsset.CloneModifierList(new IModifier[] { multiply, null, apply, counted });

            Assert.IsInstanceOf<SquarePattern>(((Multiply)copy[0]).Pattern);
            Assert.IsNull(copy[1]);
            Assert.IsInstanceOf<DummyStatusEffect>(((ApplyStatus)copy[2]).Effect);
            Assert.AreEqual(1, ((Counted)copy[3]).Callbacks);
            Assert.AreEqual(0, counted.Callbacks);
            Assert.IsNull(apply.Effect);
        }

        [Test]
        public void AMultiplyWithNoChild_StillThrows()
        {
            RecipeAsset asset = Asset("no-child", RecipeStage.OnHit, new Multiply());

            Assert.Throws<ArgumentNullException>(() => asset.ToRecipe());
        }

        [Test]
        public void AStatusThatIsAUnityObject_IsKeptByReference()
        {
            ObjectStatus status = ScriptableObject.CreateInstance<ObjectStatus>();
            created.Add(status);

            IModifier[] copy = RecipeAsset.CloneModifierList(new IModifier[] { new ApplyStatus(status) });

            Assert.AreSame(status, ((ApplyStatus)copy[0]).Effect);
        }
    }

    sealed class ObjectStatus : ScriptableObject, IStatusEffect
    {
        public string Id => "object";
    }
}
