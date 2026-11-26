#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using PocketHex.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Editor tool (run in Play, in the room): paints the wall picture «The Regulars» — four club regulars in front of the pool table,
    /// dressed in the shop's cosmetics, photographed inside the real room (ceiling, lamps, the game's own light and shadows).
    /// Writes Assets/Textures/Painting_Friends.png. Call PaintingStudio.Shoot() (script eval / DevBridge), then refresh assets.
    /// The looks are picked by hand — each regular is a character, not a random mix:
    /// the cowboy, the old captain and the king clinking mugs, and the gentleman with his cue.
    /// </summary>
    public static class PaintingStudio
    {
        public const int Width = 1600, Height = 1000; // the painting is 2.0 × 1.25 m

        private static Appearance Look(string skin, string shirt, string hair, string brows, string mustache, string hat, string head, string body) =>
            new Appearance { skin = skin, shirt = shirt, hairColor = hair, brows = brows, mustache = mustache, hat = hat, headShape = head, bodyShape = body };

        private enum Pose { HandOnHip, ToastLeft, ToastRight, HoldCue, Magic }

        // (x in the room, look, pose) — left to right as seen in the painting
        private static readonly (float x, float z, Appearance look, Pose pose)[] Regulars =
        {
            (-1.08f, -1.1f, Look("skin_6", "shirt_plaid", "hair_ginger", "brows_bushy", "mustache_handlebar", "hat_cowboy", "head_long", "body_slim"), Pose.HandOnHip),
            (-0.37f, -1.28f, Look("skin_3", "shirt_sailor", "hair_white", "brows_bushy", "mustache_walrus", "hat_pirate", "head_round", "body_broad"), Pose.ToastLeft),
            (0.37f, -1.28f, Look("skin_4", "shirt_red", "hair_auburn", "brows_arched", "mustache_classic", "hat_crown", "head_big", "body_chunky"), Pose.ToastRight),
            (1.08f, -1.1f, Look("skin_2", "shirt_tuxedo", "hair_black", "brows_arched", "mustache_pencil", "hat_tophat", "head_egg", "body_regular"), Pose.HoldCue),
        };

        private static readonly List<GameObject> Spawned = new List<GameObject>();

        /// <summary>Set the scene, render, save. Returns where the file went.</summary>
        public static string Shoot()
        {
            var prefab = FindPrefab();
            if (prefab == null) return "no character prefab (start Play in the room)";
            Clear();

            // hide everyone else in the room (bots, other players) for the shot
            var hidden = new List<GameObject>();
            foreach (var a in Object.FindObjectsByType<CharacterAvatar>(FindObjectsSortMode.None))
                if (a.gameObject.activeSelf) { a.gameObject.SetActive(false); hidden.Add(a.gameObject); }

            float floor = HubLayout.FloorY;
            foreach (var r in Regulars)
            {
                var avatar = Object.Instantiate(prefab);
                avatar.gameObject.SetActive(true);
                avatar.name = "Regular";
                avatar.transform.SetPositionAndRotation(new Vector3(r.x, floor, r.z), Quaternion.Euler(0f, 180f + r.x * -9f, 0f)); // face the camera, turned a bit to the middle
                avatar.Apply(r.look);
                avatar.SetLayer(0);
                avatar.enabled = false; // the pose below stays (no idle animation)
                Spawned.Add(avatar.gameObject);
                SetPose(avatar, r.pose);
            }

            // a soft fill light from the camera side (a portrait, not a game frame)
            var fill = new GameObject("PaintingFill").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.transform.position = new Vector3(0.6f, floor + 2.3f, -2.8f);
            fill.range = 6f;
            fill.intensity = 2.6f; // a bright, warm portrait
            fill.color = new Color(1f, 0.9f, 0.78f);
            fill.shadows = LightShadows.Soft;
            Spawned.Add(fill.gameObject);
            var fill2 = new GameObject("PaintingFill2").AddComponent<Light>();
            fill2.type = LightType.Point;
            fill2.transform.position = new Vector3(-1.4f, floor + 1.9f, -2.4f);
            fill2.range = 5f;
            fill2.intensity = 1.2f;
            fill2.color = new Color(1f, 0.95f, 0.88f);
            Spawned.Add(fill2.gameObject);

            var cam = new GameObject("PaintingCamera").AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, floor + 1.45f, -4.25f);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(0f, floor + 1.35f, 1.0f) - cam.transform.position);
            cam.fieldOfView = 46f;
            cam.nearClipPlane = 0.05f;
            cam.cullingMask = ~((1 << MirrorReflection.SelfLayer) | (1 << MirrorReflection.SurfaceLayer));
            var data = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.renderShadows = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            Spawned.Add(cam.gameObject);

            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            cam.Render(); // the second frame has the shadow maps and the post-processing history settled

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();

            string path = Path.Combine(Application.dataPath, "Textures", "Painting_Friends.png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            foreach (var go in hidden) go.SetActive(true);
            return path;
        }

        /// <summary>Remove the regulars (they stay after Shoot so the shot can be looked at in the room).</summary>
        public static string Clear()
        {
            foreach (var go in Spawned) if (go != null) Object.Destroy(go);
            Spawned.Clear();
            return "cleared";
        }

        private static CharacterAvatar FindPrefab()
        {
            var hub = Object.FindAnyObjectByType<HubController>();
            if (hub == null) return null;
            var f = typeof(HubController).GetField("_prefab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return f?.GetValue(hub) as CharacterAvatar;
        }

        // ------------------------------------------------------------------ poses and props

        private static Transform Part(CharacterAvatar a, string name)
        {
            foreach (var t in a.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>Where the hand is: the end of the arm (the arm hangs down along its local −Y at rest).</summary>
        private static Vector3 Hand(Transform arm, float length) => arm.TransformPoint(Vector3.down * length);

        private static float ArmLength(Transform arm)
        {
            var r = arm.GetComponentInChildren<Renderer>();
            if (r == null) return 0.6f;
            return Mathf.Max(0.3f, arm.position.y - r.bounds.min.y - 0.04f);
        }

        private static void SetPose(CharacterAvatar a, Pose pose)
        {
            var armL = Part(a, "ArmL");
            var armR = Part(a, "ArmR");
            var head = Part(a, "Head");
            if (armL == null || armR == null) return;
            float len = ArmLength(armR);
            switch (pose)
            {
                case Pose.HandOnHip:
                    armL.localRotation = Quaternion.Euler(-10f, 0f, 38f);
                    armR.localRotation = Quaternion.Euler(-10f, 0f, -38f);
                    if (head != null) head.localRotation = Quaternion.Euler(0f, 10f, -4f);
                    break;
                case Pose.ToastLeft: // the left hand raises a mug high above the heads, a little toward the middle (a toast)
                    armL.localRotation = Quaternion.Euler(-176f, 0f, -14f);
                    armR.localRotation = Quaternion.Euler(-6f, 0f, -6f);
                    Mug(Hand(armL, len));
                    if (head != null) head.localRotation = Quaternion.Euler(-8f, 0f, -6f);
                    break;
                case Pose.ToastRight:
                    armR.localRotation = Quaternion.Euler(-176f, 0f, 14f);
                    armL.localRotation = Quaternion.Euler(-6f, 0f, 6f);
                    Mug(Hand(armR, len));
                    if (head != null) head.localRotation = Quaternion.Euler(-8f, 0f, 6f);
                    break;
                case Pose.HoldCue: // a cue standing on the floor by the outer (left) hand, clear of the others
                    armL.localRotation = Quaternion.Euler(-14f, 0f, -24f);
                    armR.localRotation = Quaternion.Euler(-4f, 0f, -4f);
                    Cue(Hand(armL, len));
                    if (head != null) head.localRotation = Quaternion.Euler(4f, 0f, 5f);
                    break;
                case Pose.Magic: // the outer (left) hand up and out, as if casting a spell
                    armL.localRotation = Quaternion.Euler(-160f, 0f, -30f);
                    armR.localRotation = Quaternion.Euler(-28f, 0f, -8f);
                    if (head != null) head.localRotation = Quaternion.Euler(-6f, -8f, 0f);
                    break;
            }
        }

        private static void Mug(Vector3 hand)
        {
            var src = GameObject.Find("DiningMug_0");
            if (src == null) return;
            var mug = Object.Instantiate(src);
            mug.name = "PaintingMug";
            foreach (var c in mug.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            foreach (Transform t in mug.GetComponentsInChildren<Transform>(true)) t.gameObject.SetActive(true);
            mug.transform.localScale = src.transform.lossyScale * 1.6f; // a big tankard reads better in a painting
            mug.transform.position = hand + Vector3.up * 0.02f;
            Spawned.Add(mug);
        }

        private static void Cue(Vector3 hand)
        {
            var root = new GameObject("PaintingCue");
            float floor = HubLayout.FloorY, top = hand.y + 0.32f;
            Piece(root, new Vector3(hand.x, (floor + hand.y - 0.25f) / 2f, hand.z), new Vector3(0.034f, (hand.y - 0.25f - floor) / 2f, 0.034f), new Color(0.23f, 0.17f, 0.24f));
            Piece(root, new Vector3(hand.x, (hand.y - 0.25f + top) / 2f, hand.z), new Vector3(0.024f, (top - hand.y + 0.25f) / 2f, 0.024f), new Color(0.92f, 0.84f, 0.67f));
            Piece(root, new Vector3(hand.x, top + 0.01f, hand.z), new Vector3(0.02f, 0.012f, 0.02f), new Color(0.3f, 0.48f, 0.79f));
            Spawned.Add(root);
        }

        private static void Piece(GameObject root, Vector3 center, Vector3 halfScale, Color color)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(root.transform, false);
            p.transform.position = center;
            p.transform.localScale = new Vector3(halfScale.x * 2f, halfScale.y, halfScale.z * 2f);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0.55f);
            p.GetComponent<Renderer>().sharedMaterial = m;
        }
    }
}
#endif
