using System;
using System.Collections.Generic;
using PocketHex.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PocketHex.App
{
    /// <summary>
    /// Окно настроек (uGUI) с вкладками:
    ///  • GAME — мышь, обзор, экран;
    ///  • SOUND — громкость игры (один ползунок; отдельные звуки — в Unity, Resources/SoundLibrary);
    ///  • CONTROLS — все кнопки управления; клавиши можно переназначить (Controls).
    /// Открывается из главного меню и из паузы в комнате; Back или Esc — закрыть.
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        private enum Tab { Game, Sound, Controls }

        private Action _onClose;
        private RectTransform _content;
        private readonly Dictionary<Tab, Button> _tabs = new Dictionary<Tab, Button>();
        private Tab _tab = Tab.Game;

        public static bool IsOpen { get; private set; }

        /// <summary>Открыть поверх всего (свой холст).</summary>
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
            ((RectTransform)box.parent).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780, 560));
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
            var back = UiKit.Button(box, "BACK", UiKit.Blue, Close, 24f);
            ((RectTransform)back.transform).At(new Vector2(0.5f, 0f), new Vector2(0, 18), new Vector2(220, 54));
            Show(Tab.Game);
        }

        private void Show(Tab tab)
        {
            _tab = tab;
            foreach (var kv in _tabs)
            {
                var fill = kv.Value.targetGraphic as Image;
                if (fill != null) fill.color = kv.Key == tab ? UiKit.Orange : UiKit.Grey;
            }

            for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);
            switch (tab)
            {
                case Tab.Game: BuildGame(); break;
                case Tab.Sound: BuildSound(); break;
                default: BuildControls(); break;
            }
        }

        // ------------------------------------------------------------------ вкладки

        private void BuildGame()
        {
            var col = UiKit.Rect(_content, "Column").Fill();
            col.Column(10f, 0, TextAnchor.UpperLeft);
            SliderRow(col, "MOUSE SENSITIVITY", GameSettings.MinSensitivity, GameSettings.MaxSensitivity, GameSettings.MouseSensitivity,
                v => GameSettings.MouseSensitivity = v, v => $"{v / GameSettings.DefaultSensitivity:0.0}x");
            SliderRow(col, "FIELD OF VIEW", GameSettings.MinFov, GameSettings.MaxFov, GameSettings.FieldOfView,
                v => GameSettings.FieldOfView = Mathf.Round(v), v => $"{Mathf.Round(v):0}°");
            UiKit.Toggle(col, "INVERT MOUSE Y", GameSettings.InvertY, v => GameSettings.InvertY = v).Size(38f);
            // экран — две галочки в одну строку (иначе Developer mode не помещается над кнопкой Back)
            var screen = UiKit.Rect(col, "Screen");
            screen.Row(24f);
            screen.Size(38f);
            UiKit.Toggle(screen, "FULLSCREEN", GameSettings.Fullscreen, v => GameSettings.Fullscreen = v).Size(38f, 260f);
            UiKit.Toggle(screen, "VSYNC (SMOOTHER, LESS TEARING)", GameSettings.VSync, v => GameSettings.VSync = v).Size(38f).flexibleWidth = 1f;
            DeveloperRow(col);
        }

        /// <summary>
        /// Developer mode: включается кодом (BalanceSettings.DevCode) и даёт только редактор баланса —
        /// карты, бот, экономика. Правки действуют в одиночной игре.
        /// </summary>
        private void DeveloperRow(RectTransform col)
        {
            var row = UiKit.Rect(col, "Developer");
            row.Row(14f);
            row.Size(44f);
            if (PocketHex.Balance.BalanceSettings.DevMode)
            {
                var t = UiKit.Toggle(row, "DEVELOPER MODE", true, v =>
                {
                    if (v) return;
                    PocketHex.Balance.BalanceSettings.DevMode = false;
                    Show(Tab.Game);
                });
                t.Size(40f, 300f);
                UiKit.Button(row, "BALANCE EDITOR", UiKit.Orange, () => DevBalancePanel.Open(), 20f).Size(42f, 260f);
                return;
            }

            var label = UiKit.Text(row, "DEVELOPER MODE", 20, UiKit.Ink, TextAlignmentOptions.Left);
            label.Size(40f, 230f);
            string code = "";
            var input = UiKit.Input(row, "CODE", "", 8, v => code = v, 20f);
            input.contentType = TMP_InputField.ContentType.Pin;
            input.Size(42f, 140f);
            TextMeshProUGUI wrong = null;
            UiKit.Button(row, "UNLOCK", UiKit.Grey, () =>
            {
                if (code.Trim() == PocketHex.Balance.BalanceSettings.DevCode)
                {
                    PocketHex.Balance.BalanceSettings.DevMode = true;
                    Show(Tab.Game);
                }
                else if (wrong != null) wrong.text = "WRONG CODE";
            }, 20f).Size(42f, 160f);
            wrong = UiKit.Text(row, "", 16, UiKit.Red, TextAlignmentOptions.Left);
            wrong.Size(40f).flexibleWidth = 1f;
        }

        private void BuildSound()
        {
            var col = UiKit.Rect(_content, "Column").Fill();
            col.Column(8f, 0, TextAnchor.UpperLeft);
            SliderRow(col, "VOLUME", 0f, 1f, GameSettings.MasterVolume, v =>
            {
                GameSettings.MasterVolume = v;
                PreviewSound();
            }, Percent);
            SliderRow(col, "MENU MUSIC", 0f, 1f, PocketHex.Audio.Music.MenuVolume, v => PocketHex.Audio.Music.MenuVolume = v, Percent);
            SliderRow(col, "ROOM MUSIC", 0f, 1f, PocketHex.Audio.Music.RoomVolume, v => PocketHex.Audio.Music.RoomVolume = v, Percent);

            // благодарности: музыка (как требует лицензия), звуки, шрифт
            UiKit.Text(col, "CREDITS", 18, UiKit.Orange, TextAlignmentOptions.Left, 0.1f).Size(22f);
            var credits = UiKit.Text(col, CreditsText(), 13, new Color(0.35f, 0.32f, 0.36f), TextAlignmentOptions.TopLeft);
            credits.Size(90f).flexibleHeight = 1f;
        }

        /// <summary>Благодарности: имена авторов музыки из MusicLibrary.</summary>
        public static string CreditsText()
        {
            // только имена авторов музыки (без названий треков и лицензий)
            var lib = PocketHex.Audio.MusicLibrary.Current;
            if (lib == null) return "";
            var artists = new List<string>();
            foreach (var t in lib.tracks)
                if (!string.IsNullOrWhiteSpace(t.artist) && !artists.Contains(t.artist.Trim())) artists.Add(t.artist.Trim());
            return string.Join("\n", artists);
        }

        private static string Percent(float v) => $"{Mathf.RoundToInt(v * 100f)}%";

        private float _nextPreview;

        /// <summary>Пока двигают ползунок — короткий звук, чтобы слышать громкость (не чаще раза в 0.15 с).</summary>
        private void PreviewSound()
        {
            if (Time.unscaledTime < _nextPreview) return;
            _nextPreview = Time.unscaledTime + 0.15f;
            PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.BallClack, 0.8f);
        }

        /// <summary>Что не переназначается (мышь, Esc, отправка в чате) — показывается просто текстом.</summary>
        private static readonly (string section, string keys, string action)[] FixedRows =
        {
            ("IN THE ROOM", "MOUSE", "look around"),
            ("IN THE ROOM", "MOUSE WHEEL", "camera higher / lower (two fingers on a touchpad)"),
            ("IN THE ROOM", "ESC", "pause (and the room code online)"),
            ("AT THE TABLE", "MOUSE", "turn the cue"),
            ("AT THE TABLE", "HOLD LEFT CLICK", "charge the shot, release to shoot"),
            ("AT THE TABLE", "ESC", "pause / leave the match"),
            ("CHAT (ONLINE)", "ENTER", "send"),
            ("CHAT (ONLINE)", "ESC", "cancel"),
        };

        // переназначение: какое действие ждёт новую клавишу и его кнопка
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

            var reset = UiKit.Button(list, "RESET KEYS", UiKit.Red, () =>
            {
                Controls.ResetAll();
                Show(Tab.Controls);
            }, 20f);
            reset.Size(44f, 220f);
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

        /// <summary>Ждём новую клавишу: Esc — отмена, любая другая — новая клавиша действия.</summary>
        private bool UpdateRebind()
        {
            if (!_waiting.HasValue) return false;
            if (Time.frameCount <= _waitStartFrame) return true; // клик мышью по кнопке — не клавиша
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
            PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.UiTick);
            return true;
        }

        // ------------------------------------------------------------------ детали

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

        /// <summary>Отладка (DevBridge): открыть вкладку.</summary>
        public static string DebugTab(string tab)
        {
            var p = FindAnyObjectByType<SettingsPanel>();
            if (p == null) return "окно закрыто";
            p.Show((Tab)Enum.Parse(typeof(Tab), tab));
            return "вкладка " + tab;
        }

        private void Update()
        {
            if (UpdateRebind()) return; // пока ждём новую клавишу, Esc — отмена переназначения, а не закрытие окна
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Close();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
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
