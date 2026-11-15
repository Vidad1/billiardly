using System.IO;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// Профиль игрока на этом компьютере: деньги, купленные вещи, внешний вид (JSON в persistentDataPath).
    /// В редакторе денег всегда не меньше DevMoney — чтобы тестировать магазин и рулетку.
    /// </summary>
    public static class ProfileStore
    {
        public const int DevMoney = 100000;
        private const string FileName = "profile.json";

        private static PlayerProfile _current;

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static PlayerProfile Current
        {
            get
            {
                if (_current == null) Load();
                return _current;
            }
        }

        public static void Load()
        {
            _current = null;
            try
            {
                if (File.Exists(FilePath)) _current = JsonUtility.FromJson<PlayerProfile>(File.ReadAllText(FilePath));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Профиль] не прочитан, начинаем заново: {e.Message}");
            }

            _current ??= new PlayerProfile();
            _current.look ??= new Appearance();
            _current.owned ??= new System.Collections.Generic.List<string>();
#if UNITY_EDITOR
            if (_current.money < DevMoney) _current.money = DevMoney; // тестовые деньги (только в редакторе)
#endif
        }

        public static void Save()
        {
            if (_current == null) return;
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(_current, true));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Профиль] не сохранён: {e.Message}");
            }
        }
    }
}
