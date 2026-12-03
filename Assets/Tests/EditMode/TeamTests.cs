using System.Linq;
using NUnit.Framework;
using PocketHex.Core;

namespace PocketHex.Tests
{
    /// <summary>Block 17: random turn order, team mode (2 vs 2), team points and winners, the online lobby's teams.</summary>
    public class TeamTests
    {
        private static PlayerRoster Four(bool teams)
        {
            var roster = new PlayerRoster();
            for (int i = 0; i < 4; i++) roster.Add($"P{i}");
            if (teams)
            {
                roster.Players[0].Team = 0; roster.Players[1].Team = 1;
                roster.Players[2].Team = 0; roster.Players[3].Team = 1;
            }

            return roster;
        }

        [Test]
        public void TurnOrder_SameSeedSameOrder_AndItVaries()
        {
            var roster = Four(false);
            CollectionAssert.AreEqual(TurnOrder.Make(roster, 5), TurnOrder.Make(roster, 5), "online everyone gets the same order");
            var orders = Enumerable.Range(0, 30).Select(s => string.Join(",", TurnOrder.Make(roster, s))).Distinct().Count();
            Assert.Greater(orders, 5, "the order is random");
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, TurnOrder.Make(roster, 9), "everyone is in it once");
        }

        [Test]
        public void TurnOrder_TeamsAlternate()
        {
            var roster = Four(true);
            for (int seed = 0; seed < 20; seed++)
            {
                var order = TurnOrder.Make(roster, seed);
                for (int k = 1; k < order.Count; k++)
                    Assert.AreNotEqual(roster.Players[order[k]].Team, roster.Players[order[k - 1]].Team, "teams take turns");
            }
        }

        [Test]
        public void Match_FollowsTheOrder_RoundAfterLast()
        {
            var roster = Four(false);
            var order = new[] { 2, 0, 3, 1 };
            var match = new MatchState(roster, new GameRules(), order: order);
            Assert.AreEqual(roster.Players[2], match.Current);
            for (int k = 0; k < 4; k++)
            {
                Assert.AreEqual(1, match.RoundNumber);
                Assert.AreEqual(roster.Players[order[k]], match.Current);
                match.Apply(MatchRules.TimeOut(match.Current.Id));
            }

            Assert.AreEqual(2, match.RoundNumber, "a new round after the last in the order");
            Assert.AreEqual(roster.Players[2], match.Current);
        }

        [Test]
        public void Teams_ShareThePoints_AndWinTogether()
        {
            var roster = Four(true);
            Assert.IsTrue(roster.TeamMode);
            var rules = new GameRules { TargetScore = 3 };
            var match = new MatchState(roster, rules, order: new[] { 0, 1, 2, 3 });
            // P0 (team 0) pots 2 balls, then misses
            match.Apply(MatchRules.EvaluateShot(rules, match.Current.Id, new[] { 1, 2 }, false, 13, ShotModifiers.None));
            match.Apply(MatchRules.EvaluateShot(rules, match.Current.Id, new int[0], false, 13, ShotModifiers.None));
            match.Apply(MatchRules.TimeOut(match.Current.Id)); // P1
            // P2 (team 0) pots one — the team reaches 3
            var r = MatchRules.EvaluateShot(rules, match.Current.Id, new[] { 3 }, false, 12, ShotModifiers.None);
            match.Apply(r);
            Assert.AreEqual(3, match.TeamScore(0));
            Assert.IsTrue(match.IsOver, "the team's sum reached the target");
            CollectionAssert.AreEquivalent(new[] { roster.Players[0], roster.Players[2] }, match.Winners, "the whole team wins");
            Assert.AreEqual(2, roster.Players[0].Score, "each player keeps their own contribution");
        }

        [Test]
        public void TeamMode_Needs2v2()
        {
            var roster = Four(true);
            roster.Players[3].Team = 0;
            Assert.IsFalse(roster.TeamMode, "3 vs 1 isn't team mode");
            roster.ClearTeams();
            Assert.IsTrue(roster.Players.All(p => p.Team == -1));
        }

        [Test]
        public void Lobby_TeamsAndNames()
        {
            var lobby = new OnlineLobby();
            for (ulong c = 0; c < 4; c++) lobby.Join(c, $"N{c}", null);
            lobby.SetTeamMode(true);
            lobby.SetReady(1, true, 0f, 1);
            lobby.SetReady(0, true, 1f, 1);
            lobby.SetReady(2, true, 2f, 0);
            Assert.AreEqual("N1's team", lobby.TeamName(1), "named after whoever joined the side first");
            Assert.IsFalse(lobby.AllReady, "not 2 vs 2 yet");
            lobby.SetReady(3, true, 3f, 0);
            Assert.IsTrue(lobby.TeamsReady);
            Assert.IsTrue(lobby.AllReady);
            var start = OnlineMatchStart.From(lobby, 7);
            var roster = start.BuildRoster();
            Assert.IsTrue(roster.TeamMode);
            Assert.AreEqual("N2's team", roster.TeamNames[0]);
            lobby.SetTeamMode(false);
            Assert.IsTrue(lobby.members.All(m => m.team == -1));
        }
    }
}
