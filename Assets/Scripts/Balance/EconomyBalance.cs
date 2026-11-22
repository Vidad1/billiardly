using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>
    /// Баланс экономики (ассет Assets/Resources/Balance/EconomyBalance): деньги на старте, награда за победу,
    /// множитель цен, выплаты и ставки рулетки. В режиме Play правки применяются сразу.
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
