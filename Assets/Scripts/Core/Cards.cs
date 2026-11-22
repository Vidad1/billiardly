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

        /// <summary>Сила эффекта (что значит — зависит от карты, см. CardTuning.Value). 0 — у карты нет числа.</summary>
        public readonly float Value;

        /// <summary>Вес при раздаче: 1 — обычная частота, 0.5 — выпадает вдвое реже, 0 — не выпадает.</summary>
        public readonly float DraftWeight;

        /// <summary>Карта участвует в раздаче (выключенная не выпадает, но уже взятую можно сыграть).</summary>
        public readonly bool Enabled;

        public CardDefinition(CardId id, string name, string description, CardKind kind, int turns,
            bool oneShot = false, int maxPerGame = 0, bool stacks = false, float value = 0f, float draftWeight = 1f, bool enabled = true)
        {
            Id = id;
            Name = name;
            Description = description;
            Kind = kind;
            Turns = turns;
            OneShot = oneShot;
            MaxPerGame = maxPerGame;
            Stacks = stacks;
            Value = value;
            DraftWeight = draftWeight;
            Enabled = enabled;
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
    /// <summary>
    /// Настраиваемые числа одной карты (баланс). Значения по умолчанию — в CardCatalog.Defaults;
    /// в игре их подменяет ассет Resources/Balance/CardBalance (инспектор) или Developer mode.
    /// </summary>
    [Serializable]
    public sealed class CardTuning
    {
        public CardId card;
        [UnityEngine.Tooltip("Выпадает при раздаче. Выключенная карта не выпадает (уже взятую сыграть можно).")]
        public bool enabled = true;
        [UnityEngine.Tooltip("Частота при раздаче: 1 — обычно, 0.5 — вдвое реже, 2 — вдвое чаще.")]
        [UnityEngine.Min(0f)] public float draftWeight = 1f;
        [UnityEngine.Tooltip("Сколько ходов цели действует. −1 — вся игра, 0 — сразу (Skip Turn).")]
        [UnityEngine.Min(-1)] public int turns = 1;
        [UnityEngine.Tooltip("Действует только на один удар, а не на весь ход.")]
        public bool oneShot;
        [UnityEngine.Tooltip("Сколько раз игрок может получить карту за игру. 0 — без ограничений.")]
        [UnityEngine.Min(0)] public int maxPerGame;
        [UnityEngine.Tooltip("Повторный розыгрыш складывается (×2). Иначе вторую нельзя сыграть, пока действует первая.")]
        public bool stacks;
        [UnityEngine.Tooltip("Сила эффекта. Long Sight — во сколько раз длиннее линия; Extra Time / Hurry Up — секунды; " +
                             "Weak Arm — доля силы удара (0.3 = на 70% слабее); Shaky Hands — размах дрожи, градусы; " +
                             "Double Points — множитель очков; Magnet Pockets — притяжение луз, м/с². У остальных не используется.")]
        public float value;

        public CardTuning Clone() => (CardTuning)MemberwiseClone();
    }

    /// <summary>Набор карт: 5 баффов и 6 дебаффов. Числа — из CardTuning (по умолчанию — Defaults).</summary>
    public static class CardCatalog
    {
        /// <summary>Баланс по умолчанию (если ассета нет — например, в тестах).</summary>
        public static IReadOnlyList<CardTuning> Defaults => new[]
        {
            new CardTuning { card = CardId.LongSight, turns = CardDefinition.WholeGame, maxPerGame = 2, stacks = true, value = 2f },
            new CardTuning { card = CardId.ExtraTime, turns = CardDefinition.WholeGame, maxPerGame = 2, stacks = true, value = 5f },
            new CardTuning { card = CardId.MagnetPockets, turns = 1, oneShot = true, value = 4f },
            new CardTuning { card = CardId.SafetyNet, turns = CardDefinition.WholeGame, maxPerGame = 1 },
            new CardTuning { card = CardId.DoublePoints, turns = 1, oneShot = true, value = 2f },
            new CardTuning { card = CardId.BlindAim, turns = 1 },
            new CardTuning { card = CardId.WeakArm, turns = 2, value = 0.3f },
            new CardTuning { card = CardId.ShakyHands, turns = 1, value = 2.5f },
            new CardTuning { card = CardId.HurryUp, turns = CardDefinition.WholeGame, maxPerGame = 2, stacks = true, value = 3f },
            new CardTuning { card = CardId.SkipTurn, turns = 0, draftWeight = 0.4f }, // самая сильная — выпадает реже остальных
            new CardTuning { card = CardId.BrickWall, turns = 1 },
        };

        private static IReadOnlyList<CardDefinition> _all;
        private static Dictionary<CardId, CardDefinition> _byId;

        public static IReadOnlyList<CardDefinition> All
        {
            get
            {
                if (_all == null) Configure(null);
                return _all;
            }
        }

        public static CardDefinition Get(CardId id)
        {
            if (_byId == null) Configure(null);
            return _byId[id];
        }

        /// <summary>
        /// Применить баланс. Карты, которых нет в списке (или null), берут значения по умолчанию.
        /// В сети у всех должен быть одинаковый баланс — иначе матчи разойдутся.
        /// </summary>
        public static void Configure(IEnumerable<CardTuning> tuning)
        {
            var given = new Dictionary<CardId, CardTuning>();
            if (tuning != null)
                foreach (var t in tuning)
                    if (t != null) given[t.card] = t;

            var list = new List<CardDefinition>();
            foreach (var d in Defaults)
            {
                var t = given.TryGetValue(d.card, out var g) ? g : d;
                list.Add(Build(t));
            }
            _all = list;
            _byId = list.ToDictionary(c => c.Id);
        }

        private static CardDefinition Build(CardTuning t)
        {
            float v = t.value;
            var (name, kind, text) = t.card switch
            {
                CardId.LongSight => ("Long Sight", CardKind.Buff, $"Your aim line is {Times(v)} as long."),
                CardId.ExtraTime => ("Extra Time", CardKind.Buff, $"+{v:0.#} seconds for every shot."),
                CardId.MagnetPockets => ("Magnet Pockets", CardKind.Buff, "Pockets pull in balls that roll close. Not on the break."),
                CardId.SafetyNet => ("Safety Net", CardKind.Buff, "No penalty when the cue ball drops."),
                CardId.DoublePoints => ("Double Points", CardKind.Buff, Math.Abs(v - 2f) < 0.01f ? "Balls you pot are worth double." : $"Balls you pot are worth x{v:0.#}."),
                CardId.BlindAim => ("Blind Aim", CardKind.Debuff, "The shooter has no aim line."),
                CardId.WeakArm => ("Weak Arm", CardKind.Debuff, $"Shooter's shots are {Math.Round((1f - v) * 100f):0}% weaker."),
                CardId.ShakyHands => ("Shaky Hands", CardKind.Debuff, "Shooter's aim wobbles."),
                CardId.HurryUp => ("Hurry Up", CardKind.Debuff, $"Shooter gets {v:0.#} seconds less per shot."),
                CardId.SkipTurn => ("Skip Turn", CardKind.Debuff, "The shooter skips this turn."),
                CardId.BrickWall => ("Brick Wall", CardKind.Debuff, "Block one pocket with a wall."),
                _ => (t.card.ToString(), CardKind.Buff, ""),
            };
            return new CardDefinition(t.card, name, text, kind, t.turns, t.oneShot, t.maxPerGame, t.stacks, v, t.draftWeight, t.enabled);
        }

        private static string Times(float v) => Math.Abs(v - 2f) < 0.01f ? "twice" : Math.Abs(v - 3f) < 0.01f ? "three times" : $"{v:0.#}x";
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

        /// <summary>Притяжение луз, м/с² (Magnet Pockets; 0 — нет).</summary>
        public float MagnetPull;

        public static readonly ShotModifiers None = new ShotModifiers();

        // Сила эффектов — из баланса карт (CardTuning.value), см. CardCatalog.
        public static float LongSightScale => CardCatalog.Get(CardId.LongSight).Value;
        public static float ExtraTimeSeconds => CardCatalog.Get(CardId.ExtraTime).Value;
        public static float WeakArmScale => CardCatalog.Get(CardId.WeakArm).Value;
        public const float MinPowerScale = 0.1f;
        public static float ShakyDegrees => CardCatalog.Get(CardId.ShakyHands).Value;
        public static float HurryUpSeconds => CardCatalog.Get(CardId.HurryUp).Value;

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
                    case CardId.MagnetPockets:
                        m.MagnetPockets = true;
                        m.MagnetPull = Math.Max(m.MagnetPull, CardCatalog.Get(CardId.MagnetPockets).Value);
                        break;
                    case CardId.SafetyNet: m.FoulShield = true; break;
                    case CardId.DoublePoints: m.PointsMultiplier *= Math.Max(1, (int)Math.Round(CardCatalog.Get(CardId.DoublePoints).Value)); break;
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
            // выключенные в балансе и с нулевым весом не выпадают
            bool Ok(CardDefinition c) => c.Enabled && c.DraftWeight > 0f && (allowed == null || allowed(c.Id));
            var buffs = CardCatalog.All.Where(c => c.Kind == CardKind.Buff && Ok(c)).Select(c => c.Id).ToList();
            var debuffs = CardCatalog.All.Where(c => c.Kind == CardKind.Debuff && Ok(c)).Select(c => c.Id).ToList();
            var result = new List<CardId>(count);
            bool buffFirst = rng.Next(2) == 0;
            for (int i = 0; i < count; i++)
            {
                var pool = (i % 2 == 0) == buffFirst ? buffs : debuffs;
                if (pool.Count == 0) pool = buffs.Count > 0 ? buffs : debuffs;
                if (pool.Count == 0) break;
                int k = WeightedIndex(rng, pool);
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

        /// <summary>Случайный индекс с учётом веса карты (DraftWeight): вес 0.4 — выпадает в 2.5 раза реже веса 1.</summary>
        private static int WeightedIndex(Random rng, IReadOnlyList<CardId> pool)
        {
            double total = 0;
            foreach (var id in pool) total += CardCatalog.Get(id).DraftWeight;
            double roll = rng.NextDouble() * total;
            for (int i = 0; i < pool.Count; i++)
            {
                roll -= CardCatalog.Get(pool[i]).DraftWeight;
                if (roll < 0) return i;
            }
            return pool.Count - 1;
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

        /// <summary>Сейчас разбой (первый удар матча): Magnet Pockets на нём играть нельзя — пирамида и так рассыпется к лузам.</summary>
        public bool BreakShot { get; set; }

        /// <summary>Может ли игрок сыграть карту на ход shooter: бафф — только сам, дебафф — только соперник.</summary>
        public bool CanPlay(PlayerId player, CardId card, PlayerId shooter)
        {
            if (_playedThisTurn.Contains(player)) return false; // не больше одной карты за ход
            if (card == CardId.MagnetPockets && BreakShot) return false;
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
