using System;
using System.Linq;
using NUnit.Framework;
using PocketHex.Core.Geometry;
using PocketHex.Core.Physics;
using PocketHex.Core.Table;

namespace PocketHex.Tests
{
    /// <summary>Тесты физики шаров (блок 2).</summary>
    [TestFixture]
    public class PhysicsTests
    {
        private static TableSpec Huge => new TableSpec { Length = 40, Width = 20 };

        private static PoolSimulation Empty(TableSpec spec, PhysicsSettings settings = null)
        {
            var sim = new PoolSimulation(spec, settings);
            sim.ClearBalls();
            return sim;
        }

        private static double Energy(PoolSimulation sim) =>
            sim.Balls.Where(b => !b.Pocketed).Sum(b => b.Velocity.LengthSquared + 0.4 * b.Spin.LengthSquared);

        [Test]
        public void Geometry_HasCushionsJawsAndSixPockets()
        {
            var g = new TableGeometry(TableSpec.Default);
            Assert.AreEqual(6, g.Pockets.Count);
            Assert.AreEqual(4, g.Pockets.Count(p => p.IsCorner));
            // 6 бортов + 12 губок.
            Assert.AreEqual(18, g.Cushions.Count);
            foreach (var c in g.Cushions) Assert.Greater(c.Length, 0.0);
        }

        [Test]
        public void StraightShot_DistanceMatchesTheory()
        {
            var settings = new PhysicsSettings();
            var sim = Empty(Huge, settings);
            var cue = sim.AddBall(0, new Vec2(-15, 0));
            sim.Strike(0, 0.3);
            double v0 = settings.SpeedForPower(0.3);
            var outcome = sim.RunToRest();

            // Скольжение до v = 5/7·v0, затем качение.
            double g = settings.Gravity;
            double vRoll = v0 * 5 / 7;
            double slide = (v0 * v0 - vRoll * vRoll) / (2 * settings.SlidingFriction * g);
            double roll = vRoll * vRoll / (2 * settings.RollingFriction * g);
            double expected = slide + roll;
            double travelled = cue.Position.X + 15;

            Assert.AreEqual(expected, travelled, expected * 0.02, $"ожидалось {expected:0.000} м");
            Assert.AreEqual(0.0, cue.Position.Y, 1e-9);
            Assert.IsFalse(outcome.TimedOut);
            Assert.IsFalse(sim.IsMoving);
        }

        [Test]
        public void HeadOn_StunShot_CueBallNearlyStops()
        {
            var sim = Empty(Huge);
            var cue = sim.AddBall(0, new Vec2(0, 0));
            var obj = sim.AddBall(1, new Vec2(0.0575 + 0.01, 0));
            sim.Strike(0, 0.6);
            var outcome = sim.RunToRest();

            Assert.AreEqual(1, outcome.FirstContactBall);
            Assert.Less(cue.Position.X, 0.06, "биток после лобового удара без вращения почти стоит");
            Assert.Greater(obj.Position.X, 1.0, "прицельный шар уехал вперёд");
            Assert.AreEqual(0.0, obj.Position.Y, 1e-9);
        }

        [Test]
        public void HeadOn_RollingCueBall_FollowsThrough()
        {
            var sim = Empty(Huge);
            var cue = sim.AddBall(0, new Vec2(-1.5, 0));
            var obj = sim.AddBall(1, new Vec2(0, 0));
            sim.Strike(0, 0.35);
            sim.RunToRest();

            // Биток успел перейти в качение: после удара вращение тянет его вперёд («накат»).
            Assert.Greater(cue.Position.X, 0.1);
            Assert.Greater(obj.Position.X, cue.Position.X);
        }

        [Test]
        public void HeadOn_DrawShot_CueBallComesBack()
        {
            var sim = Empty(Huge);
            var cue = sim.AddBall(0, new Vec2(-0.3, 0));
            sim.AddBall(1, new Vec2(0, 0));
            sim.Strike(0, 0.6, topSpin: -1);
            sim.RunToRest();
            Assert.Less(cue.Position.X, -0.4, "оттяжка: биток вернулся назад");
        }

