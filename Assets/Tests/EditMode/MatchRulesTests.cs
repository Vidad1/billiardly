using NUnit.Framework;
using PocketHex.Core;

namespace PocketHex.Tests
{
    /// <summary>Rules and turn order (block 6).</summary>
    public class MatchRulesTests
    {
        private static readonly GameRules Rules = new GameRules();

        private static (PlayerRoster roster, MatchState state) TwoPlayers()
        {
            var roster = new PlayerRoster(4);
            roster.Add("A");
            roster.Add("B", isBot: true);
            return (roster, new MatchState(roster));
        }

        [Test]
        public void LateDrop_ScoresForLastShooter_TurnStays()
        {
            var (roster, state) = TwoPlayers();
            state.Apply(MatchRules.EvaluateShot(Rules, state.Current.Id, new int[0], false, 15)); // A misses, the ball stops on a lip
            Assert.AreEqual(roster.Players[1], state.Current);
            Assert.IsFalse(state.AwardLate(roster.Players[0].Id, 1), "B's Big Pockets drops it: A scores, the match goes on");
            Assert.AreEqual(1, roster.Players[0].Score);
            Assert.AreEqual(0, roster.Players[1].Score);
            Assert.AreEqual(roster.Players[1], state.Current, "B still shoots");
            roster.Players[0].Score = Rules.TargetScore - 1;
            Assert.IsTrue(state.AwardLate(roster.Players[0].Id, 1), "reaching the target ends the match");
            Assert.IsTrue(state.IsOver);
        }

        [Test]
        public void Pocketing_GivesPointsAndExtraTurn()
        {
            var (roster, state) = TwoPlayers();
            var r = MatchRules.EvaluateShot(Rules, state.Current.Id, new[] { 3, 7 }, false, 13);
            Assert.AreEqual(2, r.PointsGained);
            Assert.IsTrue(r.ExtraTurn);
            Assert.AreEqual(FoulKind.None, r.Foul);
            state.Apply(r);
            Assert.AreEqual(2, roster.Players[0].Score);
            Assert.AreEqual(roster.Players[0], state.Current, "potted — shoots again");
        }

        [Test]
        public void Miss_PassesTurn()
        {
            var (roster, state) = TwoPlayers();
            state.Apply(MatchRules.EvaluateShot(Rules, state.Current.Id, new int[0], false, 15));
            Assert.AreEqual(roster.Players[1], state.Current);
            Assert.AreEqual(2, state.TurnNumber);
        }

        [Test]
        public void CueBallPocketed_IsFoul_NoPoints_Respot()
        {
            var (roster, state) = TwoPlayers();
            roster.Players[0].Score = 0;
            var r = MatchRules.EvaluateShot(Rules, state.Current.Id, new[] { 2 }, true, 14);
            Assert.AreEqual(FoulKind.CueBallPocketed, r.Foul);
            Assert.AreEqual(0, r.PointsGained, "no points for a foul shot");
            Assert.AreEqual(Rules.FoulPenalty, r.Penalty);
            Assert.IsTrue(r.RespotCueBall);
            Assert.IsFalse(r.ExtraTurn);
            state.Apply(r);
            Assert.AreEqual(roster.Players[1], state.Current);
        }

        [Test]
        public void NoContact_IsNotFoul_JustPassesTurn()
        {
            var (roster, state) = TwoPlayers();
            roster.Players[0].Score = 0;
            var r = MatchRules.EvaluateShot(Rules, state.Current.Id, new int[0], false, 15);
            Assert.AreEqual(FoulKind.None, r.Foul);
            Assert.AreEqual(0, r.Penalty);
            Assert.IsFalse(r.ExtraTurn);
            state.Apply(r);
            Assert.AreEqual(roster.Players[1], state.Current);
        }

