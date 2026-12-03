using System.Linq;
using NUnit.Framework;
using PocketHex.Balance;
using PocketHex.Core;

namespace PocketHex.Tests
{
    /// <summary>Balance: card, bot and economy numbers come from the settings; Magnet is not allowed on the break; Skip Turn is rarer.</summary>
    public class BalanceTests
    {
        private static readonly GameRules Rules = new GameRules();
        private static readonly PlayerId A = new PlayerId(0), B = new PlayerId(1);

        [SetUp]
        public void Defaults()
        {
            CardCatalog.Configure(null);
            CardDraft.Configure(null);
            EconomyRules.Configure(null);
            BotTuning.Configure(null);
        }

        [TearDown]
        public void Restore() => Defaults();

        [Test]
        public void Magnet_NotOnBreak()
        {
            var cards = new MatchCards(Rules, new[] { A, B });
            cards.Give(A, CardId.MagnetPockets);
            cards.StartTurn();
            cards.BreakShot = true;
            Assert.IsFalse(cards.CanPlay(A, CardId.MagnetPockets, A), "no magnet on the break");
            cards.BreakShot = false;
            Assert.IsTrue(cards.CanPlay(A, CardId.MagnetPockets, A), "allowed after the break");
        }

        [Test]
        public void SkipTurn_RarerThanOtherDebuffs()
        {
            var rng = new System.Random(11);
            var counts = CardCatalog.All.Where(c => c.Kind == CardKind.Debuff).ToDictionary(c => c.Id, c => 0);
            for (int i = 0; i < 6000; i++)
                foreach (var id in CardDraft.Offer(rng, 2))
                    if (counts.ContainsKey(id)) counts[id]++;
            double others = counts.Where(kv => kv.Key != CardId.SkipTurn).Average(kv => kv.Value);
            Assert.Less(counts[CardId.SkipTurn], others * 0.7, $"Skip Turn {counts[CardId.SkipTurn]} vs {others:0} for the others");
            Assert.Greater(counts[CardId.SkipTurn], 0, "but still offered");
        }

        [Test]
        public void DraftVariety_RecentlyOfferedCardIsRarer()
        {
            var cards = new MatchCards(Rules, new[] { A, B });
            cards.StartDraft(new System.Random(2));
            var first = cards.Offer(A).ToList();
            foreach (var c in first)
                Assert.Less(cards.VarietyScale(A, c), 1f, "a card just offered gets a lower draft weight");
            Assert.AreEqual(1f, cards.VarietyScale(B, first[0]), 1e-4f, "only for the player who saw it");

            // statistics: after Skip Turn is offered, it comes up less often in the very next offer
            var rng = new System.Random(7);
            int afterSkip = 0, afterSkipTotal = 0, baseline = 0, baselineTotal = 0;
            for (int i = 0; i < 3000; i++)
            {
                var m = new MatchCards(Rules, new[] { A });
                m.StartDraft(rng);
                bool skipFirst = m.Offer(A).Contains(CardId.SkipTurn);
                m.Pick(A, 0);
                bool skipNext = m.Offer(A).Contains(CardId.SkipTurn);
                if (skipFirst) { afterSkipTotal++; if (skipNext) afterSkip++; }
                else { baselineTotal++; if (skipNext) baseline++; }
            }
            Assert.Less((double)afterSkip / afterSkipTotal, (double)baseline / baselineTotal * 0.7,
                $"Skip Turn right after Skip Turn: {afterSkip}/{afterSkipTotal}, otherwise {baseline}/{baselineTotal}");
        }

        [Test]
        public void DisabledCard_NeverOffered()
        {
            var tuning = CardCatalog.Defaults.Select(t => t.Clone()).ToList();
            tuning.First(t => t.card == CardId.BlindAim).enabled = false;
            CardCatalog.Configure(tuning);
            var rng = new System.Random(5);
            for (int i = 0; i < 2000; i++)
                Assert.IsFalse(CardDraft.Offer(rng, 2).Contains(CardId.BlindAim));
        }

        [Test]
        public void CardValues_FromTuning()
        {
            var tuning = CardCatalog.Defaults.Select(t => t.Clone()).ToList();
            var extra = tuning.First(t => t.card == CardId.ExtraTime);
            extra.value = 8f;
            extra.turns = 3;
            CardCatalog.Configure(tuning);
            Assert.AreEqual(8f, ShotModifiers.ExtraTimeSeconds, 1e-4f);
            Assert.AreEqual(3, CardCatalog.Get(CardId.ExtraTime).Turns);
            StringAssert.Contains("+8", CardCatalog.Get(CardId.ExtraTime).Description, "the card description follows the number");
            var m = ShotModifiers.From(new[] { new CardEffect { Card = CardId.ExtraTime, Target = A, TurnsLeft = 3 } });
            Assert.AreEqual(8f, m.TimeBonusSeconds, 1e-4f);
        }

        [Test]
        public void Economy_FromTuning()
        {
            EconomyRules.Configure(new EconomyTuning { greenPayout = 10, redBlackPayout = 3, winReward = 50, startMoney = 0, betStep = 5 });
            Assert.AreEqual(100, RouletteRules.Payout(RouletteColor.Green, 10, 0));
            Assert.AreEqual(30, RouletteRules.Payout(RouletteColor.Red, 10, 32));
            Assert.AreEqual(50, PlayerProfile.WinReward);
            Assert.AreEqual(5, RouletteRules.MinBet);
            Assert.AreEqual(0, new PlayerProfile().money, "starting money comes from the balance");
        }

        [Test]
        public void Defaults_MatchOldValues()
        {
            Assert.AreEqual(2f, ShotModifiers.LongSightScale, 1e-4f);
            Assert.AreEqual(5f, ShotModifiers.ExtraTimeSeconds, 1e-4f);
            Assert.AreEqual(0.5f, ShotModifiers.WeakArmScale, 1e-4f);
            Assert.AreEqual(0.375f, CardCatalog.Get(CardId.SkipTurn).DraftWeight, 1e-4f, "rating 9 → weight 0.375");
            Assert.AreEqual(0.875f, CardCatalog.Get(CardId.BrickWall).DraftWeight, 1e-4f, "rating 5 → weight 0.875");
            Assert.AreEqual(3f, ShotModifiers.HurryUpSeconds, 1e-4f);
            Assert.AreEqual(1000, PlayerProfile.WinReward); // online win (block 18)
            Assert.AreEqual(10, RouletteRules.MinBet);
            Assert.AreEqual(3f, BotTuning.Current.easy.aimErrorDegrees, 1e-4f);
            Assert.AreEqual(2.2f, BotTuning.Current.cutWeight, 1e-4f);
        }
    }
}
