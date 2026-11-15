using System;
using System.Collections.Generic;
using System.Linq;

namespace PocketHex.Core
{
    // Термины:
    //  • удар — один удар кием;
    //  • ход — серия ударов одного игрока, пока он не промахнётся (забил три подряд и промазал — это один ход);
    //  • круг — по одному ходу каждого игрока.

    /// <summary>Все карты игры. Номер карты уходит в сеть и в сохранения, поэтому номера не переиспользуются.</summary>
    public enum CardId
    {
        // баффы — играет тот, чей ход, на себя
        LongSight = 0,
        ExtraTime = 2,
        MagnetPockets = 3,
        SafetyNet = 4,
        DoublePoints = 5,

        // дебаффы — играют соперники на того, чей ход
        BlindAim = 100,
        WeakArm = 101,
        ShakyHands = 102,
        HurryUp = 103,
        SkipTurn = 105,
        BrickWall = 106,
    }

    public enum CardKind
    {
        Buff,   // зелёная: себе, в начале своего хода
        Debuff, // красная: тому, чей ход
    }

    /// <summary>Описание карты (надписи — на английском).</summary>
    public sealed class CardDefinition
    {
        /// <summary>Длительность «вся игра».</summary>
        public const int WholeGame = -1;

        public readonly CardId Id;
        public readonly string Name;
        public readonly string Description;
        public readonly CardKind Kind;

        /// <summary>Сколько ходов цели действует: 1, 2…; WholeGame — до конца игры; 0 — срабатывает сразу.</summary>
        public readonly int Turns;

        /// <summary>Действует только на один удар (а не на весь ход).</summary>
        public readonly bool OneShot;

        /// <summary>Сколько раз игрок может получить эту карту за игру (0 — без ограничений). Дальше она не выпадает.</summary>
        public readonly int MaxPerGame;

        /// <summary>Эффект складывается, если сыграть карту ещё раз (остальные — нельзя, пока действует первая).</summary>
        public readonly bool Stacks;

        public CardDefinition(CardId id, string name, string description, CardKind kind, int turns,
            bool oneShot = false, int maxPerGame = 0, bool stacks = false)
        {
            Id = id;
            Name = name;
            Description = description;
            Kind = kind;
            Turns = turns;
            OneShot = oneShot;
            MaxPerGame = maxPerGame;
            Stacks = stacks;
        }

        public string DurationText => OneShot ? "1 SHOT" : Turns switch
        {
            WholeGame => "WHOLE GAME",
            0 => "INSTANT",
            1 => "1 TURN",
            _ => $"{Turns} TURNS",
        };

        public override string ToString() => $"{Name} ({Kind}, {DurationText})";
    }

    /// <summary>Набор карт: 5 баффов и 6 дебаффов.</summary>
    public static class CardCatalog
    {
        public static readonly IReadOnlyList<CardDefinition> All = new[]
        {
            new CardDefinition(CardId.LongSight, "Long Sight", "Your aim line is twice as long.", CardKind.Buff, CardDefinition.WholeGame,
                maxPerGame: 2, stacks: true),
            new CardDefinition(CardId.ExtraTime, "Extra Time", "+5 seconds for every shot.", CardKind.Buff, CardDefinition.WholeGame,
                maxPerGame: 2, stacks: true),
            new CardDefinition(CardId.MagnetPockets, "Magnet Pockets", "Pockets pull in balls that roll close.", CardKind.Buff, 1, oneShot: true),
            new CardDefinition(CardId.SafetyNet, "Safety Net", "No penalty when the cue ball drops.", CardKind.Buff, CardDefinition.WholeGame,
                maxPerGame: 1),
            new CardDefinition(CardId.DoublePoints, "Double Points", "Balls you pot are worth double.", CardKind.Buff, 1, oneShot: true),

            new CardDefinition(CardId.BlindAim, "Blind Aim", "The shooter has no aim line.", CardKind.Debuff, 1),
            new CardDefinition(CardId.WeakArm, "Weak Arm", "Shooter's shots are 70% weaker.", CardKind.Debuff, 2),
            new CardDefinition(CardId.ShakyHands, "Shaky Hands", "Shooter's aim wobbles.", CardKind.Debuff, 1),
            new CardDefinition(CardId.HurryUp, "Hurry Up", "Shooter gets 3 seconds less per shot.", CardKind.Debuff, CardDefinition.WholeGame,
                maxPerGame: 2, stacks: true),
            new CardDefinition(CardId.SkipTurn, "Skip Turn", "The shooter skips this turn.", CardKind.Debuff, 0),
            new CardDefinition(CardId.BrickWall, "Brick Wall", "Block one pocket with a wall.", CardKind.Debuff, 1),
        };

