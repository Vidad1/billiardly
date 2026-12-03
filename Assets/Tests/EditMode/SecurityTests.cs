using NUnit.Framework;
using PocketHex.App;
using PocketHex.Core;
using PocketHex.Gameplay;
using PocketHex.Net;
using System.IO;

namespace PocketHex.Tests
{
    /// <summary>What a modified client or a big number must not break.</summary>
    public class SecurityTests
    {
        [Test]
        public void Money_NeverOverflows()
        {
            var p = new PlayerProfile { money = int.MaxValue - 5 };
            p.Add(1000);
            Assert.AreEqual(int.MaxValue, p.money, "saturates instead of wrapping into a negative balance");
            p.Add(int.MinValue);
            Assert.AreEqual(0, p.money);
        }

        [Test]
        public void Roulette_HugeGreenWin_DoesNotGoNegative()
        {
            int number = 0; // green
            Assert.AreEqual(int.MaxValue, RouletteRules.Payout(RouletteColor.Green, 1_000_000_000, number));
        }

        [Test]
        public void Chat_StripsRichTextTags()
        {
            Assert.AreEqual("size=500hi/size", ChatBox.Clean("<size=500>hi</size>"));
        }

        [Test]
        public void Guard_DropsAFlood()
        {
            NetGuard.Reset();
            int passed = 0;
            for (int i = 0; i < 50; i++) if (NetGuard.Allow(7, "test", 1f, 5f)) passed++;
            Assert.AreEqual(5, passed, "only the burst gets through at once");
            NetGuard.Reset();
        }

        [Test]
        public void Commands_WithNaN_AreRejected()
        {
            byte[] Shot(double angle)
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms)) NetMatch.WriteCommand(w, new ShotCommand(new PlayerId(1), angle, 0.5));
                return ms.ToArray();
            }

            using (var r = new BinaryReader(new MemoryStream(Shot(double.NaN)))) Assert.IsNull(NetMatch.ReadCommand(r));
            using (var r = new BinaryReader(new MemoryStream(Shot(1.0)))) Assert.IsNotNull(NetMatch.ReadCommand(r));
        }
    }
}
