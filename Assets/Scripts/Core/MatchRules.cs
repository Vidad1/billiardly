using System;
using System.Collections.Generic;
using System.Linq;

namespace PocketHex.Core
{
    /// <summary>Причина фола.</summary>
    public enum FoulKind
    {
        None,
        CueBallPocketed, // биток упал в лузу
        TimeOut,         // время хода вышло (без штрафа, ход просто переходит)
    }

    /// <summary>Итог хода по правилам: очки, фол, кто бьёт дальше.</summary>
    public sealed class TurnResult
    {
        public PlayerId Player;
        public int PointsGained;
        public int Penalty;
        public FoulKind Foul;
        public bool ExtraTurn;
        public bool RespotCueBall;
        public bool MatchOver;
        /// <summary>Матч окончен, потому что игрок набрал нужное число очков.</summary>
        public bool ReachedTarget;
        public int TargetScore;
        public int[] Pocketed = Array.Empty<int>();

        /// <summary>Короткое сообщение для игрока.</summary>
        public string Describe()
        {
            switch (Foul)
            {
                case FoulKind.CueBallPocketed: return Penalty > 0 ? $"Фол: биток в лузе  −{Penalty}" : "Фол: биток в лузе";
                case FoulKind.TimeOut: return "Время вышло — ход переходит";
            }

            if (PointsGained <= 0) return "Мимо — ход переходит";
            string points = $"+{PointsGained} {PointsWord(PointsGained)}";
            if (ReachedTarget) return $"{points}! Набрано {TargetScore} — победа";
            return MatchOver ? $"{points}! Все шары забиты" : $"{points}! Ещё удар";
        }

        /// <summary>«очко / очка / очков» по правилам русского языка.</summary>
        public static string PointsWord(int n)
        {
            int n100 = Math.Abs(n) % 100, n10 = n100 % 10;
            if (n100 >= 11 && n100 <= 14) return "очков";
            if (n10 == 1) return "очко";
            if (n10 >= 2 && n10 <= 4) return "очка";
            return "очков";
        }
    }

    /// <summary>
    /// Правила «каждый сам за себя»:
    ///  • любой забитый прицельный шар — очки бьющему, и он бьёт ещё раз;
    ///  • не забил (в том числе не задел ни одного шара) — ход просто переходит, без штрафа;
    ///  • фол — только биток в лузе: штраф, очков за удар нет, ход переходит,
    ///    следующий игрок ставит биток на «дом»;
    ///  • время вышло — ход переходит без штрафа;
    ///  • матч заканчивается, когда кто-то набрал TargetScore очков (по умолчанию 8)
    ///    или забиты все прицельные шары.
    /// </summary>
    public static class MatchRules
    {
        /// <param name="playerScore">Очки бьющего до удара — чтобы понять, набрал ли он TargetScore.</param>
        public static TurnResult EvaluateShot(GameRules rules, PlayerId player, int playerScore,
            IReadOnlyList<int> pocketedObjectBalls, bool cueBallPocketed, int objectBallsLeft)
        {
            var result = new TurnResult
            {
                Player = player,
                Pocketed = pocketedObjectBalls?.ToArray() ?? Array.Empty<int>(),
                MatchOver = objectBallsLeft <= 0,
                TargetScore = rules.TargetScore,
            };

            if (cueBallPocketed)
            {
                result.Foul = FoulKind.CueBallPocketed;
                result.Penalty = rules.FoulPenalty;
                result.RespotCueBall = true;
            }
            else
            {
                result.PointsGained = result.Pocketed.Length * rules.PointsPerBall;
                if (rules.TargetScore > 0 && result.PointsGained > 0 && playerScore + result.PointsGained >= rules.TargetScore)
                {
                    result.ReachedTarget = true;
                    result.MatchOver = true;
                }

                result.ExtraTurn = result.Pocketed.Length > 0 && !result.MatchOver;
            }

            return result;
        }

        public static TurnResult TimeOut(PlayerId player) => new TurnResult { Player = player, Foul = FoulKind.TimeOut };
    }

    /// <summary>Состояние матча: чей ход, очки, история ходов.</summary>
    public sealed class MatchState
    {
        private readonly PlayerRoster _roster;
        private readonly List<TurnResult> _history = new List<TurnResult>();
        private int _current;

        public MatchState(PlayerRoster roster, int firstPlayerIndex = 0)
        {
            _roster = roster ?? throw new ArgumentNullException(nameof(roster));
            if (roster.Count == 0) throw new ArgumentException("Нет игроков", nameof(roster));
            _current = Math.Max(0, Math.Min(firstPlayerIndex, roster.Count - 1));
            foreach (var p in roster.Players) p.Score = 0;
        }

        public PlayerInfo Current => _roster.Players[_current];
        public int CurrentIndex => _current;
        public int TurnNumber { get; private set; } = 1;
        public bool IsOver { get; private set; }
        public IReadOnlyList<TurnResult> History => _history;

        /// <summary>Игроки по очкам (при равенстве — в порядке очереди).</summary>
        public IReadOnlyList<PlayerInfo> Standings =>
            _roster.Players.Select((p, i) => (p, i)).OrderByDescending(t => t.p.Score).ThenBy(t => t.i).Select(t => t.p).ToList();

        /// <summary>Победители (несколько — если ничья по очкам).</summary>
        public IReadOnlyList<PlayerInfo> Winners
        {
            get
            {
                int best = _roster.Players.Max(p => p.Score);
                return _roster.Players.Where(p => p.Score == best).ToList();
            }
        }

        /// <summary>Применить итог хода: очки (не ниже нуля), конец матча, переход хода.</summary>
        public void Apply(TurnResult result)
        {
            if (IsOver) throw new InvalidOperationException("Матч уже окончен");
            if (result.Player != Current.Id) throw new InvalidOperationException("Сейчас ход другого игрока");

            var player = Current;
            player.Score = Math.Max(0, player.Score + result.PointsGained - result.Penalty);
            _history.Add(result);

            if (result.MatchOver)
            {
                IsOver = true;
                return;
            }

            if (!result.ExtraTurn) _current = (_current + 1) % _roster.Count;
            TurnNumber++;
        }
    }
}
