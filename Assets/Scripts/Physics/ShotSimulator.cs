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
    /// <summary>Result of a test shot in the sandbox.</summary>
    public struct SimulatedShot
    {
        public ShotOutcome Outcome;

        /// <summary>Where the cue ball stopped (table coordinates). Meaningless if the cue ball is pocketed.</summary>
        public Vector2 CueBallEnd;
    }

    /// <summary>
    /// A "sandbox" for the bot: an invisible copy of the table in a separate physics scene.
    /// The bot copies the current layout there, shoots and looks at the result — the real table doesn't change.
    ///
    /// A shot is computed in pieces (a few milliseconds per frame), so the game doesn't stutter.
    /// In tests (Edit mode) a normal table standing off to the side is passed instead of a separate scene.
    /// </summary>
    public sealed class ShotSimulator : IDisposable
    {
        private readonly bool _ownsScene;
        private Scene _scene;

        public TablePhysics Sandbox { get; }

        /// <summary>Sandbox from a ready table (tests).</summary>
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
        /// Create a sandbox for the table during play: a copy of the table object without models and renderers
        /// in a separate scene with its own physics.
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

            // Nobody sees the sandbox: remove models, renderers and all extra components.
            var model = copy.transform.Find("Model");
            if (model != null) Object.Destroy(model.gameObject);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) Object.Destroy(r);
            foreach (var f in copy.GetComponentsInChildren<MeshFilter>(true)) Object.Destroy(f);
            foreach (var a in copy.GetComponentsInChildren<AudioSource>(true)) Object.Destroy(a);

            return new ShotSimulator(physics, scene);
        }

        /// <summary>Play out a shot instantly (tests and simple cases).</summary>
        public SimulatedShot Run(TablePhysics source, float angle, float power)
        {
            if (!Begin(source, angle, power)) return default;
            Sandbox.RunToRest();
            return Finish();
        }

        /// <summary>
        /// Play out a set of shots in pieces: no more than msPerFrame per frame.
        /// onResult(index, result) is called after each shot; stop() == true — abort.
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
