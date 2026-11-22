using System.Linq;
using NUnit.Framework;
using PocketHex.Core;

namespace PocketHex.Tests
{
    /// <summary>Hub (block 9): cosmetics, profile and money, roulette.</summary>
    public class HubTests
    {
        [Test]
        public void Catalog_EverySlotHasFreeAndPaid_EnglishNames()
        {
            foreach (CosmeticSlot slot in System.Enum.GetValues(typeof(CosmeticSlot)))
            {
                var items = CosmeticCatalog.BySlot(slot);
                Assert.IsTrue(items.Any(i => i.Free), $"{slot}: has free items");
                if (slot != CosmeticSlot.Brows) Assert.IsTrue(items.Any(i => !i.Free), $"{slot}: has paid items");
            }

            Assert.GreaterOrEqual(CosmeticCatalog.BySlot(CosmeticSlot.Skin).Count(i => i.Free), 16, "a big skin palette");
            Assert.AreEqual(3, CosmeticCatalog.BySlot(CosmeticSlot.Brows).Count, "3 brow shapes");
            Assert.AreEqual(3, CosmeticCatalog.BySlot(CosmeticSlot.Mustache).Count(i => i.Free && i.Model != null), "3 free mustache shapes");
            CollectionAssert.IsSupersetOf(CosmeticCatalog.BySlot(CosmeticSlot.Hat).Where(i => i.Free).Select(i => i.Name).ToList(),
                new[] { "Beanie", "Cap", "Fedora" });
            Assert.AreEqual(CosmeticCatalog.All.Count, CosmeticCatalog.All.Select(i => i.Id).Distinct().Count());
            foreach (var i in CosmeticCatalog.All) Assert.IsTrue(i.Name.All(c => c < 128), $"English names: {i.Name}");
            foreach (var i in CosmeticCatalog.BySlot(CosmeticSlot.HeadShape)) Assert.AreEqual(3, i.Shape?.Length, $"{i.Id}: head scale x, y, z");
            foreach (var i in CosmeticCatalog.BySlot(CosmeticSlot.BodyShape)) Assert.AreEqual(2, i.Shape?.Length, $"{i.Id}: body and arm width");
        }

        [Test]
        public void DefaultAppearance_IsFree()
        {
            var look = new Appearance();
            foreach (CosmeticSlot slot in System.Enum.GetValues(typeof(CosmeticSlot)))
                Assert.IsTrue(look.Item(slot).Free, $"{slot} is free by default");
        }

        [Test]
        public void Profile_BuyAndEquip()
        {
            var p = new PlayerProfile();
            Assert.AreEqual(10, p.money, "$10 at the start");
            var crown = CosmeticCatalog.Get("hat_crown");
            Assert.IsFalse(p.Equip(crown), "can't equip what isn't bought");
            Assert.IsFalse(p.TryBuy(crown), "not enough money");

            p.Add(PlayerProfile.WinReward * 10);
            Assert.IsTrue(p.TryBuy(crown));
            Assert.AreEqual(10 + PlayerProfile.WinReward * 10 - crown.Price, p.money);
            Assert.IsFalse(p.TryBuy(crown), "can't buy twice");
            Assert.IsTrue(p.Equip(crown));
            Assert.AreEqual("hat_crown", p.look.hat);
            Assert.IsTrue(p.Equip(CosmeticCatalog.Get("hat_cap")), "free items — at once");
        }

        [Test]
        public void Profile_SurvivesJson()
        {
            var p = new PlayerProfile();
            p.Add(PlayerProfile.WinReward * 10);
            Assert.IsTrue(p.TryBuy(CosmeticCatalog.Get("mustache_handlebar")));
            p.Equip(CosmeticCatalog.Get("mustache_handlebar"));
            Assert.IsTrue(p.TryBuy(CosmeticCatalog.Get("head_big")));
            p.Equip(CosmeticCatalog.Get("head_big"));
            p.Equip(CosmeticCatalog.Get("body_slim"));
            var copy = UnityEngine.JsonUtility.FromJson<PlayerProfile>(UnityEngine.JsonUtility.ToJson(p));
            Assert.AreEqual(p.money, copy.money);
            CollectionAssert.AreEqual(p.owned, copy.owned);
            Assert.AreEqual("mustache_handlebar", copy.look.mustache);
            Assert.AreEqual("head_big", copy.look.headShape);
            Assert.AreEqual("body_slim", copy.look.bodyShape);

            // old saved profile (without head and body shape) — default shapes
            var old = UnityEngine.JsonUtility.FromJson<Appearance>("{\"skin\":\"skin_2\",\"hat\":\"hat_cap\"}");
            Assert.AreEqual("head_round", old.headShape);
            Assert.AreEqual("body_regular", old.bodyShape);
        }

        [Test]
        public void RandomAppearance_ValidItems()
        {
            var rng = new System.Random(5);
            for (int k = 0; k < 50; k++)
            {
                var a = Appearance.Random(rng);
                foreach (CosmeticSlot slot in System.Enum.GetValues(typeof(CosmeticSlot)))
                    Assert.AreEqual(slot, CosmeticCatalog.Get(a.Get(slot)).Slot);
            }
        }

        [Test]
        public void Roulette_WheelAndColors()
        {
            Assert.AreEqual(37, RouletteRules.WheelOrder.Count);
            Assert.AreEqual(37, RouletteRules.WheelOrder.Distinct().Count());
            Assert.AreEqual(RouletteColor.Green, RouletteRules.ColorOf(0));
            Assert.AreEqual(18, Enumerable.Range(1, 36).Count(n => RouletteRules.ColorOf(n) == RouletteColor.Red));
            Assert.AreEqual(RouletteColor.Red, RouletteRules.ColorOf(32), "next to zero — red 32");
            for (int i = 1; i < 37; i++)
                Assert.AreNotEqual(RouletteRules.ColorOf(RouletteRules.WheelOrder[i]), RouletteRules.ColorOf(RouletteRules.WheelOrder[(i % 36) + 1]),
                    "colors alternate on the wheel");
        }

        [Test]
        public void Roulette_Payouts()
        {
            Assert.AreEqual(20, RouletteRules.Payout(RouletteColor.Red, 10, 32));
            Assert.AreEqual(0, RouletteRules.Payout(RouletteColor.Black, 10, 32));
            Assert.AreEqual(360, RouletteRules.Payout(RouletteColor.Green, 10, 0));
            Assert.AreEqual(0, RouletteRules.Payout(RouletteColor.Red, 10, 0), "red loses on zero");
        }

        [Test]
        public void Roulette_BetSteps()
        {
            Assert.AreEqual(20, RouletteRules.StepBet(10, +1, 100));
            Assert.AreEqual(10, RouletteRules.StepBet(10, -1, 100), "not below $10");
            Assert.AreEqual(30, RouletteRules.StepBet(30, +1, 35), "not more than the money you have");
            Assert.AreEqual(310, RouletteRules.AddBet(10, 300, 1000), "quick button +$300");
            Assert.AreEqual(450, RouletteRules.AddBet(10, 500, 455), "quick button — not more than all your money");
        }

        [Test]
        public void Roulette_SpinIsFair()
        {
            var rng = new System.Random(9);
            int n = 37000, green = 0;
            for (int i = 0; i < n; i++)
                if (RouletteRules.Spin(rng) == 0) green++;
            Assert.AreEqual(1000, green, 150);
        }
    }
}
