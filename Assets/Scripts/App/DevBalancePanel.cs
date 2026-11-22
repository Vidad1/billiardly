using System;
using System.Globalization;
using System.Linq;
using PocketHex.Balance;
using PocketHex.Core;
using PocketHex.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PocketHex.App
{
    /// <summary>
    /// Developer mode balance editor (Settings → GAME, unlocked with code 299). Developer mode gives only this:
    /// changing card, bot and economy numbers (and your own money) right in the game. Changes are saved to balance_dev.json
    /// and apply only in singleplayer — online everyone uses the balance from the assets in Resources/Balance.
    /// </summary>
    public sealed class DevBalancePanel : MonoBehaviour
    {
        private enum Tab { Cards, Bot, Economy }

        private RectTransform _content;
        private readonly System.Collections.Generic.Dictionary<Tab, Button> _tabs = new System.Collections.Generic.Dictionary<Tab, Button>();
        private BalanceOverrides _work;
        private TextMeshProUGUI _status;
        private Action _onClose;

        public static bool IsOpen { get; private set; }

        public static DevBalancePanel Open(Action onClose = null)
        {
            var canvas = UiKit.CreateCanvas("DevBalanceCanvas", 60);
            var panel = canvas.gameObject.AddComponent<DevBalancePanel>();
            panel.Build(canvas.transform, onClose);
            return panel;
        }

        private void Build(Transform root, Action onClose)
        {
            IsOpen = true;
            _onClose = onClose;
            // working copy: changes apply only on SAVE
            _work = JsonUtility.FromJson<BalanceOverrides>(JsonUtility.ToJson(BalanceSettings.EditableOverrides()));

            var dim = UiKit.Image(UiKit.Rect(root, "Dim").Fill(), new Color(0.05f, 0.04f, 0.08f, 0.6f));
            dim.raycastTarget = true; // the settings window underneath can't be clicked
            var box = UiKit.Panel(root, "Balance", UiKit.Cream);
            ((RectTransform)box.parent).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980, 650));
            var title = UiKit.Text(box, "BALANCE EDITOR", 40, UiKit.Gold, TextAlignmentOptions.Center, 0.25f);
            title.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(900, 50));
            var note = UiKit.Text(box, "DEVELOPER MODE • SINGLEPLAYER ONLY — ONLINE MATCHES ALWAYS USE THE DEFAULT BALANCE", 14,
                new Color(0.45f, 0.42f, 0.46f), TextAlignmentOptions.Center);
            note.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -60), new Vector2(940, 22));

            var tabs = UiKit.Rect(box, "Tabs").At(new Vector2(0.5f, 1f), new Vector2(0, -92), new Vector2(640, 46));
            tabs.Row(14f, TextAnchor.MiddleCenter).childForceExpandWidth = true;
            foreach (Tab tab in Enum.GetValues(typeof(Tab)))
            {
                var t = tab;
                _tabs[tab] = UiKit.Button(tabs, tab.ToString().ToUpperInvariant(), UiKit.Grey, () => Show(t), 20f);
            }

            _content = UiKit.Rect(box, "TabContent").Fill(30, 150, 30, 100);

            var buttons = UiKit.Rect(box, "Buttons").At(new Vector2(0.5f, 0f), new Vector2(0, 16), new Vector2(720, 52));
            buttons.Row(16f, TextAnchor.MiddleCenter).childForceExpandWidth = true;
            UiKit.Button(buttons, "SAVE", UiKit.Green, Save, 22f);
            UiKit.Button(buttons, "RESET ALL", UiKit.Red, ResetAll, 22f);
            UiKit.Button(buttons, "CLOSE", UiKit.Blue, Close, 22f);
            _status = UiKit.Text(box, "", 15, UiKit.Green, TextAlignmentOptions.Center);
            _status.rectTransform.At(new Vector2(0.5f, 0f), new Vector2(0, 72), new Vector2(900, 22));

            Show(Tab.Cards);
        }

        private void Show(Tab tab)
        {
            foreach (var kv in _tabs)
                if (kv.Value.targetGraphic is Image fill) fill.color = kv.Key == tab ? UiKit.Orange : UiKit.Grey;
            for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);
            var list = UiKit.Scroll(_content, out _);
            ((RectTransform)list.parent.parent).Fill();
            switch (tab)
            {
                case Tab.Cards: BuildCards(list); break;
                case Tab.Bot: BuildBot(list); break;
                default: BuildEconomy(list); break;
            }
        }

        // ------------------------------------------------------------------ tabs

        private void BuildCards(RectTransform list)
        {
            foreach (var t in _work.cards.OrderBy(c => CardCatalog.Get(c.card).Kind).ThenBy(c => (int)c.card))
            {
                var def = CardCatalog.Get(t.card);
                var head = Row(list, 34f);
                UiKit.Text(head, def.Name.ToUpperInvariant(), 22, def.Kind == CardKind.Buff ? new Color(0.25f, 0.55f, 0.25f) : UiKit.Red,
                    TextAlignmentOptions.Left, 0.1f).Size(34f, 260f);
                UiKit.Toggle(head, "IN DRAFT", t.enabled, v => t.enabled = v, 16f).Size(34f, 150f);
                UiKit.Toggle(head, "ONE SHOT", t.oneShot, v => t.oneShot = v, 16f).Size(34f, 150f);
                UiKit.Toggle(head, "STACKS", t.stacks, v => t.stacks = v, 16f).Size(34f, 140f);

                var nums = Row(list, 40f);
                IntField(nums, "TURNS (−1 GAME)", t.turns, v => t.turns = Mathf.Max(-1, v));
                FloatField(nums, "DRAFT WEIGHT", t.draftWeight, v => t.draftWeight = Mathf.Max(0f, v));
                IntField(nums, "MAX / GAME", t.maxPerGame, v => t.maxPerGame = Mathf.Max(0, v));
                string valueLabel = ValueLabel(t.card);
                if (valueLabel != null) FloatField(nums, valueLabel, t.value, v => t.value = v);
                UiKit.Rect(list, "Gap").Size(8f);
            }
        }

        /// <summary>What the card's number means (null — the card has no number).</summary>
        private static string ValueLabel(CardId card) => card switch
        {
            CardId.LongSight => "LINE x",
            CardId.ExtraTime => "+ SECONDS",
            CardId.HurryUp => "− SECONDS",
            CardId.WeakArm => "POWER SHARE",
            CardId.ShakyHands => "WOBBLE °",
            CardId.DoublePoints => "POINTS x",
            CardId.MagnetPockets => "PULL m/s²",
            _ => null,
        };

        private void BuildBot(RectTransform list)
        {
            var b = _work.bot;
            foreach (var (name, level) in new[] { ("EASY", b.easy), ("MEDIUM", b.medium), ("HARD", b.hard) })
            {
                Header(list, name + " BOT");
                var row = Row(list, 40f);
                FloatField(row, "AIM ERROR °", level.aimErrorDegrees, v => level.aimErrorDegrees = Mathf.Max(0f, v));
                FloatField(row, "POWER ERROR", level.powerError, v => level.powerError = Mathf.Max(0f, v));
                IntField(row, "PICK FROM TOP", level.topChoices, v => level.topChoices = Mathf.Max(1, v));
            }

            Header(list, "SHOT SCORE = CUT × WEIGHT − METERS × WEIGHT");
            var score = Row(list, 40f);
            FloatField(score, "CUT WEIGHT", b.cutWeight, v => b.cutWeight = v);
            FloatField(score, "DISTANCE WEIGHT", b.distanceWeight, v => b.distanceWeight = v);
            FloatField(score, "MIN CUT", b.minCut, v => b.minCut = Mathf.Clamp01(v));

            Header(list, "HARD BOT: TEST SHOTS");
            var h1 = Row(list, 40f);
            IntField(h1, "CANDIDATES", b.hardCandidates, v => b.hardCandidates = Mathf.Max(1, v));
            IntField(h1, "RECHECK TOP", b.hardRecheck, v => b.hardRecheck = Mathf.Max(0, v));
            FloatField(h1, "RECHECK °", b.hardRecheckDegrees, v => b.hardRecheckDegrees = Mathf.Max(0f, v));
            var h2 = Row(list, 40f);
            FloatField(h2, "POT REWARD", b.potReward, v => b.potReward = v);
            FloatField(h2, "POSITION WEIGHT", b.positionWeight, v => b.positionWeight = v);
            FloatField(h2, "FOUL PENALTY", b.foulPenalty, v => b.foulPenalty = v);
            var h3 = Row(list, 40f);
            FloatField(h3, "MS PER FRAME", b.hardMsPerFrame, v => b.hardMsPerFrame = Mathf.Max(1f, v));
            FloatField(h3, "MAX SECONDS", b.hardMaxSeconds, v => b.hardMaxSeconds = Mathf.Max(0.5f, v));
        }

        private void BuildEconomy(RectTransform list)
        {
            var e = _work.economy;
            Header(list, "MONEY");
            var m = Row(list, 40f);
            IntField(m, "START MONEY", e.startMoney, v => e.startMoney = Mathf.Max(0, v));
            IntField(m, "WIN REWARD", e.winReward, v => e.winReward = Mathf.Max(0, v));
            FloatField(m, "PRICE x", e.priceMultiplier, v => e.priceMultiplier = Mathf.Max(0f, v));

            Header(list, "ROULETTE");
            var r = Row(list, 40f);
            IntField(r, "RED/BLACK PAYS x", e.redBlackPayout, v => e.redBlackPayout = Mathf.Max(0, v));
            IntField(r, "GREEN PAYS x", e.greenPayout, v => e.greenPayout = Mathf.Max(0, v));
            IntField(r, "BET STEP / MIN", e.betStep, v => e.betStep = Mathf.Max(1, v));
            var q = Row(list, 40f);
            Label(q, "QUICK BUTTONS");
            var quick = UiKit.Input(q, "100,300,500", string.Join(",", e.quickAdds ?? new int[0]), 40, s =>
            {
                var parts = s.Split(',').Select(p => int.TryParse(p.Trim(), out int n) ? n : 0).Where(n => n > 0).Take(3).ToArray();
                if (parts.Length > 0) e.quickAdds = parts;
            }, 18f);
            quick.Size(38f, 200f);

            Header(list, "YOUR PROFILE (APPLIES AT ONCE)");
            var p = Row(list, 40f);
            int money = ProfileStore.Current.money;
            IntField(p, "YOUR MONEY", money, v => money = Mathf.Max(0, v));
            var set = UiKit.Button(p, "SET", UiKit.Green, () =>
            {
                ProfileStore.Current.money = money;
                ProfileStore.Save();
                Status($"Money set to ${money:N0}");
            }, 18f);
            set.Size(38f, 110f);
        }

        // ------------------------------------------------------------------ buttons

        private void Save()
        {
            BalanceSettings.SaveOverrides(JsonUtility.FromJson<BalanceOverrides>(JsonUtility.ToJson(_work)));
            Status(PocketHex.Net.NetSession.IsOnline
                ? "Saved — it will apply in singleplayer (online uses the default balance)"
                : "Saved and applied");
        }

        private void ResetAll()
        {
            BalanceSettings.ClearOverrides();
            _work = JsonUtility.FromJson<BalanceOverrides>(JsonUtility.ToJson(BalanceSettings.EditableOverrides()));
            Show(Tab.Cards);
            Status("Back to the default balance");
        }

        private void Status(string text)
        {
            _status.text = text.ToUpperInvariant();
            PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.UiTick);
        }

        public void Close()
        {
            IsOpen = false;
            _onClose?.Invoke();
            Destroy(gameObject);
        }

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Close();
        }

        private void OnDestroy() => IsOpen = false;

        // ------------------------------------------------------------------ details

        private static RectTransform Row(RectTransform list, float height)
        {
            var row = UiKit.Rect(list, "Row");
            row.Row(14f);
            row.Size(height);
            return row;
        }

        private static void Header(RectTransform list, string text) =>
            UiKit.Text(list, text, 20, UiKit.Orange, TextAlignmentOptions.Left, 0.12f).Size(32f);

        private static void Label(RectTransform row, string text)
        {
            var t = UiKit.Text(row, text, 14, new Color(0.35f, 0.32f, 0.36f), TextAlignmentOptions.Right);
            t.Size(38f, 124f);
            t.textWrappingMode = TextWrappingModes.NoWrap;
        }

        private static void FloatField(RectTransform row, string label, float value, Action<float> set)
        {
            Label(row, label);
            var f = UiKit.Input(row, "0", value.ToString("0.###", CultureInfo.InvariantCulture), 10, s =>
            {
                if (float.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) set(v);
            }, 18f);
            f.contentType = TMP_InputField.ContentType.DecimalNumber;
            f.Size(38f, 76f);
        }

        private static void IntField(RectTransform row, string label, int value, Action<int> set)
        {
            Label(row, label);
            var f = UiKit.Input(row, "0", value.ToString(CultureInfo.InvariantCulture), 9, s =>
            {
                if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) set(v);
            }, 18f);
            f.contentType = TMP_InputField.ContentType.IntegerNumber;
            f.Size(38f, 76f);
        }
    }
}
