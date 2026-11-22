using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>
    /// Bot balance (asset Assets/Resources/Balance/BotBalance): aim and power errors per level, shot scoring weights,
    /// how many options the Hard bot plays out. In Play mode, changes apply immediately.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Balance/Bot Balance", fileName = "BotBalance")]
    public sealed class BotBalance : ScriptableObject
    {
        public BotTuning bot = new BotTuning();

        public void ResetToDefaults() => bot = new BotTuning();

        private void OnValidate()
        {
            if (Application.isPlaying) BalanceSettings.Reapply();
        }
    }
}