        private static readonly Dictionary<CardId, CardDefinition> ById = All.ToDictionary(c => c.Id);

        public static CardDefinition Get(CardId id) => ById[id];
    }

    /// <summary>Действующий эффект карты: на кого, кто сыграл, сколько ходов цели осталось.</summary>
    public sealed class CardEffect
    {
        public CardId Card;
        public PlayerId Target;
        public PlayerId By;

        /// <summary>Осталось ходов цели (CardDefinition.WholeGame — до конца игры).</summary>
        public int TurnsLeft;

        /// <summary>Для Brick Wall — номер лузы.</summary>
        public int Pocket = -1;

        public CardDefinition Definition => CardCatalog.Get(Card);
        public bool Permanent => TurnsLeft == CardDefinition.WholeGame;
    }

    /// <summary>
    /// Итог всех эффектов на ход игрока. Складываются: множители перемножаются, прибавки суммируются.
    /// </summary>
    public sealed class ShotModifiers
    {
        public float PowerScale = 1f;

        /// <summary>Длина линии прицела; 0 — линии нет (Blind Aim).</summary>
        public float AimLineScale = 1f;

        public float AimWobbleDegrees;
        public float TimeBonusSeconds;
        public int PointsMultiplier = 1;
        public bool FoulShield;
        public bool MagnetPockets;

        /// <summary>Лузы, закрытые стенкой (биты 0..5).</summary>
        public int WallMask;

        public static readonly ShotModifiers None = new ShotModifiers();

        // Сила эффектов — здесь, чтобы баланс правился в одном месте.
        public const float LongSightScale = 2f;
        public const float ExtraTimeSeconds = 5f;
        public const float WeakArmScale = 0.3f;   // на 70% слабее
        public const float MinPowerScale = 0.1f;
        public const float ShakyDegrees = 2.5f;
        public const float HurryUpSeconds = 3f;

        public static ShotModifiers From(IEnumerable<CardEffect> effects)
        {
            var m = new ShotModifiers();
            bool blind = false;
            if (effects == null) return m;
            foreach (var e in effects)
            {
                switch (e.Card)
                {
                    case CardId.LongSight: m.AimLineScale *= LongSightScale; break;
                    case CardId.ExtraTime: m.TimeBonusSeconds += ExtraTimeSeconds; break;
                    case CardId.MagnetPockets: m.MagnetPockets = true; break;
                    case CardId.SafetyNet: m.FoulShield = true; break;
                    case CardId.DoublePoints: m.PointsMultiplier *= 2; break;
                    case CardId.BlindAim: blind = true; break;
                    case CardId.WeakArm: m.PowerScale *= WeakArmScale; break;
                    case CardId.ShakyHands: m.AimWobbleDegrees += ShakyDegrees; break;
                    case CardId.HurryUp: m.TimeBonusSeconds -= HurryUpSeconds; break;
                    case CardId.BrickWall when e.Pocket >= 0: m.WallMask |= 1 << e.Pocket; break;
                }
            }

            if (blind) m.AimLineScale = 0f;
            m.PowerScale = Math.Max(MinPowerScale, m.PowerScale);
            return m;
        }
    }

    /// <summary>
    /// Случайные карты для выбора: баффы и дебаффы поровну (при выборе из двух — один бафф и один дебафф),
    /// без повторов, в случайном порядке.
    /// </summary>
    public static class CardDraft
    {
        /// <param name="allowed">Какие карты ещё могут выпасть этому игроку (лимит за игру); null — все.</param>
        public static List<CardId> Offer(Random rng, int count, Func<CardId, bool> allowed = null)
        {
            bool Ok(CardDefinition c) => allowed == null || allowed(c.Id);
            var buffs = CardCatalog.All.Where(c => c.Kind == CardKind.Buff && Ok(c)).Select(c => c.Id).ToList();
            var debuffs = CardCatalog.All.Where(c => c.Kind == CardKind.Debuff && Ok(c)).Select(c => c.Id).ToList();
            var result = new List<CardId>(count);
            bool buffFirst = rng.Next(2) == 0;
            for (int i = 0; i < count; i++)
            {
                var pool = (i % 2 == 0) == buffFirst ? buffs : debuffs;
                if (pool.Count == 0) pool = buffs.Count > 0 ? buffs : debuffs;
                if (pool.Count == 0) break;
                int k = rng.Next(pool.Count);
                result.Add(pool[k]);
                pool.RemoveAt(k);
            }

            // порядок на экране — случайный
            for (int i = result.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (result[i], result[j]) = (result[j], result[i]);
            }

            return result;
        }
    }

