using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.Table;
using PocketHex.Balance;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>The shot chosen by the bot.</summary>
    public struct BotShot
    {
        public float Angle;
        public float Power;
        public int TargetBall;
        public int Pocket;

        /// <summary>Shot score (higher is better). For the simple levels — "by eye", for the hard one — from physics.</summary>
        public float Score;

        public override string ToString() =>
            $"ball #{TargetBall} → pocket {Pocket}, angle {Angle * Mathf.Rad2Deg:0.0}°, power {Power:0.00}, score {Score:0.00}";
    }

    /// <summary>
    /// The bot's brain. Three levels:
    ///  • Easy — a "ghost ball" shot, but picks a random one of the three easiest and misses noticeably;
    ///  • Medium — the easiest shot "by eye", small error;
    ///  • Hard — plays out up to ~30 options on a copy of the table (ShotSimulator): how many balls drop,
    ///    whether the cue ball goes in, where it stops and whether there is a next shot from there.
    ///    The best options are re-checked with a shifted aim — it picks a reliable shot, not a "lucky" one.
    /// </summary>
    public static class BotBrain
    {
        private struct Profile
        {
            public float AimErrorDegrees;
            public float PowerError; // fraction of the power
            public int TopChoices;   // how many of the best to pick from at random
        }

        /// <summary>Bad Angle on the bot: the only table side it may shoot from (−1 — any) and the spots' margin.</summary>
        public static int AllowedSide = -1;
        public static float SideMargin = 0.35f;

        private static bool Allowed(TablePhysics table, Vector2 cuePos, float angle) =>
            SeatLayout.AngleFromSide(table.Table, SideMargin, cuePos, angle, AllowedSide);

        // level numbers come from the bot balance (Resources/Balance/BotBalance, defaults as before)
        private static Profile For(BotLevel level)
        {
            var t = BotTuning.Current;
            var l = level switch { BotLevel.Easy => t.easy, BotLevel.Hard => t.hard, _ => t.medium };
            return new Profile { AimErrorDegrees = l.aimErrorDegrees, PowerError = l.powerError, TopChoices = Mathf.Max(1, l.topChoices) };
        }

        // ------------------------------------------------------------------ "by eye" shots

        /// <summary>
        /// All pocket shots via the "ghost ball": the point the cue ball must reach so the object ball
        /// rolls into the pocket. Nothing in the way, cut no thinner than ~75°. Sorted best first.
        /// </summary>
        public static List<BotShot> Candidates(TablePhysics table, float minCut = -1f)
        {
            var list = new List<BotShot>();
            var tune = BotTuning.Current;
            if (minCut < 0f) minCut = tune.minCut;
            var cue = table.CueBall;
            if (cue == null || cue.Pocketed) return list;
            var cuePos = table.ToTable(cue.transform.position);
            float r = table.Table.ballRadius;
            var mouths = TableColliders.PocketMouths(table.Table);

            foreach (var ball in table.Balls)
            {
                if (ball.IsCueBall || ball.Pocketed) continue;
                var b = table.ToTable(ball.transform.position);
                for (int p = 0; p < mouths.Length; p++)
                {
                    var target = mouths[p].Target;
                    // the ball must pass between the pocket jaws without touching them (Tiny Pockets — the jaws are closer)
                    var mid = (mouths[p].JawA + mouths[p].JawB) / 2f;
                    float jaw = Mathf.Min(1f, table.PocketScale);
                    var jawA = mid + (mouths[p].JawA - mid) * jaw;
                    var jawB = mid + (mouths[p].JawB - mid) * jaw;
                    if (SegmentDistance(b, target, jawA) < r * 1.05f ||
                        SegmentDistance(b, target, jawB) < r * 1.05f) continue;
                    var toPocket = target - b;
                    float distBP = toPocket.magnitude;
                    if (distBP < 1e-4f) continue;
                    var dirBP = toPocket / distBP;
                    var ghost = b - dirBP * (2f * r);
                    var toGhost = ghost - cuePos;
                    float distCG = toGhost.magnitude;
                    if (distCG < 1e-3f) continue;
                    var dirCG = toGhost / distCG;

                    float cut = Vector2.Dot(dirCG, dirBP); // 1 — straight shot, 0 — 90° cut
                    if (cut < minCut) continue;
                    if (Blocked(table, cuePos, ghost, r, cue, ball) || Blocked(table, b, target, r, cue, ball)) continue;

                    if (!Allowed(table, cuePos, Mathf.Atan2(dirCG.y, dirCG.x))) continue; // Bad Angle
                    float power = Mathf.Clamp(0.22f + (distCG + distBP / Mathf.Max(cut, 0.4f)) * 0.2f, 0.2f, 0.85f);
                    list.Add(new BotShot
                    {
                        Angle = Mathf.Atan2(dirCG.y, dirCG.x),
                        Power = power,
                        TargetBall = ball.Number,
                        Pocket = p,
                        Score = cut * tune.cutWeight - (distCG + distBP) * tune.distanceWeight,
                    });
                }
            }

            list.Sort((a, b) => b.Score.CompareTo(a.Score));
            return list;
        }

        /// <summary>How good the position is for the next shot: the score of the best shot (−1.5 — no shots).</summary>
        public static float PositionQuality(TablePhysics table)
        {
            var c = Candidates(table);
            return c.Count > 0 ? c[0].Score : -1.5f;
        }

        /// <summary>No easy shot — hit the nearest ball at medium power.</summary>
        public static BotShot Fallback(TablePhysics table)
        {
            var best = new BotShot { Power = 0.5f, TargetBall = -1, Pocket = -1, Score = -2f };
            var cue = table.CueBall;
            if (cue == null) return best;
            var cuePos = table.ToTable(cue.transform.position);
            float nearest = float.MaxValue;
            foreach (var ball in table.Balls)
            {
                if (ball.IsCueBall || ball.Pocketed) continue;
                var d = table.ToTable(ball.transform.position) - cuePos;
                if (d.magnitude >= nearest || !Allowed(table, cuePos, Mathf.Atan2(d.y, d.x))) continue;
                nearest = d.magnitude;
                best.Angle = Mathf.Atan2(d.y, d.x);
                best.TargetBall = ball.Number;
            }

            return best;
        }

        /// <summary>Easy and medium levels: instant choice without physics (the error is already added).</summary>
        public static BotShot ChooseQuick(TablePhysics table, BotLevel level, System.Random rng)
        {
            var profile = For(level);
            var candidates = Candidates(table);
            var shot = candidates.Count == 0
                ? Fallback(table)
                : candidates[rng.Next(Mathf.Min(profile.TopChoices, candidates.Count))];
            return WithError(shot, level, rng);
        }

        /// <summary>"Hand" error: angle from a normal distribution, power ± a fraction.</summary>
        public static BotShot WithError(BotShot shot, BotLevel level, System.Random rng)
        {
            var profile = For(level);
            shot.Angle += (float)(Gaussian(rng) * profile.AimErrorDegrees) * Mathf.Deg2Rad;
            shot.Power = Mathf.Clamp(shot.Power * (1f + (float)(Gaussian(rng) * profile.PowerError)), 0.08f, 1f);
            return shot;
        }

        // ------------------------------------------------------------------ hard level (physics)

        /// <summary>Score of a test shot result. nextQuality — how good the position is after the shot.</summary>
        public static float ScoreOutcome(ShotOutcome outcome, float nextQuality)
        {
            if (outcome == null) return -100f;
            var t = BotTuning.Current;
            if (outcome.CueBallPocketed) return -t.foulPenalty + outcome.PocketedBalls.Count; // foul: no points, the turn passes
            if (outcome.PocketedBalls.Count > 0)
                return t.potReward * outcome.PocketedBalls.Count + t.positionWeight * nextQuality; // potted — shoot again, position matters
            return -1f * nextQuality; // nothing potted — a good position goes to the opponent
        }

        /// <summary>
        /// Hard bot: play out options in the sandbox in pieces (no more than msPerFrame per frame).
        /// The result (already with a small hand error) goes to done. maxSeconds — the "thinking" limit.
        /// </summary>
        public static IEnumerator ChooseHard(TablePhysics table, ShotSimulator sim, System.Random rng, Action<BotShot> done,
            float maxSeconds = -1f, float msPerFrame = -1f)
        {
            var tune = BotTuning.Current;
            if (maxSeconds <= 0f) maxSeconds = tune.hardMaxSeconds;
            if (msPerFrame <= 0f) msPerFrame = tune.hardMsPerFrame;
            var clock = Stopwatch.StartNew();
            bool OutOfTime() => clock.Elapsed.TotalSeconds > maxSeconds;

            // 1. Options: the best "by eye" shots at several powers, plus straight shots at the nearest balls.
            var plans = new List<BotShot>();
            var steps = tune.hardPowerSteps != null && tune.hardPowerSteps.Length > 0 ? tune.hardPowerSteps : new[] { 1f };
            foreach (var c in Candidates(table, Mathf.Max(0f, tune.minCut - 0.05f)).Take(tune.hardCandidates))
            foreach (float k in steps)
            {
                var s = c;
                s.Power = Mathf.Clamp(c.Power * k, 0.15f, 1f);
                plans.Add(s);
            }

            if (plans.Count < 9) plans.AddRange(DirectShots(table, 4));
            if (plans.Count == 0)
            {
                done(WithError(Fallback(table), BotLevel.Hard, rng));
                yield break;
            }

            // 2. Play out each one.
            var scores = new float[plans.Count];
            for (int i = 0; i < scores.Length; i++) scores[i] = float.MinValue;
            yield return sim.RunBatch(table, plans.Select(p => (p.Angle, p.Power)).ToList(),
                (i, result) => scores[i] = ScoreOutcome(result.Outcome, PositionQuality(sim.Sandbox)),
                msPerFrame, OutOfTime);

            // 3. The best ones — re-check with a shifted aim (reliability), take the average.
            var order = Enumerable.Range(0, plans.Count).Where(i => scores[i] > float.MinValue)
                .OrderByDescending(i => scores[i]).Take(Mathf.Max(1, tune.hardRecheck)).ToList();
            if (order.Count == 0)
            {
                done(WithError(Candidates(table).DefaultIfEmpty(Fallback(table)).First(), BotLevel.Hard, rng));
                yield break;
            }

            var robust = new List<(float angle, float power)>();
            foreach (int i in order)
            {
                robust.Add((plans[i].Angle + tune.hardRecheckDegrees * Mathf.Deg2Rad, plans[i].Power));
                robust.Add((plans[i].Angle - tune.hardRecheckDegrees * Mathf.Deg2Rad, plans[i].Power));
            }

            var extra = new float[robust.Count];
            var got = new bool[robust.Count];
            yield return sim.RunBatch(table, robust, (i, result) =>
            {
                extra[i] = ScoreOutcome(result.Outcome, PositionQuality(sim.Sandbox));
                got[i] = true;
            }, msPerFrame, () => clock.Elapsed.TotalSeconds > maxSeconds + 2f);

            int best = order[0];
            float bestScore = float.MinValue;
            for (int k = 0; k < order.Count; k++)
            {
                int i = order[k];
                float sum = scores[i], n = 1;
                if (got[2 * k]) { sum += extra[2 * k]; n++; }
                if (got[2 * k + 1]) { sum += extra[2 * k + 1]; n++; }
                float avg = sum / n;
                if (avg <= bestScore) continue;
                bestScore = avg;
                best = i;
            }

            var chosen = plans[best];
            chosen.Score = bestScore;
            done(WithError(chosen, BotLevel.Hard, rng));
        }

        /// <summary>Hard choice at once, without spreading over frames (tests).</summary>
        public static BotShot ChooseHardNow(TablePhysics table, ShotSimulator sim, System.Random rng)
        {
            BotShot result = default;
            Drain(ChooseHard(table, sim, rng, s => result = s, maxSeconds: 60f, msPerFrame: float.MaxValue));
            return result;
        }

        /// <summary>Straight shots at the center of the nearest balls at two powers — for when there are no easy pocket shots.</summary>
        private static IEnumerable<BotShot> DirectShots(TablePhysics table, int count)
        {
            var cue = table.CueBall;
            if (cue == null || cue.Pocketed) yield break;
            var cuePos = table.ToTable(cue.transform.position);
            var nearest = table.Balls.Where(b => !b.IsCueBall && !b.Pocketed)
                .OrderBy(b => (table.ToTable(b.transform.position) - cuePos).sqrMagnitude).Take(count);
            foreach (var ball in nearest)
            {
                var d = table.ToTable(ball.transform.position) - cuePos;
                float angle = Mathf.Atan2(d.y, d.x);
                if (!Allowed(table, cuePos, angle)) continue;
                foreach (float power in new[] { 0.4f, 0.7f })
                    yield return new BotShot { Angle = angle, Power = power, TargetBall = ball.Number, Pocket = -1, Score = -2f };
            }
        }

        /// <summary>Run a coroutine fully (with nested coroutines) in one call.</summary>
        private static void Drain(IEnumerator routine)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            while (stack.Count > 0)
            {
                var top = stack.Peek();
                if (!top.MoveNext()) stack.Pop();
                else if (top.Current is IEnumerator nested) stack.Push(nested);
            }
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Does another ball block the path of a ball of radius r along segment a→b.</summary>
        private static bool Blocked(TablePhysics table, Vector2 a, Vector2 b, float r, Ball skip1, Ball skip2)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-8f) return false;
            foreach (var other in table.Balls)
            {
                if (other == skip1 || other == skip2 || other.Pocketed) continue;
                var p = table.ToTable(other.transform.position);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                if (Vector2.Distance(a + ab * t, p) < 2f * r * 0.98f) return true;
            }

            return false;
        }

        private static float SegmentDistance(Vector2 a, Vector2 b, Vector2 p)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 < 1e-8f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return Vector2.Distance(a + ab * t, p);
        }

        private static double Gaussian(System.Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
