using NUnit.Framework;
using PocketHex.Core;

namespace PocketHex.Tests
{
    /// <summary>The game mode (Settings → Game): the pocket size, and what comes from the network or the saved settings.</summary>
    public class GameModeTests
    {
        [Test]
        public void HarderModes_NarrowerPockets()
        {
            Assert.AreEqual(GameMode.Normal, GameModes.Default);
            Assert.AreEqual(1.1f, GameModes.PocketScale(GameMode.Normal), 1e-4f);
            Assert.AreEqual(1.32f, GameModes.PocketScale(GameMode.Easy), 1e-4f, "Easy: 20 % wider than Normal");
            Assert.AreEqual(0.88f, GameModes.PocketScale(GameMode.Hard), 1e-4f, "Hard: 20 % narrower than Normal");
        }

        [Test]
        public void UnknownValue_BecomesTheDefault()
        {
            Assert.AreEqual(GameMode.Hard, GameModes.FromInt(2));
            Assert.AreEqual(GameModes.Default, GameModes.FromInt(7), "a bad packet or an old setting");
            Assert.AreEqual(GameModes.Default, GameModes.FromInt(-1));
        }

        [Test]
        public void MatchStart_CarriesTheHostsMode()
        {
            var start = OnlineMatchStart.From(new OnlineLobby(), 5, GameMode.Hard);
            var copy = UnityEngine.JsonUtility.FromJson<OnlineMatchStart>(UnityEngine.JsonUtility.ToJson(start));
            Assert.AreEqual(GameMode.Hard, GameModes.FromInt(copy.gameMode));
        }
    }
}
