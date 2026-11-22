using System;

namespace PocketHex.Balance
{
    /// <summary>"Hand" errors of one bot level.</summary>
    [Serializable]
    public sealed class BotLevelTuning
    {
        [UnityEngine.Tooltip("Разброс прицела, градусы (нормальный закон): больше — чаще мажет.")]
        [UnityEngine.Min(0f)] public float aimErrorDegrees;
        [UnityEngine.Tooltip("Разброс силы удара, доля (0.1 = ±10%).")]
        [UnityEngine.Min(0f)] public float powerError;
        [UnityEngine.Tooltip("Из скольких лучших ударов выбирать случайно (1 — всегда лучший).")]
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

        [UnityEngine.Header("Оценка удара «на глаз»: score = cutWeight·cut − distanceWeight·(путь, м)")]
        [UnityEngine.Tooltip("Вес прямоты удара (cut: 1 — прямой, 0 — 90°).")]
        public float cutWeight = 2.2f;
        [UnityEngine.Tooltip("Штраф за каждый метр пути битка до призрачного шара и шара до лузы.")]
        public float distanceWeight = 0.35f;
        [UnityEngine.Tooltip("Самый тонкий срез, который бот ещё рассматривает (0.25 ≈ 75°).")]
        [UnityEngine.Range(0f, 1f)] public float minCut = 0.25f;

        [UnityEngine.Header("Hard: пробные удары на копии стола")]
        [UnityEngine.Tooltip("Сколько лучших ударов «на глаз» проверять.")]
        [UnityEngine.Min(1)] public int hardCandidates = 6;
        [UnityEngine.Tooltip("Множители силы для каждого проверяемого удара.")]
        public float[] hardPowerSteps = { 0.8f, 1f, 1.3f };
        [UnityEngine.Tooltip("Сколько лучших вариантов перепроверить со сдвигом прицела.")]
        [UnityEngine.Min(0)] public int hardRecheck = 3;
        [UnityEngine.Tooltip("Сдвиг прицела при перепроверке, градусы.")]
        [UnityEngine.Min(0f)] public float hardRecheckDegrees = 0.6f;
        [UnityEngine.Tooltip("Очки за каждый забитый шар в оценке пробного удара.")]
        public float potReward = 10f;
        [UnityEngine.Tooltip("Вес удобства следующего удара.")]
        public float positionWeight = 1.5f;
        [UnityEngine.Tooltip("Штраф за биток в лузе.")]
        public float foulPenalty = 14f;
        [UnityEngine.Tooltip("Сколько миллисекунд за кадр бот может думать (больше — быстрее решает, но может подтормаживать).")]
        [UnityEngine.Min(1f)] public float hardMsPerFrame = 5f;
        [UnityEngine.Tooltip("Предел раздумий Hard-бота, секунды.")]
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
