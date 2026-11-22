using UnityEngine;

namespace PocketHex.Audio
{
    /// <summary>
    /// Фоновая музыка: живёт между сценами, играет треки из MusicLibrary по кругу (в случайном порядке, если их
    /// несколько), с плавным переходом. Громкость своя в меню и в комнате (ползунки MENU MUSIC и ROOM MUSIC
    /// в настройках, общий VOLUME поверх них); за бильярдным столом музыка плавно стихает.
    /// </summary>
    public sealed class Music : MonoBehaviour
    {
        private const string MenuKey = "BL_VolumeMusicMenu", RoomKey = "BL_VolumeMusicRoom";
        public const float DefaultMenuVolume = 0.65f, DefaultRoomVolume = 0.3f;

        private static Music _instance;
        private AudioSource _source;
        private int _track = -1;
        private float _fade = 1f;      // 0..1 — громкость перехода между треками
        private float _place;          // 0..1 — плавный переход громкости между меню, комнатой и матчем
        private bool _switching;

        /// <summary>Где сейчас игрок: от этого зависит громкость музыки (в матче её нет).</summary>
        public enum Place { Menu, Room, Match }

        public static Place Where { get; set; } = Place.Menu;

        /// <summary>Пауза (Esc в комнате): трек замирает и после паузы продолжается с того же места.</summary>
        public static bool Paused { get; set; }
        private bool _wasPaused;

        /// <summary>Ползунок MENU MUSIC (0..1): музыка в главном меню.</summary>
        public static float MenuVolume
        {
            get => PlayerPrefs.GetFloat(MenuKey, DefaultMenuVolume);
            set => PlayerPrefs.SetFloat(MenuKey, Mathf.Clamp01(value));
        }

        /// <summary>Ползунок ROOM MUSIC (0..1): музыка в комнате (лобби).</summary>
        public static float RoomVolume
        {
            get => PlayerPrefs.GetFloat(RoomKey, DefaultRoomVolume);
            set => PlayerPrefs.SetFloat(RoomKey, Mathf.Clamp01(value));
        }

        private static float PlaceVolume => Where switch
        {
            Place.Menu => MenuVolume,
            Place.Room => RoomVolume,
            _ => 0f, // за бильярдом музыки нет
        };

        /// <summary>Что сейчас играет (для отладки).</summary>
        public static string NowPlaying
        {
            get
            {
                var lib = MusicLibrary.Current;
                if (_instance == null || lib == null || _instance._track < 0 || _instance._track >= lib.tracks.Count) return "-";
                var t = lib.tracks[_instance._track];
                return $"{t.title} — {t.artist} ({_instance._source.time:0}s, vol {_instance._source.volume:0.00})";
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null || Application.isBatchMode) return;
            var lib = MusicLibrary.Current;
            if (lib == null || lib.tracks.Count == 0) return;
            var go = new GameObject("[Music]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<Music>();
        }

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.priority = 0;
            _place = PlaceVolume;
            _source.ignoreListenerPause = true;
            Next();
        }

        private void Next()
        {
            var lib = MusicLibrary.Current;
            if (lib == null || lib.tracks.Count == 0) return;
            int n = lib.tracks.Count;
            int next = n == 1 ? 0 : (_track + 1 + Random.Range(0, n - 1)) % n; // не тот же трек подряд
            _track = next;
            var t = lib.tracks[_track];
            if (t.clip == null) return;
            _source.clip = t.clip;
            _source.loop = n == 1; // один трек — просто по кругу, без паузы
            _source.Play();
            _fade = 0f;
            _switching = false;
        }

        private void Update()
        {
            var lib = MusicLibrary.Current;
            if (lib == null || _track < 0 || _track >= lib.tracks.Count) return;
            var t = lib.tracks[_track];
            if (Paused != _wasPaused)
            {
                _wasPaused = Paused;
                if (Paused) _source.Pause();
                else _source.UnPause();
            }
            if (Paused) return;

            float fadeTime = Mathf.Max(0.01f, lib.fade);

            if (!_source.loop && _source.clip != null)
            {
                // ближе к концу трека — затухание и следующий
                if (!_switching && _source.time > _source.clip.length - fadeTime) _switching = true;
                if (_switching && (_fade <= 0.001f || !_source.isPlaying)) Next();
            }

            _fade = Mathf.MoveTowards(_fade, _switching ? 0f : 1f, Time.unscaledDeltaTime / fadeTime);
            _place = Mathf.MoveTowards(_place, PlaceVolume, Time.unscaledDeltaTime * 0.8f); // ~1 с переход
            _source.volume = _place * t.volume * lib.mix * _fade;
        }
    }
}
