using System.Collections.Generic;

namespace PocketHex.Simulation
{
    public enum ShotEventType
    {
        BallBall,
        Cushion,
        Pocketed,
    }

    /// <summary>Событие удара: для правил (первое касание, забитые шары), звуков и эффектов.</summary>
    public readonly struct ShotEvent
    {
        public readonly ShotEventType Type;
        public readonly float Time;
        public readonly int BallA;
        public readonly int BallB;
        public readonly int Pocket;
        public readonly float ImpactSpeed;

        public ShotEvent(ShotEventType type, float time, int ballA, int ballB = -1, int pocket = -1, float impactSpeed = 0f)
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
            ShotEventType.BallBall => $"{Time:0.000}s шар {BallA} ↔ шар {BallB} ({ImpactSpeed:0.00} м/с)",
            ShotEventType.Cushion => $"{Time:0.000}s шар {BallA} → борт ({ImpactSpeed:0.00} м/с)",
            _ => $"{Time:0.000}s шар {BallA} в лузе {Pocket}",
        };
    }

    /// <summary>Итог удара — то, что нужно правилам.</summary>
    public sealed class ShotOutcome
    {
        /// <summary>Первый шар, которого коснулся биток (−1 — ни одного: фол).</summary>
        public int FirstContactBall = -1;

        public readonly List<int> PocketedBalls = new List<int>();
        public bool CueBallPocketed;
        public int CushionHits;
        public float Duration;
        public bool TimedOut;

        public static ShotOutcome FromEvents(IEnumerable<ShotEvent> events, float duration, bool timedOut)
        {
            var outcome = new ShotOutcome { Duration = duration, TimedOut = timedOut };
            foreach (var e in events)
            {
                switch (e.Type)
                {
                    case ShotEventType.BallBall when outcome.FirstContactBall < 0:
                        if (e.BallA == 0) outcome.FirstContactBall = e.BallB;
                        else if (e.BallB == 0) outcome.FirstContactBall = e.BallA;
                        break;
                    case ShotEventType.Cushion:
                        outcome.CushionHits++;
                        break;
                    case ShotEventType.Pocketed:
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
