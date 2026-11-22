using System.Collections.Generic;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>
    /// Card balance (asset Assets/Resources/Balance/CardBalance): for each of the 11 cards — duration, effect strength,
    /// draft frequency, per-game limit, whether it stacks. In Play mode, changes apply immediately.
    /// Created by the menu «Billiardly → Создать настройки баланса».
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Balance/Card Balance", fileName = "CardBalance")]
    public sealed class CardBalance : ScriptableObject
    {
        [Tooltip("По одной строке на карту. Карта, которой здесь нет, берёт значения по умолчанию из кода.")]
        public List<CardTuning> cards = new List<CardTuning>();

        [Tooltip("Draft variety: a card just offered to a player comes up less often for them in the next drafts.")]
        public DraftVariety variety = new DraftVariety();

        /// <summary>Fill with default values (for a new asset and the reset button).</summary>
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
