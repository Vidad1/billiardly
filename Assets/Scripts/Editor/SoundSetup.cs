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
            SoundId.CueHit => (1f, 0.04f, true, 0.05f, 2, "cue hits the cue ball, volume follows power"),
            SoundId.BallClack => (0.9f, 0.06f, true, 0.025f, 4, "ball on ball, volume follows speed"),
            SoundId.Cushion => (0.75f, 0.06f, true, 0.03f, 3, "ball on cushion"),
            SoundId.Pocket => (1f, 0.04f, true, 0.05f, 3, "ball in a pocket"),
            SoundId.UiClick => (0.8f, 0.03f, false, 0.03f, 2, "any UI button"),
            SoundId.UiTick => (0.6f, 0.04f, false, 0.03f, 2, "arrow selection: cards, pockets, bet"),
            SoundId.Denied => (0.8f, 0f, false, 0.2f, 1, "not allowed: not enough money, error"),
            SoundId.ChatPop => (0.7f, 0.03f, false, 0.1f, 2, "chat message, players joining and leaving"),
            SoundId.Ready => (0.85f, 0f, false, 0.2f, 1, "Ready at the table"),
            SoundId.CardFlip => (0.8f, 0.06f, false, 0.05f, 2, "took a card in the draft"),
            SoundId.CardBuff => (0.9f, 0f, false, 0.1f, 2, "played a buff, Safety Net"),
            SoundId.CardDebuff => (0.9f, 0f, false, 0.1f, 2, "played a debuff, Skip Turn"),
            SoundId.BrickWall => (0.9f, 0.03f, false, 0.1f, 1, "Brick Wall — a wall at a pocket"),
            SoundId.YourTurn => (0.8f, 0f, false, 0.3f, 1, "your turn started"),
            SoundId.TimerTick => (0.65f, 0f, false, 0.3f, 1, "last 5 seconds of the turn"),
            SoundId.Score => (0.85f, 0.02f, false, 0.1f, 2, "potted — a point"),
            SoundId.Foul => (0.75f, 0f, false, 0.3f, 1, "cue ball in a pocket (foul)"),
            SoundId.Win => (0.9f, 0f, false, 1f, 1, "match won"),
            SoundId.TutorialComplete => (0.9f, 0f, false, 1f, 1, "the tutorial's end screen"),
            SoundId.MatchOver => (0.85f, 0f, false, 1f, 1, "match over — not a win"),
            SoundId.Footstep => (0.45f, 0.08f, true, 0.12f, 4, "footsteps in the room (yours and others')"),
            SoundId.Chair => (0.7f, 0.05f, true, 0.2f, 2, "sat down or stood up"),
            SoundId.Eat => (0.85f, 0.04f, true, 0.3f, 2, "ate a crab"),
            SoundId.Drink => (0.85f, 0.04f, true, 0.3f, 2, "drank beer"),
            SoundId.GlassBreak => (0.9f, 0.08f, true, 0.05f, 3, "a thrown bottle breaks"),
            SoundId.RouletteRoll => (0.7f, 0f, true, 0.5f, 1, "roulette: the ball runs around"),
            SoundId.RouletteSettle => (0.8f, 0f, true, 0.5f, 1, "roulette: the ball bounces and settles"),
            SoundId.Coins => (0.85f, 0f, false, 0.2f, 1, "roulette win, purchase"),
            SoundId.Lose => (0.75f, 0f, false, 0.3f, 1, "roulette loss"),
            SoundId.WallBreak => (0.8f, 0.06f, true, 0.1f, 2, "Brick Wall falls apart when its card ends"),
            SoundId.DiceShake => (0.65f, 0.08f, true, 0.25f, 1, "the dice on the wall shaken (E)"),
            SoundId.Whoosh => (0.55f, 0.1f, true, 0.1f, 2, "a swing: a thrown bottle, a cue turned round (Mouse Inverse)"),
            _ => (1f, 0f, false, 0.02f, 3, ""),
        };

        [MenuItem("Billiardly/Build sound library", priority = 13)]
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
            return $"sound library: {LibraryPath}, sounds {lib.sounds.Count}, clips {clips}" + (missing.Count > 0 ? $", missing files: {string.Join(", ", missing)}" : "");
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
