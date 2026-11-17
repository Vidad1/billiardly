using System;
using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Audio
{
    /// <summary>
    /// Музыка игры (Resources/MusicLibrary): треки по очереди, у каждого — громкость, название, автор и текст
    /// благодарности (его требует лицензия — он показывается в настройках, вкладка SOUND, раздел CREDITS).
    /// Файлы — в Assets/Audio/Music; меню Billiardly → «Подключить музыку» добавляет новые и настраивает импорт.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Music Library", fileName = "MusicLibrary")]
    public sealed class MusicLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Track
        {
            [HideInInspector] public string name;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.7f;
            public string title;
            public string artist;
            [Tooltip("Благодарность, которую требует лицензия (показывается в игре)")]
            [TextArea(2, 5)] public string credit;
        }

        [Tooltip("Общая громкость музыки (поверх ползунка MUSIC у игрока)")]
        [Range(0f, 1f)] public float mix = 1f;

        [Tooltip("Секунды плавного затухания между треками")]
        [Range(0f, 5f)] public float fade = 2f;

        public List<Track> tracks = new List<Track>();

        private void OnValidate()
        {
            foreach (var t in tracks) t.name = string.IsNullOrEmpty(t.title) ? t.clip != null ? t.clip.name : "Track" : t.title;
        }

        private static MusicLibrary _current;

        public static MusicLibrary Current => _current != null ? _current : _current = Resources.Load<MusicLibrary>("MusicLibrary");
    }
}
