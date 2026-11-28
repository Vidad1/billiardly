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
            Assert.AreEqual(1f, GameModes.PocketScale(GameMode.Easy), 1e-4f, "Easy is the table as modelled");
            Assert.Less(GameModes.PocketScale(GameMode.Normal), GameModes.PocketScale(GameMode.Easy));
            Assert.Less(GameModes.PocketScale(GameMode.Hard), GameModes.PocketScale(GameMode.Normal));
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
