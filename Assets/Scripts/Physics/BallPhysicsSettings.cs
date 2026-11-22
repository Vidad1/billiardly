using UnityEngine;

namespace PocketHex.Simulation
{
    /// <summary>
    /// Ball physics settings. Collisions are computed by Unity's built-in physics (PhysX),
    /// our corrections handle the cloth: sliding → rolling, rolling resistance, stopping the balls.
    /// Asset: Assets/Settings/Game/BallPhysicsSettings.asset. Ability cards change some of these numbers temporarily.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Ball Physics Settings", fileName = "BallPhysicsSettings")]
    public sealed class BallPhysicsSettings : ScriptableObject
    {
        [Header("Шар")]
        [Min(0.01f)] public float ballMass = 0.17f;

        [Header("Сукно (наши поправки)")]
        [Tooltip("Трение скольжения: как быстро шар после удара переходит в качение")]
        [Range(0.01f, 1f)] public float slidingFriction = 0.2f;
        [Tooltip("Сопротивление качению: как далеко катится шар")]
        [Range(0.001f, 0.1f)] public float rollingFriction = 0.02f;
        [Tooltip("Затухание вращения вокруг вертикальной оси (рад/с²)")]
        [Min(0f)] public float spinDeceleration = 12f;
        [Tooltip("Ниже этой скорости шар останавливается (м/с)")]
        [Min(0f)] public float stopSpeed = 0.005f;

        [Header("Столкновения (PhysX)")]
        [Range(0f, 1f)] public float ballBounciness = 0.95f;
        [Range(0f, 1f)] public float ballFriction = 0.05f;
        [Range(0f, 1f)] public float cushionBounciness = 0.78f;
        [Range(0f, 1f)] public float cushionFriction = 0.15f;

        [Header("Удар")]
        [Tooltip("Скорость битка при силе 100% (м/с). Реальный сильный разбой ≈ 8–9 м/с, для игры удобнее 6–7")]
        [Min(0.5f)] public float maxShotSpeed = 6.5f;
        [Min(0f)] public float minShotSpeed = 0.12f;
        [Tooltip("Сколько вращения даёт удар выше/ниже центра при TopSpin = ±1 (доля от скорости)")]
        [Range(0f, 2.5f)] public float spinPerTopSpin = 1.25f;

        [Header("Симуляция")]
        [Tooltip("Шагов физики в секунду. Чем больше, тем точнее столкновения")]
        [Range(60, 600)] public int stepsPerSecond = 240;
        [Range(4, 32)] public int solverIterations = 12;
        [Range(1, 32)] public int solverVelocityIterations = 8;
        [Tooltip("Предел времени одного удара — защита от бесконечной симуляции")]
        [Min(5f)] public float maxShotSeconds = 40f;

        public float FixedStep => 1f / stepsPerSecond;

        public float SpeedForPower(float power) => Mathf.Lerp(minShotSpeed, maxShotSpeed, Mathf.Clamp01(power));
    }
}
