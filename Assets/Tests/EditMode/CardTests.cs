using System.Linq;
using NUnit.Framework;
using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Tests
{
    /// <summary>Карты (блок 8): каталог, выбор по редкости, рука, розыгрыш, сложение эффектов, влияние на правила.</summary>
    public class CardTests
    {
        private static readonly GameRules Rules = new GameRules();
        private static readonly PlayerId A = new PlayerId(0), B = new PlayerId(1), C = new PlayerId(2);

        private static MatchCards ThreePlayers() => new MatchCards(Rules, new[] { A, B, C });

        [Test]
        public void Catalog_SixBuffsSixDebuffs_EnglishText()
        {
            Assert.AreEqual(6, CardCatalog.All.Count(c => c.Kind == CardKind.Buff));
            Assert.AreEqual(6, CardCatalog.All.Count(c => c.Kind == CardKind.Debuff));
            Assert.AreEqual(CardCatalog.All.Count, CardCatalog.All.Select(c => c.Id).Distinct().Count());
            foreach (var c in CardCatalog.All)
            {
                Assert.IsTrue((c.Name + c.Description + c.Icon).All(ch => ch < 128), $"надписи карт — на английском: {c.Name}");
                Assert.AreSame(c, CardCatalog.Get(c.Id));
            }

            foreach (var rarity in new[] { CardRarity.Common, CardRarity.Rare, CardRarity.Epic })
                Assert.IsTrue(CardCatalog.All.Any(c => c.Rarity == rarity), $"нет карт редкости {rarity}");
        }

        [Test]
        public void Offer_DistinctCards()
        {
            var rng = new System.Random(3);
            for (int i = 0; i < 200; i++)
            {
                var offer = CardDraft.Offer(Rules, rng, 3);
                Assert.AreEqual(3, offer.Count);
                Assert.AreEqual(3, offer.Distinct().Count());
            }
        }

        [Test]
        public void Rarity_FollowsWeights()
        {
            var rng = new System.Random(11);
            const int n = 20000;
            var rolls = Enumerable.Range(0, n).Select(_ => CardDraft.RollRarity(Rules, rng)).ToList();
            Assert.AreEqual(0.65, rolls.Count(r => r == CardRarity.Common) / (double)n, 0.02);
            Assert.AreEqual(0.28, rolls.Count(r => r == CardRarity.Rare) / (double)n, 0.02);
            Assert.AreEqual(0.07, rolls.Count(r => r == CardRarity.Epic) / (double)n, 0.01);
        }

        [Test]
        public void Draft_PickSkip_FullHandNeedsReplace()
        {
            var cards = ThreePlayers();
            for (int round = 0; round < 3; round++)
            {
                cards.StartDraft(new System.Random(round));
                Assert.IsTrue(cards.Pick(A, 0));
                Assert.IsTrue(cards.SkipDraft(B));
                Assert.IsTrue(cards.Pick(C, 1));
                Assert.IsFalse(cards.DraftInProgress);
            }

            Assert.AreEqual(3, cards.Hand(A).Count);
            Assert.AreEqual(0, cards.Hand(B).Count);
            Assert.IsTrue(cards.HandFull(A));

            cards.StartDraft(new System.Random(9));
            var offered = cards.Offer(A)[2];
            Assert.IsFalse(cards.Pick(A, 2), "рука полна — без замены нельзя");
            var kept = cards.Hand(A).Skip(1).ToList();
            Assert.IsTrue(cards.Pick(A, 2, replaceIndex: 0));
            Assert.AreEqual(3, cards.Hand(A).Count);
            CollectionAssert.AreEqual(kept.Append(offered).ToList(), cards.Hand(A).ToList());
            Assert.IsFalse(cards.Pick(A, 0), "второй раз в том же круге выбрать нельзя");
        }

        [Test]
        public void Play_BuffOnlyShooter_DebuffOnlyRivals()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.PowerBoost);
            cards.Give(B, CardId.PowerBoost);
            cards.Give(B, CardId.WeakArm);
            cards.Give(A, CardId.WeakArm);

            Assert.IsTrue(cards.CanPlay(A, CardId.PowerBoost, shooter: A));
            Assert.IsFalse(cards.CanPlay(B, CardId.PowerBoost, shooter: A), "бафф — только себе");
            Assert.IsTrue(cards.CanPlay(B, CardId.WeakArm, shooter: A));
            Assert.IsFalse(cards.CanPlay(A, CardId.WeakArm, shooter: A), "дебафф — только сопернику");
            Assert.IsFalse(cards.CanPlay(C, CardId.WeakArm, shooter: A), "карты нет в руке");

            Assert.IsTrue(cards.Play(A, CardId.PowerBoost, A));
            Assert.IsTrue(cards.Play(B, CardId.WeakArm, A));
            Assert.IsFalse(cards.Play(B, CardId.WeakArm, A), "карта уже сыграна");
            Assert.AreEqual(2, cards.Active.Count);
            Assert.AreEqual(1.25f * 0.7f, cards.Modifiers.PowerScale, 1e-4f);
            CollectionAssert.DoesNotContain(cards.Hand(A).ToList(), CardId.PowerBoost);

            cards.ClearActive();
            Assert.AreEqual(1f, cards.Modifiers.PowerScale);
        }

        [Test]
        public void Modifiers_Stack()
        {
            var m = ShotModifiers.From(new[]
            {
                new PlayedCard(CardId.PowerBoost, A), new PlayedCard(CardId.PowerBoost, A),
                new PlayedCard(CardId.ShakyHands, B), new PlayedCard(CardId.ShakyHands, C),
                new PlayedCard(CardId.DoublePoints, A), new PlayedCard(CardId.DoublePoints, A),
                new PlayedCard(CardId.ExtraTime, A), new PlayedCard(CardId.HurryUp, B),
                new PlayedCard(CardId.LongSight, A), new PlayedCard(CardId.ShortSight, B),
                new PlayedCard(CardId.IceTable, B), new PlayedCard(CardId.PointThief, C), new PlayedCard(CardId.PointThief, B),
            });
            Assert.AreEqual(1.5625f, m.PowerScale, 1e-4f);
            Assert.AreEqual(5f, m.AimWobbleDegrees, 1e-4f);
            Assert.AreEqual(4, m.PointsMultiplier);
            Assert.AreEqual(1f, m.TimeBonusSeconds, 1e-4f);
            Assert.AreEqual(0.7f, m.AimLineScale, 1e-4f);
            Assert.AreEqual(ShotModifiers.IceRollingScale, m.RollingScale, 1e-4f);
            CollectionAssert.AreEqual(new[] { C, B }, m.Thieves);
        }

        private static (PlayerRoster roster, MatchState state) Match3()
        {
            var roster = new PlayerRoster(3);
            roster.Add("A");
            roster.Add("B");
            roster.Add("C");
            return (roster, new MatchState(roster, Rules));
        }

        [Test]
        public void DoublePoints_DoublesScore()
        {
            var (roster, state) = Match3();
            var mods = ShotModifiers.From(new[] { new PlayedCard(CardId.DoublePoints, A) });
            var r = MatchRules.EvaluateShot(Rules, A, new[] { 4, 5 }, false, 13, mods);
            state.Apply(r);
            Assert.AreEqual(4, roster.Players[0].Score);
            StringAssert.Contains("x2", r.Describe());
        }

        [Test]
        public void SafetyNet_NoPenalty()
        {
            var (roster, state) = Match3();
            roster.Players[0].Score = 3;
            var mods = ShotModifiers.From(new[] { new PlayedCard(CardId.SafetyNet, A) });
            var r = MatchRules.EvaluateShot(Rules, A, new int[0], true, 15, mods);
            Assert.AreEqual(FoulKind.CueBallPocketed, r.Foul);
            Assert.AreEqual(0, r.Penalty);
            Assert.IsTrue(r.RespotCueBall);
            state.Apply(r);
            Assert.AreEqual(3, roster.Players[0].Score);
            Assert.AreEqual(roster.Players[1], state.Current, "ход всё равно переходит");
        }

        [Test]
        public void PointThief_TakesPoints_ShooterKeepsTurn()
        {
            var (roster, state) = Match3();
            var mods = ShotModifiers.From(new[] { new PlayedCard(CardId.PointThief, C) });
            var r = MatchRules.EvaluateShot(Rules, A, new[] { 2, 3 }, false, 13, mods);
            state.Apply(r);
            Assert.AreEqual(0, roster.Players[0].Score);
            Assert.AreEqual(2, roster.Players[2].Score);
            Assert.AreEqual(roster.Players[0], state.Current, "забил — бьёт ещё раз, даже если очки украли");
            Assert.AreEqual("+2 points stolen by C! Shoot again", r.Describe());
        }

        [Test]
        public void PointThief_CanWinTheMatch()
        {
            var (roster, state) = Match3();
            roster.Players[2].Score = 7;
            var mods = ShotModifiers.From(new[] { new PlayedCard(CardId.PointThief, C) });
            var r = MatchRules.EvaluateShot(Rules, A, new[] { 2 }, false, 13, mods);
            state.Apply(r);
            Assert.IsTrue(state.IsOver);
            Assert.AreEqual(roster.Players[2], state.Winners.Single());
        }

        [Test]
        public void RoundNumber_GrowsAfterEveryoneShot()
        {
            var (_, state) = Match3();
            Assert.AreEqual(1, state.RoundNumber);
            state.Apply(MatchRules.EvaluateShot(Rules, A, new[] { 1 }, false, 14)); // забил — ещё удар, круг тот же
            state.Apply(MatchRules.EvaluateShot(Rules, A, new int[0], false, 14));
            state.Apply(MatchRules.EvaluateShot(Rules, B, new int[0], false, 14));
            Assert.AreEqual(1, state.RoundNumber);
            state.Apply(MatchRules.EvaluateShot(Rules, C, new int[0], false, 14));
            Assert.AreEqual(2, state.RoundNumber, "очередь вернулась к первому — новый круг");
        }

        [Test]
        public void MagnetPockets_PullsBallIn()
        {
            // Шар катится в угловую лузу так медленно, что останавливается чуть не дойдя. С магнитом — падает.
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            var mouth = TableColliders.PocketMouths(spec)[2].Target;
            Object.DestroyImmediate(spec);
            var dir = mouth.normalized;
            var start = mouth - dir * 0.5f;
            float angle = Mathf.Atan2(dir.y, dir.x);

            (bool pocketed, float left) Run(float power, float pull)
            {
                using var rig = new TableRig(x: 50f);
                var ball = rig.Add(0, start);
                rig.Init();
                var fx = TableEffects.None;
                fx.PocketPull = pull;
                rig.Table.Effects = fx;
                rig.Table.Strike(angle, power);
                var outcome = rig.Table.RunToRest();
                return (outcome.CueBallPocketed, Vector2.Dot(mouth - rig.Pos(ball), dir));
            }

            // подобрать силу: шар останавливается в 2–5 см до «рта» лузы
            float lo = 0f, hi = 0.3f, power = 0f;
            for (int i = 0; i < 30; i++)
            {
                power = (lo + hi) / 2f;
                var (pocketed, left) = Run(power, 0f);
                if (pocketed || left < 0.02f) hi = power;
                else if (left > 0.05f) lo = power;
                else break;
            }

            var without = Run(power, 0f);
            Assert.IsFalse(without.pocketed, $"без магнита шар не доходит (осталось {without.left:0.000} м)");
            var with = Run(power, ShotModifiers.MagnetPull);
            Assert.IsTrue(with.pocketed, $"с магнитом шар падает (осталось {with.left:0.000} м)");
        }

        [Test]
        public void PowerScale_ChangesShotSpeed()
        {
            using var rig = new TableRig(40f, 20f, x: 50f);
            var ball = rig.Add(0, Vector2.zero);
            rig.Init();
            var fx = TableEffects.None;
            fx.PowerScale = 0.7f;
            rig.Table.Effects = fx;
            rig.Table.Strike(0f, 0.5f);
            Assert.AreEqual(rig.Settings.SpeedForPower(0.5f) * 0.7f, ball.PlanarVelocity.magnitude, 1e-3f);
        }
    }
}
