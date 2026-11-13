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
    /// Тесты физики на настоящем PhysX: стол со шарами создаётся далеко от сцены (x = 1000),
    /// удары «проигрываются» мгновенно через TablePhysics.Step.
    /// </summary>
    public class BallPhysicsTests
    {
        private sealed class Rig : IDisposable
        {
            public readonly GameObject Root;
            public readonly TablePhysics Table;
            public readonly TableSettings Spec;
            public readonly BallPhysicsSettings Settings;
            private readonly Transform _balls;

            public Rig(float length = 2.24f, float width = 1.12f)
            {
                Spec = ScriptableObject.CreateInstance<TableSettings>();
                Spec.length = length;
                Spec.width = width;
                Settings = ScriptableObject.CreateInstance<BallPhysicsSettings>();
                Root = new GameObject("TestTable");
                Root.transform.position = new Vector3(1000f, 0f, 0f);
                TableColliders.Build(Root.transform, Spec);
                _balls = new GameObject("Balls").transform;
                _balls.SetParent(Root.transform, false);
                Table = Root.AddComponent<TablePhysics>();
                Table.Setup(Spec, Settings);
                Table.AutoStep = false;
            }

            public Ball Add(int number, Vector2 p)
            {
                var go = new GameObject($"Ball_{number}");
                go.transform.SetParent(_balls, false);
                go.AddComponent<Rigidbody>();
                go.AddComponent<SphereCollider>();
                var ball = go.AddComponent<Ball>();
                ball.SetNumber(number);
                go.transform.position = Root.transform.position + new Vector3(p.x, Spec.ballRadius, p.y);
                return ball;
            }

            public void AddRack()
            {
                foreach (var placement in RackLayout.Standard(Spec)) Add(placement.Number, placement.Position);
            }

            public void Init()
            {
                Table.Initialize();
                UnityEngine.Physics.SyncTransforms();
            }

            public Vector2 Pos(Ball b) => Table.ToTable(b.transform.position);

            public void Dispose()
            {
                Object.DestroyImmediate(Root);
                Object.DestroyImmediate(Spec);
                Object.DestroyImmediate(Settings);
            }
        }

        private static float Energy(TablePhysics t) => t.Balls.Where(b => !b.Pocketed)
            .Sum(b => b.Body.linearVelocity.sqrMagnitude + 0.4f * b.Radius * b.Radius * b.Body.angularVelocity.sqrMagnitude);

        [Test]
        public void StraightShot_DistanceMatchesTheory()
        {
            using var rig = new Rig(40f, 20f);
            var cue = rig.Add(0, new Vector2(-15f, 0f));
            rig.Init();
            Assert.IsTrue(rig.Table.Strike(0f, 0.3f));
            var outcome = rig.Table.RunToRest();

            var s = rig.Settings;
            float v0 = s.SpeedForPower(0.3f), vRoll = v0 * 5f / 7f, g = 9.81f;
            float expected = (v0 * v0 - vRoll * vRoll) / (2 * s.slidingFriction * g) + vRoll * vRoll / (2 * s.rollingFriction * g);
            float travelled = rig.Pos(cue).x + 15f;
            Assert.AreEqual(expected, travelled, expected * 0.03f, $"ожидалось {expected:0.000} м, прошёл {travelled:0.000} м");
            Assert.AreEqual(0f, rig.Pos(cue).y, 1e-3f);
            Assert.IsFalse(outcome.TimedOut);
        }

        [Test]
        public void HeadOn_StunShot_CueBallNearlyStops()
        {
            using var rig = new Rig(40f, 20f);
            var cue = rig.Add(0, Vector2.zero);
            var obj = rig.Add(1, new Vector2(rig.Spec.ballRadius * 2 + 0.01f, 0f));
            rig.Init();
            rig.Table.Strike(0f, 0.6f);
            var outcome = rig.Table.RunToRest();
            Assert.AreEqual(1, outcome.FirstContactBall);
            Assert.Less(rig.Pos(cue).x, 0.1f, "биток после лобового удара без вращения почти стоит");
            Assert.Greater(rig.Pos(obj).x, 1f, "прицельный шар уехал вперёд");
        }

        [Test]
        public void HeadOn_RollingCueBall_FollowsThrough()
        {
            using var rig = new Rig(40f, 20f);
            var cue = rig.Add(0, new Vector2(-1.5f, 0f));
            var obj = rig.Add(1, Vector2.zero);
            rig.Init();
            rig.Table.Strike(0f, 0.35f);
            rig.Table.RunToRest();
            Assert.Greater(rig.Pos(cue).x, 0.1f, "накат: биток катится за прицельным");
            Assert.Greater(rig.Pos(obj).x, rig.Pos(cue).x);
        }

        [Test]
        public void HeadOn_DrawShot_CueBallComesBack()
        {
            using var rig = new Rig(40f, 20f);
            var cue = rig.Add(0, new Vector2(-0.3f, 0f));
            rig.Add(1, Vector2.zero);
            rig.Init();
            rig.Table.Strike(0f, 0.6f, -1f);
            rig.Table.RunToRest();
            Assert.Less(rig.Pos(cue).x, -0.4f, "оттяжка: биток вернулся назад");
        }

        [Test]
        public void Cushion_Rebound_StaysOnTable()
        {
            using var rig = new Rig();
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

            Assert.IsTrue(bounced, "шар отскочил от короткого борта");
            Assert.LessOrEqual(maxX, rig.Spec.HalfLength - rig.Spec.ballRadius + 0.003f, "шар не должен заметно заходить в борт");
            Assert.IsFalse(cue.Pocketed);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void CornerPocket_StraightIn(int corner)
        {
            using var rig = new Rig();
            // Удар по биссектрисе угла (45°), как реально забивают в угловую лузу.
            var target = TableColliders.PocketCenters(rig.Spec)[corner];
            var diagonal = new Vector2(Mathf.Sign(target.x), Mathf.Sign(target.y)).normalized;
            var start = target - diagonal * 0.6f;
            var cue = rig.Add(0, start);
            rig.Init();
            var d = target - start;
            rig.Table.Strike(Mathf.Atan2(d.y, d.x), 0.5f);
            var outcome = rig.Table.RunToRest();
            Assert.IsTrue(cue.Pocketed, $"биток у {rig.Pos(cue)}");
            Assert.AreEqual(corner, cue.PocketIndex);
            Assert.IsTrue(outcome.CueBallPocketed);
        }

        [TestCase(4)]
        [TestCase(5)]
        public void SidePocket_StraightIn(int pocket)
        {
            using var rig = new Rig();
            float dir = pocket == 4 ? -1f : 1f;
            rig.Add(0, new Vector2(0f, -dir * 0.3f));
            var ball = rig.Add(7, Vector2.zero);
            rig.Init();
            rig.Table.Strike(dir * Mathf.PI / 2f, 0.45f);
            var outcome = rig.Table.RunToRest();
            Assert.AreEqual(7, outcome.FirstContactBall);
            Assert.IsTrue(ball.Pocketed, $"шар у {rig.Pos(ball)}");
            Assert.AreEqual(pocket, ball.PocketIndex);
            CollectionAssert.AreEqual(new[] { 7 }, outcome.PocketedBalls);
        }

        [Test]
        public void Break_NoEscapesNoOverlapsAndFinishes()
        {
            using var rig = new Rig();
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
                    Assert.Less(Mathf.Abs(p.x), rig.Spec.HalfLength + r, $"шаг {steps}: шар {b.Number} за бортом");
                    Assert.Less(Mathf.Abs(p.y), rig.Spec.HalfWidth + r, $"шаг {steps}: шар {b.Number} за бортом");
                }

                for (int i = 0; i < onTable.Count; i++)
                for (int j = i + 1; j < onTable.Count; j++)
                    worstOverlap = Mathf.Max(worstOverlap, 2 * r - Vector2.Distance(rig.Pos(onTable[i]), rig.Pos(onTable[j])));
            }

            UnityEngine.Debug.Log($"Разбой: {steps} шагов, {steps * rig.Settings.FixedStep:0.0} с игры, {sw.ElapsedMilliseconds} мс расчёта, макс. перекрытие {worstOverlap * 1000:0.00} мм");
            Assert.Less(worstOverlap, 0.003f, "шары не должны заметно проникать друг в друга");
            Assert.Less(steps * rig.Settings.FixedStep, rig.Settings.maxShotSeconds);
            int moved = rig.Table.Balls.Count(b => b.Number != 0 && (b.Pocketed || Vector2.Distance(start[b.Number], rig.Pos(b)) > 0.05f));
            Assert.GreaterOrEqual(moved, 8, "разбой разбил пирамиду");
        }

        [Test]
        public void Energy_NeverIncreases()
        {
            using var rig = new Rig();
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
            using var rig = new Rig();
            rig.AddRack();
            rig.Init();
            Assert.IsTrue(rig.Table.Strike(0f, 0.5f));
            rig.Table.Step(rig.Settings.FixedStep);
            Assert.IsFalse(rig.Table.Strike(0f, 0.5f));
        }

        [Test]
        public void Respot_FindsFreePlace()
        {
            using var rig = new Rig();
            rig.Add(0, Vector2.zero);
            rig.Add(5, rig.Spec.HeadSpot);
            rig.Init();
            rig.Table.Respot(0, rig.Spec.HeadSpot);
            Assert.Greater(Vector2.Distance(rig.Pos(rig.Table.CueBall), rig.Spec.HeadSpot), rig.Spec.ballRadius * 2);
        }
    }
}
