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

        /// <summary>
        /// Игра раньше называлась Pocket Hex — её сохранение лежит в соседней папке «PocketHex/Pocket Hex».
        /// Если нового профиля ещё нет, переносим старый (деньги и покупки не пропадут).
        /// </summary>
        private static void MigrateOldProfile()
        {
            try
            {
                if (File.Exists(FilePath)) return;
                var root = Path.GetDirectoryName(Path.GetDirectoryName(Application.persistentDataPath));
                if (string.IsNullOrEmpty(root)) return;
                var old = Path.Combine(root, "PocketHex", "Pocket Hex", FileName);
                if (!File.Exists(old)) return;
                Directory.CreateDirectory(Application.persistentDataPath);
                File.Copy(old, FilePath);
                Debug.Log($"[Профиль] перенесён из {old}");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Профиль] старый профиль не перенесён: {e.Message}");
            }
        }

        public static void Load()
        {
            _current = null;
            MigrateOldProfile();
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
