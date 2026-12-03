using System;
using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Audio
{
    /// <summary>All game sounds. Similar actions sound the same (e.g. all buttons — UiClick).</summary>
    public enum SoundId
    {
        // billiards (in the world, 3D)
        CueHit,        // cue hitting the cue ball (volume follows shot power)
        BallClack,     // ball on ball (volume follows speed)
        Cushion,       // ball on cushion
        Pocket,        // ball drops into a pocket

        // interface
        UiClick,       // any button
        UiTick,        // moving the selection with the arrows (cards, pockets, bet)
        Denied,        // not allowed: not enough money, connection error
        ChatPop,       // chat message, someone joined or left
        Ready,         // pressed Ready at the table

        // cards and match
        CardFlip,      // took a card in the draft
        CardBuff,      // played a buff (and Safety Net saved from a foul)
        CardDebuff,    // played a debuff (and Skip Turn)
        BrickWall,     // wall in front of a pocket
        YourTurn,      // your turn started
        TimerTick,     // last 5 seconds of the turn
        Score,         // potted — a point
        Foul,          // cue ball in a pocket
        Win,           // victory
        MatchOver,     // match over (not a win)

        // room (3D)
        Footstep,
        Chair,         // sat down or stood up
        Eat,           // crab
        Drink,         // beer
        RouletteRoll,  // the ball runs around the wheel
        RouletteSettle,// the ball bounces over the pockets and stops
        Coins,         // roulette win, purchase
        Lose,          // roulette loss
        GlassBreak,    // a thrown bottle breaks

        TutorialComplete, // the tutorial's end screen: a short fanfare (with confetti)

        // block 20 (added at the end: the library stores the ids as numbers)
        WallBreak,     // a Brick Wall falls apart when its card ends (3D)
        DiceShake,     // the dice on the wall shaken with E (3D)
        Whoosh,        // a swing through the air: a thrown bottle, Mouse Inverse turning a cue round (3D)
    }

    /// <summary>
    /// Sound library (Resources/SoundLibrary): each sound has clip variants, a volume (slider),
    /// pitch spread, 3D or not, how often it may repeat. The volume of all files is already leveled;
    /// the sliders are only for fine-tuning in Unity. The game settings have a single master slider.
    /// </summary>
    [CreateAssetMenu(menuName = "Billiardly/Sound Library", fileName = "SoundLibrary")]
    public sealed class SoundLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [HideInInspector] public string name;
            public SoundId id;
            [Tooltip("Where it plays")] public string note;
            public AudioClip[] clips = Array.Empty<AudioClip>();
            [Range(0f, 1f)] public float volume = 1f;
            [Tooltip("Random pitch spread (0.05 = ±5%) so repeats don't sound the same")]
            [Range(0f, 0.3f)] public float pitchJitter;
            [Tooltip("World sound (quieter with distance) or UI sound")]
            public bool spatial;
            [Tooltip("Not more often than once per this many seconds")]
            [Range(0f, 0.5f)] public float minInterval = 0.02f;
            [Tooltip("How many copies of the sound at once")]
            [Range(1, 8)] public int maxVoices = 3;
        }

        [Tooltip("Overall volume of all sounds (on top of the player setting)")]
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
            foreach (var e in sounds) e.name = e.id.ToString(); // element title in the Inspector
            _map = null;
        }

        private static SoundLibrary _current;

        public static SoundLibrary Current => _current != null ? _current : _current = Resources.Load<SoundLibrary>("SoundLibrary");
    }
}
