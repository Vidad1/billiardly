using System;
using System.Collections.Generic;
using System.IO;
using PocketHex.Core;
using PocketHex.Net;
using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>Balance changes from Developer mode (saved to balance_dev.json next to the profile).</summary>
    [Serializable]
    public sealed class BalanceOverrides
    {
        public List<CardTuning> cards = new List<CardTuning>();
        public BotTuning bot = new BotTuning();
        public EconomyTuning economy = new EconomyTuning();
    }

    /// <summary>
    /// Where the game balance (cards, bot, economy) comes from:
    ///  1) defaults — in code (CardCatalog.Defaults, BotTuning, EconomyTuning);
    ///  2) on top of them — assets in Assets/Resources/Balance (edited in the Inspector, applied at once in Play);
    ///  3) on top of them — Developer mode changes (singleplayer only: online everyone must have the same balance).
    /// </summary>
    public static class BalanceSettings
    {
        public const string Folder = "Balance"; // Resources/Balance
        public const string DevCode = "299";
        private const string DevModeKey = "BL_DevMode";
        private const string OverridesFile = "balance_dev.json";

        private static BalanceOverrides _overrides;
        private static bool _overridesLoaded;

        /// <summary>Developer mode is on (in the settings, via code <see cref="DevCode"/>).</summary>
        public static bool DevMode
        {
            get => PlayerPrefs.GetInt(DevModeKey, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(DevModeKey, value ? 1 : 0);
                PlayerPrefs.Save();
                Reapply();
            }
        }

        /// <summary>Developer mode changes are in effect now (on, and the game is not online).</summary>
        public static bool OverridesActive => DevMode && !NetSession.IsOnline && Overrides != null;

        private static string OverridesPath => Path.Combine(Application.persistentDataPath, OverridesFile);

        /// <summary>Saved Developer mode changes (null — no changes).</summary>
        public static BalanceOverrides Overrides
        {
            get
            {
                if (_overridesLoaded) return _overrides;
                _overridesLoaded = true;
                try
                {
                    if (File.Exists(OverridesPath)) _overrides = JsonUtility.FromJson<BalanceOverrides>(File.ReadAllText(OverridesPath));
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Balance] не удалось прочитать {OverridesFile}: {e.Message}");
                    _overrides = null;
                }
                return _overrides;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot() => Reapply();

        // ------------------------------------------------------------------ assets

        public static CardBalance CardAsset => Resources.Load<CardBalance>($"{Folder}/CardBalance");
        public static BotBalance BotAsset => Resources.Load<BotBalance>($"{Folder}/BotBalance");
        public static EconomyBalance EconomyAsset => Resources.Load<EconomyBalance>($"{Folder}/EconomyBalance");

        /// <summary>Balance from the assets (without Developer mode changes) — used for online play.</summary>
        public static BalanceOverrides FromAssets()
        {
            var b = new BalanceOverrides();
            var cards = CardAsset;
            var byId = new Dictionary<CardId, CardTuning>();
            foreach (var d in CardCatalog.Defaults) byId[d.card] = d;
            if (cards != null)
                foreach (var t in cards.cards)
                    if (t != null) byId[t.card] = t.Clone();
            b.cards = new List<CardTuning>(byId.Values);
            b.bot = BotAsset != null ? BotAsset.bot.Clone() : new BotTuning();
            b.economy = EconomyAsset != null ? EconomyAsset.economy.Clone() : new EconomyTuning();
            return b;
        }

        /// <summary>Re-apply the balance: the assets, plus Developer mode changes in singleplayer.</summary>
        public static void Reapply()
        {
            var b = OverridesActive ? Overrides : FromAssets();
            CardCatalog.Configure(b.cards);
            BotTuning.Configure(b.bot);
            EconomyRules.Configure(b.economy);
        }

        // ------------------------------------------------------------------ Developer mode

        /// <summary>Changes for the Developer mode window: the saved ones or (if none) a copy of the asset balance.</summary>
        public static BalanceOverrides EditableOverrides() => Overrides ?? FromAssets();

        /// <summary>Save Developer mode changes and apply them at once.</summary>
        public static void SaveOverrides(BalanceOverrides overrides)
        {
            if (overrides == null) return;
            _overrides = overrides;
            _overridesLoaded = true;
            try
            {
                File.WriteAllText(OverridesPath, JsonUtility.ToJson(_overrides, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Balance] не удалось сохранить {OverridesFile}: {e.Message}");
            }
            Reapply();
        }

        /// <summary>Remove all Developer mode changes — back to the asset balance.</summary>
        public static void ClearOverrides()
        {
            _overrides = null;
            _overridesLoaded = true;
            try
            {
                if (File.Exists(OverridesPath)) File.Delete(OverridesPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Balance] не удалось удалить {OverridesFile}: {e.Message}");
            }
            Reapply();
        }
    }
}
