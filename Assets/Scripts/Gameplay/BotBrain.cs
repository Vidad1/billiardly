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
    /// <summary>Удар, выбранный ботом.</summary>
    public struct BotShot
    {
        public float Angle;
        public float Power;
        public int TargetBall;
        public int Pocket;

        /// <summary>Оценка удара (чем больше, тем лучше). Для простых уровней — «на глаз», для сложного — по физике.</summary>
        public float Score;

        public override string ToString() =>
            $"шар #{TargetBall} → луза {Pocket}, угол {Angle * Mathf.Rad2Deg:0.0}°, сила {Power:0.00}, оценка {Score:0.00}";
    }

    /// <summary>
    /// Мозг бота. Три уровня:
    ///  • Easy — удар «через призрачный шар», но берёт случайный из трёх удобных и заметно ошибается;
    ///  • Medium — самый удобный удар «на глаз», небольшая ошибка;
    ///  • Hard — проигрывает до ~30 вариантов на копии стола (ShotSimulator): сколько шаров упадёт,
    ///    не уйдёт ли биток в лузу, где он остановится и будет ли оттуда следующий удар.
    ///    Лучшие варианты проверяет ещё раз со сдвигом прицела — выбирает надёжный, а не «везучий».
    /// </summary>
    public static class BotBrain
    {
        private struct Profile
        {
            public float AimErrorDegrees;
            public float PowerError; // доля от силы
            public int TopChoices;   // из скольких лучших выбирать случайно
        }

        // числа уровней — из баланса бота (Resources/Balance/BotBalance, по умолчанию как раньше)
        private static Profile For(BotLevel level)
        {
            var t = BotTuning.Current;
            var l = level switch { BotLevel.Easy => t.easy, BotLevel.Hard => t.hard, _ => t.medium };
            return new Profile { AimErrorDegrees = l.aimErrorDegrees, PowerError = l.powerError, TopChoices = Mathf.Max(1, l.topChoices) };
        }

        // ------------------------------------------------------------------ удары «на глаз»

        /// <summary>
        /// Все удары в лузу «через призрачный шар»: точку, куда должен прийти биток, чтобы прицельный шар
        /// покатился в лузу. Без помех на пути, срез не больше ~75°. Отсортированы от лучшего.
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
                    // шар должен пройти между губками лузы, не задев их
                    if (SegmentDistance(b, target, mouths[p].JawA) < r * 1.05f ||
                        SegmentDistance(b, target, mouths[p].JawB) < r * 1.05f) continue;
                    var toPocket = target - b;
                    float distBP = toPocket.magnitude;
                    if (distBP < 1e-4f) continue;
                    var dirBP = toPocket / distBP;
                    var ghost = b - dirBP * (2f * r);
                    var toGhost = ghost - cuePos;
                    float distCG = toGhost.magnitude;
                    if (distCG < 1e-3f) continue;
                    var dirCG = toGhost / distCG;

                    float cut = Vector2.Dot(dirCG, dirBP); // 1 — прямой удар, 0 — срез 90°
                    if (cut < minCut) continue;
                    if (Blocked(table, cuePos, ghost, r, cue, ball) || Blocked(table, b, target, r, cue, ball)) continue;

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

        /// <summary>Насколько удобна позиция для следующего удара: оценка лучшего удара (−1.5 — ударов нет).</summary>
        public static float PositionQuality(TablePhysics table)
        {
            var c = Candidates(table);
            return c.Count > 0 ? c[0].Score : -1.5f;
        }

        /// <summary>Нет удобного удара — бьём по ближайшему шару средне.</summary>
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
                if (d.magnitude >= nearest) continue;
                nearest = d.magnitude;
                best.Angle = Mathf.Atan2(d.y, d.x);
                best.TargetBall = ball.Number;
            }

            return best;
        }

        /// <summary>Лёгкий и средний уровень: мгновенный выбор без физики (ошибка уже добавлена).</summary>
        public static BotShot ChooseQuick(TablePhysics table, BotLevel level, System.Random rng)
        {
            var profile = For(level);
            var candidates = Candidates(table);
            var shot = candidates.Count == 0
                ? Fallback(table)
                : candidates[rng.Next(Mathf.Min(profile.TopChoices, candidates.Count))];
            return WithError(shot, level, rng);
        }

        /// <summary>Ошибка «руки»: угол по нормальному закону, сила ± доля.</summary>
        public static BotShot WithError(BotShot shot, BotLevel level, System.Random rng)
        {
            var profile = For(level);
            shot.Angle += (float)(Gaussian(rng) * profile.AimErrorDegrees) * Mathf.Deg2Rad;
            shot.Power = Mathf.Clamp(shot.Power * (1f + (float)(Gaussian(rng) * profile.PowerError)), 0.08f, 1f);
            return shot;
        }

        // ------------------------------------------------------------------ сложный уровень (физика)

        /// <summary>Оценка результата пробного удара. nextQuality — удобство позиции после удара.</summary>
        public static float ScoreOutcome(ShotOutcome outcome, float nextQuality)
        {
            if (outcome == null) return -100f;
            var t = BotTuning.Current;
            if (outcome.CueBallPocketed) return -t.foulPenalty + outcome.PocketedBalls.Count; // фол: очки не идут, ход уходит
            if (outcome.PocketedBalls.Count > 0)
                return t.potReward * outcome.PocketedBalls.Count + t.positionWeight * nextQuality; // забил — бью ещё, важна позиция
            return -1f * nextQuality; // не забил — удобная позиция достанется сопернику
        }

        /// <summary>
        /// Сложный бот: проиграть варианты в песочнице по кусочкам (не больше msPerFrame за кадр).
        /// Результат (уже с небольшой ошибкой руки) отдаётся в done. maxSeconds — предел «раздумий».
        /// </summary>
        public static IEnumerator ChooseHard(TablePhysics table, ShotSimulator sim, System.Random rng, Action<BotShot> done,
            float maxSeconds = -1f, float msPerFrame = -1f)
        {
            var tune = BotTuning.Current;
            if (maxSeconds <= 0f) maxSeconds = tune.hardMaxSeconds;
            if (msPerFrame <= 0f) msPerFrame = tune.hardMsPerFrame;
            var clock = Stopwatch.StartNew();
            bool OutOfTime() => clock.Elapsed.TotalSeconds > maxSeconds;

            // 1. Варианты: лучшие удары «на глаз» с тремя силами, плюс прямые удары по ближайшим шарам.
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

            // 2. Проиграть каждый.
            var scores = new float[plans.Count];
            for (int i = 0; i < scores.Length; i++) scores[i] = float.MinValue;
            yield return sim.RunBatch(table, plans.Select(p => (p.Angle, p.Power)).ToList(),
                (i, result) => scores[i] = ScoreOutcome(result.Outcome, PositionQuality(sim.Sandbox)),
                msPerFrame, OutOfTime);

            // 3. Три лучших — проверить со сдвигом прицела ±0.6° (надёжность), взять среднее.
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

        /// <summary>Сложный выбор сразу, без раскладки по кадрам (тесты).</summary>
        public static BotShot ChooseHardNow(TablePhysics table, ShotSimulator sim, System.Random rng)
        {
            BotShot result = default;
            Drain(ChooseHard(table, sim, rng, s => result = s, maxSeconds: 60f, msPerFrame: float.MaxValue));
            return result;
        }

        /// <summary>Прямые удары в центр ближайших шаров двумя силами — на случай, когда удобных ударов в лузу нет.</summary>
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
                foreach (float power in new[] { 0.4f, 0.7f })
                    yield return new BotShot { Angle = angle, Power = power, TargetBall = ball.Number, Pocket = -1, Score = -2f };
            }
        }

        /// <summary>Выполнить корутину целиком (с вложенными корутинами) за один вызов.</summary>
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

        // ------------------------------------------------------------------ служебное

        /// <summary>Мешает ли другой шар пути шара радиуса r по отрезку a→b.</summary>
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
