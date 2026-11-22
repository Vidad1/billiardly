using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PocketHex.Tests
{
    /// <summary>
    /// Physics tests on real PhysX: a table with balls is created far from the scene (x = 1000),
    /// shots are "played out" instantly via TablePhysics.Step.
    /// </summary>
    public class BallPhysicsTests
    {
        private static float Energy(TablePhysics t) => t.Balls.Where(b => !b.Pocketed)
            .Sum(b => b.Body.linearVelocity.sqrMagnitude + 0.4f * b.Radius * b.Radius * b.Body.angularVelocity.sqrMagnitude);

        [Test]
        public void StraightShot_DistanceMatchesTheory()
        {
            using var rig = new TableRig(40f, 20f);
            var cue = rig.Add(0, new Vector2(-15f, 0f));
            rig.Init();
            Assert.IsTrue(rig.Table.Strike(0f, 0.3f));
            var outcome = rig.Table.RunToRest();

            var s = rig.Settings;
            float v0 = s.SpeedForPower(0.3f), vRoll = v0 * 5f / 7f, g = 9.81f;
            float expected = (v0 * v0 - vRoll * vRoll) / (2 * s.slidingFriction * g) + vRoll * vRoll / (2 * s.rollingFriction * g);
            float travelled = rig.Pos(cue).x + 15f;
            Assert.AreEqual(expected, travelled, expected * 0.03f, $"expected {expected:0.000} m, travelled {travelled:0.000} m");
            Assert.AreEqual(0f, rig.Pos(cue).y, 1e-3f);
            Assert.IsFalse(outcome.TimedOut);
        }

        [Test]
        public void HeadOn_StunShot_CueBallNearlyStops()
        {
            using var rig = new TableRig(40f, 20f);
            var cue = rig.Add(0, Vector2.zero);
            var obj = rig.Add(1, new Vector2(rig.Spec.ballRadius * 2 + 0.01f, 0f));
            rig.Init();
            rig.Table.Strike(0f, 0.6f);
            var outcome = rig.Table.RunToRest();
            Assert.AreEqual(1, outcome.FirstContactBall);
            Assert.Less(rig.Pos(cue).x, 0.1f, "after a head-on hit without spin the cue ball almost stops");
            Assert.Greater(rig.Pos(obj).x, 1f, "the object ball moved forward");
        }

        [Test]
        public void HeadOn_RollingCueBall_FollowsThrough()
        {
            using var rig = new TableRig(40f, 20f);
            var cue = rig.Add(0, new Vector2(-1.5f, 0f));
            var obj = rig.Add(1, Vector2.zero);
            rig.Init();
            rig.Table.Strike(0f, 0.35f);
            rig.Table.RunToRest();
            Assert.Greater(rig.Pos(cue).x, 0.1f, "follow: the cue ball rolls after the object ball");
            Assert.Greater(rig.Pos(obj).x, rig.Pos(cue).x);
        }

        [Test]
        public void HeadOn_DrawShot_CueBallComesBack()
        {
            using var rig = new TableRig(40f, 20f);
            var cue = rig.Add(0, new Vector2(-0.3f, 0f));
            rig.Add(1, Vector2.zero);
            rig.Init();
            rig.Table.Strike(0f, 0.6f, -1f);
            rig.Table.RunToRest();
            Assert.Less(rig.Pos(cue).x, -0.4f, "draw: the cue ball came back");
        }

        [Test]
        public void Cushion_Rebound_StaysOnTable()
        {
            using var rig = new TableRig();
            var cue = rig.Add(0, Vector2.zero);
            rig.Init();
            rig.Table.Strike(0f, 0.6f);
            float maxX = float.MinValue;
            bool bounced = false;
            while (rig.Table.ShotInProgress)
            {
                rig.Table.Step(rig.Settings.FixedStep);
                maxX = Mathf.Max(maxX, rig.Pos(cue).x);
                if (cue.PlanarVelocity.x < 0f) bounced = true;
            }

            Assert.IsTrue(bounced, "the ball bounced off the short cushion");
            Assert.LessOrEqual(maxX, rig.Spec.HalfLength - rig.Spec.ballRadius + 0.003f, "the ball must not noticeably go into the cushion");
            Assert.IsFalse(cue.Pocketed);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void CornerPocket_StraightIn(int corner)
        {
            using var rig = new TableRig();
            // Shot along the corner bisector (45°), the way corner pockets are actually played.
            var target = TableColliders.PocketCenters(rig.Spec)[corner];
            var diagonal = new Vector2(Mathf.Sign(target.x), Mathf.Sign(target.y)).normalized;
            var start = target - diagonal * 0.6f;
            var cue = rig.Add(0, start);
            rig.Init();
            var d = target - start;
            rig.Table.Strike(Mathf.Atan2(d.y, d.x), 0.5f);
            var outcome = rig.Table.RunToRest();
            Assert.IsTrue(cue.Pocketed, $"cue ball at {rig.Pos(cue)}");
            Assert.AreEqual(corner, cue.PocketIndex);
            Assert.IsTrue(outcome.CueBallPocketed);
        }

        [TestCase(4)]
        [TestCase(5)]
        public void SidePocket_StraightIn(int pocket)
        {
            using var rig = new TableRig();
            float dir = pocket == 4 ? -1f : 1f;
            rig.Add(0, new Vector2(0f, -dir * 0.3f));
            var ball = rig.Add(7, Vector2.zero);
            rig.Init();
            rig.Table.Strike(dir * Mathf.PI / 2f, 0.45f);
            var outcome = rig.Table.RunToRest();
            Assert.AreEqual(7, outcome.FirstContactBall);
            Assert.IsTrue(ball.Pocketed, $"ball at {rig.Pos(ball)}");
            Assert.AreEqual(pocket, ball.PocketIndex);
            CollectionAssert.AreEqual(new[] { 7 }, outcome.PocketedBalls);
        }

        [Test]
        public void Break_NoEscapesNoOverlapsAndFinishes()
        {
            using var rig = new TableRig();
            rig.AddRack();
            rig.Init();
            var start = rig.Table.Balls.ToDictionary(b => b.Number, b => rig.Pos(b));
            var sw = Stopwatch.StartNew();
            rig.Table.Strike(0f, 1f);

            float r = rig.Spec.ballRadius;
            int steps = 0;
            float worstOverlap = 0f;
            while (rig.Table.ShotInProgress)
            {
                rig.Table.Step(rig.Settings.FixedStep);
                steps++;
                var onTable = rig.Table.Balls.Where(b => !b.Pocketed).ToList();
                foreach (var b in onTable)
                {
                    var p = rig.Pos(b);
                    Assert.Less(Mathf.Abs(p.x), rig.Spec.HalfLength + r, $"step {steps}: ball {b.Number} past the cushion");
                    Assert.Less(Mathf.Abs(p.y), rig.Spec.HalfWidth + r, $"step {steps}: ball {b.Number} past the cushion");
                }

                for (int i = 0; i < onTable.Count; i++)
                for (int j = i + 1; j < onTable.Count; j++)
                    worstOverlap = Mathf.Max(worstOverlap, 2 * r - Vector2.Distance(rig.Pos(onTable[i]), rig.Pos(onTable[j])));
            }

            UnityEngine.Debug.Log($"Break: {steps} steps, {steps * rig.Settings.FixedStep:0.0} s of play, {sw.ElapsedMilliseconds} ms of computing, max overlap {worstOverlap * 1000:0.00} mm");
            Assert.Less(worstOverlap, 0.003f, "balls must not noticeably overlap");
            Assert.Less(steps * rig.Settings.FixedStep, rig.Settings.maxShotSeconds);
            int moved = rig.Table.Balls.Count(b => b.Number != 0 && (b.Pocketed || Vector2.Distance(start[b.Number], rig.Pos(b)) > 0.05f));
            Assert.GreaterOrEqual(moved, 8, "the break broke the rack");
        }

        [Test]
        public void Energy_NeverIncreases()
        {
            using var rig = new TableRig();
            rig.AddRack();
            rig.Init();
            rig.Table.Strike(0.02f, 0.9f, 0.5f);
            rig.Table.Step(rig.Settings.FixedStep);
            float previous = Energy(rig.Table);
            while (rig.Table.ShotInProgress)
            {
                rig.Table.Step(rig.Settings.FixedStep);
                float e = Energy(rig.Table);
                Assert.LessOrEqual(e, previous * 1.001f + 1e-5f);
                previous = e;
            }
        }

        [Test]
        public void Strike_WhileMoving_Rejected()
        {
            using var rig = new TableRig();
            rig.AddRack();
            rig.Init();
            Assert.IsTrue(rig.Table.Strike(0f, 0.5f));
            rig.Table.Step(rig.Settings.FixedStep);
            Assert.IsFalse(rig.Table.Strike(0f, 0.5f));
        }

        [Test]
        public void Respot_FindsFreePlace()
        {
            using var rig = new TableRig();
            rig.Add(0, Vector2.zero);
            rig.Add(5, rig.Spec.HeadSpot);
            rig.Init();
            rig.Table.Respot(0, rig.Spec.HeadSpot);
            Assert.Greater(Vector2.Distance(rig.Pos(rig.Table.CueBall), rig.Spec.HeadSpot), rig.Spec.ballRadius * 2);
        }
    }
}
