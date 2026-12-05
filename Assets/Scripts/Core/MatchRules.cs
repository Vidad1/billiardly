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
                    if (PointsGained > 0) return Loc.F("+{0} {1}! Safety Net saved the cue ball", PointsGained, PointsWord(PointsGained));
                    if (MatchOver) return Loc.T("Cue ball pocketed — Safety Net!");
                    return ExtraTurn ? Loc.T("Cue ball pocketed — Safety Net: no penalty, shoot again") : Loc.T("Cue ball pocketed — Safety Net: no penalty, next player");
                case FoulKind.CueBallPocketed:
                    return Penalty > 0 ? Loc.F("Foul: cue ball pocketed  −{0}", Penalty) : Loc.T("Foul: cue ball pocketed");
                case FoulKind.TimeOut: return Loc.T("Time's up — next player");
            }

            if (Skipped) return Loc.T("Turn skipped!");

            if (PointsGained <= 0) return Loc.T("Miss — next player");
            string points = $"+{PointsGained} {PointsWord(PointsGained)}";
            if (PointsMultiplier > 1) points += $" (x{PointsMultiplier})";
            if (ReachedTarget) return Loc.F("{0}! {1} reached — victory", points, TargetScore);
            return MatchOver ? Loc.F("{0}! All balls pocketed", points) : Loc.F("{0}! Shoot again", points);
        }

        /// <summary>«point / points».</summary>
        public static string PointsWord(int n) => Loc.Plural(n, "point", "points");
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
        /// <param name="touchedBall">The cue ball hit an object ball (matters only for Safety Net).</param>
        public static TurnResult EvaluateShot(GameRules rules, PlayerId player,
            IReadOnlyList<int> pocketedObjectBalls, bool cueBallPocketed, int objectBallsLeft, ShotModifiers mods = null,
            bool touchedBall = false)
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
                // Safety Net: the cue ball in a pocket costs no point and potted balls count. If the cue ball touched an
                // object ball (or a ball was potted) the shooter goes on; straight into a pocket without touching any ball
                // the turn passes (only the penalty is saved). The cue ball itself never scores.
                result.Foul = FoulKind.CueBallPocketed;
                result.Shielded = true;
                result.RespotCueBall = true;
                result.PointsMultiplier = Math.Max(1, mods.PointsMultiplier);
                result.PointsGained = result.Pocketed.Length * rules.PointsPerBall * result.PointsMultiplier;
                result.ExtraTurn = (touchedBall || result.Pocketed.Length > 0) && !result.MatchOver;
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

    /// <summary>
    /// Turn order, decided once at the start of the match from the shared seed (online — the same for everyone):
    /// everyone for themselves — a random order; teams — the teams alternate (A, B, A, B), the order inside a team and
    /// the starting team are random.
    /// </summary>
    public static class TurnOrder
    {
        public static List<int> Make(PlayerRoster roster, int seed)
        {
            var rng = new Random(unchecked(seed * 31 + 17));
            var all = Enumerable.Range(0, roster.Count).ToList();
            if (!roster.TeamMode) return Shuffle(all, rng);
            var a = Shuffle(all.Where(i => roster.Players[i].Team == 0).ToList(), rng);
            var b = Shuffle(all.Where(i => roster.Players[i].Team == 1).ToList(), rng);
            if (rng.Next(2) == 1) (a, b) = (b, a);
            var order = new List<int>();
            for (int k = 0; k < Math.Max(a.Count, b.Count); k++)
            {
                if (k < a.Count) order.Add(a[k]);
                if (k < b.Count) order.Add(b[k]);
            }

            return order;
        }

        private static List<int> Shuffle(List<int> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }

            return list;
        }
    }

    /// <summary>Match state: whose turn, points (per player and, in team mode, per team), turn history.</summary>
    public sealed class MatchState
    {
        private readonly PlayerRoster _roster;
        private readonly GameRules _rules;
        private readonly List<TurnResult> _history = new List<TurnResult>();
        private readonly List<int> _order;
        private int _pos;

        /// <param name="order">Turn order — roster indices (TurnOrder.Make); null — the roster order from firstPlayerIndex.</param>
        public MatchState(PlayerRoster roster, GameRules rules = null, int firstPlayerIndex = 0, IReadOnlyList<int> order = null)
        {
            _roster = roster ?? throw new ArgumentNullException(nameof(roster));
            if (roster.Count == 0) throw new ArgumentException("No players", nameof(roster));
            _rules = rules ?? new GameRules();
            if (order != null && order.Count == roster.Count && order.Distinct().Count() == roster.Count) _order = order.ToList();
            else
            {
                int first = Math.Max(0, Math.Min(firstPlayerIndex, roster.Count - 1));
                _order = Enumerable.Range(0, roster.Count).Select(i => (first + i) % roster.Count).ToList();
            }

            foreach (var p in roster.Players) p.Score = 0;
        }

        public PlayerInfo Current => _roster.Players[_order[_pos]];
        public int CurrentIndex => _order[_pos];
        public int TurnNumber { get; private set; } = 1;

        /// <summary>Players in turn order.</summary>
        public IReadOnlyList<PlayerInfo> Order => _order.Select(i => _roster.Players[i]).ToList();

        /// <summary>Round number: grows when the order comes back to the first player (a card draft comes before a round).</summary>
        public int RoundNumber { get; private set; } = 1;
        public bool IsOver { get; private set; }
        public IReadOnlyList<TurnResult> History => _history;

        public bool TeamMode => _roster.TeamMode;

        /// <summary>A team's points: the sum of its players' points.</summary>
        public int TeamScore(int team) => _roster.Players.Where(p => p.Team == team).Sum(p => p.Score);

        /// <summary>What counts toward the target for this player: their own points, or their team's.</summary>
        public int ScoreFor(PlayerInfo p) => TeamMode && p.Team >= 0 ? TeamScore(p.Team) : p.Score;

        /// <summary>Players by points (on a tie — in turn order); in team mode — the leading team first.</summary>
        public IReadOnlyList<PlayerInfo> Standings =>
            _roster.Players.Select(p => (p, i: _order.IndexOf(_roster.Players.ToList().IndexOf(p))))
                .OrderByDescending(t => ScoreFor(t.p)).ThenBy(t => t.p.Team).ThenByDescending(t => t.p.Score).ThenBy(t => t.i)
                .Select(t => t.p).ToList();

        /// <summary>Winners (several on a tie; in team mode — the whole team). Players who left can't win if someone else stayed.</summary>
        public IReadOnlyList<PlayerInfo> Winners
        {
            get
            {
                if (TeamMode)
                {
                    int a = TeamScore(0), b = TeamScore(1);
                    return _roster.Players.Where(p => a == b || p.Team == (a > b ? 0 : 1)).ToList();
                }

                var stayed = _roster.Players.Where(p => !p.Left).ToList();
                if (stayed.Count == 0) stayed = _roster.Players.ToList();
                int best = stayed.Max(p => p.Score);
                return stayed.Where(p => p.Score == best).ToList();
            }
        }

        /// <summary>End the match early (online, only one player is left at the table).</summary>
        public void End() => IsOver = true;

        /// <summary>
        /// A ball that dropped between shots (it stopped on a pocket's lip and the next player's Big Pockets let it fall):
        /// its points go to the player whose shot left it there; whose turn it is doesn't change. Returns true when that
        /// reaches the target score (the match is over).
        /// </summary>
        public bool AwardLate(PlayerId player, int points)
        {
            if (IsOver || points <= 0) return false;
            var p = _roster.Players.FirstOrDefault(x => x.Id == player);
            if (p == null) return false;
            p.Score += points;
            if (_rules.TargetScore > 0 && ScoreFor(p) >= _rules.TargetScore) IsOver = true;
            return IsOver;
        }

        /// <summary>Apply a turn result: points (not below zero), match end, next turn.</summary>
        public void Apply(TurnResult result)
        {
            if (IsOver) throw new InvalidOperationException("The match is already over");
            if (result.Player != Current.Id) throw new InvalidOperationException("It is another player's turn");

            var player = Current;
            player.Score = Math.Max(0, player.Score + result.PointsGained - result.Penalty);
            _history.Add(result);

            result.TargetScore = _rules.TargetScore;
            if (_rules.TargetScore > 0 && result.PointsGained > 0 && ScoreFor(player) >= _rules.TargetScore)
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
                _pos = (_pos + 1) % _order.Count;
                if (_pos == 0) RoundNumber++;
            }

            TurnNumber++;
        }
    }
}
