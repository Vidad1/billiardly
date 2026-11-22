using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PocketHex.Audio;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Sounds (block 12): build Resources/SoundLibrary from the files in Assets/Audio/Sfx.
    /// Files are named after the sound: cue_hit_1.wav, cue_hit_2.wav … → SoundId.CueHit (variants are picked at random).
    /// Volume sliders already set up are not reset on rebuild — only the clips are updated.
    /// </summary>
    public static class SoundSetup
    {
        private const string SfxDir = "Assets/Audio/Sfx";
        private const string LibraryPath = "Assets/Resources/SoundLibrary.asset";

        // volume, pitch spread, 3D, not more often than (s), copies at once, where it plays
        private static (float vol, float jitter, bool spatial, float interval, int voices, string note) Defaults(SoundId id) => id switch
        {
            SoundId.CueHit => (1f, 0.04f, true, 0.05f, 2, "удар кия по битку, громкость от силы"),
            SoundId.BallClack => (0.9f, 0.06f, true, 0.025f, 4, "шар о шар, громкость от скорости"),
            SoundId.Cushion => (0.75f, 0.06f, true, 0.03f, 3, "шар о борт"),
            SoundId.Pocket => (1f, 0.04f, true, 0.05f, 3, "шар в лузе"),
            SoundId.UiClick => (0.8f, 0.03f, false, 0.03f, 2, "любая кнопка интерфейса"),
            SoundId.UiTick => (0.6f, 0.04f, false, 0.03f, 2, "выбор стрелками: карты, лузы, ставка"),
            SoundId.Denied => (0.8f, 0f, false, 0.2f, 1, "нельзя: мало денег, ошибка"),
            SoundId.ChatPop => (0.7f, 0.03f, false, 0.1f, 2, "сообщение в чате, вход и выход игроков"),
            SoundId.Ready => (0.85f, 0f, false, 0.2f, 1, "Ready у стола"),
            SoundId.CardFlip => (0.8f, 0.06f, false, 0.05f, 2, "взял карту при раздаче"),
            SoundId.CardBuff => (0.9f, 0f, false, 0.1f, 2, "сыграл бафф, Safety Net"),
            SoundId.CardDebuff => (0.9f, 0f, false, 0.1f, 2, "сыграл дебафф, Skip Turn"),
            SoundId.BrickWall => (0.9f, 0.03f, false, 0.1f, 1, "Brick Wall — стенка у лузы"),
            SoundId.YourTurn => (0.8f, 0f, false, 0.3f, 1, "начался твой ход"),
            SoundId.TimerTick => (0.65f, 0f, false, 0.3f, 1, "последние 5 секунд хода"),
            SoundId.Score => (0.85f, 0.02f, false, 0.1f, 2, "забил — очко"),
            SoundId.Foul => (0.75f, 0f, false, 0.3f, 1, "биток в лузе (фол)"),
            SoundId.Win => (0.9f, 0f, false, 1f, 1, "победа в матче"),
            SoundId.MatchOver => (0.85f, 0f, false, 1f, 1, "матч окончен — не победа"),
            SoundId.Footstep => (0.45f, 0.08f, true, 0.12f, 4, "шаги в комнате (свои и чужие)"),
            SoundId.Chair => (0.7f, 0.05f, true, 0.2f, 2, "сел на стул или встал"),
            SoundId.Eat => (0.85f, 0.04f, true, 0.3f, 2, "съел краба"),
            SoundId.Drink => (0.85f, 0.04f, true, 0.3f, 2, "выпил пива"),
            SoundId.RouletteRoll => (0.7f, 0f, true, 0.5f, 1, "рулетка: шарик бежит по кругу"),
            SoundId.RouletteSettle => (0.8f, 0f, true, 0.5f, 1, "рулетка: шарик скачет и встаёт"),
            SoundId.Coins => (0.85f, 0f, false, 0.2f, 1, "выигрыш в рулетке, покупка"),
            SoundId.Lose => (0.75f, 0f, false, 0.3f, 1, "проигрыш в рулетке"),
            _ => (1f, 0f, false, 0.02f, 3, ""),
        };

        [MenuItem("Billiardly/Собрать библиотеку звуков", priority = 13)]
        public static void BuildMenu() => Debug.Log("[Billiardly] " + Build());

        public static string Build()
        {
            ConfigureImport();
            Directory.CreateDirectory("Assets/Resources");
            var lib = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<SoundLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }

            var files = Directory.GetFiles(SfxDir, "*.wav").Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToList();
            int clips = 0;
            var missing = new System.Collections.Generic.List<string>();
            foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
            {
                string prefix = Snake(id.ToString());
                var mine = files.Where(f =>
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    return n == prefix || Regex.IsMatch(n, "^" + Regex.Escape(prefix) + "_\\d+$");
                }).Select(AssetDatabase.LoadAssetAtPath<AudioClip>).Where(c => c != null).ToArray();
                if (mine.Length == 0) missing.Add(prefix);
                clips += mine.Length;

                var e = lib.sounds.FirstOrDefault(s => s.id == id);
                if (e == null)
                {
                    var d = Defaults(id);
                    e = new SoundLibrary.Entry
                    {
                        id = id, volume = d.vol, pitchJitter = d.jitter, spatial = d.spatial,
                        minInterval = d.interval, maxVoices = d.voices, note = d.note,
                    };
                    lib.sounds.Add(e);
                }

                e.name = id.ToString();
                e.clips = mine;
            }

            lib.sounds = lib.sounds.OrderBy(s => (int)s.id).ToList();
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            return $"библиотека звуков: {LibraryPath}, звуков {lib.sounds.Count}, клипов {clips}" + (missing.Count > 0 ? $", без файлов: {string.Join(", ", missing)}" : "");
        }

        /// <summary>CueHit → cue_hit.</summary>
        public static string Snake(string pascal) => Regex.Replace(pascal, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();

        /// <summary>Import: mono, decompress on load (short sounds — no delay), Vorbis compression.</summary>
        private static void ConfigureImport()
        {
            foreach (var path in Directory.GetFiles(SfxDir, "*.wav"))
            {
                if (!(AssetImporter.GetAtPath(path) is AudioImporter imp)) continue;
                var s = imp.defaultSampleSettings;
                bool changed = !imp.forceToMono || s.loadType != AudioClipLoadType.DecompressOnLoad || s.compressionFormat != AudioCompressionFormat.Vorbis;
                if (!changed) continue;
                imp.forceToMono = true;
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.7f;
                imp.defaultSampleSettings = s;
                imp.SaveAndReimport();
            }
        }
    }
}
