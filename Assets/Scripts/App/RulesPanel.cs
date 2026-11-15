using System;
using System.Collections.Generic;
using PocketHex.Core;
using PocketHex.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PocketHex.App
{
    /// <summary>
    /// Правила игры (uGUI): вкладка BILLIARDS — бильярд в Billiardly (цель, ход, очки, фолы, победа),
    /// вкладка CARDS — раздача, розыгрыш и все карты (список собирается из каталога карт — всегда как в игре).
    /// </summary>
    public sealed class RulesPanel : MonoBehaviour
    {
        private enum Tab { Billiards, Cards }

        private Action _onClose;
        private RectTransform _content;
        private readonly Dictionary<Tab, Button> _tabs = new Dictionary<Tab, Button>();

        public static bool IsOpen { get; private set; }

        public static RulesPanel Open(Action onClose)
        {
            var canvas = UiKit.CreateCanvas("RulesCanvas", 50);
            var panel = canvas.gameObject.AddComponent<RulesPanel>();
            panel.Build(canvas.transform, onClose);
            return panel;
        }

        private void Build(Transform root, Action onClose)
        {
            _onClose = onClose;
            IsOpen = true;
            UiKit.Image(UiKit.Rect(root, "Dim").Fill(), new Color(0.05f, 0.04f, 0.08f, 0.55f));

            var box = UiKit.Panel(root, "Rules", UiKit.Cream);
            ((RectTransform)box.parent).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 640));
            var title = UiKit.Text(box, "GAME RULES", 44, UiKit.Gold, TextAlignmentOptions.Center, 0.25f);
            title.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -12), new Vector2(800, 56));

            var tabs = UiKit.Rect(box, "Tabs").At(new Vector2(0.5f, 1f), new Vector2(0, -78), new Vector2(480, 50));
            tabs.Row(14f, TextAnchor.MiddleCenter).childForceExpandWidth = true;
            foreach (Tab t in Enum.GetValues(typeof(Tab)))
            {
                var tab = t;
                _tabs[tab] = UiKit.Button(tabs, tab.ToString().ToUpperInvariant(), UiKit.Grey, () => Show(tab), 22f);
            }

            _content = UiKit.Rect(box, "TabContent").Fill(36, 146, 30, 86);
            var back = UiKit.Button(box, "BACK", UiKit.Blue, Close, 24f);
            ((RectTransform)back.transform).At(new Vector2(0.5f, 0f), new Vector2(0, 18), new Vector2(220, 54));
            Show(Tab.Billiards);
        }

        private void Show(Tab tab)
        {
            foreach (var kv in _tabs)
                if (kv.Value.targetGraphic is Image fill) fill.color = kv.Key == tab ? UiKit.Orange : UiKit.Grey;
            for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);

            var list = UiKit.Scroll(_content, out _);
            ((RectTransform)list.parent.parent).Fill();
            foreach (var (head, body) in tab == Tab.Billiards ? Billiards() : Cards())
            {
                UiKit.Text(list, head, 24, UiKit.Orange, TextAlignmentOptions.Left, 0.15f);
                UiKit.Text(list, body, 18, UiKit.Ink, TextAlignmentOptions.Left).lineSpacing = 8f;
            }
        }

        // ------------------------------------------------------------------ тексты правил

        public static List<(string head, string body)> Billiards()
        {
            var r = new GameRules();
            return new List<(string, string)>
            {
                ("THE GOAL",
                    $"Pot balls to score points. The first player to reach {r.TargetScore} points wins at once. " +
                    "If every ball is pocketed before that, the player with the most points wins (equal points — a draw)."),
                ("PLAYERS",
                    $"{r.MinPlayers} to {r.MaxPlayers} players, every player for themselves. " +
                    "Singleplayer: you against 1–3 bots. Multiplayer: up to 4 friends in one room, joined by a room code."),
                ("THE TABLE",
                    "15 colored balls are racked in a triangle, the white cue ball is the one you hit. " +
                    "There are 6 pockets: 4 in the corners and 2 in the middle of the long sides. Any colored ball counts — there are no stripes or solids."),
                ("YOUR TURN",
                    "Walk around the table to choose where to shoot from, aim with the mouse, hold the left button to charge and release to shoot. " +
                    $"You have {r.TurnTimeSeconds:0} seconds for every shot. If the time runs out, your turn ends without a penalty."),
                ("SCORING",
                    $"Every colored ball you pot is worth {r.PointsPerBall} point. Pot at least one ball and you shoot again. " +
                    "Miss, and the next player takes the turn. A turn is all your shots until you miss; a round is one turn of every player."),
                ("FOULS",
                    $"If the cue ball drops into a pocket, it is a foul: you lose {r.FoulPenalty} point (your score never goes below 0), " +
                    "balls you potted with that shot do not count, the cue ball goes back on the table and the turn passes."),
                ("WINNING",
                    "The winner earns $30. Spend money on new looks at the mirror or try your luck at the roulette in the room."),
            };
        }

        public static List<(string head, string body)> Cards()
        {
            var r = new GameRules();
            var list = new List<(string, string)>
            {
                ("YOUR HAND",
                    $"You hold up to {r.HandSize} cards. Before the match you pick a card {r.HandSize} times — every time one of {r.CardsOffered}: always one buff and one debuff. " +
                    $"Every {r.DraftEveryRounds} rounds the empty slots are filled the same way. Online you have {r.DraftPickSeconds:0} seconds for each pick."),
                ("CARD TIME",
                    $"At the start of every turn there are {r.CardWindowSeconds:0} seconds to play cards. The shooter may play a BUFF on themselves, " +
                    "the other players may play a DEBUFF on the shooter. Every player can play only one card per turn."),
                ("STACKING",
                    "The same card does not work twice at once — except Long Sight, Extra Time and Hurry Up, which add up. " +
                    "Cards with a limit stop appearing once they were dealt that many times in a match."),
            };

            foreach (var kind in new[] { CardKind.Buff, CardKind.Debuff })
            {
                var sb = new System.Text.StringBuilder();
                foreach (var c in CardCatalog.All)
                {
                    if (c.Kind != kind) continue;
                    string limit = c.MaxPerGame > 0 ? $", up to {c.MaxPerGame} per match" : "";
                    string stacks = c.Stacks ? ", stacks" : "";
                    sb.AppendLine($"<color=#B85C1E>{c.Name.ToUpperInvariant()}</color> — {c.Description} <color=#7A7480>({c.DurationText.ToLowerInvariant()}{limit}{stacks})</color>");
                }

                list.Add((kind == CardKind.Buff ? "BUFFS — PLAY ON YOURSELF" : "DEBUFFS — PLAY ON THE SHOOTER", sb.ToString().TrimEnd()));
            }

            return list;
        }

        /// <summary>Отладка (DevBridge): открыть вкладку.</summary>
        public static string DebugTab(string tab)
        {
            var p = FindAnyObjectByType<RulesPanel>();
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
            Destroy(gameObject);
            _onClose?.Invoke();
        }

        private void OnDestroy()
        {
            if (IsOpen) IsOpen = false;
        }
    }
}
