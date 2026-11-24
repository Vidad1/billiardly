using System.IO;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.App
{
    /// <summary>
    /// The player's profile on this computer: money, bought items, appearance (JSON in persistentDataPath).
    /// In the Editor there is always at least DevMoney — to test the shop and the roulette.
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
        /// The game used to be called Pocket Hex — its save lives in the neighbouring folder «PocketHex/Pocket Hex».
        /// If there is no new profile yet, the old one is moved over (money and purchases are kept).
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
                Debug.Log($"[Profile] migrated from {old}");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Profile] old profile not migrated: {e.Message}");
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
                // keep the broken file next to it (profile.json.broken) — the next save must not wipe it for good
                Debug.LogWarning($"[Profile] could not be read, starting over: {e.Message}");
                try { File.Copy(FilePath, FilePath + ".broken", true); } catch (System.Exception) { }
            }

            _current ??= new PlayerProfile();
            _current.look ??= new Appearance();
            _current.owned ??= new System.Collections.Generic.List<string>();
#if UNITY_EDITOR
            if (_current.money < DevMoney) _current.money = DevMoney; // test money (Editor only)
#endif
        }

        public static void Save()
        {
            if (_current == null) return;
            try
            {
                // write a temp file and swap it in: a crash or a full disk mid-write never leaves a half-written profile
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(_current, true));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Profile] not saved: {e.Message}");
            }
        }
    }
}
