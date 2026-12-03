using System.Linq;
using NUnit.Framework;
using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Tests
{
    /// <summary>Cards: catalog, 1-of-2 draft, playing, duration in turns, stacking effects, rules, physics.</summary>
    public class CardTests
    {
        private static readonly GameRules Rules = new GameRules();
        private static readonly PlayerId A = new PlayerId(0), B = new PlayerId(1), C = new PlayerId(2);

        private static MatchCards ThreePlayers() => new MatchCards(Rules, new[] { A, B, C });

        [Test]
        public void Catalog_BuffsAndDebuffs_EnglishText()
        {
            Assert.AreEqual(10, CardCatalog.All.Count(c => c.Kind == CardKind.Buff));
            Assert.AreEqual(10, CardCatalog.All.Count(c => c.Kind == CardKind.Debuff));
            Assert.AreEqual(CardCatalog.All.Count, CardCatalog.All.Select(c => c.Id).Distinct().Count());
            foreach (var c in CardCatalog.All)
            {
                Assert.IsTrue((c.Name + c.Description + c.DurationText).All(ch => ch < 128), $"card labels are in English: {c.Name}");
                Assert.AreSame(c, CardCatalog.Get(c.Id));
            }
        }

        [Test]
        public void Catalog_Durations()
        {
            Assert.AreEqual(CardDefinition.WholeGame, CardCatalog.Get(CardId.LongSight).Turns);
            Assert.AreEqual(CardDefinition.WholeGame, CardCatalog.Get(CardId.ExtraTime).Turns);
            Assert.AreEqual(CardDefinition.WholeGame, CardCatalog.Get(CardId.SafetyNet).Turns);
            Assert.AreEqual(CardDefinition.WholeGame, CardCatalog.Get(CardId.HurryUp).Turns);
            Assert.IsTrue(CardCatalog.Get(CardId.MagnetPockets).OneShot, "magnet lasts one shot");
            Assert.AreEqual("1 SHOT", CardCatalog.Get(CardId.MagnetPockets).DurationText);
            Assert.IsTrue(CardCatalog.Get(CardId.DoublePoints).OneShot, "x2 lasts one shot");
            Assert.AreEqual(1, CardCatalog.Get(CardId.BlindAim).Turns);
            Assert.AreEqual(1, CardCatalog.Get(CardId.BrickWall).Turns);
            Assert.AreEqual(1, CardCatalog.Get(CardId.WeakArm).Turns);
            Assert.IsFalse(CardCatalog.Get(CardId.ShakyHands).OneShot, "Shaky Hands lasts the whole turn");
            Assert.AreEqual(0, CardCatalog.Get(CardId.SkipTurn).Turns);
        }

        [Test]
        public void Offer_OneBuffOneDebuff()
        {
            var rng = new System.Random(3);
            bool buffLeft = false, debuffLeft = false;
            for (int i = 0; i < 200; i++)
            {
                var offer = CardDraft.Offer(rng, 2);
                Assert.AreEqual(2, offer.Count);
                Assert.AreEqual(1, offer.Count(c => CardCatalog.Get(c).Kind == CardKind.Buff), "one buff");
                Assert.AreEqual(1, offer.Count(c => CardCatalog.Get(c).Kind == CardKind.Debuff), "one debuff");
                if (CardCatalog.Get(offer[0]).Kind == CardKind.Buff) buffLeft = true;
                else debuffLeft = true;
            }

            Assert.IsTrue(buffLeft && debuffLeft, "the buff can be on the left or the right");
        }

        [Test]
        public void FirstDraft_ThreePicksFillHand_NoSkip()
        {
            var cards = ThreePlayers();
            cards.StartDraft(new System.Random(1));
            Assert.AreEqual(3, cards.PicksLeft(A));
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(2, cards.Offer(A).Count, "2 cards to choose from every time");
                Assert.IsTrue(cards.Pick(A, i % 2));
            }

            Assert.AreEqual(3, cards.Hand(A).Count);
            Assert.IsFalse(cards.PendingDraft.Contains(A));
            Assert.IsFalse(cards.Pick(A, 0), "full hand — no more picks");
            Assert.IsTrue(cards.DraftInProgress, "B and C are still picking");
        }

        [Test]
        public void LaterDraft_RefillsEmptySlots_FullHandSkips()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.ExtraTime);
            cards.Give(A, CardId.WeakArm);
            cards.Give(A, CardId.BlindAim); // A spent nothing
            cards.Give(B, CardId.ExtraTime); // B has two empty slots
            cards.StartDraft(new System.Random(2));
            Assert.IsFalse(cards.PendingDraft.Contains(A), "spent no cards — skips the draft");
            Assert.AreEqual(2, cards.PicksLeft(B));
            Assert.AreEqual(3, cards.PicksLeft(C));
        }

        [Test]
        public void HurryUp_CancelsExtraTime_InsteadOfSecondIcon()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.ExtraTime);
            cards.Give(B, CardId.HurryUp);
            cards.StartTurn();
            Assert.IsTrue(cards.Play(A, CardId.ExtraTime, A));
            cards.StartTurn();
            Assert.IsTrue(cards.Play(B, CardId.HurryUp, A));
            Assert.AreEqual(0, cards.EffectsOn(A).Count(), "the time debuff took the time buff away, no second icon");
            Assert.AreEqual(0f, cards.ModifiersFor(A).TimeBonusSeconds, 1e-4f);
        }

        [Test]
        public void DraftRounds_EveryTwoRounds()
        {
            var cards = ThreePlayers();
            var draft = Enumerable.Range(1, 10).Where(cards.IsDraftRound).ToArray();
            CollectionAssert.AreEqual(new[] { 1, 3, 5, 7, 9 }, draft);
        }

        [Test]
        public void Play_BuffOnlyShooter_DebuffOnlyRivals()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.DoublePoints);
            cards.Give(B, CardId.DoublePoints);
            cards.Give(B, CardId.WeakArm);
            cards.Give(A, CardId.WeakArm);

            Assert.IsTrue(cards.CanPlay(A, CardId.DoublePoints, shooter: A));
            Assert.IsFalse(cards.CanPlay(B, CardId.DoublePoints, shooter: A), "a buff — only on yourself");
            Assert.IsTrue(cards.CanPlay(B, CardId.WeakArm, shooter: A));
            Assert.IsFalse(cards.CanPlay(A, CardId.WeakArm, shooter: A), "a debuff — only on an opponent");
            Assert.IsFalse(cards.CanPlay(C, CardId.WeakArm, shooter: A), "the card is not in the hand");

            Assert.IsTrue(cards.Play(A, CardId.DoublePoints, A));
            Assert.IsTrue(cards.Play(B, CardId.WeakArm, A));
            Assert.IsFalse(cards.Play(B, CardId.WeakArm, A), "the card was already played");
            var m = cards.ModifiersFor(A);
            Assert.AreEqual(2, m.PointsMultiplier);
            Assert.AreEqual(ShotModifiers.WeakArmScale, m.PowerScale, 1e-4f);
            Assert.AreEqual(1f, cards.ModifiersFor(B).PowerScale, "effects only on the shooter");
        }

        [Test]
        public void OneCardPerTurn()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.DoublePoints);
            cards.Give(A, CardId.ExtraTime);
            cards.Give(B, CardId.WeakArm);
            cards.Give(B, CardId.ShakyHands);
            cards.Give(C, CardId.HurryUp);
            cards.StartTurn();

            Assert.IsTrue(cards.Play(A, CardId.DoublePoints, A));
            Assert.IsFalse(cards.Play(A, CardId.ExtraTime, A), "no second buff per turn");
            Assert.IsFalse(cards.HasPlayable(A, A));
            Assert.IsTrue(cards.Play(B, CardId.WeakArm, A));
            Assert.IsFalse(cards.Play(B, CardId.ShakyHands, A), "no second debuff per turn");
            Assert.IsTrue(cards.Play(C, CardId.HurryUp, A), "each opponent has their own one card");

            cards.StartTurn();
            Assert.IsTrue(cards.CanPlay(B, CardId.ShakyHands, A), "allowed again next turn");
        }

        [Test]
        public void Durations_CountTargetTurns()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.DoublePoints);
            cards.Give(A, CardId.LongSight);
            cards.Give(B, CardId.WeakArm);
            cards.Play(A, CardId.DoublePoints, A);
            cards.StartTurn(); // to check durations — as if these were different turns
            cards.Play(A, CardId.LongSight, A);
            cards.Play(B, CardId.WeakArm, A);

            cards.EndTurn(B); // someone else's turn changes nothing
            Assert.AreEqual(3, cards.EffectsOn(A).Count());

            cards.EndShot(A); // the shot is played — x2 is over, the rest stays
            Assert.AreEqual(1, cards.ModifiersFor(A).PointsMultiplier, "Double Points lasts one shot");
            Assert.AreEqual(ShotModifiers.WeakArmScale, cards.ModifiersFor(A).PowerScale, 1e-4f);

            cards.EndTurn(A); // A's turn is over
            var m = cards.ModifiersFor(A);
            Assert.AreEqual(1f, m.PowerScale, 1e-4f, "Weak Arm ended after one turn");
            Assert.AreEqual(ShotModifiers.LongSightScale, m.AimLineScale, 1e-4f);
            for (int i = 0; i < 10; i++) cards.EndTurn(A);
            Assert.AreEqual(ShotModifiers.LongSightScale, cards.ModifiersFor(A).AimLineScale, 1e-4f, "Long Sight — whole game");
        }

        [Test]
        public void Limits_PerGame()
        {
            Assert.AreEqual(2, CardCatalog.Get(CardId.LongSight).MaxPerGame);
            Assert.AreEqual(2, CardCatalog.Get(CardId.ExtraTime).MaxPerGame);
            Assert.AreEqual(1, CardCatalog.Get(CardId.SafetyNet).MaxPerGame);
            Assert.AreEqual(2, CardCatalog.Get(CardId.HurryUp).MaxPerGame);
            foreach (var id in new[] { CardId.MagnetPockets, CardId.DoublePoints, CardId.BlindAim, CardId.WeakArm,
                         CardId.ShakyHands, CardId.SkipTurn, CardId.BrickWall })
                Assert.AreEqual(0, CardCatalog.Get(id).MaxPerGame, $"{id} — unlimited");
        }

        [Test]
        public void LimitedCards_StopAppearingAfterLimit()
        {
            // many drafts: the player takes the limited card whenever it comes up and "spends" it at once
            var cards = new MatchCards(Rules, new[] { A });
            var rng = new System.Random(4);
            var limited = new[] { CardId.LongSight, CardId.ExtraTime, CardId.SafetyNet, CardId.HurryUp };
            for (int round = 0; round < 300; round++)
            {
                cards.StartDraft(rng);
                while (cards.PendingDraft.Contains(A))
                {
                    var offer = cards.Offer(A);
                    foreach (var c in offer)
                        if (!cards.CanReceive(A, c)) Assert.Fail($"{c} offered beyond the limit");
                    int pick = offer.ToList().FindIndex(c => limited.Contains(c));
                    cards.Pick(A, pick >= 0 ? pick : 0);
                }

                foreach (var c in cards.Hand(A).ToList())
                {
                    cards.Play(A, c, CardCatalog.Get(c).Kind == CardKind.Buff ? A : B, pocket: 0);
                    cards.StartTurn();
                }

                cards.EndTurn(A);
                cards.EndTurn(B);
            }

            foreach (var c in limited)
                Assert.AreEqual(CardCatalog.Get(c).MaxPerGame, cards.TimesReceived(A, c), $"{c} received exactly as many times as allowed");
            Assert.Greater(cards.TimesReceived(A, CardId.DoublePoints) + cards.TimesReceived(A, CardId.MagnetPockets), 0);
        }

        [Test]
        public void OnlyTimeAndSightCardsStack()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.LongSight);
            cards.Give(A, CardId.LongSight);
            cards.Give(A, CardId.ExtraTime);
            cards.Give(B, CardId.HurryUp);
            cards.Give(C, CardId.HurryUp);
            cards.Give(B, CardId.BlindAim);

            cards.Play(A, CardId.LongSight, A);
            cards.Play(B, CardId.HurryUp, A);
            cards.Play(C, CardId.HurryUp, A);
            cards.StartTurn();
            Assert.IsTrue(cards.Play(A, CardId.LongSight, A), "a second Long Sight is allowed, it stacks");
            cards.StartTurn();
            cards.Play(A, CardId.ExtraTime, A);

            var m = cards.ModifiersFor(A);
            Assert.AreEqual(ShotModifiers.LongSightScale * ShotModifiers.LongSightScale, m.AimLineScale, 1e-4f);
            // two Hurry Ups stack; then Extra Time cancels one of them (it isn't added on top)
            Assert.AreEqual(-ShotModifiers.HurryUpSeconds, m.TimeBonusSeconds, 1e-4f);
        }

        [Test]
        public void TimeCards_WorkForWholeGame()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.ExtraTime);
            cards.Give(B, CardId.HurryUp);
            cards.Play(A, CardId.ExtraTime, A);
            cards.Play(B, CardId.HurryUp, A);
            cards.Give(B, CardId.HurryUp);
            cards.StartTurn();
            cards.Play(B, CardId.HurryUp, A); // the first Hurry Up only cancelled Extra Time; this one stays
            for (int i = 0; i < 5; i++) cards.EndTurn(A);
            Assert.AreEqual(-ShotModifiers.HurryUpSeconds, cards.ModifiersFor(A).TimeBonusSeconds, 1e-4f);
        }

        [Test]
        public void SameCard_DoesNotStack()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.DoublePoints);
            cards.Give(A, CardId.DoublePoints);
            cards.Give(A, CardId.ExtraTime);
            cards.Give(B, CardId.WeakArm);
            cards.Give(C, CardId.WeakArm);
            cards.StartTurn();

            Assert.IsTrue(cards.Play(A, CardId.DoublePoints, A));
            Assert.IsTrue(cards.Play(B, CardId.WeakArm, A));
            Assert.IsFalse(cards.CanPlay(C, CardId.WeakArm, A), "no second Weak Arm on the same player");
            cards.StartTurn();
            Assert.IsFalse(cards.CanPlay(A, CardId.DoublePoints, A), "no second x2 while x2 is active");
            Assert.AreEqual(2, cards.ModifiersFor(A).PointsMultiplier);
            Assert.IsTrue(cards.CanPlay(A, CardId.ExtraTime, A), "another card is allowed");

            cards.EndShot(A); // x2 is over after the shot
            cards.StartTurn();
            Assert.IsTrue(cards.CanPlay(A, CardId.DoublePoints, A), "allowed again after it ends");
            Assert.IsTrue(cards.CanPlay(C, CardId.WeakArm, B), "allowed on another player");
        }

        [Test]
        public void LongSight_CancelsBlindAim()
        {
            var cards = ThreePlayers();
            cards.Give(B, CardId.BlindAim);
            cards.Give(A, CardId.LongSight);
            cards.Play(B, CardId.BlindAim, A);
            Assert.AreEqual(0f, cards.ModifiersFor(A).AimLineScale, "Blind Aim alone hides the line");
            cards.Play(A, CardId.LongSight, A);
            Assert.AreEqual(ShotModifiers.LongSightScale, cards.ModifiersFor(A).AimLineScale, 1e-4f, "Long Sight cancels Blind Aim");
        }

        [Test]
        public void Magnet_LastsOneShot_OtherEffectsWholeTurn()
        {
            var cards = ThreePlayers();
            cards.Give(A, CardId.MagnetPockets);
            cards.Give(B, CardId.WeakArm);
            cards.Play(A, CardId.MagnetPockets, A);
            cards.Play(B, CardId.WeakArm, A);
            Assert.IsTrue(cards.ModifiersFor(A).MagnetPockets);

            cards.EndShot(A); // potted — the turn goes on, but the magnet is already over
            Assert.IsFalse(cards.ModifiersFor(A).MagnetPockets);
            Assert.AreEqual(ShotModifiers.WeakArmScale, cards.ModifiersFor(A).PowerScale, 1e-4f, "turn effects stay");
        }

        [Test]
        public void SkipTurn_PendingUntilTurnEnds()
        {
            var cards = ThreePlayers();
            cards.Give(B, CardId.SkipTurn);
            Assert.IsTrue(cards.Play(B, CardId.SkipTurn, A));
            Assert.IsTrue(cards.SkipPending(A));
            Assert.IsFalse(cards.SkipPending(B));
            cards.EndTurn(A);
            Assert.IsFalse(cards.SkipPending(A));
        }

        [Test]
        public void BrickWall_NeedsPocket_SetsMask()
        {
            var cards = ThreePlayers();
            cards.Give(B, CardId.BrickWall);
            Assert.IsFalse(cards.Play(B, CardId.BrickWall, A), "not without a pocket");
            Assert.IsTrue(cards.Play(B, CardId.BrickWall, A, pocket: 4));
            Assert.AreEqual(1 << 4, cards.ModifiersFor(A).WallMask);
            cards.EndTurn(A);
            Assert.AreEqual(0, cards.ModifiersFor(A).WallMask, "the wall lasts one turn");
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
            var mods = ShotModifiers.From(new[] { new CardEffect { Card = CardId.DoublePoints, Target = A, TurnsLeft = 1 } });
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
            var mods = ShotModifiers.From(new[] { new CardEffect { Card = CardId.SafetyNet, Target = A, TurnsLeft = CardDefinition.WholeGame } });
            var r = MatchRules.EvaluateShot(Rules, A, new int[0], true, 15, mods);
            Assert.AreEqual(FoulKind.CueBallPocketed, r.Foul);
            Assert.AreEqual(0, r.Penalty);
            Assert.IsTrue(r.RespotCueBall);
            Assert.IsFalse(r.ExtraTurn, "nothing potted: no penalty, but the turn passes");
            state.Apply(r);
            Assert.AreEqual(3, roster.Players[0].Score);
            Assert.AreNotEqual(roster.Players[0], state.Current, "the turn passed");
            Assert.AreEqual("Cue ball pocketed — Safety Net: no penalty, next player", r.Describe());

            // potted a ball and the cue ball together — the ball counts and the shooter goes on
            var r2 = MatchRules.EvaluateShot(Rules, A, new[] { 7 }, true, 14, mods);
            Assert.IsTrue(r2.ExtraTurn);
            Assert.AreEqual(1, r2.PointsGained);

            // touched a ball, nothing potted, the cue ball dropped — no penalty, no point, the shooter goes on
            var r3 = MatchRules.EvaluateShot(Rules, A, new int[0], true, 15, mods, touchedBall: true);
            Assert.IsTrue(r3.ExtraTurn);
            Assert.AreEqual(0, r3.PointsGained);
            Assert.AreEqual(0, r3.Penalty);
            Assert.AreEqual("Cue ball pocketed — Safety Net: no penalty, shoot again", r3.Describe());

            // without Safety Net touching a ball changes nothing — still a foul
            var r4 = MatchRules.EvaluateShot(Rules, A, new int[0], true, 15, null, touchedBall: true);
            Assert.IsFalse(r4.ExtraTurn);
            Assert.AreEqual(Rules.FoulPenalty, r4.Penalty);
        }

        [Test]
        public void SkipTurnResult_PassesTurn()
        {
            var (roster, state) = Match3();
            var r = MatchRules.SkipTurn(A);
            state.Apply(r);
            Assert.AreEqual(roster.Players[1], state.Current);
            Assert.AreEqual("Turn skipped!", r.Describe());
        }

        [Test]
        public void RoundNumber_GrowsAfterEveryoneHadATurn()
        {
            var (_, state) = Match3();
            Assert.AreEqual(1, state.RoundNumber);
            state.Apply(MatchRules.EvaluateShot(Rules, A, new[] { 1 }, false, 14)); // potted — the turn goes on
            state.Apply(MatchRules.EvaluateShot(Rules, A, new int[0], false, 14));
            state.Apply(MatchRules.EvaluateShot(Rules, B, new int[0], false, 14));
            Assert.AreEqual(1, state.RoundNumber);
            state.Apply(MatchRules.EvaluateShot(Rules, C, new int[0], false, 14));
            Assert.AreEqual(2, state.RoundNumber, "back to the first player — a new round");
        }

        // ------------------------------------------------------------------ physics

        /// <summary>A shot: the cue ball drives ball 5 into a corner pocket. Returns the shot result and how far the ball fell short of the pocket mouth.</summary>
        private static (ShotOutcome outcome, float left) MagnetShot(float power, float pull)
        {
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            var mouth = TableColliders.PocketMouths(spec)[2].Target;
            Object.DestroyImmediate(spec);
            var dir = mouth.normalized;
            using var rig = new TableRig(x: 50f);
            var ball = rig.Add(5, mouth - dir * 0.35f);
            rig.Add(0, mouth - dir * 0.65f);
            rig.Init();
            var fx = TableEffects.None;
            fx.PocketPull = pull;
            rig.Table.Effects = fx;
            rig.Table.Strike(Mathf.Atan2(dir.y, dir.x), power);
            var outcome = rig.Table.RunToRest();
            return (outcome, Vector2.Dot(mouth - rig.Pos(ball), dir));
        }

        [Test]
        public void MagnetPockets_PullsBallIn_AndItCounts()
        {
            // pick the power: without the magnet ball 5 stops 3–6 cm short of the pocket mouth
            float lo = 0f, hi = 0.4f, power = 0f;
            for (int i = 0; i < 30; i++)
            {
                power = (lo + hi) / 2f;
                var (o, left) = MagnetShot(power, 0f);
                if (o.PocketedBalls.Contains(5) || left < 0.03f) hi = power;
                else if (left > 0.06f) lo = power;
                else break;
            }

            var without = MagnetShot(power, 0f);
            Assert.IsEmpty(without.outcome.PocketedBalls, $"without the magnet the ball falls short (left {without.left:0.000} m)");
            var with = MagnetShot(power, TablePhysics.MagnetPull);
            CollectionAssert.Contains(with.outcome.PocketedBalls, 5, $"with the magnet the ball drops (left {with.left:0.000} m)");
            Assert.IsFalse(with.outcome.CueBallPocketed);

            // by the rules: points count, the turn goes on, the magnet is removed after the shot
            var cards = ThreePlayers();
            cards.Give(A, CardId.MagnetPockets);
            cards.Play(A, CardId.MagnetPockets, A);
            var r = MatchRules.EvaluateShot(Rules, A, with.outcome.PocketedBalls, with.outcome.CueBallPocketed, 14, cards.ModifiersFor(A));
            Assert.AreEqual(1, r.PointsGained);
            Assert.IsTrue(r.ExtraTurn, "potted with the magnet — shoots again");
            cards.EndShot(A);
            Assert.IsFalse(cards.ModifiersFor(A).MagnetPockets, "the next shot has no magnet");
        }

        [Test]
        public void MagnetPockets_DoesNotPullCueBall()
        {
            // The cue ball rolls toward a pocket and stops just short — with the magnet it still doesn't drop (otherwise a foul).
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            var mouth = TableColliders.PocketMouths(spec)[2].Target;
            Object.DestroyImmediate(spec);
            var dir = mouth.normalized;
            float angle = Mathf.Atan2(dir.y, dir.x);

            (bool pocketed, float left) Run(float power, float pull)
            {
                using var rig = new TableRig(x: 50f);
                var cue = rig.Add(0, mouth - dir * 0.5f);
                rig.Init();
                var fx = TableEffects.None;
                fx.PocketPull = pull;
                rig.Table.Effects = fx;
                rig.Table.Strike(angle, power);
                return (rig.Table.RunToRest().CueBallPocketed, Vector2.Dot(mouth - rig.Pos(cue), dir));
            }

            float lo = 0f, hi = 0.3f, power = 0f;
            for (int i = 0; i < 30; i++)
            {
                power = (lo + hi) / 2f;
                var (pocketed, left) = Run(power, 0f);
                if (pocketed || left < 0.03f) hi = power;
                else if (left > 0.06f) lo = power;
                else break;
            }

            var without = Run(power, 0f);
            var with = Run(power, TablePhysics.MagnetPull);
            Assert.IsFalse(with.pocketed, "the magnet doesn't pull the cue ball");
            Assert.AreEqual(without.left, with.left, 1e-4f);
        }

        [Test]
        public void MagnetPockets_DoesNotReachFar()
        {
            // The ball rolls past, far from the pockets (table center) — the magnet doesn't touch it.
            float Run(float pull)
            {
                using var rig = new TableRig(x: 50f);
                var ball = rig.Add(0, new Vector2(-0.6f, 0f));
                rig.Init();
                var fx = TableEffects.None;
                fx.PocketPull = pull;
                rig.Table.Effects = fx;
                rig.Table.Strike(0f, 0.15f);
                rig.Table.RunToRest();
                return rig.Pos(ball).y;
            }

            Assert.AreEqual(Run(0f), Run(TablePhysics.MagnetPull), 1e-4f);
        }

        [Test]
        public void BrickWall_BlocksPocket()
        {
            // A straight shot into a corner pocket: without a wall — the ball drops, with a wall — it bounces back.
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            var mouth = TableColliders.PocketMouths(spec)[1].Target;
            Object.DestroyImmediate(spec);
            var dir = mouth.normalized;
            float angle = Mathf.Atan2(dir.y, dir.x);

            bool Run(int wallMask)
            {
                using var rig = new TableRig(x: 50f);
                rig.Add(0, mouth - dir * 0.4f);
                rig.Init();
                var fx = TableEffects.None;
                fx.WallMask = wallMask;
                rig.Table.Effects = fx;
                rig.Table.Strike(angle, 0.18f);
                return rig.Table.RunToRest().CueBallPocketed;
            }

            Assert.IsTrue(Run(0), "without a wall the ball drops");
            Assert.IsFalse(Run(1 << 1), "the wall blocks the pocket");
            Assert.IsTrue(Run(1 << 3), "a wall at another pocket doesn't matter");
        }

        [Test]
        public void PowerScale_ChangesShotSpeed()
        {
            using var rig = new TableRig(40f, 20f, x: 50f);
            var ball = rig.Add(0, Vector2.zero);
            rig.Init();
            var fx = TableEffects.None;
            fx.PowerScale = ShotModifiers.WeakArmScale;
            rig.Table.Effects = fx;
            rig.Table.Strike(0f, 0.5f);
            Assert.AreEqual(rig.Settings.SpeedForPower(0.5f) * ShotModifiers.WeakArmScale, ball.PlanarVelocity.magnitude, 1e-3f);
        }
    }
}
