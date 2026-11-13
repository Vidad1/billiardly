using System.Collections.Generic;

namespace PocketHex.Core.Physics
{
    public enum SimEventType
    {
        BallBall,
        BallCushion,
        Pocketed,
    }

    /// <summary>Событие симуляции: для правил (первое касание, забитые шары), звуков и эффектов.</summary>
    public readonly struct SimEvent
    {
        public readonly SimEventType Type;
        public readonly double Time;
        public readonly int BallA;

        /// <summary>Второй шар (для BallBall), иначе −1.</summary>
        public readonly int BallB;

        /// <summary>Номер лузы (для Pocketed), иначе −1.</summary>
        public readonly int Pocket;

        /// <summary>Скорость сближения при ударе (для громкости звука).</summary>
        public readonly double ImpactSpeed;

        public SimEvent(SimEventType type, double time, int ballA, int ballB = -1, int pocket = -1, double impactSpeed = 0)
        {
            Type = type;
            Time = time;
            BallA = ballA;
            BallB = ballB;
            Pocket = pocket;
            ImpactSpeed = impactSpeed;
        }

        public override string ToString() => Type switch
        {
            SimEventType.BallBall => $"{Time:0.000}s шар {BallA} ↔ шар {BallB} ({ImpactSpeed:0.00} м/с)",
            SimEventType.BallCushion => $"{Time:0.000}s шар {BallA} → борт ({ImpactSpeed:0.00} м/с)",
            _ => $"{Time:0.000}s шар {BallA} в лузе {Pocket}",
        };
    }

    /// <summary>Итог удара — то, что нужно правилам игры.</summary>
    public sealed class ShotOutcome
    {
        /// <summary>Первый шар, которого коснулся биток (−1 — ни одного: фол).</summary>
        public int FirstContactBall = -1;

        public readonly List<int> PocketedBalls = new List<int>();
        public bool CueBallPocketed;
        public int CushionHits;
        public double Duration;

        /// <summary>Симуляция остановлена по пределу времени (не должно случаться в норме).</summary>
        public bool TimedOut;

        public static ShotOutcome FromEvents(IEnumerable<SimEvent> events, double duration, bool timedOut)
        {
            var outcome = new ShotOutcome { Duration = duration, TimedOut = timedOut };
            foreach (var e in events)
            {
                switch (e.Type)
                {
                    case SimEventType.BallBall when outcome.FirstContactBall < 0:
                        if (e.BallA == 0) outcome.FirstContactBall = e.BallB;
                        else if (e.BallB == 0) outcome.FirstContactBall = e.BallA;
                        break;
                    case SimEventType.BallCushion:
                        outcome.CushionHits++;
                        break;
                    case SimEventType.Pocketed:
                        if (e.BallA == 0) outcome.CueBallPocketed = true;
                        else outcome.PocketedBalls.Add(e.BallA);
                        break;
                }
            }

            return outcome;
        }

        public override string ToString() =>
            $"первое касание: {(FirstContactBall < 0 ? "нет" : "#" + FirstContactBall)}, " +
            $"забиты: [{string.Join(", ", PocketedBalls)}]{(CueBallPocketed ? ", биток в лузе" : "")}, " +
            $"бортов: {CushionHits}, {Duration:0.0} с";
    }
}
