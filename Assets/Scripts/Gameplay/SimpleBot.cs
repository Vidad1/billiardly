using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Простой бот (до блока «Бот»): ищет удар «через призрачный шар» — точку, куда должен прийти биток,
    /// чтобы прицельный шар покатился в лузу. Выбирает самый удобный (малый срез, короткий путь, без помех),
    /// добавляет небольшую ошибку прицела. Если удобного удара нет — просто бьёт по ближайшему шару.
    /// </summary>
    public static class SimpleBot
    {
        public struct Shot
        {
            public float Angle;
            public float Power;
            public int TargetBall;
            public int Pocket;
        }

        public static Shot Choose(TablePhysics table, System.Random rng, float aimErrorDegrees = 1.2f)
        {
            var cue = table.CueBall;
            var cuePos = table.ToTable(cue.transform.position);
            float r = table.Table.ballRadius;
            var pockets = TableColliders.PocketCenters(table.Table);

            Shot best = default;
            float bestScore = float.MinValue;
            bool found = false;

            foreach (var ball in table.Balls)
            {
                if (ball.IsCueBall || ball.Pocketed) continue;
                var b = table.ToTable(ball.transform.position);
                for (int p = 0; p < pockets.Length; p++)
                {
                    var toPocket = pockets[p] - b;
                    float distBP = toPocket.magnitude;
                    var dirBP = toPocket / distBP;
                    var ghost = b - dirBP * (2f * r);
                    var toGhost = ghost - cuePos;
                    float distCG = toGhost.magnitude;
                    if (distCG < 1e-3f) continue;
                    var dirCG = toGhost / distCG;

                    float cut = Vector2.Dot(dirCG, dirBP); // 1 — прямой удар, 0 — срез 90°
                    if (cut < 0.3f) continue;
                    if (Blocked(table, cuePos, ghost, r, cue, ball) || Blocked(table, b, pockets[p], r, cue, ball)) continue;

                    float score = cut * 2.2f - (distCG + distBP) * 0.35f;
                    if (score <= bestScore) continue;
                    bestScore = score;
                    found = true;
                    float power = Mathf.Clamp(0.22f + (distCG + distBP / Mathf.Max(cut, 0.4f)) * 0.2f, 0.22f, 0.85f);
                    best = new Shot { Angle = Mathf.Atan2(dirCG.y, dirCG.x), Power = power, TargetBall = ball.Number, Pocket = p };
                }
            }

            if (!found)
            {
                // Нет удобного удара в лузу — бьём по ближайшему шару средне.
                float nearest = float.MaxValue;
                foreach (var ball in table.Balls)
                {
                    if (ball.IsCueBall || ball.Pocketed) continue;
                    var d = table.ToTable(ball.transform.position) - cuePos;
                    if (d.magnitude >= nearest) continue;
                    nearest = d.magnitude;
                    best = new Shot { Angle = Mathf.Atan2(d.y, d.x), Power = 0.5f, TargetBall = ball.Number, Pocket = -1 };
                }
            }

            float error = (float)(Gaussian(rng) * aimErrorDegrees) * Mathf.Deg2Rad;
            best.Angle += error;
            return best;
        }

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

        private static double Gaussian(System.Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Cos(2.0 * System.Math.PI * u2);
        }
    }
}
