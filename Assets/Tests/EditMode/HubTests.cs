using System.Linq;
using NUnit.Framework;
using PocketHex.Core;

namespace PocketHex.Tests
{
    /// <summary>Хаб (блок 9): косметика, профиль и деньги, рулетка.</summary>
    public class HubTests
    {
        [Test]
        public void Catalog_EverySlotHasFreeAndPaid_EnglishNames()
        {
            foreach (CosmeticSlot slot in System.Enum.GetValues(typeof(CosmeticSlot)))
            {
                var items = CosmeticCatalog.BySlot(slot);
                Assert.IsTrue(items.Any(i => i.Free), $"{slot}: есть бесплатные");
                if (slot != CosmeticSlot.Brows) Assert.IsTrue(items.Any(i => !i.Free), $"{slot}: есть платные");
            }

            Assert.GreaterOrEqual(CosmeticCatalog.BySlot(CosmeticSlot.Skin).Count(i => i.Free), 16, "большая палитра кожи");
            Assert.AreEqual(3, CosmeticCatalog.BySlot(CosmeticSlot.Brows).Count, "3 формы бровей");
            Assert.AreEqual(3, CosmeticCatalog.BySlot(CosmeticSlot.Mustache).Count(i => i.Free && i.Model != null), "3 бесплатные формы усов");
            CollectionAssert.IsSupersetOf(CosmeticCatalog.BySlot(CosmeticSlot.Hat).Where(i => i.Free).Select(i => i.Name).ToList(),
                new[] { "Beanie", "Cap", "Fedora" });
            Assert.AreEqual(CosmeticCatalog.All.Count, CosmeticCatalog.All.Select(i => i.Id).Distinct().Count());
            foreach (var i in CosmeticCatalog.All) Assert.IsTrue(i.Name.All(c => c < 128), $"английские названия: {i.Name}");
            foreach (var i in CosmeticCatalog.BySlot(CosmeticSlot.HeadShape)) Assert.AreEqual(3, i.Shape?.Length, $"{i.Id}: масштаб головы x, y, z");
            foreach (var i in CosmeticCatalog.BySlot(CosmeticSlot.BodyShape)) Assert.AreEqual(2, i.Shape?.Length, $"{i.Id}: ширина тела и рук");
        }

        [Test]
        public void DefaultAppearance_IsFree()
        {
            var look = new Appearance();
            foreach (CosmeticSlot slot in System.Enum.GetValues(typeof(CosmeticSlot)))
                Assert.IsTrue(look.Item(slot).Free, $"{slot} по умолчанию бесплатный");
        }

        [Test]
        public void Profile_BuyAndEquip()
        {
            var p = new PlayerProfile();
            Assert.AreEqual(10, p.money, "в начале $10");
            var crown = CosmeticCatalog.Get("hat_crown");
            Assert.IsFalse(p.Equip(crown), "не купленное надеть нельзя");
            Assert.IsFalse(p.TryBuy(crown), "денег не хватает");

            p.Add(PlayerProfile.WinReward * 10);
            Assert.IsTrue(p.TryBuy(crown));
            Assert.AreEqual(10 + PlayerProfile.WinReward * 10 - crown.Price, p.money);
            Assert.IsFalse(p.TryBuy(crown), "второй раз не покупается");
            Assert.IsTrue(p.Equip(crown));
            Assert.AreEqual("hat_crown", p.look.hat);
            Assert.IsTrue(p.Equip(CosmeticCatalog.Get("hat_cap")), "бесплатное — сразу");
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

            // старый сохранённый профиль (без формы головы и тела) — формы по умолчанию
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
            Assert.AreEqual(RouletteColor.Red, RouletteRules.ColorOf(32), "рядом с зеро — красное 32");
            for (int i = 1; i < 37; i++)
                Assert.AreNotEqual(RouletteRules.ColorOf(RouletteRules.WheelOrder[i]), RouletteRules.ColorOf(RouletteRules.WheelOrder[(i % 36) + 1]),
                    "на колесе цвета чередуются");
        }

        [Test]
        public void Roulette_Payouts()
        {
            Assert.AreEqual(20, RouletteRules.Payout(RouletteColor.Red, 10, 32));
            Assert.AreEqual(0, RouletteRules.Payout(RouletteColor.Black, 10, 32));
            Assert.AreEqual(360, RouletteRules.Payout(RouletteColor.Green, 10, 0));
            Assert.AreEqual(0, RouletteRules.Payout(RouletteColor.Red, 10, 0), "на зеро красное проигрывает");
        }

        [Test]
        public void Roulette_BetSteps()
        {
            Assert.AreEqual(20, RouletteRules.StepBet(10, +1, 100));
            Assert.AreEqual(10, RouletteRules.StepBet(10, -1, 100), "меньше $10 нельзя");
            Assert.AreEqual(30, RouletteRules.StepBet(30, +1, 35), "больше, чем есть денег, — нельзя");
            Assert.AreEqual(310, RouletteRules.AddBet(10, 300, 1000), "быстрая кнопка +$300");
            Assert.AreEqual(450, RouletteRules.AddBet(10, 500, 455), "быстрая кнопка — не больше всех денег");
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
