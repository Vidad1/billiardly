using UnityEngine;

namespace PocketHex.Audio
{
    /// <summary>
    /// Background music: lives between scenes, plays MusicLibrary tracks in a loop (in random order if there are
    /// several), with a smooth crossfade. Separate volume in the menu and in the room (MENU MUSIC and ROOM MUSIC sliders
    /// in the settings, the master VOLUME on top of them); at the pool table the music fades out smoothly.
    /// </summary>
    public sealed class Music : MonoBehaviour
    {
        private const string MenuKey = "BL_VolumeMusicMenu", RoomKey = "BL_VolumeMusicRoom";
        public const float DefaultMenuVolume = 0.65f, DefaultRoomVolume = 0.3f;

        private static Music _instance;
        private AudioSource _source;
        private int _track = -1;
        private float _fade = 1f;      // 0..1 — crossfade volume between tracks
        private float _place;          // 0..1 — smooth volume change between menu, room and match
        private bool _switching;

        /// <summary>Where the player is now: the music volume depends on it (there is none in the match).</summary>
        public enum Place { Menu, Room, Match }

        public static Place Where { get; set; } = Place.Menu;

        /// <summary>Pause (Esc in the room): the music keeps playing, only quieter (the settings window does the same).</summary>
        public static bool Paused { get; set; }
        private float _duck = 1f;
        private const float DuckVolume = 0.3f; // how loud the music is in the pause / settings

        /// <summary>MENU MUSIC slider (0..1): music in the main menu.</summary>
        public static float MenuVolume
        {
            get => PlayerPrefs.GetFloat(MenuKey, DefaultMenuVolume);
            set => PlayerPrefs.SetFloat(MenuKey, Mathf.Clamp01(value));
        }

        /// <summary>ROOM MUSIC slider (0..1): music in the room (lobby).</summary>
        public static float RoomVolume
        {
            get => PlayerPrefs.GetFloat(RoomKey, DefaultRoomVolume);
            set => PlayerPrefs.SetFloat(RoomKey, Mathf.Clamp01(value));
        }

        private static float PlaceVolume => Where switch
        {
            Place.Menu => MenuVolume,
            Place.Room => RoomVolume,
            _ => 0f, // no music at the pool table
        };

        /// <summary>What is playing now (for debugging).</summary>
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
            int next = n == 1 ? 0 : (_track + 1 + Random.Range(0, n - 1)) % n; // not the same track twice in a row
            _track = next;
            var t = lib.tracks[_track];
            if (t.clip == null) return;
            _source.clip = t.clip;
            _source.loop = n == 1; // a single track — just loop it, without a pause
            _source.Play();
            _fade = 0f;
            _switching = false;
        }

        private void Update()
        {
            var lib = MusicLibrary.Current;
            if (lib == null || _track < 0 || _track >= lib.tracks.Count) return;
            var t = lib.tracks[_track];
            // pause and the settings window: the music doesn't stop, it gets quieter (smoothly)
            bool duck = Paused || PocketHex.App.SettingsPanel.IsOpen;
            _duck = Mathf.MoveTowards(_duck, duck ? DuckVolume : 1f, Time.unscaledDeltaTime * 2.5f);

            float fadeTime = Mathf.Max(0.01f, lib.fade);

            if (!_source.loop && _source.clip != null)
            {
                // near the end of the track — fade out and go to the next one
                if (!_switching && _source.time > _source.clip.length - fadeTime) _switching = true;
                if (_switching && (_fade <= 0.001f || !_source.isPlaying)) Next();
            }

            _fade = Mathf.MoveTowards(_fade, _switching ? 0f : 1f, Time.unscaledDeltaTime / fadeTime);
            _place = Mathf.MoveTowards(_place, PlaceVolume, Time.unscaledDeltaTime * 0.8f); // ~1 s transition
            _source.volume = _place * t.volume * lib.mix * _fade * _duck;
        }
    }
}
