using System;
using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Audio
{
    /// <summary>Все звуки игры. Похожие действия звучат одинаково (например, все кнопки — UiClick).</summary>
    public enum SoundId
    {
        // бильярд (в мире, 3D)
        CueHit,        // удар кия по битку (громкость — от силы удара)
        BallClack,     // шар о шар (громкость — от скорости)
        Cushion,       // шар о борт
        Pocket,        // шар падает в лузу

        // интерфейс
        UiClick,       // любая кнопка
        UiTick,        // перемещение выбора стрелками (карты, лузы, ставка)
        Denied,        // нельзя: не хватает денег, ошибка подключения
        ChatPop,       // сообщение в чате, кто-то вошёл или вышел
        Ready,         // нажал Ready у стола

        // карты и матч
        CardFlip,      // взял карту при раздаче
        CardBuff,      // сыграл бафф (и Safety Net спас от фола)
        CardDebuff,    // сыграл дебафф (и Skip Turn)
        BrickWall,     // стенка перед лузой
        YourTurn,      // начался твой ход
        TimerTick,     // последние 5 секунд хода
        Score,         // забил — очко
        Foul,          // биток в лузе
        Win,           // победа
        MatchOver,     // матч окончен (не победа)

        // комната (3D)
        Footstep,
        Chair,         // сел или встал
        Eat,           // краб
        Drink,         // пиво
        RouletteRoll,  // шарик бежит по кругу
        RouletteSettle,// шарик скачет по ячейкам и останавливается
        Coins,         // выигрыш в рулетке, покупка
        Lose,          // проигрыш в рулетке
    }

    /// <summary>
    /// Библиотека звуков (Resources/SoundLibrary): у каждого звука — клипы-варианты, громкость (ползунок),
    /// разброс высоты тона, 3D или нет, как часто может повторяться. Громкость всех файлов уже выровнена,
    /// ползунками — только тонкая подстройка в Unity. В настройках игры — один общий ползунок.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Sound Library", fileName = "SoundLibrary")]
    public sealed class SoundLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [HideInInspector] public string name;
            public SoundId id;
            [Tooltip("Где звучит")] public string note;
            public AudioClip[] clips = Array.Empty<AudioClip>();
            [Range(0f, 1f)] public float volume = 1f;
            [Tooltip("Случайный разброс высоты тона (0.05 = ±5%) — повторы не звучат одинаково")]
            [Range(0f, 0.3f)] public float pitchJitter;
            [Tooltip("Звук в мире (тише с расстоянием) или интерфейса")]
            public bool spatial;
            [Tooltip("Не чаще, чем раз в столько секунд")]
            [Range(0f, 0.5f)] public float minInterval = 0.02f;
            [Tooltip("Сколько копий звука одновременно")]
            [Range(1, 8)] public int maxVoices = 3;
        }

        [Tooltip("Общая громкость всех звуков (поверх настройки игрока)")]
        [Range(0f, 1f)] public float mix = 1f;

        public List<Entry> sounds = new List<Entry>();

        private Dictionary<SoundId, Entry> _map;

        public Entry Get(SoundId id)
        {
            if (_map == null || _map.Count != sounds.Count)
            {
                _map = new Dictionary<SoundId, Entry>();
                foreach (var e in sounds) _map[e.id] = e;
            }

            return _map.TryGetValue(id, out var entry) ? entry : null;
        }

        private void OnValidate()
        {
            foreach (var e in sounds) e.name = e.id.ToString(); // заголовок элемента в инспекторе
            _map = null;
        }

        private static SoundLibrary _current;

        public static SoundLibrary Current => _current != null ? _current : _current = Resources.Load<SoundLibrary>("SoundLibrary");
    }
}
