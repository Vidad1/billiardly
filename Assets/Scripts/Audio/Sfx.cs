using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Audio
{
    /// <summary>
    /// Проигрыватель звуков: Sfx.Play(SoundId.Score) — звук интерфейса, Sfx.Play(SoundId.Pocket, позиция) — звук в мире.
    /// Свой набор AudioSource (живёт между сценами); общая громкость — AudioListener.volume (ползунок в настройках).
    /// </summary>
    public sealed class Sfx : MonoBehaviour
    {
        private const int PoolSize = 24;

        private static Sfx _instance;
        private readonly List<AudioSource> _pool = new List<AudioSource>();
        private readonly Dictionary<SoundId, float> _lastPlayed = new Dictionary<SoundId, float>();
        private readonly Dictionary<AudioSource, SoundId> _playing = new Dictionary<AudioSource, SoundId>();
        private int _next;

        /// <summary>Звуки выключены (тесты, песочница бота).</summary>
        public static bool Muted { get; set; }

        private static Sfx Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("[Sfx]");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<Sfx>();
                return _instance;
            }
        }

        /// <summary>Звук интерфейса (не зависит от того, где камера).</summary>
        public static void Play(SoundId id, float volume = 1f) => Play(id, null, volume);

        /// <summary>Звук в мире: громче рядом с камерой (если звук помечен как 3D).</summary>
        public static void Play(SoundId id, Vector3? at, float volume = 1f, float pitch = 1f)
        {
            if (Muted || !Application.isPlaying || volume <= 0.001f) return;
            var lib = SoundLibrary.Current;
            var e = lib != null ? lib.Get(id) : null;
            if (e == null || e.clips == null || e.clips.Length == 0) return;
            Instance.PlayEntry(e, at, volume * e.volume * lib.mix, pitch);
        }

        private void PlayEntry(SoundLibrary.Entry e, Vector3? at, float volume, float pitch)
        {
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(e.id, out float last) && now - last < e.minInterval) return;

            int voices = 0;
            foreach (var kv in _playing)
                if (kv.Value == e.id && kv.Key.isPlaying) voices++;
            if (voices >= e.maxVoices) return;

            var clip = e.clips[Random.Range(0, e.clips.Length)];
            if (clip == null) return;
            var src = NextSource();
            bool spatial = e.spatial && at.HasValue;
            src.transform.position = spatial ? at.Value : Vector3.zero;
            src.spatialBlend = spatial ? 0.85f : 0f;
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = pitch * (1f + Random.Range(-e.pitchJitter, e.pitchJitter));
            src.Play();
            _playing[src] = e.id;
            _lastPlayed[e.id] = now;
            _counts[e.id] = _counts.TryGetValue(e.id, out int c) ? c + 1 : 1;
        }

        private AudioSource NextSource()
        {
            // свободный источник, иначе — самый старый по кругу
            foreach (var s in _pool)
                if (!s.isPlaying) return s;
            if (_pool.Count < PoolSize)
            {
                var go = new GameObject("Voice");
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.rolloffMode = AudioRolloffMode.Logarithmic;
                s.minDistance = 1.5f;
                s.maxDistance = 18f;
                s.dopplerLevel = 0f;
                _pool.Add(s);
                return s;
            }

            _next = (_next + 1) % _pool.Count;
            _pool[_next].Stop();
            return _pool[_next];
        }

        // ------------------------------------------------------------------ отладка (DevBridge)

        private readonly Dictionary<SoundId, int> _counts = new Dictionary<SoundId, int>();

        /// <summary>Сколько раз прозвучал каждый звук с начала игры.</summary>
        public static string DebugStats()
        {
            if (_instance == null) return "звуков не было";
            var parts = new List<string>();
            foreach (var kv in _instance._counts) parts.Add($"{kv.Key}={kv.Value}");
            return $"громкость {AudioListener.volume:0.00}; " + string.Join(", ", parts);
        }

        /// <summary>Остановить звук (например, рулетка, если ушли из комнаты).</summary>
        public static void Stop(SoundId id)
        {
            if (_instance == null) return;
            foreach (var kv in _instance._playing)
                if (kv.Value == id && kv.Key.isPlaying) kv.Key.Stop();
        }
    }
}
