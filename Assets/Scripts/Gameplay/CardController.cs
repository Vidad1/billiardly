using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PocketHex.Core;
using PocketHex.UI;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Карты в матче (добавляется к GameManager): выбор перед кругом, окно розыгрыша перед ударом,
    /// решения ботов и временный интерфейс (рука, выбор, сыгранные карты).
    /// Состояние карт меняется только командами PickCardCommand / PlayCardCommand — в сети их будет исполнять хост.
    /// </summary>
    public sealed class CardController : MonoBehaviour
    {
        private const float CardW = 120f, CardH = 164f;

        private GameManager _game;
        private GameRules _rules;
        private System.Random _rng;
        private MatchCards _cards;

        // выбор перед кругом
        private PlayerInfo _drafting;
        private int _pendingOffer = -1;

        // окно розыгрыша
        private PlayerInfo _shooter;
        private bool _windowOpen;
        private float _windowLeft;
        private readonly HashSet<PlayerId> _done = new HashSet<PlayerId>();

        public MatchCards Cards => _cards;
        public bool WindowOpen => _windowOpen;
        public float WindowLeft => _windowLeft;
        public bool DraftOpen => _cards != null && _cards.DraftInProgress;

        public void Init(GameManager game, GameRules rules, System.Random rng)
        {
            _game = game;
            _rules = rules;
            _rng = rng;
            _cards = new MatchCards(rules, game.Roster.Players.Select(p => p.Id));
            game.Commands.Register<PickCardCommand>(HandlePick);
            game.Commands.Register<PlayCardCommand>(HandlePlay);
        }

        private IReadOnlyList<PlayerInfo> Players => _game.Roster.Players;
        private IEnumerable<PlayerInfo> Humans => Players.Where(p => !p.IsBot);

        // ------------------------------------------------------------------ команды

        private bool HandlePick(PickCardCommand cmd)
        {
            if (!_cards.DraftInProgress) return false;
            return cmd.OfferIndex < 0 ? _cards.SkipDraft(cmd.Issuer) : _cards.Pick(cmd.Issuer, cmd.OfferIndex, cmd.ReplaceIndex);
        }

        private bool HandlePlay(PlayCardCommand cmd)
        {
            if (!_windowOpen || _shooter == null) return false;
            if (!_cards.Play(cmd.Issuer, cmd.Card, _shooter.Id)) return false;
            var player = _game.Roster.Find(cmd.Issuer);
            var card = CardCatalog.Get(cmd.Card);
            string text = card.Kind == CardKind.Buff
                ? $"{player.DisplayName}: {card.Name}!"
                : $"{player.DisplayName} → {_shooter.DisplayName}: {card.Name}!";
            _game.ShowToast(text, CardView.KindColor(card.Kind));
            if (!_cards.HasPlayable(cmd.Issuer, _shooter.Id)) _done.Add(cmd.Issuer);
            return true;
        }

        // ------------------------------------------------------------------ выбор перед кругом

        /// <summary>Каждому — CardsOffered карт на выбор. Боты выбирают сразу, люди — по очереди на экране выбора.</summary>
        public IEnumerator RunDraft()
        {
            _cards.StartDraft(_rng);
            foreach (var bot in Players.Where(p => p.IsBot)) BotPick(bot);

            while (_cards.DraftInProgress)
            {
                _drafting = Humans.FirstOrDefault(h => _cards.PendingDraft.Contains(h.Id));
                if (_drafting == null) break; // остались только боты (не должно случаться)
                yield return null;
            }

            _drafting = null;
            _pendingOffer = -1;
        }

        private void BotPick(PlayerInfo bot)
        {
            var offer = _cards.Offer(bot.Id);
            if (offer.Count == 0) return;
            // самая редкая карта (при равенстве — случайная)
            int best = Enumerable.Range(0, offer.Count)
                .OrderByDescending(i => (int)CardCatalog.Get(offer[i]).Rarity).ThenBy(_ => _rng.Next()).First();

            var hand = _cards.Hand(bot.Id);
            if (!_cards.HandFull(bot.Id))
            {
                _game.Commands.Submit(new PickCardCommand(bot.Id, best));
                return;
            }

            int weakest = Enumerable.Range(0, hand.Count).OrderBy(i => (int)CardCatalog.Get(hand[i]).Rarity).First();
            bool better = CardCatalog.Get(offer[best]).Rarity > CardCatalog.Get(hand[weakest]).Rarity;
            _game.Commands.Submit(better ? new PickCardCommand(bot.Id, best, weakest) : new PickCardCommand(bot.Id, -1));
        }

        // ------------------------------------------------------------------ окно розыгрыша

        /// <summary>
        /// Окно перед ударом: бьющий играет баффы, соперники — дебаффы. Если ни у кого нет подходящих карт — окна нет.
        /// Закрывается по времени или когда все нажали «Done» (боты решают сами).
        /// </summary>
        public IEnumerator RunWindow(PlayerInfo shooter, float seconds)
        {
            _shooter = shooter;
            if (seconds <= 0f || !Players.Any(p => _cards.HasPlayable(p.Id, shooter.Id))) yield break;

            _windowOpen = true;
            _windowLeft = seconds;
            _done.Clear();
            foreach (var p in Players)
            {
                if (!_cards.HasPlayable(p.Id, shooter.Id)) _done.Add(p.Id);
                else if (p.IsBot) StartCoroutine(BotWindow(p, Random.Range(0.6f, Mathf.Min(2.6f, seconds * 0.6f))));
            }

            while (_windowLeft > 0f && !Players.All(p => _done.Contains(p.Id)))
            {
                _windowLeft -= Time.deltaTime;
                yield return null;
            }

            _windowOpen = false;
            if (_cards.Active.Count > 0) yield return new WaitForSeconds(0.5f);
        }

        /// <summary>Закончить окно досрочно (отладка, тайм-аут хода).</summary>
        public void CloseWindow() => _windowLeft = 0f;

        /// <summary>Удар сыгран — карты сгорают.</summary>
        public void EndShot()
        {
            _cards.ClearActive();
            _shooter = null;
        }

        private IEnumerator BotWindow(PlayerInfo bot, float delay)
        {
            yield return new WaitForSeconds(delay);
            int played = 0;
            foreach (var card in BotChooseCards(bot))
            {
                if (!_windowOpen || played >= 2) break;
                if (_game.Commands.Submit(new PlayCardCommand(bot.Id, card)))
                {
                    played++;
                    yield return new WaitForSeconds(0.45f);
                }
            }

            _done.Add(bot.Id);
        }

        /// <summary>Какие карты бот хочет сыграть сейчас (простые правила + немного случайности).</summary>
        private List<CardId> BotChooseCards(PlayerInfo bot)
        {
            var result = new List<CardId>();
            float p = bot.BotLevel switch { BotLevel.Easy => 0.35f, BotLevel.Hard => 0.6f, _ => 0.5f };
            float shotQuality = BotBrain.PositionQuality(_game.Table); // насколько удобный удар у бьющего
            bool shooterThreat = _rules.TargetScore > 0 && _shooter.Score >= _rules.TargetScore - 2;
            bool Roll(float chance) => _rng.NextDouble() < chance;

            foreach (var card in _cards.Hand(bot.Id).ToList())
            {
                if (!_cards.CanPlay(bot.Id, card, _shooter.Id)) continue;
                bool play = card switch
                {
                    CardId.LongSight => false, // боту линия прицела не нужна
                    CardId.ExtraTime => bot.BotLevel == BotLevel.Hard && Roll(p * 0.5f),
                    CardId.DoublePoints => shotQuality > 0.6f || (bot.BotLevel == BotLevel.Easy && Roll(p)),
                    CardId.MagnetPockets => Roll(p),
                    CardId.SafetyNet => Roll(p * 0.6f),
                    CardId.PowerBoost => Roll(p * 0.5f),
                    CardId.PointThief => shotQuality > 0.6f || shooterThreat,
                    _ => shooterThreat ? Roll(0.9f) : Roll(p), // остальные дебаффы
                };
                if (play) result.Add(card);
            }

            return result;
        }

        // ------------------------------------------------------------------ интерфейс (временный IMGUI)

        private void OnGUI()
        {
            if (_cards == null || _game.Match == null) return;
            Gui.Begin();
            GUI.depth = -5; // поверх экрана хода

            if (!_game.Match.IsOver) DrawHands();
            DrawActive();
            if (_drafting != null) DrawDraft();
        }

        /// <summary>Руки людей внизу справа. В окне розыгрыша подходящие карты подсвечены и кликабельны.</summary>
        private void DrawHands()
        {
            var humans = Humans.ToList();
            if (humans.Count == 0) return;
            float scale = humans.Count > 1 ? 0.62f : 0.82f;
            float w = CardW * scale, h = CardH * scale, gap = 10f;
            float rowW = _rules.HandSize * (w + gap) - gap;

            for (int k = 0; k < humans.Count; k++)
            {
                var player = humans[k];
                float x = Gui.Width - 18 - rowW;
                float y = Gui.Height - 46 - h - k * (h + 34);
                bool window = _windowOpen && _shooter != null && !_done.Contains(player.Id);

                string caption = humans.Count > 1 ? $"{player.DisplayName}'s cards" : "Your cards";
                Gui.OutlinedLabel(new Rect(x, y - 26, rowW, 22), caption, 15, _game.ColorOf(player), TextAnchor.MiddleLeft);

                var hand = _cards.Hand(player.Id);
                for (int i = 0; i < _rules.HandSize; i++)
                {
                    var r = new Rect(x + i * (w + gap), y, w, h);
                    if (i >= hand.Count)
                    {
                        Gui.Round(r, new Color(0f, 0f, 0f, 0.18f), 12f * scale);
                        continue;
                    }

                    var card = hand[i];
                    bool playable = window && _cards.CanPlay(player.Id, card, _shooter.Id);
                    if (CardView.Draw(r, CardCatalog.Get(card), playable, dim: _windowOpen && !playable))
                        _game.Commands.Submit(new PlayCardCommand(player.Id, card));
                }

                if (window && Gui.CartoonButton(new Rect(x - 104, y + h - 44, 92, 40), "Done", new Color(0.45f, 0.45f, 0.5f)))
                    _done.Add(player.Id);
            }
        }

        /// <summary>Сыгранные на этот удар карты — плашками под баннером хода.</summary>
        private void DrawActive()
        {
            var active = _cards.Active;
            if (active.Count == 0) return;
            const float w = 168, h = 30, gap = 8;
            float total = active.Count * (w + gap) - gap;
            float x = (Gui.Width - total) / 2f, y = 104;
            for (int i = 0; i < active.Count; i++)
            {
                var by = _game.Roster.Find(active[i].By);
                CardView.Badge(new Rect(x + i * (w + gap), y, w, h), active[i].Definition, by != null ? _game.ColorOf(by) : Color.white);
            }
        }

        /// <summary>Экран выбора карты перед кругом (для человека, чья очередь выбирать).</summary>
        private void DrawDraft()
        {
            var player = _drafting;
            var offer = _cards.Offer(player.Id);
            var hand = _cards.Hand(player.Id);
            Gui.Round(new Rect(0, 0, Gui.Width, Gui.Height), new Color(0.05f, 0.04f, 0.08f, 0.55f), 0f);

            bool replacing = _pendingOffer >= 0;
            string title = replacing ? "Hand is full — pick a card to give up" : $"{player.DisplayName}, pick a card";
            Gui.OutlinedLabel(new Rect(0, 70, Gui.Width, 50), title, 32, replacing ? Color.white : _game.ColorOf(player));
            Gui.OutlinedLabel(new Rect(0, 116, Gui.Width, 30), $"Round {_game.Match.RoundNumber}", 18, new Color(1f, 0.9f, 0.6f));

            const float scale = 1.45f, gap = 34f;
            float w = CardW * scale, h = CardH * scale;
            float total = offer.Count * (w + gap) - gap;
            float x = (Gui.Width - total) / 2f, y = 168;
            for (int i = 0; i < offer.Count; i++)
            {
                var r = new Rect(x + i * (w + gap), y, w, h);
                if (!CardView.Draw(r, CardCatalog.Get(offer[i]), !replacing, dim: replacing && i != _pendingOffer, selected: i == _pendingOffer)) continue;
                if (_cards.HandFull(player.Id)) _pendingOffer = i;
                else _game.Commands.Submit(new PickCardCommand(player.Id, i));
            }

            float by = y + h + 34;
            if (!replacing)
            {
                if (Gui.CartoonButton(new Rect((Gui.Width - 160) / 2f, by, 160, 46), "Skip", new Color(0.45f, 0.45f, 0.5f)))
                    _game.Commands.Submit(new PickCardCommand(player.Id, -1));
                return;
            }

            // рука: кликнуть карту, которую отдать
            const float hs = 0.9f;
            float hw = CardW * hs, hh = CardH * hs, hgap = 16f;
            float htotal = hand.Count * (hw + hgap) - hgap;
            float hx = (Gui.Width - htotal) / 2f;
            Gui.OutlinedLabel(new Rect(0, by - 6, Gui.Width, 26), "Your hand", 17, Color.white);
            for (int i = 0; i < hand.Count; i++)
            {
                var r = new Rect(hx + i * (hw + hgap), by + 24, hw, hh);
                if (CardView.Draw(r, CardCatalog.Get(hand[i]), true))
                {
                    _game.Commands.Submit(new PickCardCommand(player.Id, _pendingOffer, i));
                    _pendingOffer = -1;
                }
            }

            if (Gui.CartoonButton(new Rect(hx + htotal + 30, by + 24 + hh - 46, 130, 46), "Cancel", new Color(0.45f, 0.45f, 0.5f)))
                _pendingOffer = -1;
        }

        // ------------------------------------------------------------------ отладка (DevBridge)

        public static string DebugState()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null || c._cards == null) return "нет карт";
            var hands = string.Join(" | ", c.Players.Select(p => $"{p.DisplayName}: {string.Join(",", c._cards.Hand(p.Id))}"));
            var active = string.Join(",", c._cards.Active.Select(a => a.Card));
            return $"выбор={c.DraftOpen} окно={c._windowOpen} ({c._windowLeft:0.0}) руки [{hands}] сыграны [{active}]";
        }

        /// <summary>Человек берёт первую предложенную карту (проверка выбора без мыши).</summary>
        public static string DebugPickFirst()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null || c._drafting == null) return "сейчас не выбор";
            var p = c._drafting;
            bool ok = c._game.Commands.Submit(new PickCardCommand(p.Id, 0, c._cards.HandFull(p.Id) ? 0 : -1));
            return ok ? $"{p.DisplayName} взял карту" : "отклонено";
        }

        /// <summary>Дать каждому игроку по карте каждого вида — проверить окно розыгрыша.</summary>
        public static string DebugGiveCards()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null) return "нет карт";
            foreach (var p in c.Players)
            {
                c._cards.Give(p.Id, CardId.DoublePoints);
                c._cards.Give(p.Id, CardId.ShakyHands);
                c._cards.Give(p.Id, CardId.LongSight);
            }

            return DebugState();
        }

        /// <summary>Человек играет первую подходящую карту.</summary>
        public static string DebugPlayFirst()
        {
            var c = FindAnyObjectByType<CardController>();
            if (c == null || !c._windowOpen) return "окно закрыто";
            foreach (var p in c.Humans)
            foreach (var card in c._cards.Hand(p.Id).ToList())
                if (c._game.Commands.Submit(new PlayCardCommand(p.Id, card)))
                    return $"{p.DisplayName}: {card}";
            return "нечего играть";
        }
    }
}
