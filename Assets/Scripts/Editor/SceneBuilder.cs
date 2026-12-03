using System.IO;
using PocketHex.App;
using PocketHex.Gameplay;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// Initial project build: settings, materials, the Table/Ball/Cue prefabs, the MainMenu and Game scenes,
    /// post-processing and lighting in the How to Fish style. Run from the Billiardly menu.
    ///
    /// This is a "starter generator": after the build the scenes and prefabs are normal assets edited in the Editor.
    /// Rebuilding overwrites the prefabs and scenes (settings and materials are kept).
    /// If Assets/Models has Table.fbx / Cue.fbx / Ball.fbx / Room.fbx — the models are used, otherwise placeholders.
    /// </summary>
    public static class SceneBuilder
    {
        private const string SettingsDir = "Assets/Settings/Game";
        private const string PrefabsDir = "Assets/Prefabs";
        private const string ScenesDir = "Assets/Scenes";
        private const string ModelsDir = "Assets/Models";
        private const string VolumePath = "Assets/Settings/GameVolumeProfile.asset";
        private const string GameConfigPath = SettingsDir + "/GameConfig.asset";
        private const string TableSettingsPath = SettingsDir + "/TableSettings.asset";

        public static string GameScenePath => $"{ScenesDir}/{SceneNames.Game}.unity";
        public static string MenuScenePath => $"{ScenesDir}/{SceneNames.MainMenu}.unity";

        [MenuItem("Billiardly/Build prefabs and scenes", priority = 0)]
        public static void BuildAll()
        {
            // The build recreates the scenes: the open scene will close, so unsaved work is left alone.
            var open = SceneManager.GetActiveScene();
            if (open.isDirty && !string.IsNullOrEmpty(open.path))
            {
                Debug.LogError("[Billiardly] Save or discard the changes in the open scene before rebuilding.");
                return;
            }

            Directory.CreateDirectory(SettingsDir);
            Directory.CreateDirectory(PrefabsDir);
            Directory.CreateDirectory(ScenesDir);
            AssetDatabase.Refresh();

            var gameConfig = GetOrCreateAsset<GameConfig>(GameConfigPath);
            var tableSettings = GetOrCreateAsset<TableSettings>(TableSettingsPath);
            var physics = GetOrCreateAsset<BallPhysicsSettings>($"{SettingsDir}/BallPhysicsSettings.asset");

            var ballPrefab = BuildBallPrefab(tableSettings);
            var tablePrefab = BuildTablePrefab(tableSettings, physics, ballPrefab);
            var cuePrefab = BuildCuePrefab();
            var volume = BuildVolumeProfile();
            TuneRenderPipeline();

            BuildMenuScene(gameConfig);
            BuildGameScene(gameConfig, tableSettings, tablePrefab, cuePrefab, volume);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MenuScenePath, true),
                new EditorBuildSettingsScene(GameScenePath, true),
            };
            ApplyProductSettings();

            EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);

            Debug.Log("[Billiardly] Build done: prefabs in Assets/Prefabs, scenes MainMenu and Game.");
        }

        /// <summary>Game name, company and build identifier.</summary>
        public static string ApplyProductSettings()
        {
            PlayerSettings.productName = "Billiardly";
            PlayerSettings.companyName = "Billiardly";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.billiardly.game");
            // The game must not pause without focus: the host of an online game keeps computing shots.
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            return $"{PlayerSettings.companyName}/{PlayerSettings.productName} {PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone)}";
        }

        /// <summary>Swap the model materials for the project materials (after re-exporting from Blender) — without rebuilding scenes.</summary>
        [MenuItem("Billiardly/Update model materials", priority = 10)]
        public static void RefreshModelMaterials()
        {
            foreach (var name in new[] { "Table", "Cue", "Ball", "Room", "Character" }) LoadModel(name);
            AssetDatabase.SaveAssets();
            Debug.Log("[Billiardly] Model materials updated.");
        }

        /// <summary>
        /// Hub (block 9): the character prefab from Character.fbx, room colliders (to walk), the reference in the Game scene's GameManager.
        /// Doesn't rebuild the scene — only adds to it.
        /// </summary>
        [MenuItem("Billiardly/Set up character and hub room", priority = 11)]
        public static void SetupHub()
        {
            string roomPath = $"{ModelsDir}/Room.fbx";
            if (AssetImporter.GetAtPath(roomPath) is ModelImporter roomImporter && !roomImporter.addCollider)
            {
                roomImporter.addCollider = true; // floor, walls and furniture are solid for the player
                roomImporter.SaveAndReimport();
            }

            LoadModel("Room");
            var model = LoadModel("Character");
            if (model == null)
            {
                Debug.LogError("[Billiardly] No Assets/Models/Character.fbx — run Art/Blender/scripts/build_character.py");
                return;
            }

            Directory.CreateDirectory(PrefabsDir);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = "Character";
            if (instance.GetComponent<CharacterAvatar>() == null) instance.AddComponent<CharacterAvatar>();
            foreach (var r in instance.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            var prefab = PrefabUtility.SaveAsPrefabAsset(instance, $"{PrefabsDir}/Character.prefab");
            Object.DestroyImmediate(instance);

            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            var manager = Object.FindAnyObjectByType<GameManager>();
            if (manager != null) SetField(manager, "characterPrefab", prefab.GetComponent<CharacterAvatar>());
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Billiardly] Character and hub set up: Assets/Prefabs/Character.prefab, Game.unity.");
        }

        /// <summary>
        /// Rebuild only the character prefab after re-exporting Character.fbx (new hats etc.):
        /// materials from StyleKit, the prefab in the same place (scene references are kept), no scenes are opened.
        /// </summary>
        [MenuItem("Billiardly/Rebuild character prefab", priority = 12)]
        public static string RebuildCharacterPrefab()
        {
            var model = LoadModel("Character");
            if (model == null) return "error: no Assets/Models/Character.fbx";
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = "Character";
            if (instance.GetComponent<CharacterAvatar>() == null) instance.AddComponent<CharacterAvatar>();
            foreach (var r in instance.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            PrefabUtility.SaveAsPrefabAsset(instance, $"{PrefabsDir}/Character.prefab");
            int parts = instance.transform.childCount;
            Object.DestroyImmediate(instance);
            AssetDatabase.SaveAssets();
            return $"character prefab rebuilt: {parts} parts";
        }

        /// <summary>The same for DevBridge (invoke): returns a string.</summary>
        public static string DebugSetupHub()
        {
            SetupHub();
            return "hub set up";
        }

        [MenuItem("Billiardly/Open scene Game", priority = 20)]
        public static void OpenGame()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(GameScenePath);
        }

        [MenuItem("Billiardly/Open scene MainMenu", priority = 21)]
        public static void OpenMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(MenuScenePath);
        }

        private static T GetOrCreateAsset<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        /// <summary>
        /// Load a model and swap its embedded materials for the project materials (Assets/Materials) with the same name —
        /// so colors and smoothness are edited in one place, and PlayerCue finds the cue inlay by the name "CueAccent".
        /// </summary>
        private static GameObject LoadModel(string name)
        {
            string path = $"{ModelsDir}/{name}.fbx";
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) return null;

            bool changed = false;
            foreach (var embedded in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(embedded is Material m)) continue;
                var fallback = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
                var target = StyleKit.GetNamed(m.name, fallback);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(m), target);
                changed = true;
            }

            if (changed)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        // ------------------------------------------------------------------ ball

        private static GameObject BuildBallPrefab(TableSettings t)
        {
            var root = new GameObject("Ball");
            var body = root.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezePositionY;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.mass = 0.17f;
            root.AddComponent<SphereCollider>().radius = t.ballRadius;
            root.AddComponent<Ball>();

            GameObject mesh;
            var model = LoadModel("Ball");
            if (model != null)
            {
                mesh = (GameObject)PrefabUtility.InstantiatePrefab(model);
                mesh.transform.SetParent(root.transform, false);
                // The ball model has unit diameter (1 m) centered at zero.
                mesh.transform.localScale = Vector3.one * (t.ballRadius * 2f);
            }
            else
            {
                mesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(mesh.GetComponent<Collider>());
                mesh.transform.SetParent(root.transform, false);
                mesh.transform.localScale = Vector3.one * (t.ballRadius * 2f);
            }

            mesh.name = "Mesh";
            return SavePrefab(root, "Ball");
        }

        private static Material BallMaterial(int number) =>
            StyleKit.GetOrCreate($"Ball_{number:00}", Color.white, 0.82f, BallTextures.GetOrCreate(number));

        // ------------------------------------------------------------------ table

        private static GameObject BuildTablePrefab(TableSettings t, BallPhysicsSettings physics, GameObject ballPrefab)
        {
            var root = new GameObject("Table");
            var tablePhysics = root.AddComponent<TablePhysics>();
            tablePhysics.Setup(t, physics);

            var modelRoot = new GameObject("Model").transform;
            modelRoot.SetParent(root.transform, false);
            var model = LoadModel("Table");
            if (model != null)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.transform.SetParent(modelRoot, false);
            }
            else
            {
                PlaceholderTable(modelRoot, t);
            }

            TableColliders.Build(root.transform, t);

            var balls = new GameObject("Balls").transform;
            balls.SetParent(root.transform, false);
            foreach (var placement in RackLayout.Standard(t))
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(ballPrefab, balls);
                go.name = placement.Number == 0 ? "Ball_Cue" : $"Ball_{placement.Number:00}";
                go.GetComponent<Ball>().SetNumber(placement.Number);
                go.transform.localPosition = new Vector3(placement.Position.x, t.ballRadius, placement.Position.y);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = BallMaterial(placement.Number);
            }

            return SavePrefab(root, "Table");
        }

        /// <summary>Placeholder table from primitives (before the Blender model).</summary>
        private static void PlaceholderTable(Transform parent, TableSettings t)
        {
            float L = t.length, W = t.width, rail = t.railWidth, hx = L / 2, hz = W / 2;
            float cut = t.cornerPocketCut, side = t.sidePocketMouth / 2;
            var cloth = StyleKit.GetOrCreate("Cloth", StyleKit.Cloth, 0.05f);
            var cushion = StyleKit.GetOrCreate("CushionCloth", StyleKit.CushionCloth, 0.05f);
            var wood = StyleKit.GetOrCreate("Wood", StyleKit.Wood, 0.25f);
            var pocket = StyleKit.GetOrCreate("Pocket", StyleKit.Pocket, 0.1f);

            Box(parent, "Cloth", new Vector3(0, -0.02f, 0), new Vector3(L + rail, 0.04f, W + rail), cloth);
            Box(parent, "Frame", new Vector3(0, -0.12f, 0), new Vector3(L + rail * 2, 0.2f, W + rail * 2), wood);
            foreach (float sx in new[] { -1f, 0f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                Box(parent, "Leg", new Vector3(sx * (hx - 0.05f), -0.48f, sz * (hz - 0.02f)), new Vector3(0.12f, 0.6f, 0.12f), wood);
            foreach (float sz in new[] { -1f, 1f })
            {
                Box(parent, "Rail", new Vector3((-hx + cut - side) / 2, 0.02f, sz * (hz + rail / 2)), new Vector3(hx - cut - side, 0.04f, rail), cushion);
                Box(parent, "Rail", new Vector3((hx - cut + side) / 2, 0.02f, sz * (hz + rail / 2)), new Vector3(hx - cut - side, 0.04f, rail), cushion);
            }

            foreach (float sx in new[] { -1f, 1f })
                Box(parent, "Rail", new Vector3(sx * (hx + rail / 2), 0.02f, 0), new Vector3(rail, 0.04f, 2 * (hz - cut)), cushion);
            foreach (var p in TableColliders.PocketCenters(t))
            {
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(disc.GetComponent<Collider>());
                disc.name = "Pocket";
                disc.transform.SetParent(parent, false);
                disc.transform.localPosition = new Vector3(p.x, 0.001f, p.y);
                disc.transform.localScale = new Vector3(t.pocketRadius * 2, 0.002f, t.pocketRadius * 2);
                disc.GetComponent<Renderer>().sharedMaterial = pocket;
            }
        }

        private static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        // ------------------------------------------------------------------ cue

        private static GameObject BuildCuePrefab()
        {
            var root = new GameObject("Cue");
            var cue = root.AddComponent<PlayerCue>();
            var modelRoot = new GameObject("Model").transform;
            modelRoot.SetParent(root.transform, false);

            Renderer[] accents;
            var model = LoadModel("Cue");
            if (model != null)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.transform.SetParent(modelRoot, false);
                accents = System.Array.FindAll(instance.GetComponentsInChildren<Renderer>(),
                    r => System.Array.Exists(r.sharedMaterials, m => m != null && m.name.Contains("Accent")));
            }
            else
            {
                var shaft = StyleKit.GetOrCreate("CueShaft", StyleKit.CueShaft, 0.4f);
                var butt = StyleKit.GetOrCreate("CueButt", StyleKit.CueButt, 0.4f);
                var accent = StyleKit.GetOrCreate("CueAccent", StyleKit.AccentDefault, 0.4f);
                var tip = StyleKit.GetOrCreate("CueTip", StyleKit.CueTip, 0.1f);
                Segment(modelRoot, "Tip", 0f, 0.012f, 0.0062f, tip);
                Segment(modelRoot, "Shaft", 0.012f, 0.86f, 0.0075f, shaft);
                var acc = Segment(modelRoot, "Accent", 0.86f, 0.95f, 0.012f, accent);
                Segment(modelRoot, "Butt", 0.95f, 1.45f, 0.0145f, butt);
                accents = new[] { acc };
            }

            var so = new SerializedObject(cue);
            so.FindProperty("model").objectReferenceValue = modelRoot;
            var list = so.FindProperty("accentRenderers");
            list.arraySize = accents.Length;
            for (int i = 0; i < accents.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = accents[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return SavePrefab(root, "Cue");
        }

        private static Renderer Segment(Transform parent, string name, float from, float to, float radius, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            float len = to - from;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localPosition = new Vector3(0, 0, -(from + len / 2));
            go.transform.localScale = new Vector3(radius * 2, len / 2, radius * 2);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return r;
        }

        private static GameObject SavePrefab(GameObject root, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabsDir}/{name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ lighting and post-processing

        private static VolumeProfile BuildVolumeProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            if (profile != null) return profile;

            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumePath);

            var tone = Add<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.Neutral);

            var bloom = Add<Bloom>(profile);
            bloom.intensity.Override(0.25f);
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(0.6f);

            var color = Add<ColorAdjustments>(profile);
            color.postExposure.Override(0.2f);
            color.contrast.Override(6f);
            color.saturation.Override(-6f);

            var wb = Add<WhiteBalance>(profile);
            wb.temperature.Override(5f);

            // Lifted bluish shadows — an "airy" look, like the How to Fish screenshots.
            var smh = Add<ShadowsMidtonesHighlights>(profile);
            smh.shadows.Override(new Vector4(0.92f, 0.97f, 1.1f, 0.06f));

            var vignette = Add<Vignette>(profile);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        /// <summary>Better shadows for a small scene: a shorter distance gives crisper ball shadows.</summary>
        private static void TuneRenderPipeline()
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            if (asset == null) return;
            asset.shadowDistance = 10f;
            asset.shadowCascadeCount = 2;
            var so = new SerializedObject(asset);
            var res = so.FindProperty("m_MainLightShadowmapResolution");
            if (res != null) res.intValue = 4096;
            // shadows from the room lamps (point lights — 6 faces each): a bigger atlas
            var add = so.FindProperty("m_AdditionalLightsShadowmapResolution");
            if (add != null) add.intValue = 4096;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        // ------------------------------------------------------------------ scenes

        private static T Reload<T>(T asset) where T : Object
        {
            var path = AssetDatabase.GetAssetPath(asset);
            return string.IsNullOrEmpty(path) ? asset : AssetDatabase.LoadAssetAtPath<T>(path);
        }

        private static Scene BeginScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        private static void EndScene(Scene scene, string path) => EditorSceneManager.SaveScene(scene, path);

        private static void BuildMenuScene(GameConfig config) => BuildMenuSceneAdditive();

        /// <summary>
        /// Main menu scene (block 11): the same room, lighting and table as in the game, the menu camera and the character on the table.
        /// Built as a separate scene next to the open one — the open one (even unsaved) is left alone.
        /// </summary>
        [MenuItem("Billiardly/Build main menu scene", priority = 1)]
        public static void BuildMenuSceneMenu() => Debug.Log("[Billiardly] " + BuildMenuSceneAdditive());

        /// <summary>
        /// Rebuild the menu scene even if it is open with unsaved changes (for example, the author's temporary camera —
        /// its position is already moved into MenuBackdrop). After the build the menu scene is opened again.
        /// </summary>
        public static string RebuildMenuSceneReplacingOpen()
        {
            if (SceneManager.GetActiveScene().path == MenuScenePath)
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); // close the open menu without saving
            string result = BuildMenuSceneAdditive();
            EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Single);
            return result;
        }

        public static string BuildMenuSceneAdditive()
        {
            var previous = SceneManager.GetActiveScene();
            // next to an open saved scene — as a separate one; if an empty untitled scene is open — right in it
            bool alone = string.IsNullOrEmpty(previous.path) && previous.rootCount == 0;
            var scene = alone ? previous : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene); // light and fog are written into the active scene
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(GameConfigPath);
            var t = AssetDatabase.LoadAssetAtPath<TableSettings>(TableSettingsPath);
            var tablePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/Table.prefab");
            var volume = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);

            var table = BuildEnvironment(volume, tablePrefab);
            if (table != null)
            {
                // in the menu the table is just decoration
                foreach (var b in table.GetComponentsInChildren<Behaviour>())
                    if (b is TablePhysics) b.enabled = false;
            }

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetPositionAndRotation(MenuBackdrop.CameraPosition, Quaternion.Euler(MenuBackdrop.CameraEuler));
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = MenuBackdrop.CameraFov;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = StyleKit.Fog;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var backdrop = new GameObject("MenuBackdrop").AddComponent<MenuBackdrop>();
            var character = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/Character.prefab");
            if (character != null) SetField(backdrop, "characterPrefab", character.GetComponent<CharacterAvatar>());
            SetField(backdrop, "menuCamera", cam);

            var menu = new GameObject("MainMenu").AddComponent<MainMenu>();
            SetField(menu, "config", config);

            string summary = $"menu scene built: {MenuScenePath} (table {(table != null ? "yes" : "no")}, character {(character != null ? "yes" : "no")})";
            EditorSceneManager.SaveScene(scene, MenuScenePath);
            if (alone) return summary;
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
            return summary;
        }

        /// <summary>
        /// Add (replace) the room lamps in the saved Game and MainMenu scenes without rebuilding them.
        /// An open unsaved scene is left alone.
        /// </summary>
        [MenuItem("Billiardly/Update lamps in scenes", priority = 14)]
        public static void UpdateRoomLightsMenu() => Debug.Log("[Billiardly] " + UpdateRoomLights());

        public static string UpdateRoomLights() => UpdateRoomLights(GameScenePath, MenuScenePath);

        /// <summary>The same for the given scenes only (e.g. just the Game scene).</summary>
        public static string UpdateRoomLights(params string[] paths)
        {
            var report = new System.Text.StringBuilder();
            foreach (var path in paths)
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = false;
                if (!scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    opened = true;
                }
                else if (scene.isDirty)
                {
                    report.Append($"{path}: open with unsaved changes — skipped; ");
                    continue;
                }

                Transform environment = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name == RoomLighting.RootName) Object.DestroyImmediate(root);
                    else if (root.name == "Environment") environment = root.transform;
                }

                if (environment != null)
                    for (int i = environment.childCount - 1; i >= 0; i--)
                        if (environment.GetChild(i).name == RoomLighting.RootName) Object.DestroyImmediate(environment.GetChild(i).gameObject);

                var lights = RoomLighting.Build(environment);
                if (environment == null) SceneManager.MoveGameObjectToScene(lights.gameObject, scene);
                int count = lights.childCount;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                if (opened) EditorSceneManager.CloseScene(scene, true);
                report.Append($"{path}: lamps {count}; ");
            }

            return report.ToString();
        }

        /// <summary>Light, fog, post-processing, room and table — shared by the menu and the game. Returns the table.</summary>
        private static GameObject BuildEnvironment(VolumeProfile volume, GameObject tablePrefab)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = StyleKit.SunColor;
            sun.intensity = RoomLighting.SunIntensity; // only overall brightness: shadows come from the room lamps
            sun.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(46f, 200f, 0f); // "window" light on the back wall

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = StyleKit.AmbientSky;
            RenderSettings.ambientEquatorColor = StyleKit.AmbientEquator;
            RenderSettings.ambientGroundColor = StyleKit.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = RoomLighting.FogColor;
            RenderSettings.fogStartDistance = RoomLighting.FogStart;
            RenderSettings.fogEndDistance = RoomLighting.FogEnd;
            RenderSettings.skybox = null;

            var volumeGo = new GameObject("Global Volume");
            var v = volumeGo.AddComponent<Volume>();
            v.isGlobal = true;
            v.sharedProfile = volume;

            var environment = new GameObject("Environment").transform;
            var room = LoadModel("Room");
            if (room != null)
            {
                var roomGo = (GameObject)PrefabUtility.InstantiatePrefab(room);
                roomGo.transform.SetParent(environment, false);
                // Walls and furniture cast shadows: the sun through the windows gives bright patches on the floor, chairs and the table give shadows.
            }
            else PlaceholderRoom(environment);

            RoomLighting.Build(environment); // lamps under the ceiling

            if (tablePrefab == null) return null;
            var table = (GameObject)PrefabUtility.InstantiatePrefab(tablePrefab);
            table.transform.position = Vector3.zero;
            return table;
        }

        private static void BuildGameScene(GameConfig config, TableSettings t, GameObject tablePrefab, GameObject cuePrefab, VolumeProfile volume)
        {
            var scene = BeginScene();
            // Changing the scene unloads "unused" assets — fetch the references again.
            config = AssetDatabase.LoadAssetAtPath<GameConfig>(GameConfigPath);
            t = AssetDatabase.LoadAssetAtPath<TableSettings>(TableSettingsPath);
            tablePrefab = Reload(tablePrefab);
            cuePrefab = Reload(cuePrefab);
            volume = Reload(volume);

            // light, fog, post-processing, room and table
            var table = BuildEnvironment(volume, tablePrefab);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = StyleKit.Fog;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var tableCam = camGo.AddComponent<TableCamera>();
            SetField(tableCam, "table", t);
            SetField(tableCam, "target", table.transform);

            var cues = new GameObject("Cues").transform;

            var manager = new GameObject("GameManager").AddComponent<GameManager>();
            SetField(manager, "config", config);
            SetField(manager, "table", table.GetComponent<TablePhysics>());
            SetField(manager, "cuesRoot", cues);
            SetField(manager, "cuePrefab", cuePrefab.GetComponent<PlayerCue>());
            SetField(manager, "tableCamera", tableCam);
            var character = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/Character.prefab");
            if (character != null) SetField(manager, "characterPrefab", character.GetComponent<CharacterAvatar>());

            tableCam.Fit();
            EndScene(scene, GameScenePath);
        }

        /// <summary>Debug (DevBridge invoke): model bounds in the open scene.</summary>
        public static string DebugBounds()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in Object.FindObjectsByType<Camera>())
                sb.AppendLine($"CAMERA {c.name} main={c == Camera.main} pos={c.transform.position} rot={c.transform.eulerAngles} fov={c.fieldOfView}");
            foreach (var r in Object.FindObjectsByType<MeshRenderer>())
            {
                if (r.transform.parent != null && r.transform.parent.parent != null && r.transform.parent.parent.name == "Balls")
                {
                    var m = r.sharedMaterial;
                    var tex = m != null ? m.GetTexture("_BaseMap") : null;
                    sb.AppendLine($"BALL {r.transform.parent.name}: mat={(m != null ? m.name : "null")} tex={(tex != null ? tex.name : "null")} color={(m != null ? m.GetColor("_BaseColor").ToString() : "")}");
                    continue;
                }
                sb.AppendLine($"{r.name}: center={r.bounds.center} size={r.bounds.size} mats={r.sharedMaterials.Length} shadows={r.shadowCastingMode}");
            }

            return sb.ToString();
        }

        private static void PlaceholderRoom(Transform parent)
        {
            var floor = StyleKit.GetOrCreate("Floor", StyleKit.Floor, 0.1f);
            var wall = StyleKit.GetOrCreate("Wall", StyleKit.Wall, 0.05f);
            Box(parent, "Floor", new Vector3(0, -0.83f, 0), new Vector3(9f, 0.1f, 7f), floor);
            Box(parent, "Wall_Back", new Vector3(0, 0.6f, 3.5f), new Vector3(9f, 3f, 0.1f), wall);
            Box(parent, "Wall_Left", new Vector3(-4.5f, 0.6f, 0), new Vector3(0.1f, 3f, 7f), wall);
            Box(parent, "Wall_Right", new Vector3(4.5f, 0.6f, 0), new Vector3(0.1f, 3f, 7f), wall);
        }

        private static void SetField(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[Billiardly] No field {field} on {target.GetType().Name}");
                return;
            }

            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
