using System.Collections.Generic;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>
    /// Where the game balance (cards, bot, economy) comes from:
    ///  1) defaults — in code (CardCatalog.Defaults, BotTuning, EconomyTuning);
    ///  2) on top of them — the assets in Assets/Resources/Balance (edited in the Inspector, applied at once in Play).
    /// Everyone online plays the same build, so everyone has the same balance.
    /// </summary>
    public static class BalanceSettings
    {
        public const string Folder = "Balance"; // Resources/Balance
        public const string DevCode = "299";
        private const string DevModeKey = "BL_DevMode";

        /// <summary>Developer mode is on (Settings → GAME, code <see cref="DevCode"/>): it only lets you add money.</summary>
        public static bool DevMode
        {
            get => PlayerPrefs.GetInt(DevModeKey, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(DevModeKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot() => Reapply();

        public static CardBalance CardAsset => Resources.Load<CardBalance>($"{Folder}/CardBalance");
        public static BotBalance BotAsset => Resources.Load<BotBalance>($"{Folder}/BotBalance");
        public static EconomyBalance EconomyAsset => Resources.Load<EconomyBalance>($"{Folder}/EconomyBalance");

        /// <summary>Apply the balance from the assets (missing assets or cards — default values).</summary>
        public static void Reapply()
        {
            var cards = CardAsset;
            var byId = new Dictionary<CardId, CardTuning>();
            foreach (var d in CardCatalog.Defaults) byId[d.card] = d;
            if (cards != null)
                foreach (var t in cards.cards)
                    if (t != null) byId[t.card] = t.Clone();
            CardCatalog.Configure(byId.Values);
            CardDraft.Configure(cards != null ? cards.variety : null);
            BotTuning.Configure(BotAsset != null ? BotAsset.bot : null);
            EconomyRules.Configure(EconomyAsset != null ? EconomyAsset.economy : null);
        }
    }
}
