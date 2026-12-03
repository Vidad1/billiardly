using System.Linq;
using NUnit.Framework;
using PocketHex.Core;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Tests
{
    /// <summary>The 9 cards of block 17: rules (Steady Hands, Steal, teams), pocket size, Bad Angle.</summary>
    public class NewCardsTests
    {
        private static readonly GameRules Rules = new GameRules();
        private static readonly PlayerId A = new PlayerId(0), B = new PlayerId(1), C = new PlayerId(2), D = new PlayerId(3);

        [SetUp]
        public void Defaults() => CardCatalog.Configure(null);

        [Test]
        public void Ratings_GiveDraftWeights()
        {
            Assert.AreEqual(0.625f, CardCatalog.Get(CardId.Trajectory).DraftWeight, 1e-4f, "rating 7");
            Assert.AreEqual(0.5f, CardCatalog.Get(CardId.SteadyHands).DraftWeight, 1e-4f, "rating 8");
            Assert.AreEqual(0.875f, CardCatalog.Get(CardId.TinyPockets).DraftWeight, 1e-4f, "rating 5");
            Assert.AreEqual(CardKind.Buff, CardCatalog.Get(CardId.Steal).Kind);
            Assert.AreEqual(CardKind.Debuff, CardCatalog.Get(CardId.BadAngle).Kind);
            Assert.IsFalse(CardCatalog.Get(CardId.Fog).OneShot, "Fog lasts the whole turn");
            foreach (var c in CardCatalog.All)
                if (c.Kind == CardKind.Debuff) Assert.IsFalse(c.OneShot, $"{c.Name}: every debuff lasts the whole turn");
        }

        [Test]
        public void SteadyHands_RemovesAndBlocksThreeDebuffs()
        {
            var cards = new MatchCards(Rules, new[] { A, B, C });
            cards.Give(B, CardId.WeakArm);
            cards.Give(C, CardId.BlindAim);
            cards.Give(C, CardId.HurryUp);
            cards.Give(A, CardId.SteadyHands);
            cards.StartTurn();
            Assert.IsTrue(cards.Play(B, CardId.WeakArm, A));
            Assert.IsTrue(cards.Play(A, CardId.SteadyHands, A));
            Assert.AreEqual(1f, cards.ModifiersFor(A).PowerScale, 1e-4f, "Weak Arm is removed");
            Assert.IsFalse(cards.CanPlay(C, CardId.BlindAim, A), "Blind Aim can't be played on a steady shooter");
            Assert.IsTrue(cards.CanPlay(C, CardId.HurryUp, A), "other debuffs still can");
        }

        [Test]
        public void SteadyHands_AlsoRemovesMouseInverseAndShakyHands()
        {
            var cards = new MatchCards(Rules, new[] { A, B, C });
            cards.Give(B, CardId.MouseInverse);
            cards.Give(C, CardId.ShakyHands);
            cards.Give(A, CardId.SteadyHands);
            cards.StartTurn();
            Assert.IsTrue(cards.Play(B, CardId.MouseInverse, A));
            Assert.IsTrue(cards.Play(C, CardId.ShakyHands, A));
            Assert.IsTrue(cards.ModifiersFor(A).InvertAim);
            Assert.IsTrue(cards.Play(A, CardId.SteadyHands, A));
            var m = cards.ModifiersFor(A);
            Assert.IsFalse(m.InvertAim, "Mouse Inverse is removed");
            Assert.AreEqual(0f, m.AimWobbleDegrees, 1e-4f, "Shaky Hands is removed");
        }

        [Test]
        public void AfterAPot_TheShooterMayPlayAnotherBuff_DebuffsStayOncePerTurn()
        {
            var cards = new MatchCards(Rules, new[] { A, B, C });
            cards.Give(A, CardId.BigPockets);
            cards.Give(A, CardId.DoublePoints);
            cards.Give(B, CardId.WeakArm);
            cards.Give(B, CardId.Fog);
            cards.StartTurn();
            Assert.IsTrue(cards.Play(B, CardId.WeakArm, A), "the turn's debuff");
            Assert.IsTrue(cards.Play(A, CardId.BigPockets, A), "the turn's buff");
            Assert.IsFalse(cards.CanPlay(A, CardId.DoublePoints, A), "one card per window");
            cards.EndShot(A); // the shot potted a ball: one-shot Big Pockets is gone
            cards.StartShot(A);
            cards.WindowKind = CardKind.Buff;
            Assert.IsTrue(cards.Play(A, CardId.DoublePoints, A), "another buff before the next shot");
            Assert.AreEqual(1f, cards.ModifiersFor(A).PocketScale, 1e-4f, "the first shot's Big Pockets doesn't carry over");
            Assert.IsFalse(cards.CanPlay(B, CardId.Fog, A), "no second debuff in the turn");
        }

        [Test]
        public void Steal_TakesACard_SameOnEveryCopy()
        {
            CardId Run()
            {
                var cards = new MatchCards(Rules, new[] { A, B, C }) { StealSeed = 42 };
                cards.Give(A, CardId.Steal);
                cards.Give(B, CardId.SkipTurn);
                cards.Give(B, CardId.Fog);
                cards.Give(C, CardId.ExtraTime);
                cards.StartTurn();
                Assert.IsTrue(cards.Play(A, CardId.Steal, A));
                Assert.AreEqual(1, cards.Hand(A).Count, "the stolen card is in the thief's hand");
                Assert.AreEqual(2, cards.Hand(B).Count + cards.Hand(C).Count, "one card left the victims");
                return cards.LastStolen;
            }

            Assert.AreEqual(Run(), Run(), "online all copies steal the same card");
        }

        [Test]
        public void Window_DebuffsFirst_ThenBuffs()
        {
            var cards = new MatchCards(Rules, new[] { A, B });
            cards.Give(A, CardId.ExtraTime);   // the shooter's buff
            cards.Give(B, CardId.WeakArm);     // the opponent's debuff
            cards.WindowKind = CardKind.Debuff;
            Assert.IsFalse(cards.HasPlayable(A, A), "the shooter waits while the opponents choose debuffs");
            Assert.IsTrue(cards.Play(B, CardId.WeakArm, A));
            cards.WindowKind = CardKind.Buff;
            Assert.IsFalse(cards.HasPlayable(B, A));
            Assert.IsTrue(cards.Play(A, CardId.ExtraTime, A), "then the shooter answers with a buff");
        }

        [Test]
        public void Steal_SkipsCardsTheThiefCantUse()
        {
            var cards = new MatchCards(Rules, new[] { A, B });
            cards.Give(A, CardId.SafetyNet);
            cards.StartTurn();
            Assert.IsTrue(cards.Play(A, CardId.SafetyNet, A), "A's Safety Net is on for the whole game");
            cards.Give(A, CardId.Steal);
            cards.Give(B, CardId.SafetyNet);
            cards.StartTurn();
            Assert.IsFalse(cards.CanPlay(A, CardId.Steal, A), "a second Safety Net is of no use to A");
            cards.Give(B, CardId.WeakArm);
            Assert.IsTrue(cards.Play(A, CardId.Steal, A));
            Assert.AreEqual(CardId.WeakArm, cards.LastStolen, "Steal takes the usable card");
        }

        [Test]
        public void DoublePoints_MoreLikely_WhenFarBehind()
        {
            var scores = new System.Collections.Generic.Dictionary<PlayerId, int> { [A] = 9, [B] = 4, [C] = 5 };
            var cards = new MatchCards(Rules, new[] { A, B, C }) { ScoreOf = p => scores[p] };
            Assert.AreEqual(1.2f, cards.CatchUpScale(B), 1e-4f, "5 behind the leader");
            Assert.AreEqual(1f, cards.CatchUpScale(C), 1e-4f, "exactly 4 behind — no bonus");
            Assert.AreEqual(1f, cards.CatchUpScale(A), 1e-4f, "the leader");
        }

        [Test]
        public void Steal_CantTakeAnotherSteal()
        {
            var cards = new MatchCards(Rules, new[] { A, B });
            cards.Give(A, CardId.Steal);
            cards.Give(B, CardId.Steal);
            cards.StartTurn();
            Assert.IsFalse(cards.CanPlay(A, CardId.Steal, A), "B holds only a Steal — nothing to take");
            cards.Give(B, CardId.Fog);
            Assert.IsTrue(cards.Play(A, CardId.Steal, A));
            Assert.AreEqual(CardId.Fog, cards.LastStolen);
        }

        [Test]
        public void Steal_NeedsAVictim()
        {
            var cards = new MatchCards(Rules, new[] { A, B });
            cards.Give(A, CardId.Steal);
            cards.StartTurn();
            Assert.IsFalse(cards.CanPlay(A, CardId.Steal, A), "the opponent has no cards");
        }

        [Test]
        public void Teams_BuffOnTeammate_NoDebuffOnTeammate()
        {
            var cards = new MatchCards(Rules, new[] { A, B, C, D }) { TeamOf = p => p.Value % 2 }; // A+C vs B+D
            cards.Give(C, CardId.ExtraTime);
            cards.Give(C, CardId.WeakArm);
            cards.Give(B, CardId.ExtraTime);
            cards.Give(A, CardId.Steal);
            cards.StartTurn();
            Assert.IsTrue(cards.CanPlay(C, CardId.ExtraTime, A), "a teammate can give a buff");
            Assert.IsFalse(cards.CanPlay(C, CardId.WeakArm, A), "no debuffs on your own team");
            Assert.IsFalse(cards.CanPlay(B, CardId.ExtraTime, A), "an opponent can't give a buff");
            Assert.IsTrue(cards.Play(C, CardId.ExtraTime, A));
            Assert.IsFalse(cards.Hand(C).Contains(CardId.ExtraTime), "the buff is spent — it can't be used again");
            Assert.IsTrue(cards.StealVictims(A).All(v => v.Value % 2 == 1), "Steal takes only from the other team");
        }

        [Test]
        public void BadAngle_NeedsASide()
        {
            var cards = new MatchCards(Rules, new[] { A, B });
            cards.Give(B, CardId.BadAngle);
            cards.StartTurn();
            Assert.IsFalse(cards.Play(B, CardId.BadAngle, A, -1));
            Assert.IsTrue(cards.Play(B, CardId.BadAngle, A, 2));
            Assert.AreEqual(2, cards.ModifiersFor(A).AllowedSide);
        }

        [Test]
        public void PocketCards_Modifiers()
        {
            var big = ShotModifiers.From(new[] { new CardEffect { Card = CardId.BigPockets, Target = A, TurnsLeft = 1 } });
            var tiny = ShotModifiers.From(new[] { new CardEffect { Card = CardId.TinyPockets, Target = A, TurnsLeft = 1 } });
            Assert.AreEqual(1.3f, big.PocketScale, 1e-4f);
            Assert.AreEqual(0.8f, tiny.PocketScale, 1e-4f);
            var both = ShotModifiers.From(new[]
            {
                new CardEffect { Card = CardId.TinyPockets, Target = A, TurnsLeft = 1 }, new CardEffect { Card = CardId.BigPockets, Target = A, TurnsLeft = 1 },
            });
            Assert.AreEqual(1f, both.PocketScale, 1e-4f, "Big and Tiny Pockets cancel out");
        }

        [Test]
        public void BadAngle_AnglesFromOneSide()
        {
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            // the cue ball in the middle, shooting toward +x: the cue lies toward −x — the left side (0)
            Assert.IsTrue(SeatLayout.AngleFromSide(spec, 0.35f, Vector2.zero, 0f, 0));
            Assert.IsFalse(SeatLayout.AngleFromSide(spec, 0.35f, Vector2.zero, 0f, 2));
            float clamped = SeatLayout.ClampAngleToSide(spec, 0.35f, Vector2.zero, 0f, 2);
            Assert.IsTrue(SeatLayout.AngleFromSide(spec, 0.35f, Vector2.zero, clamped, 2), "the clamped angle is allowed");
            Object.DestroyImmediate(spec);
        }

        // ------------------------------------------------------------------ physics: pocket size

        /// <summary>A straight roll into the side pocket at +y (or right beside it), offset x from its middle.</summary>
        private static bool RollIntoSidePocket(float offset, float scale)
        {
            using var rig = new TableRig(x: 60f);
            var pockets = TableColliders.PocketCenters(rig.Spec);
            int side = Enumerable.Range(0, pockets.Length).First(i => Mathf.Abs(pockets[i].x) < 0.01f && pockets[i].y > 0f);
            var mid = (TableColliders.PocketMouths(rig.Spec)[side].JawA + TableColliders.PocketMouths(rig.Spec)[side].JawB) / 2f;
            rig.Add(0, new Vector2(mid.x + offset, rig.Spec.HalfWidth - 0.35f));
            rig.Init();
            var fx = TableEffects.None;
            fx.PocketScale = scale;
            rig.Table.Effects = fx;
            rig.Table.Strike(Mathf.PI / 2f, 0.2f);
            return rig.Table.RunToRest().CueBallPocketed;
        }

        [Test]
        public void TinyPockets_BlockABallNearTheJaw()
        {
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            float half = spec.sidePocketMouth / 2f, r = spec.ballRadius;
            Object.DestroyImmediate(spec);
            float offset = half * 0.8f - r; // fits the normal mouth, not the narrow one
            Assert.IsTrue(RollIntoSidePocket(offset, 1f), "the normal pocket takes it");
            Assert.IsFalse(RollIntoSidePocket(offset, 0.6f), "the narrowed pocket doesn't");
            Assert.IsTrue(RollIntoSidePocket(0f, 0.8f), "the middle still goes in");
        }

        [Test]
        public void BigPockets_TakeABallBesideTheJaw()
        {
            var spec = ScriptableObject.CreateInstance<TableSettings>();
            float half = spec.sidePocketMouth / 2f, r = spec.ballRadius;
            Object.DestroyImmediate(spec);
            float offset = half - r * 0.5f; // hits the normal jaw; the pulled-back jaws (×1.3) let it through
            Assert.IsFalse(RollIntoSidePocket(offset, 1f), "a normal pocket misses it");
            Assert.IsTrue(RollIntoSidePocket(offset, 1.3f), "a big pocket takes it");
        }
    }
}
