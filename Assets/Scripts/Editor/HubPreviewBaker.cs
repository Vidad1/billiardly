using System.Collections.Generic;
using PocketHex.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Bakes the room's code-built visuals (the roulette console and buttons, the candle flame) into
    /// Assets/Prefabs/HubPreview.prefab, so the editor shows them without Play (<see cref="HubPreview"/>).
    /// Two steps (DevBridge / script eval): <see cref="CaptureInPlay"/> in Play, in the room — copies those objects
    /// (renderers, text, lights only) and saves their run-time meshes, materials and textures as assets;
    /// then, out of Play, <see cref="PlaceInGameScene"/> puts the prefab into the Game scene (once) and saves it.
    /// Run again whenever that code changes how they look.
    /// </summary>
    public static class HubPreviewBaker
    {
        private const string PrefabPath = "Assets/Prefabs/HubPreview.prefab";
        private const string Folder = "Assets/Models/HubPreview";
        private static readonly string[] Sources = { "Roulette", "CandleFlame" };

        public static string CaptureInPlay()
        {
            if (!Application.isPlaying) return "enter Play first (in the room)";
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets/Models", "HubPreview");
            var saved = new Dictionary<Object, Object>();
            var root = new GameObject("HubPreview");
            var found = new List<string>();
            try
            {
                foreach (var name in Sources)
                {
                    var src = GameObject.Find(name);
                    if (src == null) continue;
                    // copied while inactive: the copy's scripts don't wake up (the candle would grow a second flame)
                    bool was = src.activeSelf;
                    src.SetActive(false);
                    var copy = Object.Instantiate(src, src.transform.position, src.transform.rotation);
                    src.SetActive(was);
                    copy.name = "Preview_" + name;
                    Strip(copy);
                    copy.SetActive(true);
                    copy.transform.SetParent(root.transform, true);
                    found.Add(name);
                }

                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = (Material)Persist(mats[i], saved);
                    r.sharedMaterials = mats;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null) mf.sharedMesh = (Mesh)Persist(mf.sharedMesh, saved);
                }

                // no HubPreview yet: in Play it would switch the copy off at once (it's added out of Play, PlaceInGameScene)
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.Destroy(root);
            }

            AssetDatabase.SaveAssets();
            return $"captured {string.Join(", ", found)}: {saved.Count} assets";
        }

        /// <summary>Out of Play: an instance of the prefab in the Game scene (an old one is replaced); the scene is saved.</summary>
        public static string PlaceInGameScene()
        {
            if (Application.isPlaying) return "stop Play first";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) return "nothing captured";
            var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            contents.SetActive(true);
            if (contents.GetComponent<HubPreview>() == null) contents.AddComponent<HubPreview>();
            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
            PrefabUtility.UnloadPrefabContents(contents);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var scene = SceneManager.GetSceneByPath(SceneBuilder.GameScenePath);
            bool opened = false;
            if (!scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(SceneBuilder.GameScenePath, OpenSceneMode.Additive);
                opened = true;
            }
            else if (scene.isDirty) return "the Game scene has unsaved changes — skipped";

            foreach (var g in scene.GetRootGameObjects())
                if (g.name == prefab.name) Object.DestroyImmediate(g);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            inst.transform.SetAsLastSibling();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            if (opened) EditorSceneManager.CloseScene(scene, true);
            return "placed in " + scene.path;
        }

        /// <summary>Only what is seen stays: no scripts (except TextMesh, a built-in), no colliders.</summary>
        private static void Strip(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var b in go.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(b);
        }

        /// <summary>A run-time object (no asset path) → its copy saved as an asset; assets stay as they are.</summary>
        private static Object Persist(Object o, Dictionary<Object, Object> saved)
        {
            if (o == null || AssetDatabase.Contains(o)) return o;
            if (saved.TryGetValue(o, out var done)) return done;
            Object copy;
            string ext;
            switch (o)
            {
                case Mesh m: copy = Object.Instantiate(m); ext = "asset"; break;
                case Texture2D t: copy = Object.Instantiate(t); ext = "asset"; break;
                case Material mat:
                {
                    var mc = new Material(mat);
                    foreach (var prop in mc.GetTexturePropertyNames())
                    {
                        var tex = mc.GetTexture(prop);
                        if (tex != null && !AssetDatabase.Contains(tex)) mc.SetTexture(prop, (Texture)Persist(tex, saved));
                    }
                    copy = mc;
                    ext = "mat";
                    break;
                }
                default: return o;
            }

            string name = o.name.Replace("(Clone)", "").Replace("(Instance)", "").Trim();
            if (name.Length == 0) name = o.GetType().Name;
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            var path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{name}.{ext}");
            AssetDatabase.CreateAsset(copy, path);
            saved[o] = copy;
            return copy;
        }
    }
}
