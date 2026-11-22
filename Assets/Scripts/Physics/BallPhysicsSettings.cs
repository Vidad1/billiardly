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
        [Header("Ball")]
        [Min(0.01f)] public float ballMass = 0.17f;

        [Header("Cloth (our corrections)")]
        [Tooltip("Sliding friction: how fast the ball goes from sliding to rolling after a hit")]
        [Range(0.01f, 1f)] public float slidingFriction = 0.2f;
        [Tooltip("Rolling resistance: how far the ball rolls")]
        [Range(0.001f, 0.1f)] public float rollingFriction = 0.02f;
        [Tooltip("Decay of spin around the vertical axis (rad/s²)")]
        [Min(0f)] public float spinDeceleration = 12f;
        [Tooltip("Below this speed the ball stops (m/s)")]
        [Min(0f)] public float stopSpeed = 0.005f;

        [Header("Collisions (PhysX)")]
        [Range(0f, 1f)] public float ballBounciness = 0.95f;
        [Range(0f, 1f)] public float ballFriction = 0.05f;
        [Range(0f, 1f)] public float cushionBounciness = 0.78f;
        [Range(0f, 1f)] public float cushionFriction = 0.15f;

        [Header("Shot")]
        [Tooltip("Cue ball speed at 100% power (m/s). A real hard break ≈ 8–9 m/s, 6–7 plays better")]
        [Min(0.5f)] public float maxShotSpeed = 6.5f;
        [Min(0f)] public float minShotSpeed = 0.12f;
        [Tooltip("How much spin a hit above/below center gives at TopSpin = ±1 (fraction of the speed)")]
        [Range(0f, 2.5f)] public float spinPerTopSpin = 1.25f;

        [Header("Simulation")]
        [Tooltip("Physics steps per second. More — more accurate collisions")]
        [Range(60, 600)] public int stepsPerSecond = 240;
        [Range(4, 32)] public int solverIterations = 12;
        [Range(1, 32)] public int solverVelocityIterations = 8;
        [Tooltip("Time limit of one shot — protection against an endless simulation")]
        [Min(5f)] public float maxShotSeconds = 40f;

        public float FixedStep => 1f / stepsPerSecond;

        public float SpeedForPower(float power) => Mathf.Lerp(minShotSpeed, maxShotSpeed, Mathf.Clamp01(power));
    }
}
