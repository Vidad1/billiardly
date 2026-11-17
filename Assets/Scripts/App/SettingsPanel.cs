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
    ///  • CONTROLS — все кнопки управления (комната, стол, карты, чат).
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
            UiKit.Toggle(col, "FULLSCREEN", GameSettings.Fullscreen, v => GameSettings.Fullscreen = v).Size(38f);
            UiKit.Toggle(col, "VSYNC (SMOOTHER, LESS TEARING)", GameSettings.VSync, v => GameSettings.VSync = v).Size(38f);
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

        /// <summary>Текст благодарностей: треки из MusicLibrary, звуки ElevenLabs, шрифт.</summary>
        public static string CreditsText()
        {
            var sb = new System.Text.StringBuilder();
            var lib = PocketHex.Audio.MusicLibrary.Current;
            if (lib != null)
                foreach (var t in lib.tracks)
                    sb.AppendLine(!string.IsNullOrEmpty(t.credit) ? t.credit.Trim() : $"Music: \"{t.title}\" by {t.artist}");
            sb.AppendLine("Sound effects made with ElevenLabs (elevenlabs.io)");
            sb.Append("Font: ZeroCool");
            return sb.ToString();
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

        /// <summary>Все кнопки управления по разделам.</summary>
        public static readonly (string section, (string keys, string action)[] rows)[] Controls =
        {
            ("IN THE ROOM", new[]
            {
                ("W A S D", "move"),
                ("SHIFT", "run"),
                ("MOUSE", "look around"),
                ("E / LEFT CLICK", "use: table, mirror, roulette, chair"),
                ("SPACE", "stand up from a chair"),
                ("ESC", "pause (and the room code online)"),
                ("C", "copy the room code (online)"),
            }),
            ("AT THE TABLE", new[]
            {
                ("A / D", "walk around the table (hold SHIFT — slowly)"),
                ("MOUSE", "turn the cue (hold SHIFT — slowly)"),
                ("HOLD LEFT CLICK", "charge the shot, release to shoot"),
                ("E", "cancel the shot"),
                ("TAB", "view the whole table"),
                ("SPACE", "speed up rolling balls (singleplayer)"),
                ("ESC", "leave the match"),
            }),
            ("CARDS", new[]
            {
                ("A / D OR ARROWS", "choose a card or a pocket"),
                ("SPACE", "take or play the card"),
                ("ENTER", "skip: done with cards this turn"),
                ("BACKSPACE", "cancel choosing a pocket (Brick Wall)"),
            }),
            ("CHAT (ONLINE)", new[]
            {
                ("T", "write a message"),
                ("ENTER", "send"),
                ("ESC", "cancel"),
            }),
        };

        private void BuildControls()
        {
            var list = UiKit.Scroll(_content, out _);
            ((RectTransform)list.parent.parent).Fill();
            foreach (var (section, rows) in Controls)
            {
                UiKit.Text(list, section, 24, UiKit.Orange, TextAlignmentOptions.Left, 0.15f).Size(34f);
                foreach (var (keys, action) in rows)
                {
                    var row = UiKit.Rect(list, "Row");
                    row.Row(16f);
                    row.Size(30f);
                    var k = UiKit.Text(row, keys, 18, UiKit.Ink, TextAlignmentOptions.Right);
                    k.Size(30f, 230f);
                    k.textWrappingMode = TextWrappingModes.NoWrap;
                    var a = UiKit.Text(row, action.ToUpperInvariant(), 18, new Color(0.35f, 0.32f, 0.36f), TextAlignmentOptions.Left);
                    a.Size(30f).flexibleWidth = 1f;
                }
            }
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
