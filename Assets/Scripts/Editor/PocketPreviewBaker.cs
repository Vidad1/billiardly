using System.Collections.Generic;
using System.IO;
using PocketHex.Gameplay;
using PocketHex.Simulation;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Bakes the pockets as the game builds them into the table prefab, so they show without Play (<see cref="PocketPreview"/>).
    /// Two steps (DevBridge / script eval): <see cref="CaptureInPlay"/> in Play, in a room at Normal pockets — it saves
    /// the built meshes and materials as assets and notes what changed; then, out of Play, <see cref="ApplyToPrefab"/>
    /// writes that into Assets/Prefabs/Table.prefab. Run again whenever PocketTrim's look changes.
    /// </summary>
    public static class PocketPreviewBaker
    {
        private const string PrefabPath = "Assets/Prefabs/Table.prefab";
        private const string Folder = "Assets/Models/PocketPreview";
        private const string NotePath = "Library/PocketPreviewBake.json";

        [System.Serializable]
        private class Note
        {
            public List<SwapNote> swaps = new List<SwapNote>();
            public List<ToggleNote> toggles = new List<ToggleNote>();
            public List<NewNote> added = new List<NewNote>();
        }

        [System.Serializable] private class SwapNote { public string path; public string mesh; }
        [System.Serializable] private class ToggleNote { public string path; public bool enabledInPlay; public bool preview; }

        [System.Serializable]
        private class NewNote
        {
            public string parent, name, mesh;
            public Vector3 pos, scale;
            public Quaternion rot;
            public int layer;
            public List<string> materials = new List<string>();
        }

        /// <summary>In Play: save what the run-time code built on the room's table.</summary>
        public static string CaptureInPlay()
        {
            if (!Application.isPlaying) return "enter Play first (a room at Normal pockets)";
            TablePhysics table = null;
            foreach (var t in Object.FindObjectsByType<TablePhysics>())
                if (t.name != "BotSandbox") table = t;
            if (table == null) return "no table";
            var root = table.transform.root;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) return "no prefab";

            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets/Models", "PocketPreview");
            var saved = new Dictionary<Object, string>();
            var note = new Note();

            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                string path = PathOf(mf.transform, root);
                var inPrefab = path.Length == 0 ? prefab.transform : prefab.transform.Find(path);
                var r = mf.GetComponent<MeshRenderer>();
                if (inPrefab != null)
                {
                    var pmf = inPrefab.GetComponent<MeshFilter>();
                    if (pmf != null && mf.sharedMesh != null && pmf.sharedMesh != mf.sharedMesh)
                        note.swaps.Add(new SwapNote { path = path, mesh = Save(mf.sharedMesh, saved) });
                    var pr = inPrefab.GetComponent<MeshRenderer>();
                    if (pr != null && r != null && pr.enabled != r.enabled)
                        note.toggles.Add(new ToggleNote { path = path, enabledInPlay = pr.enabled, preview = r.enabled });
                    continue;
                }

                // built at run time: only the pocket trim and the cloth top (not the card effects)
                if (!(mf.name.StartsWith("PocketTrim_") || mf.name == "ClothTop")) continue;
                if (r == null || !r.enabled || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
                var n = new NewNote
                {
                    parent = PathOf(mf.transform.parent, root), name = "Preview_" + mf.name,
                    mesh = Save(mf.sharedMesh, saved),
                    pos = mf.transform.localPosition, rot = mf.transform.localRotation, scale = mf.transform.localScale,
                    layer = mf.gameObject.layer,
                };
                foreach (var m in r.sharedMaterials) n.materials.Add(Save(m, saved));
                note.added.Add(n);
            }

            AssetDatabase.SaveAssets();
            File.WriteAllText(NotePath, JsonUtility.ToJson(note, true));
            return $"captured: {note.swaps.Count} meshes swapped, {note.toggles.Count} renderers toggled, {note.added.Count} new objects, {saved.Count} assets";
        }

        /// <summary>Out of Play: write the captured preview into the table prefab (an old preview is replaced).</summary>
        public static string ApplyToPrefab()
        {
            if (Application.isPlaying) return "stop Play first";
            if (!File.Exists(NotePath)) return "nothing captured";
            var note = JsonUtility.FromJson<Note>(File.ReadAllText(NotePath));
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var old = root.GetComponent<PocketPreview>();
                if (old != null)
                {
                    old.Restore();
                    Object.DestroyImmediate(old);
                }

                var preview = root.AddComponent<PocketPreview>();
                int missing = 0;
                foreach (var s in note.swaps)
                {
                    var t = Find(root.transform, s.path);
                    var mf = t != null ? t.GetComponent<MeshFilter>() : null;
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(s.mesh);
                    if (mf == null || mesh == null) { missing++; continue; }
                    preview.swaps.Add(new PocketPreview.Swap { filter = mf, original = mf.sharedMesh });
                    mf.sharedMesh = mesh;
                }

                foreach (var g in note.toggles)
                {
                    var t = Find(root.transform, g.path);
                    var r = t != null ? t.GetComponent<MeshRenderer>() : null;
                    if (r == null) { missing++; continue; }
                    preview.toggles.Add(new PocketPreview.Toggle { renderer = r, enabledInPlay = g.enabledInPlay });
                    r.enabled = g.preview;
                }

                foreach (var a in note.added)
                {
                    var parent = Find(root.transform, a.parent);
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(a.mesh);
                    if (parent == null || mesh == null) { missing++; continue; }
                    var go = new GameObject(a.name);
                    go.layer = a.layer;
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = a.pos;
                    go.transform.localRotation = a.rot;
                    go.transform.localScale = a.scale;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mats = new Material[a.materials.Count];
                    for (int i = 0; i < mats.Length; i++) mats[i] = AssetDatabase.LoadAssetAtPath<Material>(a.materials[i]);
                    go.AddComponent<MeshRenderer>().sharedMaterials = mats;
                    preview.baked.Add(go);
                }

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                return $"prefab updated: {preview.swaps.Count} swaps, {preview.toggles.Count} toggles, {preview.baked.Count} objects, {missing} missing";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static string Save(Object asset, Dictionary<Object, string> saved)
        {
            if (asset == null) return "";
            string existing = AssetDatabase.GetAssetPath(asset);
            if (!string.IsNullOrEmpty(existing)) return existing;
            if (saved.TryGetValue(asset, out var path)) return path;
            Object copy = asset is Mesh m ? Object.Instantiate(m) : asset is Material mat ? new Material(mat) : null;
            if (copy == null) return "";
            path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{Clean(asset.name)}.{(asset is Mesh ? "asset" : "mat")}");
            AssetDatabase.CreateAsset(copy, path);
            saved[asset] = path;
            return path;
        }

        private static string Clean(string name)
        {
            name = name.Replace("(Clone)", "").Replace("(Instance)", "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Length > 0 ? name : "Mesh";
        }

        private static string PathOf(Transform t, Transform root)
        {
            if (t == null || t == root) return "";
            var parts = new List<string>();
            for (; t != null && t != root; t = t.parent) parts.Insert(0, t.name);
            return string.Join("/", parts);
        }

        private static Transform Find(Transform root, string path) => path.Length == 0 ? root : root.Find(path);
    }
}
