using PocketHex.Audio;
using System.Collections.Generic;
using System.Linq;
using PocketHex.App;
using PocketHex.Core;
using PocketHex.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Customization window at the mirror (temporary IMGUI). Left — the character (a separate camera renders it into a texture),
    /// right — the categories. ↑ / ↓ (or the move keys W / S) — category, ← / → (A / D) — item (tried on at once), Space — buy / equip,
    /// E or Esc — close (unbought items come off). The cue is shown next to the character.
    /// </summary>
    public sealed class CustomizationPanel : MonoBehaviour
    {
        private const int PreviewLayer = 31;
        private static readonly Vector3 PreviewSpot = new Vector3(0f, -60f, 0f);

        private static readonly (CosmeticSlot slot, string title)[] Slots =
        {
            (CosmeticSlot.Skin, "Skin"), (CosmeticSlot.Shirt, "Shirt"), (CosmeticSlot.HairColor, "Hair color"),
            (CosmeticSlot.Brows, "Brows"), (CosmeticSlot.Mustache, "Mustache"), (CosmeticSlot.Hat, "Hat"),
            (CosmeticSlot.HeadShape, "Head shape"), (CosmeticSlot.BodyShape, "Body"), (CosmeticSlot.Cue, "Cue"),
        };

        private CharacterAvatar _preview;
        private PlayerCue _previewCue;
        private Camera _camera;
        private RenderTexture _rt;
        private Material _blit;
        private Appearance _tryOn;
        private int _slot;
        private string _status;
        private float _statusUntil;
        private float _spin;
        private Color _playerColor;

        public bool IsOpen { get; private set; }

        /// <summary>What's equipped changed (update the character and the cue in the game).</summary>
        public event System.Action Changed;

        public void Init(CharacterAvatar characterPrefab, PlayerCue cuePrefab, Color playerColor)
        {
            _playerColor = playerColor;
            var root = new GameObject("CustomizationPreview").transform;
            root.SetParent(transform, false);
            root.position = PreviewSpot;

            _preview = Instantiate(characterPrefab, root);
            _preview.transform.localPosition = Vector3.zero;
            _preview.SetLayer(PreviewLayer);
            _preview.SetShadows(false, false);

            if (cuePrefab != null)
            {
                _previewCue = Instantiate(cuePrefab, root);
                foreach (var t in _previewCue.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = PreviewLayer;
                foreach (var r in _previewCue.GetComponentsInChildren<Renderer>(true)) r.receiveShadows = false;
                // the cue stands upright to the right of the character, butt down
                _previewCue.PlaceAt(PreviewSpot + new Vector3(0.55f, 1.5f, 0.05f), Quaternion.Euler(-90f, 0f, 0f));
                _previewCue.SetElevation(0f);
            }

            // sRGB texture: the camera writes linear colors into it, and our PreviewBlit shader shows them
            // with the same colors as in the room (the built-in Unlit/Texture drew the preview dark/purple in the build)
            _rt = new RenderTexture(560, 837, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "CustomizationPreview", antiAliasing = 4 };
            _camera = new GameObject("PreviewCamera").AddComponent<Camera>();
            _camera.transform.SetParent(root, false);
            _camera.transform.position = PreviewSpot + new Vector3(0.18f, 1.1f, 2.95f);
            _camera.transform.rotation = Quaternion.LookRotation(PreviewSpot + new Vector3(0.18f, 1.05f, 0f) - _camera.transform.position);
            _camera.fieldOfView = 44f; // the preview window is taller (9 categories) — the same width is visible as before
            _camera.cullingMask = 1 << PreviewLayer;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.2f, 0.33f, 0.4f);
            _camera.targetTexture = _rt;
            _camera.enabled = false;
            // the same color grading as the main camera (otherwise the colors are paler than in the room)
            var data = _camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var main = Camera.main;
            if (main != null) main.cullingMask &= ~(1 << PreviewLayer);
            ApplyPreview(ProfileStore.Current.look);
        }

        /// <summary>The SAVE button was clicked this frame (the try-on is saved; the room closes the window).</summary>
        public bool SaveClicked { get; private set; }

        private void LateUpdate() => SaveClicked = false;

        public void Open()
        {
            IsOpen = true;
            SaveClicked = false;
            _tryOn = ProfileStore.Current.look.Clone();
            _camera.enabled = true;
            ApplyPreview(_tryOn);
        }

        public void Close()
        {
            IsOpen = false;
            _camera.enabled = false;
            ApplyPreview(ProfileStore.Current.look);
        }

        private void ApplyPreview(Appearance look)
        {
            _preview.Apply(look);
            if (_previewCue != null) _previewCue.ApplySkin(look.Item(CosmeticSlot.Cue), _playerColor);
        }

        private List<CosmeticItem> Items => CosmeticCatalog.BySlot(Slots[_slot].slot).ToList();

        private void Update()
        {
            if (!IsOpen) return;
            _spin += Time.deltaTime * 25f;
            _preview.transform.localRotation = Quaternion.Euler(0f, Mathf.Sin(_spin * Mathf.Deg2Rad) * 35f, 0f);

            var kb = Keyboard.current;
            if (kb == null) return;
            // arrows, and the movement keys too (W/A/S/D by default — or whatever the player rebound them to)
            bool up = kb.upArrowKey.wasPressedThisFrame || Controls.Pressed(Control.MoveForward);
            bool down = kb.downArrowKey.wasPressedThisFrame || Controls.Pressed(Control.MoveBack);
            bool left = kb.leftArrowKey.wasPressedThisFrame || Controls.Pressed(Control.MoveLeft);
            bool right = kb.rightArrowKey.wasPressedThisFrame || Controls.Pressed(Control.MoveRight);
            if (up) { _slot = (_slot + Slots.Length - 1) % Slots.Length; Sfx.Play(SoundId.UiTick); }
            if (down) { _slot = (_slot + 1) % Slots.Length; Sfx.Play(SoundId.UiTick); }
            int dir = (right ? 1 : 0) - (left ? 1 : 0);
            if (dir != 0)
            {
                Step(dir);
                Sfx.Play(SoundId.UiTick);
            }
            if (kb.spaceKey.wasPressedThisFrame) BuyOrEquip();
        }

        private void Step(int dir)
        {
            var items = Items;
            var slot = Slots[_slot].slot;
            int i = items.FindIndex(x => x.Id == _tryOn.Get(slot));
            i = ((i < 0 ? 0 : i) + dir + items.Count) % items.Count;
            _tryOn.Set(slot, items[i].Id);
            ApplyPreview(_tryOn);
        }

        private void BuyOrEquip()
        {
            var profile = ProfileStore.Current;
            var item = _tryOn.Item(Slots[_slot].slot);
            if (!profile.Owns(item))
            {
                if (!profile.TryBuy(item))
                {
                    Status($"Not enough money for {item.Name}");
                    Sfx.Play(SoundId.Denied);
                    return;
                }

                Status($"Bought {item.Name}!");
                Sfx.Play(SoundId.Coins);
            }
            else Status($"{item.Name} equipped");

            profile.Equip(item);
            ProfileStore.Save();
            Changed?.Invoke();
        }

        /// <summary>Owned items in the try-on that differ from what's equipped (items not bought yet can't be saved).</summary>
        private bool Unsaved()
        {
            var profile = ProfileStore.Current;
            foreach (var (slot, _) in Slots)
            {
                var item = _tryOn.Item(slot);
                if (profile.Owns(item) && profile.look.Get(slot) != item.Id) return true;
            }

            return false;
        }

        /// <summary>E («save»): the same as the SAVE button, when there is something to save.</summary>
        public void SaveIfUnsaved()
        {
            if (Unsaved()) SaveTryOn();
        }

        /// <summary>SAVE: equip every owned item of the try-on.</summary>
        private void SaveTryOn()
        {
            var profile = ProfileStore.Current;
            foreach (var (slot, _) in Slots)
            {
                var item = _tryOn.Item(slot);
                if (profile.Owns(item)) profile.Equip(item);
            }

            ProfileStore.Save();
            Changed?.Invoke();
            Status("Saved");
        }

        private void Status(string text)
        {
            _status = text;
            _statusUntil = Time.unscaledTime + 2f;
        }

        // ------------------------------------------------------------------ UI

        private void OnGUI()
        {
            if (!IsOpen) return;
            Gui.Begin();
            GUI.depth = -10;
            var profile = ProfileStore.Current;

            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.55f), 0f);
            var panel = Gui.Centered(900, 690);
            Gui.Card(panel, Gui.Panel, 22f, 4f);
            Gui.OutlinedLabel(new Rect(panel.x, panel.y + 12, panel.width, 44), "Customize", 32, Color.white);
            Gui.Text(new Rect(panel.x, panel.y + 18, panel.width - 30, 36), $"${profile.money:N0}", 24, new Color(0.25f, 0.55f, 0.25f), TextAnchor.MiddleRight);

            // character
            var view = new Rect(panel.x + 26, panel.y + 70, 380, 568);
            Gui.Round(new Rect(view.x - 4, view.y - 4, view.width + 8, view.height + 8), Gui.Ink, 16f);
            if (Event.current.type == EventType.Repaint)
            {
                // GUI.DrawTexture in linear space brightens a render texture twice, and the built-in
                // Unlit/Texture doesn't draw it at all in the build — so we draw with our own shader (Resources/RuntimeShaders/PreviewBlit)
                if (_blit == null)
                {
                    var sample = Resources.Load<Material>("RuntimeShaders/PreviewBlit");
                    if (sample != null) _blit = new Material(sample);
                }

                if (_blit != null) Graphics.DrawTexture(view, _rt, _blit);
                else GUI.DrawTexture(view, _rt, ScaleMode.ScaleAndCrop);
            }

            // categories
            float x = view.xMax + 30, y = panel.y + 76, w = panel.xMax - x - 26;
            for (int s = 0; s < Slots.Length; s++)
            {
                bool sel = s == _slot;
                var row = new Rect(x, y, w, 47);
                var item = _tryOn.Item(Slots[s].slot);
                Gui.Card(row, sel ? new Color(1f, 0.88f, 0.55f) : new Color(0.93f, 0.89f, 0.8f), 12f, sel ? 3f : 2f);
                Gui.Text(new Rect(row.x + 14, row.y, 120, row.height), Slots[s].title, 17, Gui.Ink);

                // color swatch
                if (item.Color != null)
                    Gui.Round(new Rect(row.x + 140, row.y + 11.5f, 24, 24), CosmeticLook.ColorOf(item, Color.white), 12f);
                string arrows = sel ? $"<   {item.Name}   >" : item.Name;
                Gui.Text(new Rect(row.x + 172, row.y, w - 290, row.height), arrows, 18, Gui.Ink);

                string tag;
                Color tagColor;
                if (profile.look.Get(Slots[s].slot) == item.Id) { tag = "EQUIPPED"; tagColor = new Color(0.25f, 0.55f, 0.3f); }
                else if (profile.Owns(item)) { tag = item.Free ? "FREE" : "OWNED"; tagColor = new Color(0.3f, 0.45f, 0.7f); }
                else { tag = $"${item.Price}"; tagColor = profile.money >= item.Price ? new Color(0.75f, 0.45f, 0.1f) : new Color(0.8f, 0.25f, 0.2f); }
                Gui.Text(new Rect(row.x, row.y, w - 14, row.height), tag, 16, tagColor, TextAnchor.MiddleRight);
                y += 53;
            }

            var cur = _tryOn.Item(Slots[_slot].slot);
            string action = profile.Owns(cur) ? (profile.look.Get(Slots[_slot].slot) == cur.Id ? "Equipped" : "Space — equip") : $"Space — buy for ${cur.Price}";
            float aw = w - 160f; // the action and status on the left, SAVE on the right
            // SAVE: 10 % smaller (140 × 45), centred in the free band between the list and the keys line at the bottom
            float bandTop = y, bandBottom = panel.yMax - 40f, by = (bandTop + bandBottom) / 2f - 22.5f;
            Gui.Text(new Rect(x, by + 8, aw, 28), action, 18, Gui.Ink, TextAnchor.MiddleCenter);
            if (Time.unscaledTime < _statusUntil) Gui.OutlinedLabel(new Rect(x, by + 36, aw, 30), _status, 18, new Color(1f, 0.85f, 0.4f));
            // SAVE: green while the try-on has owned items that aren't equipped yet, grey (and inactive) when there's nothing to save
            bool unsaved = Unsaved();
            if (Gui.CartoonButton(new Rect(x + w - 140, by, 140, 45), "Save", new Color(0.36f, 0.72f, 0.4f), unsaved))
            {
                SaveTryOn();
                SaveClicked = true;
            }
            Gui.OutlinedLabel(new Rect(panel.x, panel.yMax - 34, panel.width, 24),
                $"{Controls.Name(Control.MoveForward)}/{Controls.Name(Control.MoveBack)} or ↑ ↓ — category  •  {Controls.Name(Control.MoveLeft)}/{Controls.Name(Control.MoveRight)} or ← → — item  •  Space — buy / equip  •  {Controls.Name(Control.Interact)} — save", 14, Color.white);
        }

        private void OnDestroy()
        {
            if (_rt != null) _rt.Release();
        }

        // ------------------------------------------------------------------ debug

        public static string DebugState()
        {
            var p = FindAnyObjectByType<CustomizationPanel>();
            if (p == null) return "no window";
            return $"open={p.IsOpen} category={Slots[p._slot].title} tryOn={JsonUtility.ToJson(p._tryOn)} money=${ProfileStore.Current.money}";
        }

        public static string DebugPixel()
        {
            var p = FindAnyObjectByType<CustomizationPanel>();
            if (p == null) return "none";
            var prev = RenderTexture.active;
            RenderTexture.active = p._rt;
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, false);
            t.ReadPixels(new Rect(5, 5, 1, 1), 0, 0);
            RenderTexture.active = prev;
            return $"rt sRGB={p._rt.sRGB} fmt={p._rt.graphicsFormat} pixel={t.GetPixel(0, 0)} bg={p._camera.backgroundColor} space={QualitySettings.activeColorSpace}";
        }

        public static string DebugKey(string key)
        {
            var p = FindAnyObjectByType<CustomizationPanel>();
            if (p == null || !p.IsOpen) return "window closed";
            switch (key)
            {
                case "up": p._slot = (p._slot + Slots.Length - 1) % Slots.Length; break;
                case "down": p._slot = (p._slot + 1) % Slots.Length; break;
                case "left": p.Step(-1); break;
                case "right": p.Step(1); break;
                case "space": p.BuyOrEquip(); break;
            }

            return DebugState();
        }
    }
}
