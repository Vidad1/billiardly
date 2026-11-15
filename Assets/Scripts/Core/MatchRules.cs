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
        /// <summary>Матч окончен, потому что игрок набрал нужное число очков (ставит MatchState.Apply).</summary>
        public bool ReachedTarget;
        public int TargetScore;

        /// <summary>Ход пропущен (карта Skip Turn).</summary>
        public bool Skipped;

        /// <summary>Фол без штрафа (карта Safety Net).</summary>
        public bool Shielded;

        /// <summary>Очки удвоены картой.</summary>
        public int PointsMultiplier = 1;
        public int[] Pocketed = Array.Empty<int>();

        /// <summary>Короткое сообщение для игрока.</summary>
        public string Describe()
        {
            switch (Foul)
            {
                case FoulKind.CueBallPocketed when Shielded:
                    if (PointsGained > 0) return $"+{PointsGained} {PointsWord(PointsGained)}! Safety Net saved the cue ball";
                    return MatchOver ? "Cue ball pocketed — Safety Net!" : "Cue ball pocketed — Safety Net! Shoot again";
                case FoulKind.CueBallPocketed:
                    return Penalty > 0 ? $"Foul: cue ball pocketed  −{Penalty}" : "Foul: cue ball pocketed";
                case FoulKind.TimeOut: return "Time's up — next player";
            }

            if (Skipped) return "Turn skipped!";

            if (PointsGained <= 0) return "Miss — next player";
            string points = $"+{PointsGained} {PointsWord(PointsGained)}";
            if (PointsMultiplier > 1) points += $" (x{PointsMultiplier})";
            if (ReachedTarget) return $"{points}! {TargetScore} reached — victory";
            return MatchOver ? $"{points}! All balls pocketed" : $"{points}! Shoot again";
        }

        /// <summary>«point / points».</summary>
        public static string PointsWord(int n) => Math.Abs(n) == 1 ? "point" : "points";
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
        /// <param name="mods">Эффекты карт на этот ход (удвоение очков, страховка от фола).</param>
        public static TurnResult EvaluateShot(GameRules rules, PlayerId player,
            IReadOnlyList<int> pocketedObjectBalls, bool cueBallPocketed, int objectBallsLeft, ShotModifiers mods = null)
        {
            mods ??= ShotModifiers.None;
            var result = new TurnResult
            {
                Player = player,
                Pocketed = pocketedObjectBalls?.ToArray() ?? Array.Empty<int>(),
                MatchOver = objectBallsLeft <= 0,
                TargetScore = rules.TargetScore,
            };

            if (cueBallPocketed && mods.FoulShield)
            {
                // Safety Net: биток в лузе — не фол: без штрафа, забитые шары засчитываются, ход не переходит
                result.Foul = FoulKind.CueBallPocketed;
                result.Shielded = true;
                result.RespotCueBall = true;
                result.PointsMultiplier = Math.Max(1, mods.PointsMultiplier);
                result.PointsGained = result.Pocketed.Length * rules.PointsPerBall * result.PointsMultiplier;
                result.ExtraTurn = !result.MatchOver;
            }
            else if (cueBallPocketed)
            {
                result.Foul = FoulKind.CueBallPocketed;
                result.Penalty = rules.FoulPenalty;
                result.RespotCueBall = true;
            }
            else
            {
                result.PointsMultiplier = Math.Max(1, mods.PointsMultiplier);
                result.PointsGained = result.Pocketed.Length * rules.PointsPerBall * result.PointsMultiplier;
                result.ExtraTurn = result.Pocketed.Length > 0 && !result.MatchOver;
            }

            return result;
        }

        public static TurnResult TimeOut(PlayerId player) => new TurnResult { Player = player, Foul = FoulKind.TimeOut };

        /// <summary>Ход пропущен картой Skip Turn — без штрафа, ход переходит.</summary>
        public static TurnResult SkipTurn(PlayerId player) => new TurnResult { Player = player, Skipped = true };
    }

    /// <summary>Состояние матча: чей ход, очки, история ходов.</summary>
    public sealed class MatchState
    {
        private readonly PlayerRoster _roster;
        private readonly GameRules _rules;
        private readonly List<TurnResult> _history = new List<TurnResult>();
        private readonly int _first;
        private int _current;

        public MatchState(PlayerRoster roster, GameRules rules = null, int firstPlayerIndex = 0)
        {
            _roster = roster ?? throw new ArgumentNullException(nameof(roster));
            if (roster.Count == 0) throw new ArgumentException("Нет игроков", nameof(roster));
            _rules = rules ?? new GameRules();
            _current = _first = Math.Max(0, Math.Min(firstPlayerIndex, roster.Count - 1));
            foreach (var p in roster.Players) p.Score = 0;
        }

        public PlayerInfo Current => _roster.Players[_current];
        public int CurrentIndex => _current;
        public int TurnNumber { get; private set; } = 1;

        /// <summary>Номер круга: растёт, когда очередь возвращается к первому игроку (перед кругом — выбор карт).</summary>
        public int RoundNumber { get; private set; } = 1;
        public bool IsOver { get; private set; }
        public IReadOnlyList<TurnResult> History => _history;

        /// <summary>Игроки по очкам (при равенстве — в порядке очереди).</summary>
        public IReadOnlyList<PlayerInfo> Standings =>
            _roster.Players.Select((p, i) => (p, i)).OrderByDescending(t => t.p.Score).ThenBy(t => t.i).Select(t => t.p).ToList();

        /// <summary>Победители (несколько — если ничья по очкам). Вышедшие из матча не побеждают, если остался кто-то ещё.</summary>
        public IReadOnlyList<PlayerInfo> Winners
        {
            get
            {
                var stayed = _roster.Players.Where(p => !p.Left).ToList();
                if (stayed.Count == 0) stayed = _roster.Players.ToList();
                int best = stayed.Max(p => p.Score);
                return stayed.Where(p => p.Score == best).ToList();
            }
        }

        /// <summary>Закончить матч досрочно (в сети за столом остался один игрок).</summary>
        public void End() => IsOver = true;

        /// <summary>Применить итог хода: очки (не ниже нуля), конец матча, переход хода.</summary>
        public void Apply(TurnResult result)
        {
            if (IsOver) throw new InvalidOperationException("Матч уже окончен");
            if (result.Player != Current.Id) throw new InvalidOperationException("Сейчас ход другого игрока");

            var player = Current;
            player.Score = Math.Max(0, player.Score + result.PointsGained - result.Penalty);
            _history.Add(result);

            result.TargetScore = _rules.TargetScore;
            if (_rules.TargetScore > 0 && result.PointsGained > 0 && player.Score >= _rules.TargetScore)
            {
                result.ReachedTarget = true;
                result.MatchOver = true;
                result.ExtraTurn = false;
            }

            if (result.MatchOver)
            {
                IsOver = true;
                return;
            }

            if (!result.ExtraTurn)
            {
                _current = (_current + 1) % _roster.Count;
                if (_current == _first) RoundNumber++;
            }

            TurnNumber++;
        }
    }
}
