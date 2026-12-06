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
    /// Game rules (uGUI): BILLIARDS tab — billiards in Billiardly (goal, turn, points, fouls, victory),
    /// CARDS tab — draft, playing and all cards (the list is built from the card catalog — always matches the game).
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
            var title = UiKit.Text(box, Loc.T("GAME RULES"), 44, UiKit.Gold, TextAlignmentOptions.Center, 0.25f);
            title.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -12), new Vector2(800, 56));

            var tabs = UiKit.Rect(box, "Tabs").At(new Vector2(0.5f, 1f), new Vector2(0, -78), new Vector2(480, 50));
            tabs.Row(14f, TextAnchor.MiddleCenter).childForceExpandWidth = true;
            foreach (Tab t in Enum.GetValues(typeof(Tab)))
            {
                var tab = t;
                _tabs[tab] = UiKit.Button(tabs, Loc.Upper(Loc.Ctx("tab", tab.ToString())), UiKit.Grey, () => Show(tab), 22f);
            }

            _content = UiKit.Rect(box, "TabContent").Fill(36, 146, 30, 86);
            var back = UiKit.Button(box, Loc.T("BACK"), UiKit.Blue, Close, 24f);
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

        // ------------------------------------------------------------------ rules texts

        public static List<(string head, string body)> Billiards()
        {
            var r = new GameRules();
            return new List<(string, string)>
            {
                (Loc.T("THE GOAL"),
                    Loc.F("Pot balls to score points. The first player to reach {0} points wins at once. If every ball is pocketed before that, the player with the most points wins (equal points — a draw).", r.TargetScore)),
                (Loc.T("PLAYERS"),
                    Loc.F("{0} to {1} players, every player for themselves — or two teams of two (see TEAM MODE). Singleplayer: you against 1–3 bots. Multiplayer: up to 4 friends in one room, joined by a room code.", r.MinPlayers, r.MaxPlayers)),
                (Loc.T("TURN ORDER"),
                    Loc.T("When the match starts the turn order is drawn at random and shown on screen; then everyone shoots in that order. In team mode the teams take turns: a player of one team, then a player of the other.")),
                (Loc.T("TEAM MODE"),
                    Loc.T("With exactly 4 players (or you and 3 bots) the host can walk up to the pool table and press Z to switch between everyone-for-themselves and team mode. To pick a team, press E at one of the two short ends of the table — each end is a team, 2 players each; the team is named after whoever joined it first (e.g. \"Bob's team\"). With fewer than 4 players, or not 2 against 2, team mode doesn't start. Team points are the sum of both players' points; the first team to reach the target wins together. The top left shows only the team names and scores; press Tab to see how many points each player brought.")),
                (Loc.T("THE TABLE"),
                    Loc.T("15 colored balls are racked in a triangle, the white cue ball is the one you hit. There are 6 pockets: 4 in the corners and 2 in the middle of the long sides. Any colored ball counts — there are no stripes or solids.")),
                (Loc.T("YOUR TURN"),
                    Loc.F("Walk around the table to choose where to shoot from, aim with the mouse, hold the left button to charge and release to shoot. You have {0:0} seconds for every shot. If the time runs out, your turn ends without a penalty.", r.TurnTimeSeconds)),
                (Loc.T("SCORING"),
                    Loc.F("Every colored ball you pot is worth {0} point. Pot at least one ball and you shoot again. Miss, and the next player takes the turn. A turn is all your shots until you miss; a round is one turn of every player.", r.PointsPerBall)),
                (Loc.T("FOULS"),
                    Loc.F("If the cue ball drops into a pocket, it is a foul: you lose {0} point (your score never goes below 0), balls you potted with that shot do not count, the cue ball goes back on the table and the turn passes. With Safety Net there is no penalty and the balls count (the cue ball itself scores nothing): if the cue ball touched a colored ball first, you shoot again; if it went straight into a pocket without touching any ball, the turn passes.", r.FoulPenalty)),
                (Loc.T("WINNING"),
                    Loc.F("The winner (in team mode — both players of the winning team) earns money: ${0} against an easy bot, ${1} against a medium one, ${2} against a hard one, ${3} online. Spend money on new looks at the mirror or try your luck at the roulette in the room.", EconomyRules.WinRewardAgainst(BotLevel.Easy), EconomyRules.WinRewardAgainst(BotLevel.Medium), EconomyRules.WinRewardAgainst(BotLevel.Hard), PlayerProfile.WinReward)),
            };
        }

        public static List<(string head, string body)> Cards()
        {
            var r = new GameRules();
            var list = new List<(string, string)>
            {
                (Loc.T("YOUR HAND"),
                    Loc.F("You hold up to {0} cards. Before the match you pick a card {1} times — every time one of {2}: always one buff and one debuff. Every {3} rounds the empty slots are filled the same way. Online you have {4:0} seconds for each pick.", r.HandSize, r.HandSize, r.CardsOffered, r.DraftEveryRounds, r.DraftPickSeconds)),
                (Loc.T("CARD TIME"),
                    Loc.F("At the start of every turn cards are played in two steps, {0:0} seconds each. First the other players may play a DEBUFF on the shooter, then the shooter answers with a BUFF on themselves — already knowing what hit them. Every player can play only one card per turn (Steal doesn't count) — except buffs: after every pot the shooter (and the teammate) may play one more buff before the next shot. A card is used up when played — one card works on one player only.", r.CardWindowSeconds)),
                (Loc.T("CARDS IN TEAMS"),
                    Loc.T("Allies can't play debuffs on each other. You can give your BUFF to your ally when it's their turn — but then it's gone and you can't use it yourself later. Steal takes cards only from the other team.")),
                (Loc.T("RARITY"),
                    Loc.T("Every card has a strength rating: the stronger the card, the rarer it is in drafts. A card that was just offered to you also comes up less often in your next few drafts, so drafts stay varied.")),
                (Loc.T("STACKING"),
                    Loc.T("The same card does not work twice at once — except Long Sight, Extra Time and Hurry Up, which add up. Cards with a limit stop appearing once they were dealt that many times in a match. Extra Time and Hurry Up cancel each other: one on a player who has the other removes it instead of adding up. Long Sight cancels Blind Aim; Steady Hands removes Weak Arm, Blind Aim, Shaky Hands and Mouse Inverse and blocks them for the turn; Big and Tiny Pockets cancel each other out: the pockets stay normal.")),
                (Loc.T("SPECIAL CARDS"),
                    Loc.T("BALL IN HAND — before your shot the table is shown from above: move the cue ball with the mouse (or the walk keys) and click to put it down. BAD ANGLE — walls rise at the corners of the side where you stand: you can't walk past them and can only shoot with the cue on your side. FOG — the fog is thicker the farther you look, so from the top view it's even harder to see. MAGNET POCKETS — can't be played on the break.")),
            };

            foreach (var kind in new[] { CardKind.Buff, CardKind.Debuff })
            {
                var sb = new System.Text.StringBuilder();
                foreach (var c in CardCatalog.All)
                {
                    if (c.Kind != kind) continue;
                    string limit = c.MaxPerGame > 0 ? Loc.F(", up to {0} per match", c.MaxPerGame) : "";
                    string stacks = c.Stacks ? Loc.T(", stacks") : "";
                    string rarity = c.DraftWeight >= 1f ? Loc.T("common") : c.DraftWeight >= 0.75f ? Loc.T("uncommon") : Loc.T("rare");
                    sb.AppendLine(Loc.F("<color=#B85C1E>{0}</color> — {1} <color=#7A7480>({2}{3}{4}, {5})</color>", Loc.Upper(c.Name), c.Description, c.DurationText.ToLowerInvariant(), limit, stacks, rarity));
                }

                list.Add((kind == CardKind.Buff ? Loc.T("BUFFS — PLAY ON YOURSELF (OR YOUR ALLY)") : Loc.T("DEBUFFS — PLAY ON THE SHOOTER"), sb.ToString().TrimEnd()));
            }

            return list;
        }

        /// <summary>Debug (DevBridge): open a tab.</summary>
        public static string DebugTab(string tab)
        {
            var p = FindAnyObjectByType<RulesPanel>();
            if (p == null) return "window closed";
            p.Show((Tab)Enum.Parse(typeof(Tab), tab));
            return "tab " + tab;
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
