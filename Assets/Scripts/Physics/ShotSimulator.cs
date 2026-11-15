using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using PocketHex.Table;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PocketHex.Simulation
{
    /// <summary>Результат пробного удара в песочнице.</summary>
    public struct SimulatedShot
    {
        public ShotOutcome Outcome;

        /// <summary>Где остановился биток (координаты стола). Не имеет смысла, если биток в лузе.</summary>
        public Vector2 CueBallEnd;
    }

    /// <summary>
    /// «Песочница» для бота: невидимая копия стола в отдельной физической сцене.
    /// Бот копирует туда текущую расстановку, бьёт и смотрит, что получилось, — настоящий стол не меняется.
    ///
    /// Удар считается по кусочкам (несколько миллисекунд за кадр), поэтому игра не подтормаживает.
    /// В тестах (режим редактора) вместо отдельной сцены передаётся обычный стол, стоящий в стороне.
    /// </summary>
    public sealed class ShotSimulator : IDisposable
    {
        private readonly bool _ownsScene;
        private Scene _scene;

        public TablePhysics Sandbox { get; }

        /// <summary>Песочница из готового стола (тесты).</summary>
        public ShotSimulator(TablePhysics sandbox)
        {
            Sandbox = sandbox;
            Sandbox.AutoStep = false;
            Sandbox.Silent = true;
        }

        private ShotSimulator(TablePhysics sandbox, Scene scene) : this(sandbox)
        {
            _scene = scene;
            _ownsScene = true;
        }

        /// <summary>
        /// Создать песочницу для стола во время игры: копия объекта стола без моделей и рендеров
        /// в отдельной сцене со своей физикой.
        /// </summary>
        public static ShotSimulator CreateFor(TablePhysics source)
        {
            var scene = SceneManager.CreateScene("BotSandbox_" + System.Guid.NewGuid().ToString("N").Substring(0, 8),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var copy = Object.Instantiate(source.gameObject, source.transform.position, source.transform.rotation);
            copy.name = "BotSandbox";
            var physics = copy.GetComponent<TablePhysics>();
            physics.AutoStep = false;
            physics.Silent = true;
            SceneManager.MoveGameObjectToScene(copy, scene);

            // Песочницу никто не видит: убираем модели, рендеры и все лишние компоненты.
            var model = copy.transform.Find("Model");
            if (model != null) Object.Destroy(model.gameObject);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) Object.Destroy(r);
            foreach (var f in copy.GetComponentsInChildren<MeshFilter>(true)) Object.Destroy(f);
            foreach (var a in copy.GetComponentsInChildren<AudioSource>(true)) Object.Destroy(a);

            return new ShotSimulator(physics, scene);
        }

        /// <summary>Проиграть удар мгновенно (тесты и простые случаи).</summary>
        public SimulatedShot Run(TablePhysics source, float angle, float power)
        {
            if (!Begin(source, angle, power)) return default;
            Sandbox.RunToRest();
            return Finish();
        }

        /// <summary>
        /// Проиграть набор ударов по кусочкам: не больше msPerFrame за кадр.
        /// onResult(index, result) вызывается после каждого удара; stop() == true — прервать.
        /// </summary>
        public IEnumerator RunBatch(TablePhysics source, IReadOnlyList<(float angle, float power)> shots,
            Action<int, SimulatedShot> onResult, float msPerFrame = 5f, Func<bool> stop = null)
        {
            var clock = Stopwatch.StartNew();
            var physics = Sandbox.Settings;
            int maxSteps = Mathf.CeilToInt(physics.maxShotSeconds * physics.stepsPerSecond) + 2;

            for (int i = 0; i < shots.Count; i++)
            {
                if (stop != null && stop()) yield break;
                if (!Begin(source, shots[i].angle, shots[i].power))
                {
                    onResult(i, default);
                    continue;
                }

                for (int step = 0; step < maxSteps && Sandbox.ShotInProgress; step++)
                {
                    Sandbox.Step(physics.FixedStep);
                    if (clock.Elapsed.TotalMilliseconds < msPerFrame) continue;
                    yield return null;
                    clock.Restart();
                    if (stop != null && stop()) yield break;
                }

                onResult(i, Finish());
            }
        }

        private bool Begin(TablePhysics source, float angle, float power)
        {
            Sandbox.CopyStateFrom(source);
            return Sandbox.Strike(angle, power);
        }

        private SimulatedShot Finish()
        {
            var cue = Sandbox.CueBall;
            return new SimulatedShot
            {
                Outcome = Sandbox.LastOutcome,
                CueBallEnd = cue != null ? Sandbox.ToTable(cue.transform.position) : Vector2.zero,
            };
        }

        public void Dispose()
        {
            if (!_ownsScene) return;
            if (_scene.IsValid() && _scene.isLoaded) SceneManager.UnloadSceneAsync(_scene);
        }
    }
}
