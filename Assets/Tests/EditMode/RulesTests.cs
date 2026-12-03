using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PocketHex.Core;
using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Tests
{
    /// <summary>Rules, players, commands, rack and spots around the table.</summary>
    public class RulesTests
    {
        private TableSettings _table;

        [SetUp]
        public void SetUp() => _table = ScriptableObject.CreateInstance<TableSettings>();

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_table);

        [Test]
        public void TableSettings_DefaultIsValid() => Assert.IsNull(_table.Validate());

        [Test]
        public void Rack_Has16BallsWithoutOverlap()
        {
            var rack = RackLayout.Standard(_table);
            Assert.AreEqual(16, rack.Count);
            Assert.AreEqual(16, rack.Select(b => b.Number).Distinct().Count());
            for (int i = 0; i < rack.Count; i++)
            for (int j = i + 1; j < rack.Count; j++)
                Assert.GreaterOrEqual(Vector2.Distance(rack[i].Position, rack[j].Position), _table.ballRadius * 2 - 1e-6f);
            var eight = rack.First(b => b.Number == 8);
            Assert.AreEqual(0f, eight.Position.y, 1e-6f);
        }

        [Test]
        public void Seats_OutsideTableAndFacingCenter()
        {
            foreach (int count in new[] { 1, 4, 8, 12, 32 })
            {
                var seats = SeatLayout.Build(_table, count, 0.25f);
                Assert.AreEqual(count, seats.Count);
                foreach (var s in seats)
                {
                    bool outside = Mathf.Abs(s.Position.x) > _table.HalfLength + _table.railWidth ||
                                   Mathf.Abs(s.Position.y) > _table.HalfWidth + _table.railWidth;
                    Assert.IsTrue(outside, $"Spot {s.Index} is inside the table");
                    var facing = new Vector2(Mathf.Cos(s.FacingAngle), Mathf.Sin(s.FacingAngle));
                    Assert.AreEqual(1f, Vector2.Dot(facing, (-s.Position).normalized), 1e-4f);
                }
            }
        }

        [Test]
        public void Seats_EvaluateMatchesBuildAndWraps()
        {
            var seats = SeatLayout.Build(_table, 8, 0.25f);
            for (int i = 0; i < seats.Count; i++)
            {
                var s = SeatLayout.Evaluate(_table, 8, 0.25f, i);
                Assert.AreEqual(i, s.Index);
                Assert.Less(Vector2.Distance(seats[i].Position, s.Position), 1e-4f);
            }

            // Between spots — on the perimeter; after the last spot comes the first again.
            var mid = SeatLayout.Evaluate(_table, 8, 0.25f, 1.5f).Position;
            Assert.Greater(Vector2.Distance(mid, seats[1].Position), 0.1f);
            Assert.Less(Vector2.Distance(SeatLayout.Evaluate(_table, 8, 0.25f, 8f).Position, seats[0].Position), 1e-4f);
            Assert.AreEqual(7, SeatLayout.Evaluate(_table, 8, 0.25f, -1f).Index);
        }

        [Test]
        public void Roster_AssignsIdsAndLimits()
        {
            var roster = new PlayerRoster(4);
            var a = roster.Add("A");
            var b = roster.Add("B", isBot: true);
            Assert.AreEqual(0, a.Id.Value);
            Assert.AreEqual(1, b.Id.Value);
            roster.Remove(a.Id);
            Assert.AreEqual(0, roster.Add("C").Id.Value);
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
            bus.Executed += executed.Add;
            bus.Register<ChangeSeatCommand>(c => c.SeatIndex >= 0);
            Assert.IsTrue(bus.Submit(new ChangeSeatCommand(new PlayerId(0), 3)));
            Assert.IsFalse(bus.Submit(new ChangeSeatCommand(new PlayerId(0), -1)));
            Assert.IsFalse(bus.Submit(new ShotCommand(new PlayerId(0), 0, 0.5)));
            Assert.AreEqual(1, executed.Count);
        }

        private enum S { A, B }

        private sealed class Rec : StateBase
        {
            private readonly string _n;
            private readonly List<string> _log;
            public Rec(string n, List<string> log) { _n = n; _log = log; }
            public override void Enter() => _log.Add("enter " + _n);
            public override void Exit() => _log.Add("exit " + _n);
            public override void Tick(double dt) => _log.Add("tick " + _n);
        }

        [Test]
        public void StateMachine_EnterExitTick()
        {
            var log = new List<string>();
            var sm = new StateMachine<S>().Add(S.A, new Rec("A", log)).Add(S.B, new Rec("B", log));
            sm.Change(S.A);
            sm.Tick(0.5);
            sm.Change(S.B);
            CollectionAssert.AreEqual(new[] { "enter A", "tick A", "exit A", "enter B" }, log);
        }

        [Test]
        public void GameRules_DefaultsMatchDesign()
        {
            var rules = new GameRules();
            Assert.IsNull(rules.Validate());
            Assert.AreEqual(15.0, rules.TurnTimeSeconds, 1e-9);
            Assert.AreEqual(7.0, rules.CardWindowSeconds, 1e-9);
            Assert.AreEqual(2, rules.CardsOffered);
            Assert.AreEqual(3, rules.HandSize);
            Assert.AreEqual(2, rules.DraftEveryRounds);
            Assert.AreEqual(10, rules.TargetScore);
        }
    }
}
