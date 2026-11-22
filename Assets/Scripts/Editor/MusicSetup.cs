using System.IO;
using System.Linq;
using PocketHex.Audio;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Music: build Resources/MusicLibrary from the files in Assets/Audio/Music (mp3, wav, ogg).
    /// Import is streaming (Streaming, Vorbis): long tracks don't sit in memory whole.
    /// Title and author come from the file tags if they are empty; fields already filled in are left alone.
    /// </summary>
    public static class MusicSetup
    {
        private const string MusicDir = "Assets/Audio/Music";
        private const string LibraryPath = "Assets/Resources/MusicLibrary.asset";

        [MenuItem("Billiardly/Подключить музыку", priority = 31)]
        public static string Setup()
        {
            var lib = AssetDatabase.LoadAssetAtPath<MusicLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<MusicLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }

            var files = Directory.Exists(MusicDir)
                ? Directory.GetFiles(MusicDir).Where(f => f.EndsWith(".mp3") || f.EndsWith(".wav") || f.EndsWith(".ogg")).OrderBy(f => f).ToList()
                : new System.Collections.Generic.List<string>();
            foreach (var path in files)
            {
                var file = path.Replace('\\', '/');
                if (AssetImporter.GetAtPath(file) is AudioImporter imp)
                {
                    var s = imp.defaultSampleSettings;
                    s.loadType = AudioClipLoadType.Streaming;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.6f;
                    s.preloadAudioData = false;
                    imp.defaultSampleSettings = s;
                    imp.loadInBackground = true;
                    imp.forceToMono = false;
                    imp.SaveAndReimport();
                }

                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(file);
                if (clip == null || lib.tracks.Any(t => t.clip == clip)) continue;
                var (title, artist) = Tags(file);
                lib.tracks.Add(new MusicLibrary.Track
                {
                    clip = clip,
                    name = title ?? clip.name,
                    title = title ?? clip.name.Replace('-', ' ').Replace('_', ' '),
                    artist = artist ?? "",
                    volume = 0.7f,
                });
            }

            lib.tracks.RemoveAll(t => t.clip == null);
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            return $"музыка: {lib.tracks.Count} трек(ов): " + string.Join("; ", lib.tracks.Select(t => $"{t.title} — {t.artist}"));
        }

        /// <summary>Title and author from ID3 tags (via ffprobe, if available).</summary>
        private static (string title, string artist) Tags(string assetPath)
        {
            try
            {
                foreach (var probe in new[] { "/opt/homebrew/bin/ffprobe", "/usr/local/bin/ffprobe", "ffprobe" })
                {
                    if (probe.StartsWith("/") && !File.Exists(probe)) continue;
                    var psi = new System.Diagnostics.ProcessStartInfo(probe,
                        $"-v error -show_entries format_tags=title,artist -of default=nw=1 \"{Path.GetFullPath(assetPath)}\"")
                    { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                    using var p = System.Diagnostics.Process.Start(psi);
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    string title = null, artist = null;
                    foreach (var line in output.Split('\n'))
                    {
                        if (line.StartsWith("TAG:title=")) title = line.Substring(10).Trim();
                        if (line.StartsWith("TAG:artist=")) artist = line.Substring(11).Trim();
                    }

                    return (title, artist);
                }
            }
            catch
            {
                // no ffprobe — titles from the file name
            }

            return (null, null);
        }
    }
}
