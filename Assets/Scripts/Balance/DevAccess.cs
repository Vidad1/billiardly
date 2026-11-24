using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace PocketHex.Balance
{
    /// <summary>
    /// The developer-mode lock (Settings → GAME).
    ///  • The code is not stored in the build as text — only its SHA-256 hash.
    ///  • Wrong codes: after <see cref="TriesPerLock"/> misses the field locks for 30 s, every next lock is twice as long (up to 1 hour).
    ///    The counter and the lock survive a restart of the game.
    ///  • The "on" flag in PlayerPrefs is a hash bound to this device and the code: writing «1» there by hand doesn't turn the mode on.
    /// It's a game on the player's own computer, so this stops casual guessing and editing, not a determined hacker
    /// (who can change the game files anyway) — money in an online match is never trusted from it (see NetSession).
    /// </summary>
    public static class DevAccess
    {
        public const int TriesPerLock = 3;
        private const float FirstLockSeconds = 30f, MaxLockSeconds = 3600f;
        private const string Salt = "billiardly-dev:";
        private const string CodeHash = "717420f27c421c7e1724d5916154e0c200505df9ea54dde2cd4c10237e34dad8";
        private const string FlagKey = "BL_DevMode", FailsKey = "BL_DevFails", LocksKey = "BL_DevLocks", LockUntilKey = "BL_DevLockUntil";

        /// <summary>Developer mode is on (it only lets you add money).</summary>
        public static bool On
        {
            get => PlayerPrefs.GetString(FlagKey, "") == DeviceFlag;
            set
            {
                if (value) PlayerPrefs.SetString(FlagKey, DeviceFlag);
                else PlayerPrefs.DeleteKey(FlagKey);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Seconds left until the next try is allowed (0 — not locked).</summary>
        public static float LockedFor
        {
            get
            {
                if (!long.TryParse(PlayerPrefs.GetString(LockUntilKey, "0"), out long until)) return 0f;
                double left = (new DateTime(until, DateTimeKind.Utc) - DateTime.UtcNow).TotalSeconds;
                // a lock longer than possible means the clock or the file was tampered with — keep the longest lock
                return (float)Math.Max(0, Math.Min(left, MaxLockSeconds));
            }
        }

        /// <summary>Tries left before the next lock.</summary>
        public static int TriesLeft => Math.Max(0, TriesPerLock - PlayerPrefs.GetInt(FailsKey, 0));

        public enum Result { Ok, Wrong, Locked }

        /// <summary>Check a typed code. Locked — no check at all until the lock ends.</summary>
        public static Result TryUnlock(string code)
        {
            if (LockedFor > 0f) return Result.Locked;
            if (FixedTimeEquals(Hash(Salt + (code ?? "").Trim()), CodeHash))
            {
                PlayerPrefs.DeleteKey(FailsKey);
                PlayerPrefs.DeleteKey(LocksKey);
                On = true;
                return Result.Ok;
            }

            int fails = PlayerPrefs.GetInt(FailsKey, 0) + 1;
            if (fails >= TriesPerLock)
            {
                int locks = PlayerPrefs.GetInt(LocksKey, 0);
                float seconds = Mathf.Min(MaxLockSeconds, FirstLockSeconds * Mathf.Pow(2f, locks));
                PlayerPrefs.SetString(LockUntilKey, DateTime.UtcNow.AddSeconds(seconds).Ticks.ToString());
                PlayerPrefs.SetInt(LocksKey, locks + 1);
                fails = 0;
            }

            PlayerPrefs.SetInt(FailsKey, fails);
            PlayerPrefs.Save();
            return LockedFor > 0f ? Result.Locked : Result.Wrong;
        }

        private static string DeviceFlag => Hash(CodeHash + SystemInfo.deviceUniqueIdentifier);

        private static string Hash(string text)
        {
            using var sha = SHA256.Create();
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        /// <summary>Comparison that takes the same time wherever the strings differ.</summary>
        private static bool FixedTimeEquals(string a, string b)
        {
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
