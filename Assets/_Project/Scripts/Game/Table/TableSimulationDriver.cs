using System;
using PocketHex.Core.Physics;
using PocketHex.Core.Table;
using UnityEngine;

namespace PocketHex.Game.Table
{
    /// <summary>
    /// Связывает физику ядра (PoolSimulation) с отображением: шагает симуляцию с фиксированным шагом
    /// в реальном времени и двигает BallView. Можно ускорять (TimeScale) — удобно ждать, пока шары докатятся.
    /// </summary>
    public sealed class TableSimulationDriver : MonoBehaviour
    {
        [Tooltip("Множитель скорости симуляции (1 — реальное время)")]
        [Range(0.1f, 8f)] public float timeScale = 1f;

        private TableView _view;
        private double _accumulator;

        public PoolSimulation Simulation { get; private set; }
        public bool IsMoving => Simulation.ShotInProgress || Simulation.IsMoving;

        /// <summary>Все шары остановились после удара.</summary>
        public event Action<ShotOutcome> ShotFinished;

        /// <summary>Событие физики (удар шаров, борт, луза) — для звуков и эффектов.</summary>
        public event Action<SimEvent> SimEventRaised;

        public static TableSimulationDriver Create(TableView view, TableSpec spec, PhysicsSettings settings = null)
        {
            var driver = view.gameObject.AddComponent<TableSimulationDriver>();
            driver._view = view;
            driver.Simulation = PoolSimulation.CreateRacked(spec, settings);
            driver.Simulation.ShotFinished += o => driver.ShotFinished?.Invoke(o);
            view.SyncFrom(driver.Simulation.Balls, roll: false);
            return driver;
        }

        public void Rack()
        {
            Simulation.Rack();
            _accumulator = 0;
            _view.SyncFrom(Simulation.Balls, roll: false);
        }

        /// <summary>Обновить шары на экране после ручного изменения симуляции (расстановка, возврат битка).</summary>
        public void SyncView() => _view.SyncFrom(Simulation.Balls, roll: false);

        /// <summary>Удар по битку. Возвращает false, если бить сейчас нельзя.</summary>
        public bool Strike(double angle, double power, double topSpin = 0)
        {
            if (IsMoving || Simulation.CueBall == null || Simulation.CueBall.Pocketed) return false;
            Simulation.Strike(angle, power, topSpin);
            _accumulator = 0;
            return true;
        }

        private void Update()
        {
            if (!IsMoving) return;

            double step = Simulation.Settings.TimeStep;
            _accumulator += Time.deltaTime * timeScale;

            // Ограничение, чтобы после зависания кадра не считать секунды симуляции разом.
            int maxSteps = Mathf.CeilToInt(0.25f * timeScale / (float)step);
            int steps = 0;
            while (_accumulator >= step && steps < maxSteps && IsMoving)
            {
                Simulation.Step();
                foreach (var e in Simulation.StepEvents) SimEventRaised?.Invoke(e);
                _accumulator -= step;
                steps++;
            }

            if (steps >= maxSteps) _accumulator = 0;
            _view.SyncFrom(Simulation.Balls, roll: true);
        }
    }
}
