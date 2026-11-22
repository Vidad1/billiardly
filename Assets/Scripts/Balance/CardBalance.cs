using System.Collections.Generic;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>
    /// Баланс карт (ассет Assets/Resources/Balance/CardBalance): у каждой из 11 карт — длительность, сила эффекта,
    /// частота при раздаче, лимит за игру, складывается ли. В режиме Play правки применяются сразу.
    /// Создаётся меню «Billiardly → Создать настройки баланса».
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Balance/Card Balance", fileName = "CardBalance")]
    public sealed class CardBalance : ScriptableObject
    {
        [Tooltip("По одной строке на карту. Карта, которой здесь нет, берёт значения по умолчанию из кода.")]
        public List<CardTuning> cards = new List<CardTuning>();

        /// <summary>Заполнить значениями по умолчанию (для нового ассета и кнопки сброса).</summary>
        public void ResetToDefaults()
        {
            cards = new List<CardTuning>();
            foreach (var t in CardCatalog.Defaults) cards.Add(t.Clone());
        }

        private void OnValidate()
        {
            if (Application.isPlaying) BalanceSettings.Reapply();
        }
    }
}
