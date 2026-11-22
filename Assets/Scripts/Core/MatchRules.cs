using System;
using System.Collections.Generic;
using System.Linq;

namespace PocketHex.Core
{
    /// <summary>Foul reason.</summary>
    public enum FoulKind
    {
        None,
        CueBallPocketed, // the cue ball fell into a pocket
        TimeOut,         // the turn time ran out (no penalty, the turn just passes)
    }

    /// <summary>Turn result by the rules: points, foul, who shoots next.</summary>
    public sealed class TurnResult
    {
        public PlayerId Player;
        public int PointsGained;
        public int Penalty;
        public FoulKind Foul;
        public bool ExtraTurn;
        public bool RespotCueBall;
        public bool MatchOver;
        /// <summary>The match is over because a player reached the target score (set by MatchState.Apply).</summary>
        public bool ReachedTarget;
        public int TargetScore;

        /// <summary>The turn was skipped (Skip Turn card).</summary>
        public bool Skipped;

        /// <summary>A foul without a penalty (Safety Net card).</summary>
        public bool Shielded;

        /// <summary>Points multiplied by a card.</summary>
        public int PointsMultiplier = 1;
        public int[] Pocketed = Array.Empty<int>();

        /// <summary>A short message for the player.</summary>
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
    /// "Every player for themselves" rules:
    ///  • any potted object ball — points to the shooter, and they shoot again;
    ///  • nothing potted (including not touching any ball) — the turn just passes, no penalty;
    ///  • a foul is only the cue ball in a pocket: penalty, no points for the shot, the turn passes,
    ///    the next player places the cue ball on the head spot;
    ///  • time ran out — the turn passes without a penalty;
    ///  • the match ends when someone reaches TargetScore points (10 by default)
    ///    or all object balls are potted.
    /// </summary>
    public static class MatchRules
    {
        /// <param name="mods">Card effects for this turn (double points, foul protection).</param>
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
                // Safety Net: the cue ball in a pocket is not a foul: no penalty, potted balls count, the turn doesn't pass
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

        /// <summary>Turn skipped by the Skip Turn card — no penalty, the turn passes.</summary>
        public static TurnResult SkipTurn(PlayerId player) => new TurnResult { Player = player, Skipped = true };
    }

    /// <summary>Match state: whose turn, points, turn history.</summary>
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
            if (roster.Count == 0) throw new ArgumentException("No players", nameof(roster));
            _rules = rules ?? new GameRules();
            _current = _first = Math.Max(0, Math.Min(firstPlayerIndex, roster.Count - 1));
            foreach (var p in roster.Players) p.Score = 0;
        }

        public PlayerInfo Current => _roster.Players[_current];
        public int CurrentIndex => _current;
        public int TurnNumber { get; private set; } = 1;

        /// <summary>Round number: grows when the order comes back to the first player (a card draft comes before a round).</summary>
        public int RoundNumber { get; private set; } = 1;
        public bool IsOver { get; private set; }
        public IReadOnlyList<TurnResult> History => _history;

        /// <summary>Players by points (on a tie — in turn order).</summary>
        public IReadOnlyList<PlayerInfo> Standings =>
            _roster.Players.Select((p, i) => (p, i)).OrderByDescending(t => t.p.Score).ThenBy(t => t.i).Select(t => t.p).ToList();

        /// <summary>Winners (several on a tie). Players who left can't win if someone else stayed.</summary>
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

        /// <summary>End the match early (online, only one player is left at the table).</summary>
        public void End() => IsOver = true;

        /// <summary>Apply a turn result: points (not below zero), match end, next turn.</summary>
        public void Apply(TurnResult result)
        {
            if (IsOver) throw new InvalidOperationException("The match is already over");
            if (result.Player != Current.Id) throw new InvalidOperationException("It is another player's turn");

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