        [Test]
        public void ReachingTargetScore_EndsMatch()
        {
            var (roster, state) = TwoPlayers();
            Assert.AreEqual(10, Rules.TargetScore, "by default the game is to 10 points");
            state.Apply(MatchRules.EvaluateShot(Rules, state.Current.Id, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 10 }, false, 6));
            Assert.IsFalse(state.IsOver);
            var r = MatchRules.EvaluateShot(Rules, state.Current.Id, new[] { 9 }, false, 5);
            state.Apply(r);
            Assert.IsTrue(r.MatchOver);
            Assert.IsTrue(r.ReachedTarget);
            Assert.IsFalse(r.ExtraTurn);
            Assert.AreEqual("+1 point! 10 reached — victory", r.Describe());
            Assert.IsTrue(state.IsOver);
            Assert.AreEqual(10, roster.Players[0].Score);
            Assert.AreEqual(roster.Players[0], state.Winners[0]);
        }

        [Test]
        public void TargetZero_PlaysUntilAllBalls()
        {
            var rules = new GameRules { TargetScore = 0 };
            var roster = new PlayerRoster(2);
            roster.Add("A");
            roster.Add("B");
            var state = new MatchState(roster, rules);
            roster.Players[0].Score = 20;
            var r = MatchRules.EvaluateShot(rules, state.Current.Id, new[] { 1 }, false, 3);
            state.Apply(r);
            Assert.IsFalse(r.MatchOver);
            Assert.IsTrue(r.ExtraTurn);
        }

        [Test]
        public void Score_NeverNegative()
        {
            var (roster, state) = TwoPlayers();
            state.Apply(MatchRules.EvaluateShot(Rules, state.Current.Id, new int[0], true, 15));
            Assert.AreEqual(0, roster.Players[0].Score);
        }

        [Test]
        public void Penalty_TakesPoints()
        {
            var (roster, state) = TwoPlayers();
            state.Apply(MatchRules.EvaluateShot(Rules, state.Current.Id, new[] { 1, 2, 3 }, false, 12));
            state.Apply(MatchRules.EvaluateShot(Rules, state.Current.Id, new int[0], true, 12));
            Assert.AreEqual(3 - Rules.FoulPenalty, roster.Players[0].Score);
        }

        [Test]
        public void TimeOut_PassesTurnWithoutPenalty()
        {
            var (roster, state) = TwoPlayers();
            roster.Players[0].Score = 0;
            state.Apply(MatchRules.TimeOut(state.Current.Id));
            Assert.AreEqual(0, roster.Players[0].Score);
            Assert.AreEqual(roster.Players[1], state.Current);
        }

        [Test]
        public void LastBall_EndsMatch_WithWinner()
        {
            var (roster, state) = TwoPlayers();
            var r = MatchRules.EvaluateShot(Rules, state.Current.Id, new[] { 8 }, false, 0);
            Assert.IsTrue(r.MatchOver);
            Assert.IsFalse(r.ExtraTurn);
            state.Apply(r);
            Assert.IsTrue(state.IsOver);
            Assert.AreEqual(roster.Players[0], state.Winners[0]);
            Assert.Throws<System.InvalidOperationException>(() => state.Apply(MatchRules.TimeOut(state.Current.Id)));
        }

        [Test]
        public void Turns_RotateThroughFourPlayers()
        {
            var roster = new PlayerRoster(4);
            for (int i = 0; i < 4; i++) roster.Add("P" + i);
            var state = new MatchState(roster);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(roster.Players[i], state.Current);
                state.Apply(MatchRules.EvaluateShot(Rules, state.Current.Id, new int[0], false, 15));
            }

            Assert.AreEqual(roster.Players[0], state.Current, "after the fourth — the first again");
        }

        [Test]
        public void WrongPlayer_Rejected()
        {
            var (roster, state) = TwoPlayers();
            Assert.Throws<System.InvalidOperationException>(() => state.Apply(MatchRules.TimeOut(roster.Players[1].Id)));
        }

        [TestCase(1, "point")]
        [TestCase(2, "points")]
        [TestCase(0, "points")]
        [TestCase(15, "points")]
        public void PointsWord_Plural(int n, string word) => Assert.AreEqual(word, TurnResult.PointsWord(n));

        [Test]
        public void Describe_IsReadable()
        {
            Assert.AreEqual("+1 point! Shoot again", MatchRules.EvaluateShot(Rules, new PlayerId(0), new[] { 1 }, false, 10).Describe());
            StringAssert.StartsWith("Foul: cue ball pocketed", MatchRules.EvaluateShot(Rules, new PlayerId(0), new int[0], true, 10).Describe());
        }
    }
}
