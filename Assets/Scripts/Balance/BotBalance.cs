using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>
    /// Баланс бота (ассет Assets/Resources/Balance/BotBalance): ошибки прицела и силы по уровням, веса оценки ударов,
    /// сколько вариантов проигрывает Hard-бот. В режиме Play правки применяются сразу.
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
