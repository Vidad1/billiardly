using System.IO;
using NUnit.Framework;
using PocketHex.Core;
using PocketHex.Gameplay;
using PocketHex.Simulation;

namespace PocketHex.Tests
{
    /// <summary>Online match (block 10.2): packing commands and the shot result, a player leaving, early end.</summary>
    public class NetMatchTests
    {
        private static IGameCommand RoundTrip(IGameCommand cmd)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            NetMatch.WriteCommand(w, cmd);
            w.Flush();
            ms.Position = 0;
            return NetMatch.ReadCommand(new BinaryReader(ms));
        }

        [Test]
        public void Commands_SurviveRoundTrip()
        {
            var shot = (ShotCommand)RoundTrip(new ShotCommand(new PlayerId(2), 1.234567, 0.75, -0.5));
            Assert.AreEqual(2, shot.Issuer.Value);
            Assert.AreEqual(1.234567, shot.Angle, 1e-12, "lossless angle — the shot is the same for everyone");
            Assert.AreEqual(0.75, shot.Power, 1e-12);
            Assert.AreEqual(-0.5, shot.TopSpin, 1e-12);

            var pick = (PickCardCommand)RoundTrip(new PickCardCommand(new PlayerId(1), 1));
            Assert.AreEqual(1, pick.OfferIndex);

            var play = (PlayCardCommand)RoundTrip(new PlayCardCommand(new PlayerId(3), CardId.BrickWall, 4));
            Assert.AreEqual(CardId.BrickWall, play.Card);
            Assert.AreEqual(4, play.Pocket);

            Assert.AreEqual(5, ((ChangeSeatCommand)RoundTrip(new ChangeSeatCommand(new PlayerId(0), 5))).SeatIndex);
            Assert.AreEqual(3, RoundTrip(new EndCardsCommand(new PlayerId(3))).Issuer.Value);
        }

        [Test]
        public void Outcome_SurvivesRoundTrip()
        {
            var o = new ShotOutcome { FirstContactBall = 7, CueBallPocketed = true, CushionHits = 3, Duration = 4.5f, TimedOut = false };
            o.PocketedBalls.Add(7);
            o.PocketedBalls.Add(11);
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            NetMatch.WriteOutcome(w, o);
            w.Flush();
            ms.Position = 0;
            var copy = NetMatch.ReadOutcome(new BinaryReader(ms));
            Assert.AreEqual(7, copy.FirstContactBall);
            Assert.IsTrue(copy.CueBallPocketed);
            Assert.AreEqual(3, copy.CushionHits);
            CollectionAssert.AreEqual(new[] { 7, 11 }, copy.PocketedBalls);
        }

        [Test]
        public void MatchStart_BuildsRosterBySlot_SameSeedSameDraft()
        {
            var lobby = new OnlineLobby();
            lobby.Join(0, "Host", null);
            lobby.Join(5, "Guest", null);
            lobby.Leave(0);
            lobby.Join(9, "Late", null); // took slot 0
            var start = OnlineMatchStart.From(lobby, 42);
            var roster = start.BuildRoster();
            Assert.AreEqual(2, roster.Count);
            Assert.AreEqual("Late", roster.Find(new PlayerId(0)).DisplayName);
            Assert.AreEqual("Guest", roster.Find(new PlayerId(1)).DisplayName);

            // same seed — same cards on every copy of the game
            var a = CardDraft.Offer(new System.Random(start.seed), 2);
            var b = CardDraft.Offer(new System.Random(start.seed), 2);
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void LeftPlayer_CannotWin_EndStopsMatch()
        {
            var roster = new PlayerRoster();
            var a = roster.Add("A");
            var b = roster.Add("B");
            var match = new MatchState(roster, new GameRules());
            a.Score = 5;
            b.Score = 2;
            a.Left = true;
            CollectionAssert.AreEqual(new[] { b }, match.Winners, "a player who left does not win");
            match.End();
            Assert.IsTrue(match.IsOver);
        }
    }
}
