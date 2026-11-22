using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using PocketHex.Core;
using PocketHex.Gameplay;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PocketHex.Tests
{
    /// <summary>Bot (block 7): sandbox, shot choice, levels, walking around the table.</summary>
    public class BotTests
    {
        /// <summary>A real table and a sandbox next to it (x = 50 and x = −50: near zero float precision is higher), with the same set of balls.</summary>
        private sealed class Pair : System.IDisposable
        {
            public readonly TableRig Real = new TableRig(x: 50f);
            public readonly TableRig Box = new TableRig(x: -50f);
            public readonly ShotSimulator Sim;

            public Pair(params (int n, Vector2 p)[] balls)
            {
                foreach (var (n, p) in balls)
                {
                    Real.Add(n, p);
                    Box.Add(n, p + new Vector2(0.3f, 0.2f)); // a deliberately different layout — the sandbox will overwrite it
                }

                Real.Init();
                Box.Init();
                Sim = new ShotSimulator(Box.Table);
            }

            public void Dispose()
            {
                Real.Dispose();
                Box.Dispose();
            }
        }

        /// <summary>A ball in front of the top-right corner pocket, the cue ball in line — a simple straight shot.</summary>
        private static Pair EasyPot()
        {
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            var pocket = TableColliders.PocketCenters(spec)[0];
            Object.DestroyImmediate(spec);
            var dir = pocket.normalized;
            var ball = pocket - dir * 0.35f;
            var cue = ball - dir * 0.45f;
            return new Pair((0, cue), (5, ball), (9, new Vector2(-0.7f, 0.3f)));
        }

        [Test]
        public void Simulation_DoesNotTouchRealTable()
        {
            using var pair = EasyPot();
            var before = pair.Real.Table.Balls.Select(b => pair.Real.Pos(b)).ToArray();
            var shot = BotBrain.Candidates(pair.Real.Table)[0];
            var sim = pair.Sim.Run(pair.Real.Table, shot.Angle, shot.Power);

            CollectionAssert.Contains(sim.Outcome.PocketedBalls, 5, $"в песочнице шар должен упасть: {shot}; {sim.Outcome}");
            var after = pair.Real.Table.Balls.Select(b => pair.Real.Pos(b)).ToArray();
            for (int i = 0; i < before.Length; i++) Assert.Less(Vector2.Distance(before[i], after[i]), 1e-5f);
            Assert.IsFalse(pair.Real.Table.Balls.Any(b => b.Pocketed));
        }

        [Test]
        public void Simulation_MatchesRealShot()
        {
            using var pair = EasyPot();
            var shot = BotBrain.Candidates(pair.Real.Table)[0];
            var sim = pair.Sim.Run(pair.Real.Table, shot.Angle, shot.Power);

            pair.Real.Table.Strike(shot.Angle, shot.Power);
            var real = pair.Real.Table.RunToRest();
            CollectionAssert.AreEquivalent(real.PocketedBalls, sim.Outcome.PocketedBalls);
            Assert.AreEqual(real.CueBallPocketed, sim.Outcome.CueBallPocketed);
            Assert.Less(Vector2.Distance(pair.Real.Pos(pair.Real.Table.CueBall), sim.CueBallEnd), 0.01f,
                $"биток в песочнице останавливается там же, где на настоящем столе: real {real}, sim {sim.Outcome}");
        }

        [Test]
        public void Candidates_PreferStraightPot()
        {
            using var pair = EasyPot();
            var best = BotBrain.Candidates(pair.Real.Table)[0];
            Assert.AreEqual(5, best.TargetBall);
            Assert.AreEqual(0, best.Pocket);
        }

        [Test]
        public void Candidates_SkipBlockedPath()
        {
            using var pair = EasyPot();
            // put ball 9 right between the cue ball and ball 5
            var cue = pair.Real.Pos(pair.Real.Table.CueBall);
            var target = pair.Real.Pos(pair.Real.Table.Find(5));
            var nine = pair.Real.Table.Find(9);
            nine.ResetTo(pair.Real.Table.ToWorld((cue + target) / 2f, pair.Real.Spec.ballRadius));
            Physics.SyncTransforms();
            Assert.IsFalse(BotBrain.Candidates(pair.Real.Table).Any(c => c.TargetBall == 5 && c.Pocket == 0));
        }

        [Test]
        public void HardBot_PotsEasyBall()
        {
            using var pair = EasyPot();
            var clock = Stopwatch.StartNew();
            var shot = BotBrain.ChooseHardNow(pair.Real.Table, pair.Sim, new System.Random(1));
            Debug.Log($"Сложный бот думал {clock.ElapsedMilliseconds} мс: {shot}");

            pair.Real.Table.Strike(shot.Angle, shot.Power);
            var outcome = pair.Real.Table.RunToRest();
            Assert.IsFalse(outcome.CueBallPocketed);
            Assert.IsNotEmpty(outcome.PocketedBalls, "сложный бот забивает простой шар");
        }

        [Test]
        public void HardBot_AvoidsScratch()
        {
            // A ball right at the pocket, the cue ball straight behind it: a hard straight shot sends the cue ball in too.
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            var pocket = TableColliders.PocketCenters(spec)[0];
            Object.DestroyImmediate(spec);
            var dir = pocket.normalized;
            var ball = pocket - dir * 0.09f;
            using var pair = new Pair((0, ball - dir * 0.3f), (5, ball), (9, new Vector2(-0.7f, 0.3f)));

            var shot = BotBrain.ChooseHardNow(pair.Real.Table, pair.Sim, new System.Random(2));
            var sim = pair.Sim.Run(pair.Real.Table, shot.Angle, shot.Power);
            Assert.IsFalse(sim.Outcome.CueBallPocketed, $"сложный бот не должен отправлять биток в лузу: {shot}");
        }

        [Test]
        public void Levels_EasyMissesMoreThanHard()
        {
            var shot = new BotShot { Angle = 0f, Power = 0.5f };
            var rng = new System.Random(7);
            float Spread(BotLevel level) => Enumerable.Range(0, 400)
                .Select(_ => Mathf.Abs(BotBrain.WithError(shot, level, rng).Angle)).Average();

            float easy = Spread(BotLevel.Easy), medium = Spread(BotLevel.Medium), hard = Spread(BotLevel.Hard);
            Assert.Greater(easy, medium);
            Assert.Greater(medium, hard);
            Assert.Less(hard * Mathf.Rad2Deg, 0.5f);
        }

        [Test]
        public void ScoreOutcome_PrefersPotOverScratch()
        {
            var pot = new ShotOutcome();
            pot.PocketedBalls.Add(3);
            var scratch = new ShotOutcome { CueBallPocketed = true };
            scratch.PocketedBalls.Add(3);
            var miss = new ShotOutcome();
            Assert.Greater(BotBrain.ScoreOutcome(pot, 0f), BotBrain.ScoreOutcome(miss, 0f));
            Assert.Greater(BotBrain.ScoreOutcome(miss, 0f), BotBrain.ScoreOutcome(scratch, 0f));
            Assert.Greater(BotBrain.ScoreOutcome(pot, 2f), BotBrain.ScoreOutcome(pot, -1f), "забил — лучше с удобной позицией");
        }

        [TestCase(0.3f, -2f)]
        [TestCase(2f, 0.1f)]
        [TestCase(-0.5f, 1.5f)]
        [TestCase(-3f, 0.2f)]
        [TestCase(-3f, -0.2f)]
        public void SeatAt_IsInverseOfEvaluate(float x, float y)
        {
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            const int count = 24;
            const float margin = 0.25f;
            var dir = new Vector2(x, y).normalized;
            var onPerimeter = SeatLayout.RayToPerimeter(spec, margin, Vector2.zero, dir);
            float seat = SeatLayout.SeatAt(spec, count, margin, onPerimeter);
            var back = SeatLayout.Evaluate(spec, count, margin, seat).Position;
            Object.DestroyImmediate(spec);
            Assert.Less(Vector2.Distance(onPerimeter, back), 1e-3f, $"seat {seat:0.00}: {onPerimeter} → {back}");
        }

        [Test]
        public void Effects_IceRollsFarther()
        {
            float Distance(float rollingScale)
            {
                using var rig = new TableRig(40f, 20f);
                var ball = rig.Add(0, Vector2.zero);
                rig.Init();
                var effects = TableEffects.None;
                effects.RollingScale = rollingScale;
                rig.Table.Effects = effects;
                rig.Table.Strike(0f, 0.3f);
                rig.Table.RunToRest();
                return rig.Pos(ball).x;
            }

            float normal = Distance(1f), ice = Distance(0.5f);
            Assert.Greater(ice, normal * 1.6f, $"обычный {normal:0.00} м, лёд {ice:0.00} м");
        }
    }
}
