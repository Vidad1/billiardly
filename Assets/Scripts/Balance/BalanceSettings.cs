using System;
using System.Collections.Generic;
using System.IO;
using PocketHex.Core;
using PocketHex.Net;
using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>Правки баланса из Developer mode (сохраняются в balance_dev.json рядом с профилем).</summary>
    [Serializable]
    public sealed class BalanceOverrides
    {
        public List<CardTuning> cards = new List<CardTuning>();
        public BotTuning bot = new BotTuning();
        public EconomyTuning economy = new EconomyTuning();
    }

    /// <summary>
    /// Откуда берётся баланс игры (карты, бот, экономика):
    ///  1) значения по умолчанию — в коде (CardCatalog.Defaults, BotTuning, EconomyTuning);
    ///  2) поверх них — ассеты из Assets/Resources/Balance (правятся в инспекторе, в Play — сразу);
    ///  3) поверх них — правки Developer mode (только в одиночной игре: в сети у всех должен быть одинаковый баланс).
    /// </summary>
    public static class BalanceSettings
    {
        public const string Folder = "Balance"; // Resources/Balance
        public const string DevCode = "299";
        private const string DevModeKey = "BL_DevMode";
        private const string OverridesFile = "balance_dev.json";

        private static BalanceOverrides _overrides;
        private static bool _overridesLoaded;

        /// <summary>Developer mode включён (в настройках, по коду <see cref="DevCode"/>).</summary>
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

        /// <summary>Правки Developer mode сейчас действуют (включён и игра не сетевая).</summary>
        public static bool OverridesActive => DevMode && !NetSession.IsOnline && Overrides != null;

        private static string OverridesPath => Path.Combine(Application.persistentDataPath, OverridesFile);

        /// <summary>Сохранённые правки Developer mode (null — правок нет).</summary>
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

        // ------------------------------------------------------------------ ассеты

        public static CardBalance CardAsset => Resources.Load<CardBalance>($"{Folder}/CardBalance");
        public static BotBalance BotAsset => Resources.Load<BotBalance>($"{Folder}/BotBalance");
        public static EconomyBalance EconomyAsset => Resources.Load<EconomyBalance>($"{Folder}/EconomyBalance");

        /// <summary>Баланс из ассетов (без правок Developer mode) — с ним играют по сети.</summary>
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

        /// <summary>Применить баланс заново: ассеты, а в одиночной игре с Developer mode — ещё и его правки.</summary>
        public static void Reapply()
        {
            var b = OverridesActive ? Overrides : FromAssets();
            CardCatalog.Configure(b.cards);
            BotTuning.Configure(b.bot);
            EconomyRules.Configure(b.economy);
        }

        // ------------------------------------------------------------------ Developer mode

        /// <summary>Правки для окна Developer mode: сохранённые или (если их нет) копия баланса из ассетов.</summary>
        public static BalanceOverrides EditableOverrides()
        {
            if (Overrides == null)
            {
                _overrides = FromAssets();
                _overridesLoaded = true;
            }
            return _overrides;
        }

        /// <summary>Сохранить правки Developer mode и сразу применить.</summary>
        public static void SaveOverrides()
        {
            if (_overrides == null) return;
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

        /// <summary>Убрать все правки Developer mode — снова баланс из ассетов.</summary>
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
