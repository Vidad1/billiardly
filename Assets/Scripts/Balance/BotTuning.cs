using System;

namespace PocketHex.Balance
{
    /// <summary>"Hand" errors of one bot level.</summary>
    [Serializable]
    public sealed class BotLevelTuning
    {
        [UnityEngine.Tooltip("Aim spread, degrees (normal distribution): bigger — misses more often.")]
        [UnityEngine.Min(0f)] public float aimErrorDegrees;
        [UnityEngine.Tooltip("Shot power spread, fraction (0.1 = ±10%).")]
        [UnityEngine.Min(0f)] public float powerError;
        [UnityEngine.Tooltip("How many of the best shots to pick from at random (1 — always the best).")]
        [UnityEngine.Min(1)] public int topChoices = 1;

        public BotLevelTuning Clone() => (BotLevelTuning)MemberwiseClone();
    }

    /// <summary>
    /// Bot numbers (balance). Defaults are what the code used before; in the game they are replaced by the asset
    /// Resources/Balance/BotBalance or by Developer mode. Read by BotBrain.
    /// </summary>
    [Serializable]
    public sealed class BotTuning
    {
        public BotLevelTuning easy = new BotLevelTuning { aimErrorDegrees = 3f, powerError = 0.22f, topChoices = 3 };
        public BotLevelTuning medium = new BotLevelTuning { aimErrorDegrees = 1.2f, powerError = 0.1f, topChoices = 1 };
        public BotLevelTuning hard = new BotLevelTuning { aimErrorDegrees = 0.35f, powerError = 0.04f, topChoices = 1 };

        [UnityEngine.Header("'By eye' shot score: score = cutWeight·cut − distanceWeight·(path, m)")]
        [UnityEngine.Tooltip("Weight of shot straightness (cut: 1 — straight, 0 — 90°).")]
        public float cutWeight = 2.2f;
        [UnityEngine.Tooltip("Penalty per meter of the cue ball's path to the ghost ball and the ball's path to the pocket.")]
        public float distanceWeight = 0.35f;
        [UnityEngine.Tooltip("The thinnest cut the bot still considers (0.25 ≈ 75°).")]
        [UnityEngine.Range(0f, 1f)] public float minCut = 0.25f;

        [UnityEngine.Header("Hard: test shots on a copy of the table")]
        [UnityEngine.Tooltip("How many of the best 'by eye' shots to test.")]
        [UnityEngine.Min(1)] public int hardCandidates = 6;
        [UnityEngine.Tooltip("Power multipliers for each tested shot.")]
        public float[] hardPowerSteps = { 0.8f, 1f, 1.3f };
        [UnityEngine.Tooltip("How many of the best options to re-check with a shifted aim.")]
        [UnityEngine.Min(0)] public int hardRecheck = 3;
        [UnityEngine.Tooltip("Aim shift for the re-check, degrees.")]
        [UnityEngine.Min(0f)] public float hardRecheckDegrees = 0.6f;
        [UnityEngine.Tooltip("Points per potted ball when scoring a test shot.")]
        public float potReward = 10f;
        [UnityEngine.Tooltip("Weight of how good the next shot is.")]
        public float positionWeight = 1.5f;
        [UnityEngine.Tooltip("Penalty for the cue ball in a pocket.")]
        public float foulPenalty = 14f;
        [UnityEngine.Tooltip("How many milliseconds per frame the bot may think (more — decides faster but may stutter).")]
        [UnityEngine.Min(1f)] public float hardMsPerFrame = 5f;
        [UnityEngine.Tooltip("Hard bot thinking limit, seconds.")]
        [UnityEngine.Min(0.5f)] public float hardMaxSeconds = 6f;

        public BotTuning Clone()
        {
            var c = (BotTuning)MemberwiseClone();
            c.easy = easy?.Clone() ?? new BotTuning().easy;
            c.medium = medium?.Clone() ?? new BotTuning().medium;
            c.hard = hard?.Clone() ?? new BotTuning().hard;
            c.hardPowerSteps = (float[])hardPowerSteps?.Clone() ?? new[] { 0.8f, 1f, 1.3f };
            return c;
        }

        // ------------------------------------------------------------------ current values

        private static BotTuning _current = new BotTuning();

        /// <summary>Current bot balance (without an asset — default values).</summary>
        public static BotTuning Current => _current;

        public static void Configure(BotTuning tuning) => _current = tuning?.Clone() ?? new BotTuning();
    }
}