        [Test]
        public void Cushion_StraightRebound_StaysOnTable()
        {
            var spec = TableSpec.Default;
            var sim = Empty(spec);
            var cue = sim.AddBall(0, new Vec2(0, 0));
            sim.Strike(0, 0.5);

            double maxX = double.MinValue;
            bool bounced = false;
            for (int i = 0; i < 20000 && (sim.ShotInProgress || i == 0); i++)
            {
                sim.Step();
                maxX = Math.Max(maxX, cue.Position.X);
                if (cue.Velocity.X < 0) bounced = true;
            }

            Assert.IsTrue(bounced, "шар отскочил от короткого борта");
            Assert.LessOrEqual(maxX, spec.HalfLength - spec.BallRadius + 1e-9);
            Assert.IsFalse(cue.Pocketed);
        }

        [Test]
        public void Cushion_AngledRebound_ReflectsAcrossRail()
        {
            var spec = TableSpec.Default;
            var sim = Empty(spec);
            var cue = sim.AddBall(0, new Vec2(-0.9, 0));
            sim.Strike(Math.PI / 4, 0.25); // к длинному борту под 45°, в стороне от средней лузы
            bool hit = false;
            while (sim.ShotInProgress)
            {
                sim.Step();
                if (sim.StepEvents.Any(e => e.Type == SimEventType.BallCushion))
                {
                    hit = true;
                    Assert.Greater(cue.Velocity.X, 0.0, "вдоль борта шар продолжает движение");
                    Assert.Less(cue.Velocity.Y, 0.0, "поперёк борта — отражение");
                    break;
                }
            }

            Assert.IsTrue(hit);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void CornerPocket_StraightIn(int corner)
        {
            var spec = TableSpec.Default;
            var sim = Empty(spec);
            var target = new TableGeometry(spec).Pockets[corner].Center;
            var start = target * 0.3;
            var cue = sim.AddBall(0, start);
            sim.Strike((target - start).Angle, 0.5);
            var outcome = sim.RunToRest();
            Assert.IsTrue(cue.Pocketed);
            Assert.AreEqual(corner, cue.PocketIndex);
            Assert.IsTrue(outcome.CueBallPocketed);
        }

        [TestCase(4)]
        [TestCase(5)]
        public void SidePocket_StraightIn(int pocket)
        {
            var spec = TableSpec.Default;
            var sim = Empty(spec);
            sim.AddBall(0, new Vec2(-0.5, 0));
            var ball = sim.AddBall(7, new Vec2(0, 0));
            var dir = pocket == 4 ? -1.0 : 1.0;
            sim.Find(0).Position = new Vec2(0, -dir * 0.3);
            sim.Strike(dir > 0 ? Math.PI / 2 : -Math.PI / 2, 0.45);
            var outcome = sim.RunToRest();
            Assert.AreEqual(7, outcome.FirstContactBall);
            Assert.IsTrue(ball.Pocketed, $"шар у {ball.Position}");
            Assert.AreEqual(pocket, ball.PocketIndex);
            CollectionAssert.AreEqual(new[] { 7 }, outcome.PocketedBalls);
        }

        [Test]
        public void Break_NoOverlapsNoEscapesAndFinishes()
        {
            var spec = TableSpec.Default;
            var sim = PoolSimulation.CreateRacked(spec);
            var start = sim.Balls.ToDictionary(b => b.Number, b => b.Position);
            sim.Strike(0, 1.0);

            double r = spec.BallRadius;
            int steps = 0;
            while (sim.ShotInProgress)
            {
                sim.Step();
                steps++;
                var onTable = sim.Balls.Where(b => !b.Pocketed).ToList();
                foreach (var b in onTable)
                {
                    // Шар может быть за линией борта только в «рту» лузы (неглубоко).
                    Assert.Less(Math.Abs(b.Position.X), spec.HalfLength + r, $"шаг {steps}: {b}");
                    Assert.Less(Math.Abs(b.Position.Y), spec.HalfWidth + r, $"шаг {steps}: {b}");
                }

                for (int i = 0; i < onTable.Count; i++)
                for (int j = i + 1; j < onTable.Count; j++)
                    Assert.Greater(Vec2.Distance(onTable[i].Position, onTable[j].Position), 2 * r - 1e-6,
                        $"шаг {steps}: перекрытие {onTable[i]} и {onTable[j]}");
            }

            Assert.Less(steps * sim.Settings.TimeStep, sim.Settings.MaxShotSeconds);
            int moved = sim.Balls.Count(b => b.Number != 0 && (b.Pocketed || Vec2.Distance(start[b.Number], b.Position) > 0.05));
            Assert.GreaterOrEqual(moved, 8, "разбой разбил пирамиду");
        }

        [Test]
        public void Energy_NeverIncreases()
        {
            var sim = PoolSimulation.CreateRacked(TableSpec.Default);
            sim.Strike(0.02, 0.9, topSpin: 0.5);
            double previous = Energy(sim);
            while (sim.ShotInProgress)
            {
                sim.Step();
                double e = Energy(sim);
                Assert.LessOrEqual(e, previous + 1e-9);
                previous = e;
            }
        }

        [Test]
        public void SameShot_IsDeterministic()
        {
            var a = PoolSimulation.CreateRacked(TableSpec.Default);
            var b = PoolSimulation.CreateRacked(TableSpec.Default);
            a.Strike(0.013, 0.95);
            b.Strike(0.013, 0.95);
            var oa = a.RunToRest();
            var ob = b.RunToRest();
            for (int i = 0; i < a.Balls.Count; i++)
            {
                Assert.AreEqual(a.Balls[i].Position, b.Balls[i].Position);
                Assert.AreEqual(a.Balls[i].Pocketed, b.Balls[i].Pocketed);
            }

            Assert.AreEqual(oa.ToString(), ob.ToString());
        }

        [Test]
        public void Clone_IsIndependent()
        {
            var sim = PoolSimulation.CreateRacked(TableSpec.Default);
            var copy = sim.Clone();
            copy.Strike(0, 1);
            copy.RunToRest();
            Assert.AreEqual(TableSpec.Default.HeadSpot, sim.CueBall.Position);
            Assert.IsFalse(sim.IsMoving);
        }

        [Test]
        public void RunToRest_WithoutShot_ReturnsImmediately()
        {
            var sim = PoolSimulation.CreateRacked(TableSpec.Default);
            var outcome = sim.RunToRest();
            Assert.AreEqual(-1, outcome.FirstContactBall);
            Assert.AreEqual(0.0, outcome.Duration, 1e-12);
        }

        [Test]
        public void Strike_WhileMoving_Throws()
        {
            var sim = PoolSimulation.CreateRacked(TableSpec.Default);
            sim.Strike(0, 0.5);
            sim.Step();
            Assert.Throws<InvalidOperationException>(() => sim.Strike(0, 0.5));
        }

        [Test]
        public void Respot_FindsFreePlace()
        {
            var spec = TableSpec.Default;
            var sim = Empty(spec);
            sim.AddBall(5, spec.HeadSpot);
            sim.Respot(0, spec.HeadSpot);
            Assert.Greater(Vec2.Distance(sim.CueBall.Position, spec.HeadSpot), 2 * spec.BallRadius);
            Assert.IsFalse(sim.CueBall.Pocketed);
        }

        [Test]
        public void Break_IsFastEnoughForBot()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 5; i++)
            {
                var sim = PoolSimulation.CreateRacked(TableSpec.Default);
                sim.Strike(0.01 * i, 1.0);
                sim.RunToRest();
            }

            // Сложному боту нужно «примерять» сотни ударов: один разбой должен считаться за миллисекунды.
            Assert.Less(sw.Elapsed.TotalMilliseconds / 5, 250.0);
        }
    }
}
