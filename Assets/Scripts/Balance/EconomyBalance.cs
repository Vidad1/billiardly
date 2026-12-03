using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>
    /// Economy balance (asset Assets/Resources/Balance/EconomyBalance): starting money, win reward,
    /// price multiplier, roulette payouts and bets. In Play mode, changes apply immediately.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Balance/Economy Balance", fileName = "EconomyBalance")]
    public sealed class EconomyBalance : ScriptableObject
    {
        public EconomyTuning economy = new EconomyTuning();

        public void ResetToDefaults() => economy = new EconomyTuning();

        private void OnValidate()
        {
            if (Application.isPlaying) BalanceSettings.Reapply();
        }
    }
}
