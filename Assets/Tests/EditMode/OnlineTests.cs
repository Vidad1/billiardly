using System.Linq;
using NUnit.Framework;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Tests
{
    /// <summary>Online room (block 10): slots, nicknames, readiness, spectators, roster broadcast.</summary>
    public class OnlineTests
    {
        [Test]
        public void CleanName_KeepsSafeCharacters_LimitsLength()
        {
            Assert.AreEqual("Alex", PlayerProfile.CleanName("  Alex  "));
            Assert.AreEqual("Mr Bean_2-x", PlayerProfile.CleanName("Mr   Bean_2-x!!"));
            Assert.AreEqual("Player", PlayerProfile.CleanName("   "));
            Assert.AreEqual("Player", PlayerProfile.CleanName(null));
            Assert.AreEqual(PlayerProfile.MaxNameLength, PlayerProfile.CleanName(new string('a', 40)).Length);
        }

        [Test]
        public void Lobby_GivesSlotsInJoinOrder_ReusesFreedSlot_MaxFour()
        {
            var lobby = new OnlineLobby();
            Assert.AreEqual(0, lobby.Join(0, "Host", null).slot);
            Assert.AreEqual(1, lobby.Join(5, "B", null).slot);
            Assert.AreEqual(2, lobby.Join(7, "C", null).slot);
            Assert.IsTrue(lobby.Leave(5));
            Assert.AreEqual(1, lobby.Join(9, "D", null).slot, "a freed slot goes to a new player");
            Assert.AreEqual(3, lobby.Join(11, "E", null).slot);
            Assert.IsNull(lobby.Join(12, "F", null), "not more than 4");
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, lobby.members.Select(m => m.slot).ToArray(), "the list is in slot order");
        }

        [Test]
        public void Lobby_RejoinUpdatesNameAndLook_DuplicateNamesGetNumber()
        {
            var lobby = new OnlineLobby();
            lobby.Join(0, "Alex", null);
            var b = lobby.Join(3, "Alex", null);
            Assert.AreEqual("Alex 2", b.name);
            var look = new Appearance { hat = "hat_cap" };
            var again = lobby.Join(3, "Sam", look);
            Assert.AreSame(b, again, "same player — same slot");
            Assert.AreEqual("Sam", again.name);
            Assert.AreEqual("hat_cap", again.look.hat);
            look.hat = "hat_none";
            Assert.AreEqual("hat_cap", again.look.hat, "the look is copied");
        }

        [Test]
        public void Lobby_AllReady_NeedsTwoPlayers_IgnoresSpectators()
        {
            var lobby = new OnlineLobby();
            lobby.Join(0, "A", null);
            lobby.SetReady(0, true, 1f);
            Assert.IsFalse(lobby.AllReady, "one player is not a match");

            lobby.Join(1, "B", null);
            Assert.IsFalse(lobby.AllReady);
            lobby.SetReady(1, true, 4f);
            Assert.IsTrue(lobby.AllReady);
            Assert.AreEqual(4f, lobby.Find(1).startSeat);

            lobby.matchRunning = true;
            var late = lobby.Join(2, "Late", null);
            Assert.IsTrue(late.spectator, "joined during a match — watches");
            lobby.SetReady(2, true, 0f);
            Assert.IsFalse(late.ready, "a spectator can't press Ready");
            Assert.AreEqual(2, lobby.Players.Count());

            lobby.EndMatch();
            Assert.IsFalse(late.spectator, "after the match plays with everyone");
            Assert.IsTrue(lobby.members.All(m => !m.ready && m.startSeat < 0f), "readiness is reset");
        }

        [Test]
        public void Lobby_EndMatch_ResetsScoresAndRound()
        {
            var lobby = new OnlineLobby { matchRunning = true, matchRound = 4, currentSlot = 1 };
            lobby.Join(0, "A", null).score = 5;
            lobby.EndMatch();
            Assert.AreEqual(0, lobby.Find(0).score);
            Assert.AreEqual(0, lobby.matchRound);
            Assert.AreEqual(-1, lobby.currentSlot);
            Assert.IsFalse(lobby.matchRunning);
        }

        [Test]
        public void Chat_Clean_RemovesControlsAndLimitsLength()
        {
            Assert.AreEqual("hi there", PocketHex.App.ChatBox.Clean("  hi \n\t  there  "));
            Assert.AreEqual("", PocketHex.App.ChatBox.Clean("   "));
            Assert.AreEqual(PocketHex.App.ChatBox.MaxLength, PocketHex.App.ChatBox.Clean(new string('x', 300)).Length);
        }

        [Test]
        public void Lobby_SurvivesJsonRoundTrip()
        {
            var lobby = new OnlineLobby();
            lobby.Join(0, "Host", new Appearance { shirt = "shirt_blue" });
            lobby.Join(42, "Guest", null);
            lobby.SetReady(42, true, 2.5f);
            var copy = JsonUtility.FromJson<OnlineLobby>(JsonUtility.ToJson(lobby));
            Assert.AreEqual(2, copy.Count);
            Assert.AreEqual(42UL, copy.FindSlot(1).clientId);
            Assert.IsTrue(copy.Find(42).ready);
            Assert.AreEqual(2.5f, copy.Find(42).startSeat);
            Assert.AreEqual("shirt_blue", copy.Find(0).look.shirt);
        }

        [Test]
        public void Roster_AddAt_UsesNetworkSlot()
        {
            var roster = new PlayerRoster();
            var p = roster.AddAt(new PlayerId(2), "Me");
            Assert.AreEqual(2, p.Id.Value);
            Assert.AreEqual(2, p.ColorIndex, "color by room slot");
            Assert.Throws<System.ArgumentException>(() => roster.AddAt(new PlayerId(2), "Again"));
        }
    }
}