    /// <summary>
    /// Карты в матче.
    ///  • Раздача — перед игрой и затем каждые DraftEveryRounds кругов: на каждый пустой слот игрок
    ///    выбирает 1 из CardsOffered случайных карт (пропустить нельзя). Кто не потратил карты — пропускает раздачу.
    ///  • В начале хода тот, чей ход, играет бафф на себя, соперники — дебафф на него (каждый — не больше одной карты).
    ///  • Эффект действует TurnsLeft ходов цели (или всю игру) и складывается с другими. Одинаковые карты
    ///    складываются только у Extra Time, Hurry Up и Long Sight; у остальных вторую нельзя сыграть, пока действует первая.
    ///  • Некоторые карты игрок может получить ограниченное число раз за игру (MaxPerGame) — потом они не выпадают.
    /// </summary>
    public sealed class MatchCards
    {
        private readonly GameRules _rules;
        private readonly Dictionary<PlayerId, List<CardId>> _hands = new Dictionary<PlayerId, List<CardId>>();
        private readonly Dictionary<PlayerId, List<CardId>> _offers = new Dictionary<PlayerId, List<CardId>>();
        private readonly Dictionary<PlayerId, int> _picksLeft = new Dictionary<PlayerId, int>();
        private readonly List<CardEffect> _effects = new List<CardEffect>();
        private readonly List<PlayerId> _order = new List<PlayerId>();
        private readonly HashSet<PlayerId> _skipPending = new HashSet<PlayerId>();
        private Random _rng;

        public MatchCards(GameRules rules, IEnumerable<PlayerId> players)
        {
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            foreach (var p in players)
            {
                _hands[p] = new List<CardId>();
                _order.Add(p);
            }
        }

        public IReadOnlyList<CardId> Hand(PlayerId player) => _hands.TryGetValue(player, out var h) ? h : (IReadOnlyList<CardId>)Array.Empty<CardId>();
        public bool HandFull(PlayerId player) => Hand(player).Count >= _rules.HandSize;
        public IReadOnlyList<CardEffect> Effects => _effects;

        /// <summary>Раздача в этом круге: в первом и затем каждые DraftEveryRounds (1, 4, 7… при 3).</summary>
        public bool IsDraftRound(int round) => round == 1 || (round - 1) % _rules.DraftEveryRounds == 0;

        // ------------------------------------------------------------------ раздача

        public bool DraftInProgress => _offers.Count > 0;

        /// <summary>Чьи выборы ещё не закончены (в порядке очереди).</summary>
        public IEnumerable<PlayerId> PendingDraft => _order.Where(_offers.ContainsKey);

        public IReadOnlyList<CardId> Offer(PlayerId player) => _offers.TryGetValue(player, out var o) ? o : (IReadOnlyList<CardId>)Array.Empty<CardId>();

        /// <summary>Сколько ещё карт выбрать игроку в этой раздаче (включая текущую).</summary>
        public int PicksLeft(PlayerId player) => _picksLeft.TryGetValue(player, out var n) ? n : 0;

        /// <summary>Сколько всего выборов было у игрока в этой раздаче.</summary>
        public int PicksTotal(PlayerId player) => _picksTotal.TryGetValue(player, out var n) ? n : 0;

        private readonly Dictionary<PlayerId, int> _picksTotal = new Dictionary<PlayerId, int>();

        // сколько раз игрок уже получал карту (для лимита «за игру»)
        private readonly Dictionary<(PlayerId, CardId), int> _received = new Dictionary<(PlayerId, CardId), int>();

        public int TimesReceived(PlayerId player, CardId card) => _received.TryGetValue((player, card), out var n) ? n : 0;

        /// <summary>Может ли карта ещё выпасть игроку: у карт с лимитом — пока не получена MaxPerGame раз.</summary>
        public bool CanReceive(PlayerId player, CardId card)
        {
            int max = CardCatalog.Get(card).MaxPerGame;
            return max <= 0 || TimesReceived(player, card) < max;
        }

        private List<CardId> NewOffer(PlayerId player, Random rng) => CardDraft.Offer(rng, _rules.CardsOffered, c => CanReceive(player, c));

        /// <summary>
        /// Начать раздачу: каждому — по выбору на пустой слот. Кто не потратил ни одной карты (рука полна), пропускает.
        /// </summary>
        public void StartDraft(Random rng)
        {
            _rng = rng;
            _offers.Clear();
            _picksLeft.Clear();
            _picksTotal.Clear();
            foreach (var p in _order)
            {
                int empty = _rules.HandSize - _hands[p].Count;
                if (empty <= 0) continue;
                _picksLeft[p] = _picksTotal[p] = empty;
                _offers[p] = NewOffer(p, rng);
            }
        }

