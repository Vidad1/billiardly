using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PocketHex.Core.Commands;
using PocketHex.Core.Flow;
using PocketHex.Core.Geometry;
using PocketHex.Core.Players;
using PocketHex.Core.Rules;
using PocketHex.Core.Table;

namespace PocketHex.Tests
{
    /// <summary>Тесты каркаса (блок 1): геометрия, расстановка, игроки, команды, автомат состояний, правила.</summary>
    [TestFixture]
    public class CoreBasicsTests
    {
        [Test]
        public void Vec2_BasicMath()
        {
            var a = new Vec2(3, 4);
            Assert.AreEqual(5.0, a.Length, 1e-12);
            Assert.AreEqual(1.0, a.Normalized.Length, 1e-12);
            Assert.AreEqual(0.0, Vec2.Dot(a, a.Perp), 1e-12);
            Assert.AreEqual(0.0, Vec2.Zero.Normalized.Length, 1e-12);
            var dir = Vec2.FromAngle(Math.PI / 2);
            Assert.AreEqual(0.0, dir.X, 1e-12);
            Assert.AreEqual(1.0, dir.Y, 1e-12);
        }

        [Test]
        public void TableSpec_DefaultIsValid()
        {
            Assert.IsNull(TableSpec.Default.Validate());
            var bad = TableSpec.Default.Clone();
            bad.SidePocketMouth = bad.BallRadius;
            Assert.IsNotNull(bad.Validate());
        }

        [Test]
        public void Rack_Has16BallsWithoutOverlap()
        {
            var spec = TableSpec.Default;
            var rack = RackLayout.Standard(spec);
            Assert.AreEqual(16, rack.Count);
            Assert.AreEqual(16, rack.Select(b => b.Number).Distinct().Count());
            Assert.AreEqual(0, rack[0].Number);

            for (int i = 0; i < rack.Count; i++)
            for (int j = i + 1; j < rack.Count; j++)
                Assert.GreaterOrEqual(Vec2.Distance(rack[i].Position, rack[j].Position), spec.BallRadius * 2);

            foreach (var b in rack)
            {
                Assert.Less(Math.Abs(b.Position.X), spec.HalfLength - spec.BallRadius);
                Assert.Less(Math.Abs(b.Position.Y), spec.HalfWidth - spec.BallRadius);
            }
        }

        [Test]
        public void Rack_EightBallInCenterOfThirdRow()
        {
            var spec = TableSpec.Default;
            var eight = RackLayout.Standard(spec).First(b => b.Number == 8);
            Assert.AreEqual(0.0, eight.Position.Y, 1e-9);
            Assert.Greater(eight.Position.X, spec.FootSpot.X);
        }

        [Test]
        public void Seats_AreOutsideTableAndEvenlyCounted()
        {
            var spec = TableSpec.Default;
            foreach (int count in new[] { 1, 4, 8, 12, 32 })
            {
                var seats = SeatLayout.Build(spec, count, 0.25);
                Assert.AreEqual(count, seats.Count);
                foreach (var s in seats)
                {
                    bool outside = Math.Abs(s.Position.X) > spec.HalfLength + spec.RailWidth ||
                                   Math.Abs(s.Position.Y) > spec.HalfWidth + spec.RailWidth;
                    Assert.IsTrue(outside, $"Точка {s.Index} внутри стола: {s.Position}");

                    // Точка смотрит в центр стола.
                    var toCenter = (-s.Position).Normalized;
                    Assert.AreEqual(1.0, Vec2.Dot(toCenter, Vec2.FromAngle(s.FacingAngle)), 1e-9);
                }
            }
        }

        [Test]
        public void Seats_FirstIsAtLeftShortRail()
        {
            var seats = SeatLayout.Build(TableSpec.Default, 8, 0.25);
            Assert.Less(seats[0].Position.X, 0);
            Assert.AreEqual(0.0, seats[0].Position.Y, 1e-9);
        }

        [Test]
        public void Roster_AssignsIdsAndLimits()
        {
            var roster = new PlayerRoster(4);
            var a = roster.Add("A");
            var b = roster.Add("B", isBot: true);
            Assert.AreEqual(0, a.Id.Value);
            Assert.AreEqual(1, b.Id.Value);
            Assert.IsTrue(b.IsBot);

            roster.Remove(a.Id);
            var c = roster.Add("C");
            Assert.AreEqual(0, c.Id.Value, "Освободившийся id переиспользуется");

            roster.Add("D");
            roster.Add("E");
            Assert.IsTrue(roster.IsFull);
            Assert.Throws<InvalidOperationException>(() => roster.Add("F"));
        }

        [Test]
        public void CommandBus_RoutesAndRejects()
        {
            var bus = new CommandBus();
            var executed = new List<IGameCommand>();
            var rejected = new List<string>();
            bus.Executed += executed.Add;
            bus.Rejected += (_, reason) => rejected.Add(reason);

            bus.Register<ChangeSeatCommand>(c => c.SeatIndex >= 0);

            Assert.IsTrue(bus.Submit(new ChangeSeatCommand(new PlayerId(0), 3)));
            Assert.IsFalse(bus.Submit(new ChangeSeatCommand(new PlayerId(0), -1)));
            Assert.IsFalse(bus.Submit(new ShotCommand(new PlayerId(0), 0, 0.5)), "Нет обработчика удара");
            Assert.AreEqual(1, executed.Count);
            Assert.AreEqual(2, rejected.Count);
        }

        [Test]
        public void ShotCommand_ClampsInput()
        {
            var shot = new ShotCommand(new PlayerId(1), 1.0, 5.0, -3);
            Assert.AreEqual(1.0, shot.Power, 1e-12);
            Assert.AreEqual(-1.0, shot.TopSpin, 1e-12);
        }

        private enum TestState { A, B }

        private sealed class RecordingState : StateBase
        {
            public readonly List<string> Log;
            private readonly string _name;
            public RecordingState(string name, List<string> log) { _name = name; Log = log; }
            public override void Enter() => Log.Add($"enter {_name}");
            public override void Exit() => Log.Add($"exit {_name}");
            public override void Tick(double dt) => Log.Add($"tick {_name}");
        }

        [Test]
        public void StateMachine_EnterExitTick()
        {
            var log = new List<string>();
            var sm = new StateMachine<TestState>()
                .Add(TestState.A, new RecordingState("A", log))
                .Add(TestState.B, new RecordingState("B", log));

            sm.Change(TestState.A);
            sm.Tick(0.5);
            sm.Tick(0.25);
            Assert.AreEqual(0.75, sm.TimeInState, 1e-12);
            sm.Change(TestState.B);
            Assert.AreEqual(0.0, sm.TimeInState, 1e-12);

            CollectionAssert.AreEqual(new[] { "enter A", "tick A", "tick A", "exit A", "enter B" }, log);
        }

        [Test]
        public void GameRules_DefaultsMatchDesign()
        {
            var rules = new GameRules();
            Assert.IsNull(rules.Validate());
            Assert.AreEqual(15.0, rules.TurnTimeSeconds, 1e-12);
            Assert.AreEqual(5.0, rules.CardWindowSeconds, 1e-12);
            Assert.AreEqual(3, rules.CardsOffered);
            Assert.AreEqual(3, rules.HandSize);
            double total = rules.ChanceOf(CardRarity.Common) + rules.ChanceOf(CardRarity.Rare) + rules.ChanceOf(CardRarity.Epic);
            Assert.AreEqual(1.0, total, 1e-12);
            Assert.AreEqual(0.07, rules.ChanceOf(CardRarity.Epic), 1e-12);
        }
    }
}
