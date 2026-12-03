using System;
using System.Collections.Generic;
using PocketHex.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PocketHex.App
{
    /// <summary>
    /// Settings window (uGUI) with tabs:
    ///  • GAME — mouse, view, game mode (pocket size), screen;
    ///  • GRAPHICS — "&lt; value &gt;" rows (arrows with the mouse or the arrow keys): preset, render, MSAA, shadows, post-processing, bloom, SMAA, VSync, FPS;
    ///  • SOUND — game volume (one slider; individual sounds — in Unity, Resources/SoundLibrary);
    ///  • CONTROLS — all control keys; keys can be rebound (Controls).
    /// Changes take effect with APPLY (Enter); BACK / Esc without APPLY throws them away.
    /// Opened from the main menu and from the pause in the room; Back or Esc — close.
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        private enum Tab { Game, Graphics, Sound, Controls }

        private Action _onClose;
        private RectTransform _content;
        private readonly Dictionary<Tab, Button> _tabs = new Dictionary<Tab, Button>();
        private Tab _tab = Tab.Game;

        public static bool IsOpen { get; private set; }

        /// <summary>Open on top of everything (its own canvas).</summary>
        public static SettingsPanel Open(Action onClose)
        {
            var canvas = UiKit.CreateCanvas("SettingsCanvas", 50);
            var panel = canvas.gameObject.AddComponent<SettingsPanel>();
            panel.Build(canvas.transform, onClose);
            return panel;
        }

        private void Build(Transform root, Action onClose)
        {
            _onClose = onClose;
            IsOpen = true;
            var dim = UiKit.Image(UiKit.Rect(root, "Dim").Fill(), new Color(0.05f, 0.04f, 0.08f, 0.55f));
            dim.raycastTarget = true;

            var box = UiKit.Panel(root, "Settings", UiKit.Cream);
            ((RectTransform)box.parent).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780, 610));
            var title = UiKit.Text(box, "SETTINGS", 44, UiKit.Gold, TextAlignmentOptions.Center, 0.25f);
            title.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -12), new Vector2(700, 56));

            var tabs = UiKit.Rect(box, "Tabs").At(new Vector2(0.5f, 1f), new Vector2(0, -78), new Vector2(660, 50));
            tabs.Row(14f, TextAnchor.MiddleCenter).childForceExpandWidth = true;
            foreach (Tab t in Enum.GetValues(typeof(Tab)))
            {
                var tab = t;
                var b = UiKit.Button(tabs, tab.ToString().ToUpperInvariant(), UiKit.Grey, () => Show(tab), 22f);
                _tabs[tab] = b;
            }

            _content = UiKit.Rect(box, "TabContent").Fill(40, 146, 40, 86);
            _back = UiKit.Button(box, "BACK", UiKit.Blue, Close, 24f);
            ((RectTransform)_back.transform).At(new Vector2(0.5f, 0f), new Vector2(0, 18), new Vector2(220, 54));
            // CONTROLS tab only: RESET KEYS between BACK and APPLY
            _resetKeys = UiKit.Button(box, "RESET KEYS", UiKit.Red, () =>
            {
                Controls.ResetAll();
                Show(Tab.Controls);
            }, 22f);
            ((RectTransform)_resetKeys.transform).At(new Vector2(0.5f, 0f), new Vector2(0, 18), new Vector2(220, 54));
            _apply = UiKit.Button(box, "APPLY", UiKit.Green, ApplyAll, 24f);
            ((RectTransform)_apply.transform).At(new Vector2(0.5f, 0f), new Vector2(125, 18), new Vector2(220, 54));
            Snapshot();
            Show(Tab.Game);
        }

        private Button _back, _resetKeys, _apply;

        private void Show(Tab tab)
        {
            _tab = tab;
            bool controls = tab == Tab.Controls;
            _resetKeys.gameObject.SetActive(controls);
            ((RectTransform)_back.transform).anchoredPosition = new Vector2(controls ? -245f : -125f, 18f);
            ((RectTransform)_apply.transform).anchoredPosition = new Vector2(controls ? 245f : 125f, 18f);
            _rows.Clear();
            _hint = null;
            foreach (var kv in _tabs)
            {
                var fill = kv.Value.targetGraphic as Image;
                if (fill != null) fill.color = kv.Key == tab ? UiKit.Orange : UiKit.Grey;
            }

            for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);
            switch (tab)
            {
                case Tab.Game: BuildGame(); break;
                case Tab.Graphics: BuildGraphics(); break;
                case Tab.Sound: BuildSound(); break;
                default: BuildControls(); break;
            }

            RefreshApply();
        }

        // ------------------------------------------------------------------ tabs

        private void BuildGame()
        {
            var col = UiKit.Rect(_content, "Column").Fill();
            col.Column(10f, 0, TextAnchor.UpperLeft);
            SliderRow(col, "MOUSE SENSITIVITY", GameSettings.MinSensitivity, GameSettings.MaxSensitivity, _sens,
                v => { _sens = v; RefreshApply(); }, v => $"{v / GameSettings.DefaultSensitivity:0.0}x");
            SliderRow(col, "FIELD OF VIEW", GameSettings.MinFov, GameSettings.MaxFov, _fov,
                v => { _fov = Mathf.Round(v); RefreshApply(); }, v => $"{Mathf.Round(v):0}°");
            // the game mode: a "< value >" row like in GRAPHICS (the arrows or Left / Right) — changed only from the main menu,
            // never in the middle of a singleplayer game or an online room
            bool modeLocked = FindAnyObjectByType<MainMenu>() == null;
            ArrowRowUi(col, "GAME MODE (POCKET SIZE)", () => PocketHex.Core.GameModes.Label(_mode),
                d => _mode = (PocketHex.Core.GameMode)Wrap((int)_mode + d, 3), null, modeLocked);
            if (modeLocked)
                UiKit.Text(col, "LEAVE THE CURRENT LOBBY TO CHANGE IT", 14, new Color(0.55f, 0.52f, 0.56f), TextAlignmentOptions.Left).Size(20f);
            _selected = 0;
            // check boxes: one neat column of equal rows (they don't stretch to fill the window); Developer mode is the last one
            var toggles = UiKit.Rect(col, "Toggles");
            var list = toggles.Column(ToggleGap, 0, TextAnchor.UpperLeft);
            list.childForceExpandWidth = false;
            toggles.Size(3 * ToggleRow + 2 * ToggleGap).flexibleHeight = 0f;
            UiKit.Toggle(toggles, "INVERT MOUSE Y", _invertY, v => { _invertY = v; RefreshApply(); }).Size(ToggleRow, 320f).flexibleHeight = 0f;
            UiKit.Toggle(toggles, "FULLSCREEN", _fullscreen, v => { _fullscreen = v; RefreshApply(); }).Size(ToggleRow, 320f).flexibleHeight = 0f;
            DeveloperRow(toggles);
            RefreshRows();
        }

        private const float ToggleRow = 34f, ToggleGap = 10f;

        /// <summary>
        /// Developer mode: a check box like the others. Clicking the empty box shows the code field; the right code
        /// turns the box green and shows ADD MONEY. Wrong codes lock the field for a while (<see cref="PocketHex.Balance.DevAccess"/>).
        /// Unchecking turns the mode off.
        /// </summary>
        private void DeveloperRow(RectTransform col)
        {
            var row = UiKit.Rect(col, "Developer");
            row.Row(14f).childForceExpandHeight = false;
            var le = row.Size(ToggleRow);
            le.flexibleHeight = 0f;
            le.flexibleWidth = 1f;
            bool on = PocketHex.Balance.BalanceSettings.DevMode;
            Toggle box = null;
            box = UiKit.Toggle(row, "DEVELOPER MODE", on, v =>
            {
                if (PocketHex.Balance.BalanceSettings.DevMode)
                {
                    if (v) return;
                    PocketHex.Balance.BalanceSettings.DevMode = false; // unchecked — off
                    Show(Tab.Game);
                    return;
                }

                box.SetIsOnWithoutNotify(false); // stays empty until the right code
                SetCodeVisible(_devCodeArea == null || !_devCodeArea.activeSelf);
            });
            var boxLe = box.Size(ToggleRow, 250f);
            boxLe.flexibleHeight = 0f;
            boxLe.flexibleWidth = 0f; // the field / ADD MONEY sit right after the label
            if (on)
            {
                UiKit.Button(row, "ADD MONEY", UiKit.Orange, OpenAddMoney, 18f).Size(ToggleRow + 4f, 200f);
                return;
            }

            // the code field: hidden until the box is clicked
            var area = UiKit.Rect(row, "Code");
            area.Row(10f).childForceExpandHeight = false;
            area.Size(ToggleRow, 120f + 10f + 70f + 10f + 330f); // the field, OK and the message — side by side, no gaps
            _devCodeArea = area.gameObject;
            string code = "";
            var input = UiKit.Input(area, "CODE", "", 8, v => code = v, 18f);
            input.contentType = TMP_InputField.ContentType.Pin;
            input.Size(ToggleRow, 120f);
            _devCodeInput = input;
            var status = UiKit.Text(area, "", 15, UiKit.Red, TextAlignmentOptions.Left);
            void Submit()
            {
                switch (PocketHex.Balance.DevAccess.TryUnlock(code))
                {
                    case PocketHex.Balance.DevAccess.Result.Ok:
                        Show(Tab.Game); // rebuilt: a green box and ADD MONEY
                        return;
                    case PocketHex.Balance.DevAccess.Result.Wrong:
                        int left = PocketHex.Balance.DevAccess.TriesLeft;
                        status.text = $"WRONG CODE — {left} {(left == 1 ? "TRY" : "TRIES")} LEFT";
                        break;
                    default:
                        status.text = LockText();
                        break;
                }

                input.SetTextWithoutNotify("");
                code = "";
            }

            input.onSubmit.AddListener(_ => Submit());
            UiKit.Button(area, "OK", UiKit.Grey, Submit, 18f).Size(ToggleRow + 4f, 70f);
            status.Size(ToggleRow, 330f);
            status.transform.SetAsLastSibling(); // the message goes after OK
            _devStatus = status;
            area.gameObject.SetActive(false);
        }

        private GameObject _devCodeArea;
        private TMP_InputField _devCodeInput;
        private TextMeshProUGUI _devStatus;

        private static string LockText() => $"LOCKED — TRY AGAIN IN {Mathf.CeilToInt(PocketHex.Balance.DevAccess.LockedFor)} S";

        /// <summary>A live countdown while the code field is locked; when it ends the field works again.</summary>
        private void UpdateDevLock()
        {
            if (_devCodeArea == null || !_devCodeArea.activeInHierarchy) return;
            bool locked = PocketHex.Balance.DevAccess.LockedFor > 0f;
            if (locked) _devStatus.text = LockText();
            else if (!_devCodeInput.interactable)
            {
                _devStatus.text = "";
                _devCodeInput.interactable = true;
            }
            if (locked) _devCodeInput.interactable = false;
        }

        private void SetCodeVisible(bool visible)
        {
            if (_devCodeArea == null) return;
            _devCodeArea.SetActive(visible);
            if (!visible) return;
            bool locked = PocketHex.Balance.DevAccess.LockedFor > 0f;
            _devStatus.text = locked ? LockText() : "";
            _devCodeInput.interactable = !locked;
            if (!locked) _devCodeInput.ActivateInputField();
        }

        // ------------------------------------------------------------------ Developer mode: add money

        private GameObject _moneyDialog;

        /// <summary>A small window over the settings: amount, Accept / Cancel. Accept adds the amount to the player's money.</summary>
        private void OpenAddMoney()
        {
            if (_moneyDialog != null) return;
            var host = _content.parent;
            var dim = UiKit.Image(UiKit.Rect(host, "MoneyDim").Fill(), new Color(0.05f, 0.04f, 0.08f, 0.45f), 16f);
            dim.raycastTarget = true;
            _moneyDialog = dim.gameObject;
            var box = UiKit.Panel(dim.transform, "AddMoney", UiKit.Cream);
            ((RectTransform)box.parent).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(440, 250));
            UiKit.Text(box, "ADD MONEY", 30, UiKit.Gold, TextAlignmentOptions.Center, 0.2f).rectTransform
                .At(new Vector2(0.5f, 1f), new Vector2(0, -14), new Vector2(400, 40));
            UiKit.Text(box, $"YOU HAVE ${ProfileStore.Current.money:N0}", 16, new Color(0.35f, 0.32f, 0.36f), TextAlignmentOptions.Center).rectTransform
                .At(new Vector2(0.5f, 1f), new Vector2(0, -56), new Vector2(400, 24));
            string amount = "";
            var input = UiKit.Input(box, "AMOUNT", "", 9, v => amount = v, 22f);
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            ((RectTransform)input.transform).At(new Vector2(0.5f, 1f), new Vector2(0, -90), new Vector2(260, 46));
            var error = UiKit.Text(box, "", 15, UiKit.Red, TextAlignmentOptions.Center);
            error.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -140), new Vector2(400, 22));

            var buttons = UiKit.Rect(box, "Buttons").At(new Vector2(0.5f, 0f), new Vector2(0, 16), new Vector2(380, 50));
            buttons.Row(16f, TextAnchor.MiddleCenter).childForceExpandWidth = true;
            UiKit.Button(buttons, "ACCEPT", UiKit.Green, () =>
            {
                if (!int.TryParse(amount.Trim(), out int add) || add <= 0)
                {
                    error.text = "ENTER A POSITIVE AMOUNT";
                    return;
                }
                var profile = ProfileStore.Current;
                profile.money = (int)System.Math.Min(int.MaxValue, (long)profile.money + add);
                ProfileStore.Save();
                PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.Coins);
                CloseAddMoney();
            }, 20f);
            UiKit.Button(buttons, "CANCEL", UiKit.Red, CloseAddMoney, 20f);
            input.Select();
        }

        private void CloseAddMoney()
        {
            if (_moneyDialog != null) Destroy(_moneyDialog);
            _moneyDialog = null;
        }

        // ------------------------------------------------------------------ graphics

        // a "< value >" row: the arrows (or Left / Right on the selected row) step through the options
        private sealed class ArrowRow
        {
            public Func<string> Value;
            public Action<int> Step;
            public string Hint;
            public Image Back;
            public TextMeshProUGUI ValueText;
            public bool Locked; // shown greyed out, can't be changed here
        }

        private readonly List<ArrowRow> _rows = new List<ArrowRow>();
        private int _selected;
        private TextMeshProUGUI _hint;

        private static readonly string[] Levels = { "LOW", "MEDIUM", "HIGH", "ULTRA" };
        private static string OnOff(bool v) => v ? "ON" : "OFF";
        private static int Wrap(int v, int count) => (v % count + count) % count;

        private void BuildGraphics()
        {
            var col = UiKit.Rect(_content, "Column").Fill();
            col.Column(4f, 0, TextAnchor.UpperLeft);
            ArrowRowUi(col, "PRESET", () => _gfx.Preset.ToString().ToUpperInvariant(), d =>
            {
                var p = _gfx.Preset;
                int next = p == GraphicsQuality.Preset.Custom ? (d > 0 ? 0 : 3) : Wrap((int)p + d, 4);
                int fps = _gfx.Fps;
                _gfx = GraphicsQuality.Options.For((GraphicsQuality.Preset)next);
                _gfx.Fps = fps;
            }, "SETS EVERYTHING BELOW AT ONCE (EXCEPT VSYNC AND FPS)");
            ArrowRowUi(col, "RENDER QUALITY", () => Levels[_gfx.Render] + $"  {GraphicsQuality.ScaleFor(_gfx.Render) * 100f:0}%",
                d => _gfx.Render = Wrap(_gfx.Render + d, 4), "RESOLUTION, THE MIRROR AND SOFT CORNER SHADOWS (LOW AND MEDIUM — NO CORNER SHADOWS, THE MIRROR UPDATES EVERY OTHER FRAME)");
            ArrowRowUi(col, "MSAA", () => _gfx.Msaa switch { 0 => "OFF", 1 => "2X", 2 => "4X", _ => "8X" },
                d => _gfx.Msaa = Wrap(_gfx.Msaa + d, 4), "SMOOTHS THE EDGES OF THE TABLE, CUES AND FURNITURE");
            ArrowRowUi(col, "SHADOWS", () => Levels[_gfx.Shadows], d => _gfx.Shadows = Wrap(_gfx.Shadows + d, 4),
                "LOW — ONLY OVER THE TABLE  •  MEDIUM — NO WALL LANTERNS  •  HIGH — ALL LAMPS, LOWER DETAIL  •  ULTRA — ALL, SHARPEST");
            ArrowRowUi(col, "POST-PROCESSING", () => OnOff(_gfx.Post), _ => _gfx.Post = !_gfx.Post, "COLOR GRADING, TONEMAPPING AND VIGNETTE");
            ArrowRowUi(col, "BLOOM", () => OnOff(_gfx.Bloom), _ => _gfx.Bloom = !_gfx.Bloom, "THE GLOW AROUND LAMPS AND BRIGHT LIGHTS");
            ArrowRowUi(col, "SMAA", () => OnOff(_gfx.Smaa), _ => _gfx.Smaa = !_gfx.Smaa, "EXTRA EDGE SMOOTHING AFTER THE FRAME IS DRAWN");
            ArrowRowUi(col, "VSYNC", () => OnOff(_vsync), _ =>
            {
                _vsync = !_vsync;
                if (_vsync) _gfx.Fps = 0; // VSync and an FPS limit don't work together
            }, "SMOOTHER, NO TEARING (THE MONITOR SETS THE FPS)");
            ArrowRowUi(col, "FPS LIMIT", () => _gfx.Fps == 0 ? "OFF" : _gfx.Fps.ToString(), d =>
            {
                int i = Array.IndexOf(GraphicsQuality.FpsOptions, _gfx.Fps);
                _gfx.Fps = GraphicsQuality.FpsOptions[Wrap((i < 0 ? 0 : i) + d, GraphicsQuality.FpsOptions.Length)];
                if (_gfx.Fps > 0) _vsync = false; // a limit turns VSync off
            }, "A LIMIT TURNS VSYNC OFF");
            _hint = UiKit.Text(col, "", 14, new Color(0.4f, 0.37f, 0.42f), TextAlignmentOptions.Left);
            _hint.Size(36f);
            _selected = Mathf.Clamp(_selected, 0, _rows.Count - 1);
            RefreshRows();
        }

        private void ArrowRowUi(RectTransform parent, string label, Func<string> value, Action<int> step, string hint, bool locked = false)
        {
            var row = new ArrowRow { Value = value, Step = step, Hint = hint, Locked = locked };
            int index = _rows.Count;
            _rows.Add(row);
            var rt = UiKit.Rect(parent, "Row " + label);
            rt.Size(32f);
            row.Back = UiKit.Image(UiKit.Rect(rt, "Back").Fill(), Color.clear, 8f);
            rt.gameObject.AddComponent<Hover>().OnEnter = () =>
            {
                _selected = index;
                RefreshRows();
            };
            var name = UiKit.Text(rt, label, 19, locked ? new Color(0.55f, 0.52f, 0.56f) : UiKit.Ink, TextAlignmentOptions.Left);
            name.rectTransform.Fill(12, 0, 300, 0);
            var area = UiKit.Rect(rt, "Choice").At(new Vector2(1f, 0.5f), new Vector2(-6, 0), new Vector2(290, 28), new Vector2(1f, 0.5f));
            var left = UiKit.Button(area, "<", UiKit.Grey, () => StepRow(index, -1), 18f);
            ((RectTransform)left.transform).At(new Vector2(0f, 0.5f), Vector2.zero, new Vector2(40, 28), new Vector2(0f, 0.5f));
            var right = UiKit.Button(area, ">", UiKit.Grey, () => StepRow(index, 1), 18f);
            ((RectTransform)right.transform).At(new Vector2(1f, 0.5f), Vector2.zero, new Vector2(40, 28), new Vector2(1f, 0.5f));
            row.ValueText = UiKit.Text(area, "", 19, locked ? new Color(0.6f, 0.57f, 0.6f) : UiKit.Orange, TextAlignmentOptions.Center);
            row.ValueText.rectTransform.Fill(44, 0, 44, 0);
            if (locked) left.interactable = right.interactable = false;
        }

        private void StepRow(int index, int dir)
        {
            if (index < 0 || index >= _rows.Count || _rows[index].Locked) return;
            _selected = index;
            _rows[index].Step(dir);
            RefreshRows();
        }

        private void RefreshRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].ValueText.text = _rows[i].Value();
                _rows[i].Back.color = i == _selected && !_rows[i].Locked ? new Color(0.92f, 0.58f, 0.24f, 0.2f) : Color.clear;
            }

            if (_hint != null && _selected < _rows.Count) _hint.text = _rows[_selected].Hint ?? "";
            RefreshApply();
        }

        /// <summary>The mouse over a row selects it (so the arrow keys change what's under the mouse).</summary>
        private sealed class Hover : MonoBehaviour, IPointerEnterHandler
        {
            public Action OnEnter;
            public void OnPointerEnter(PointerEventData e) => OnEnter?.Invoke();
        }

        // ------------------------------------------------------------------ APPLY: what the window changed, but hasn't saved yet

        private float _sens, _fov;
        private bool _invertY, _fullscreen, _vsync;
        private PocketHex.Core.GameMode _mode;
        private GraphicsQuality.Options _gfx;
        private float _volume, _menuMusic, _roomMusic;           // sound — what was saved (the sliders change it live, to hear it)
        private Dictionary<Control, UnityEngine.InputSystem.Key> _keys; // controls — what was saved

        private void Snapshot()
        {
            _sens = GameSettings.MouseSensitivity;
            _fov = GameSettings.FieldOfView;
            _invertY = GameSettings.InvertY;
            _fullscreen = GameSettings.Fullscreen;
            _vsync = GameSettings.VSync;
            _mode = GameSettings.Mode;
            _gfx = GraphicsQuality.Current;
            _volume = GameSettings.MasterVolume;
            _menuMusic = PocketHex.Audio.Music.MenuVolume;
            _roomMusic = PocketHex.Audio.Music.RoomVolume;
            _keys = new Dictionary<Control, UnityEngine.InputSystem.Key>();
            foreach (var d in Controls.All) _keys[d.Id] = Controls.KeyOf(d.Id);
        }

        private bool Dirty()
        {
            if (!Mathf.Approximately(_sens, GameSettings.MouseSensitivity) || !Mathf.Approximately(_fov, GameSettings.FieldOfView)
                || _invertY != GameSettings.InvertY || _fullscreen != GameSettings.Fullscreen || _vsync != GameSettings.VSync || _mode != GameSettings.Mode
                || !_gfx.Equals(GraphicsQuality.Current)) return true;
            if (!Mathf.Approximately(_volume, GameSettings.MasterVolume) || !Mathf.Approximately(_menuMusic, PocketHex.Audio.Music.MenuVolume)
                || !Mathf.Approximately(_roomMusic, PocketHex.Audio.Music.RoomVolume)) return true;
            foreach (var d in Controls.All)
                if (_keys.TryGetValue(d.Id, out var k) && k != Controls.KeyOf(d.Id)) return true;
            return false;
        }

        private void RefreshApply()
        {
            if (_apply == null) return;
            bool dirty = Dirty();
            _apply.interactable = dirty;
            _apply.SetLabel(dirty ? "APPLY" : "APPLIED");
        }

        /// <summary>APPLY (or Enter): everything changed in any tab takes effect and is saved.</summary>
        private void ApplyAll()
        {
            if (_gfx.Fps > 0) _vsync = false; // an FPS limit works only without VSync
            GameSettings.MouseSensitivity = _sens;
            GameSettings.FieldOfView = _fov;
            GameSettings.InvertY = _invertY;
            GameSettings.Mode = _mode;
            if (_fullscreen != GameSettings.Fullscreen) GameSettings.Fullscreen = _fullscreen;
            if (_vsync != GameSettings.VSync) GameSettings.VSync = _vsync;
            if (!_gfx.Equals(GraphicsQuality.Current)) GraphicsQuality.Set(_gfx);
            GameSettings.Save();
            Snapshot();
            Show(_tab);
        }

        /// <summary>Closing without APPLY: the live sound sliders and rebound keys go back to what was saved.</summary>
        private void Revert()
        {
            GameSettings.MasterVolume = _volume;
            PocketHex.Audio.Music.MenuVolume = _menuMusic;
            PocketHex.Audio.Music.RoomVolume = _roomMusic;
            foreach (var kv in _keys)
                if (Controls.KeyOf(kv.Key) != kv.Value) Controls.Set(kv.Key, kv.Value);
        }

        private void BuildSound()
        {
            var col = UiKit.Rect(_content, "Column").Fill();
            col.Column(8f, 0, TextAnchor.UpperLeft);
            SliderRow(col, "VOLUME", 0f, 1f, GameSettings.MasterVolume, v =>
            {
                GameSettings.MasterVolume = v;
                PreviewSound();
                RefreshApply();
            }, Percent);
            SliderRow(col, "MENU MUSIC", 0f, 1f, PocketHex.Audio.Music.MenuVolume, v => { PocketHex.Audio.Music.MenuVolume = v; RefreshApply(); }, Percent);
            SliderRow(col, "ROOM MUSIC", 0f, 1f, PocketHex.Audio.Music.RoomVolume, v => { PocketHex.Audio.Music.RoomVolume = v; RefreshApply(); }, Percent);

            // credits: music (as the license requires), sounds, font
            UiKit.Text(col, "CREDITS", 18, UiKit.Orange, TextAlignmentOptions.Left, 0.1f).Size(22f);
            var credits = UiKit.Text(col, CreditsText(), 13, new Color(0.35f, 0.32f, 0.36f), TextAlignmentOptions.TopLeft);
            credits.Size(90f).flexibleHeight = 1f;
        }

        /// <summary>Credits: names of the music authors from MusicLibrary.</summary>
        public static string CreditsText()
        {
            // only the music authors' names (no track titles or licenses)
            var lib = PocketHex.Audio.MusicLibrary.Current;
            if (lib == null) return "";
            var artists = new List<string>();
            foreach (var t in lib.tracks)
                if (!string.IsNullOrWhiteSpace(t.artist) && !artists.Contains(t.artist.Trim())) artists.Add(t.artist.Trim());
            return string.Join("\n", artists);
        }

        private static string Percent(float v) => $"{Mathf.RoundToInt(v * 100f)}%";

        private float _nextPreview;

        /// <summary>While a slider moves — a short sound to hear the volume (at most once per 0.15 s).</summary>
        private void PreviewSound()
        {
            if (Time.unscaledTime < _nextPreview) return;
            _nextPreview = Time.unscaledTime + 0.15f;
            PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.BallClack, 0.8f);
        }

        /// <summary>What can't be rebound (mouse, Esc, sending in chat) — shown as plain text.</summary>
        private static readonly (string section, string keys, string action)[] FixedRows =
        {
            ("IN THE ROOM", "MOUSE", "look around"),
            ("IN THE ROOM", "ESC", "pause (and the room code online)"),
            ("AT THE TABLE", "MOUSE", "turn the cue"),
            ("AT THE TABLE", "HOLD LEFT CLICK", "charge the shot, release to shoot"),
            ("AT THE TABLE", "ESC", "pause / leave the match"),
            ("CHAT (ONLINE)", "ENTER", "send"),
            ("CHAT (ONLINE)", "ESC", "cancel"),
        };

        // rebinding: which action is waiting for a new key, and its button
        private Control? _waiting;
        private Button _waitingButton;
        private int _waitStartFrame;

        private void BuildControls()
        {
            var list = UiKit.Scroll(_content, out _);
            ((RectTransform)list.parent.parent).Fill();
            UiKit.Text(list, "CLICK A KEY TO CHANGE IT, THEN PRESS THE NEW KEY (ESC — CANCEL)", 15, new Color(0.35f, 0.32f, 0.36f), TextAlignmentOptions.Left).Size(26f);

            string section = null;
            foreach (var d in Controls.All)
            {
                if (d.Section != section)
                {
                    if (section != null) AddFixedRows(list, section);
                    section = d.Section;
                    UiKit.Text(list, section, 24, UiKit.Orange, TextAlignmentOptions.Left, 0.15f).Size(34f);
                }

                var row = UiKit.Rect(list, "Row");
                row.Row(16f);
                row.Size(38f);
                var def = d;
                Button key = null;
                key = UiKit.Button(row, Controls.Name(d.Id), UiKit.Grey, () => StartRebind(def.Id, key), 17f);
                key.Size(34f, 160f);
                var a = UiKit.Text(row, d.Label.ToUpperInvariant(), 17, new Color(0.35f, 0.32f, 0.36f), TextAlignmentOptions.Left);
                a.Size(34f).flexibleWidth = 1f;
            }
            if (section != null) AddFixedRows(list, section);
            foreach (var group in new[] { "CHAT (ONLINE)" })
            {
                UiKit.Text(list, group, 24, UiKit.Orange, TextAlignmentOptions.Left, 0.15f).Size(34f);
                AddFixedRows(list, group);
            }

        }

        private static void AddFixedRows(RectTransform list, string section)
        {
            foreach (var (s, keys, action) in FixedRows)
            {
                if (s != section) continue;
                var row = UiKit.Rect(list, "Row");
                row.Row(16f);
                row.Size(30f);
                var k = UiKit.Text(row, keys, 17, UiKit.Ink, TextAlignmentOptions.Center);
                k.Size(30f, 160f);
                k.textWrappingMode = TextWrappingModes.NoWrap;
                UiKit.FitWidth(k);
                var a = UiKit.Text(row, action.ToUpperInvariant(), 17, new Color(0.35f, 0.32f, 0.36f), TextAlignmentOptions.Left);
                a.Size(30f).flexibleWidth = 1f;
            }
        }

        private void StartRebind(Control c, Button button)
        {
            if (_waitingButton != null && _waiting.HasValue) _waitingButton.SetLabel(Controls.Name(_waiting.Value));
            _waiting = c;
            _waitingButton = button;
            _waitStartFrame = Time.frameCount;
            button.SetLabel("PRESS A KEY");
        }

        /// <summary>Waiting for a new key: Esc — cancel, any other — the action's new key.</summary>
        private bool UpdateRebind()
        {
            if (!_waiting.HasValue) return false;
            if (Time.frameCount <= _waitStartFrame) return true; // a mouse click on the button is not a key
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return true;
            if (kb.escapeKey.wasPressedThisFrame)
            {
                _waitingButton.SetLabel(Controls.Name(_waiting.Value));
                _waiting = null;
                return true;
            }

            var key = Controls.PressedKeyThisFrame();
            if (key == UnityEngine.InputSystem.Key.None) return true;
            Controls.Set(_waiting.Value, key);
            _waitingButton.SetLabel(Controls.Name(_waiting.Value));
            _waiting = null;
            RefreshApply();
            PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.UiTick);
            return true;
        }

        // ------------------------------------------------------------------ details

        private static void SliderRow(RectTransform parent, string label, float min, float max, float value, Action<float> set, Func<float, string> format)
        {
            var head = UiKit.Rect(parent, "Head");
            head.Size(28f);
            var name = UiKit.Text(head, label, 20, UiKit.Ink, TextAlignmentOptions.Left);
            name.rectTransform.Fill();
            var shown = UiKit.Text(head, format(value), 20, UiKit.Orange, TextAlignmentOptions.Right);
            shown.rectTransform.Fill();
            var slider = UiKit.Slider(parent, min, max, value, v =>
            {
                set(v);
                shown.text = format(v);
            });
            slider.Size(30f);
        }

        /// <summary>Debug (DevBridge): open a tab.</summary>
        public static string DebugTab(string tab)
        {
            var p = FindAnyObjectByType<SettingsPanel>();
            if (p == null) return "window closed";
            p.Show((Tab)Enum.Parse(typeof(Tab), tab));
            return "tab " + tab;
        }

        private void Update()
        {
            if (_moneyDialog != null)
            {
                var k = UnityEngine.InputSystem.Keyboard.current;
                if (k != null && k.escapeKey.wasPressedThisFrame) CloseAddMoney(); // Esc closes the dialog, not the settings
                return;
            }
            UpdateDevLock();
            if (UpdateRebind()) return; // while waiting for a new key, Esc cancels the rebind instead of closing the window
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }

            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && Dirty() && !(EventSystem.current?.currentSelectedGameObject?.GetComponent<TMP_InputField>() != null))
                ApplyAll();
            if (_rows.Count == 0) return;
            if (kb.upArrowKey.wasPressedThisFrame) { _selected = Wrap(_selected - 1, _rows.Count); RefreshRows(); }
            if (kb.downArrowKey.wasPressedThisFrame) { _selected = Wrap(_selected + 1, _rows.Count); RefreshRows(); }
            if (kb.leftArrowKey.wasPressedThisFrame) { StepRow(_selected, -1); PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.UiTick); }
            if (kb.rightArrowKey.wasPressedThisFrame) { StepRow(_selected, 1); PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.UiTick); }
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Revert();
            GameSettings.Save();
            Destroy(gameObject);
            _onClose?.Invoke();
        }

        private void OnDestroy()
        {
            if (IsOpen) IsOpen = false;
        }
    }
}