        /// <summary>Взять карту offerIndex из текущего предложения; если слоты ещё есть — сразу новое предложение.</summary>
        public bool Pick(PlayerId player, int offerIndex)
        {
            if (!_offers.TryGetValue(player, out var offer) || offerIndex < 0 || offerIndex >= offer.Count) return false;
            var card = offer[offerIndex];
            _hands[player].Add(card);
            _received[(player, card)] = TimesReceived(player, card) + 1;
            int left = --_picksLeft[player];
            if (left > 0 && !HandFull(player)) _offers[player] = NewOffer(player, _rng ?? new Random());
            else
            {
                _offers.Remove(player);
                _picksLeft.Remove(player);
            }

            return true;
        }

        // ------------------------------------------------------------------ розыгрыш

        /// <summary>Может ли игрок сыграть карту на ход shooter: бафф — только сам, дебафф — только соперник.</summary>
        public bool CanPlay(PlayerId player, CardId card, PlayerId shooter)
        {
            if (_playedThisTurn.Contains(player)) return false; // не больше одной карты за ход
            if (!_hands.TryGetValue(player, out var hand) || !hand.Contains(card)) return false;
            var kind = CardCatalog.Get(card).Kind;
            if (kind == CardKind.Buff ? player != shooter : player == shooter) return false;
            // Складываются только Extra Time, Hurry Up и Long Sight. Остальные одинаковые эффекты — нет:
            // второй x2, второй Weak Arm и т.п. сыграть нельзя, пока действует первый.
            return CardCatalog.Get(card).Stacks || !_effects.Any(e => e.Target == shooter && e.Card == card);
        }

        public bool HasPlayable(PlayerId player, PlayerId shooter) => Hand(player).Any(c => CanPlay(player, c, shooter));

        private readonly HashSet<PlayerId> _playedThisTurn = new HashSet<PlayerId>();

        /// <summary>Начало хода: каждый может снова сыграть одну карту.</summary>
        public void StartTurn() => _playedThisTurn.Clear();

        /// <summary>Игрок уже сыграл карту в этом ходе (больше одной за ход нельзя).</summary>
        public bool PlayedThisTurn(PlayerId player) => _playedThisTurn.Contains(player);

        /// <summary>Сыграть карту на ход shooter. pocket — для Brick Wall (0..5).</summary>
        public bool Play(PlayerId player, CardId card, PlayerId shooter, int pocket = -1)
        {
            if (!CanPlay(player, card, shooter)) return false;
            if (card == CardId.BrickWall && (pocket < 0 || pocket > 5)) return false;
            _hands[player].Remove(card);
            _playedThisTurn.Add(player);

            var def = CardCatalog.Get(card);
            if (card == CardId.SkipTurn)
            {
                _skipPending.Add(shooter);
                _lastPlayed = new CardEffect { Card = card, Target = shooter, By = player, TurnsLeft = 0 };
                return true;
            }

            _lastPlayed = new CardEffect { Card = card, Target = shooter, By = player, TurnsLeft = def.Turns, Pocket = pocket };
            _effects.Add(_lastPlayed);
            return true;
        }

        private CardEffect _lastPlayed;

        /// <summary>Последняя сыгранная карта (для сообщений).</summary>
        public CardEffect LastPlayed => _lastPlayed;

        /// <summary>Должен ли игрок пропустить ход (сыграли Skip Turn). Сбрасывается вызовом EndTurn.</summary>
        public bool SkipPending(PlayerId player) => _skipPending.Contains(player);

        /// <summary>Эффекты, которые действуют на ход игрока.</summary>
        public IEnumerable<CardEffect> EffectsOn(PlayerId player) => _effects.Where(e => e.Target == player);

        public ShotModifiers ModifiersFor(PlayerId player) => ShotModifiers.From(EffectsOn(player));

        /// <summary>Удар игрока сыгран: эффекты «на один удар» (Magnet Pockets, Double Points) снимаются.</summary>
        public void EndShot(PlayerId player) => _effects.RemoveAll(e => e.Target == player && e.Definition.OneShot);

        /// <summary>Ход игрока закончился: у его временных эффектов на ход меньше, истёкшие снимаются.</summary>
        public void EndTurn(PlayerId player)
        {
            _skipPending.Remove(player);
            foreach (var e in _effects.Where(e => e.Target == player && !e.Permanent)) e.TurnsLeft--;
            _effects.RemoveAll(e => e.Target == player && !e.Permanent && e.TurnsLeft <= 0);
        }

        /// <summary>Положить карту в руку напрямую (тесты, отладка).</summary>
        public void Give(PlayerId player, CardId card)
        {
            if (_hands.TryGetValue(player, out var hand) && hand.Count < _rules.HandSize) hand.Add(card);
        }
    }
}
