using System.IO;
using PocketHex.Balance;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Creates the balance assets in Assets/Resources/Balance (cards, bot, economy) with default values.
    /// Existing ones are left alone — they are edited in the Inspector.
    /// </summary>
    public static class BalanceSetup
    {
        private const string Dir = "Assets/Resources/Balance";

        [MenuItem("Billiardly/Создать настройки баланса", priority = 15)]
        public static void SetupMenu() => Debug.Log("[Billiardly] " + Setup());

        public static string Setup()
        {
            Directory.CreateDirectory(Dir);
            int made = 0;
            made += Make<CardBalance>("CardBalance", a => a.ResetToDefaults());
            made += Make<BotBalance>("BotBalance", a => a.ResetToDefaults());
            made += Make<EconomyBalance>("EconomyBalance", a => a.ResetToDefaults());
            AssetDatabase.SaveAssets();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<CardBalance>($"{Dir}/CardBalance.asset");
            return $"настройки баланса: {Dir} (новых {made})";
        }

        private static int Make<T>(string name, System.Action<T> fill) where T : ScriptableObject
        {
            string path = $"{Dir}/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<T>(path) != null) return 0;
            var asset = ScriptableObject.CreateInstance<T>();
            fill(asset);
            AssetDatabase.CreateAsset(asset, path);
            return 1;
        }
    }
}
