using System;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PocketHex.Tests
{
    /// <summary>
    /// Тестовый стол на настоящем PhysX: коллайдеры бортов и шары без моделей, далеко от сцены (по умолчанию x = 1000).
    /// Удары «проигрываются» мгновенно через TablePhysics.Step / RunToRest.
    /// </summary>
    internal sealed class TableRig : IDisposable
    {
        public readonly GameObject Root;
        public readonly TablePhysics Table;
        public readonly TableSettings Spec;
        public readonly BallPhysicsSettings Settings;
        private readonly Transform _balls;

        public TableRig(float length = 2.24f, float width = 1.12f, float x = 1000f)
        {
            Spec = ScriptableObject.CreateInstance<TableSettings>();
            Spec.length = length;
            Spec.width = width;
            Settings = ScriptableObject.CreateInstance<BallPhysicsSettings>();
            Root = new GameObject("TestTable");
            Root.transform.position = new Vector3(x, 0f, 0f);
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
}
