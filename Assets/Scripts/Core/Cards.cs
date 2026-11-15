using System;
using System.Collections.Generic;
using System.Linq;

namespace PocketHex.Core
{
    /// <summary>Все карты игры. Новые карты добавляются в конец (номер карты уходит в сеть и в сохранения).</summary>
    public enum CardId
    {
        // баффы — играет тот, кто бьёт, на себя
        LongSight = 0,
        PowerBoost = 1,
        ExtraTime = 2,
        MagnetPockets = 3,
        SafetyNet = 4,
        DoublePoints = 5,

        // дебаффы — играют соперники на того, кто бьёт
        ShortSight = 100,
        WeakArm = 101,
        ShakyHands = 102,
        HurryUp = 103,
        IceTable = 104,
        PointThief = 105,
    }

    public enum CardKind
    {
        Buff,   // себе, перед своим ударом
        Debuff, // тому, кто бьёт
    }

    /// <summary>Описание карты: название, текст, редкость, значок (надписи — на английском).</summary>
    public sealed class CardDefinition
    {
        public readonly CardId Id;
        public readonly string Name;
        public readonly string Description;
        public readonly string Icon;
        public readonly CardRarity Rarity;
        public readonly CardKind Kind;

        public CardDefinition(CardId id, string name, string description, string icon, CardRarity rarity, CardKind kind)
        {
            Id = id;
            Name = name;
            Description = description;
            Icon = icon;
            Rarity = rarity;
            Kind = kind;
        }

        public override string ToString() => $"{Name} ({Rarity} {Kind})";
    }

    /// <summary>Набор карт версии 1: 6 баффов и 6 дебаффов.</summary>
    public static class CardCatalog
    {
        public static readonly IReadOnlyList<CardDefinition> All = new[]
        {
            new CardDefinition(CardId.LongSight, "Long Sight", "Your aim line is twice as long.", "<->", CardRarity.Common, CardKind.Buff),
            new CardDefinition(CardId.PowerBoost, "Power Boost", "Your shots are 25% stronger.", "PWR+", CardRarity.Common, CardKind.Buff),
            new CardDefinition(CardId.ExtraTime, "Extra Time", "+8 seconds to aim.", "+8s", CardRarity.Common, CardKind.Buff),
            new CardDefinition(CardId.MagnetPockets, "Magnet Pockets", "Pockets pull rolling balls in.", "(U)", CardRarity.Rare, CardKind.Buff),
            new CardDefinition(CardId.SafetyNet, "Safety Net", "No penalty if the cue ball drops.", "NET", CardRarity.Rare, CardKind.Buff),
            new CardDefinition(CardId.DoublePoints, "Double Points", "Balls you pot are worth double.", "x2", CardRarity.Epic, CardKind.Buff),

            new CardDefinition(CardId.ShortSight, "Short Sight", "Shooter's aim line gets short.", ">-<", CardRarity.Common, CardKind.Debuff),
            new CardDefinition(CardId.WeakArm, "Weak Arm", "Shooter's shots are 30% weaker.", "PWR-", CardRarity.Common, CardKind.Debuff),
            new CardDefinition(CardId.ShakyHands, "Shaky Hands", "Shooter's aim wobbles.", "~~", CardRarity.Common, CardKind.Debuff),
            new CardDefinition(CardId.HurryUp, "Hurry Up", "Shooter loses 7 seconds.", "-7s", CardRarity.Rare, CardKind.Debuff),
            new CardDefinition(CardId.IceTable, "Ice Table", "Balls roll much farther.", "ICE", CardRarity.Rare, CardKind.Debuff),
            new CardDefinition(CardId.PointThief, "Point Thief", "If the shooter pots, you get the points.", "$", CardRarity.Epic, CardKind.Debuff),
        };

        private static readonly Dictionary<CardId, CardDefinition> ById = All.ToDictionary(c => c.Id);

        public static CardDefinition Get(CardId id) => ById[id];
    }

    /// <summary>Сыгранная карта: кто сыграл.</summary>
    public readonly struct PlayedCard
    {
        public readonly CardId Card;
        public readonly PlayerId By;

        public PlayedCard(CardId card, PlayerId by)
        {
            Card = card;
            By = by;
        }

        public CardDefinition Definition => CardCatalog.Get(Card);
    }

    /// <summary>
    /// Итог всех карт на один удар. Эффекты складываются: множители перемножаются, прибавки суммируются.
    /// </summary>
    public sealed class ShotModifiers
    {
        public float PowerScale = 1f;
        public float AimLineScale = 1f;
        public float AimWobbleDegrees;
        public float TimeBonusSeconds;
        public int PointsMultiplier = 1;
        public bool FoulShield;
        public float PocketPull;
        public float RollingScale = 1f;

        /// <summary>Воры очков в порядке розыгрыша (очки забирает первый).</summary>
        public readonly List<PlayerId> Thieves = new List<PlayerId>();

        public static readonly ShotModifiers None = new ShotModifiers();

        // Сила эффектов — здесь, чтобы баланс правился в одном месте.
        public const float LongSightScale = 2f;
        public const float PowerBoostScale = 1.25f;
        public const float ExtraTimeSeconds = 8f;
        public const float MagnetPull = 2.5f;
        public const float ShortSightScale = 0.35f;
        public const float WeakArmScale = 0.7f;
        public const float ShakyDegrees = 2.5f;
        public const float HurryUpSeconds = 7f;
        public const float IceRollingScale = 0.45f;

        public static ShotModifiers From(IEnumerable<PlayedCard> cards)
        {
            var m = new ShotModifiers();
            if (cards == null) return m;
            foreach (var c in cards)
            {
                switch (c.Card)
                {
                    case CardId.LongSight: m.AimLineScale *= LongSightScale; break;
                    case CardId.PowerBoost: m.PowerScale *= PowerBoostScale; break;
                    case CardId.ExtraTime: m.TimeBonusSeconds += ExtraTimeSeconds; break;
                    case CardId.MagnetPockets: m.PocketPull += MagnetPull; break;
                    case CardId.SafetyNet: m.FoulShield = true; break;
                    case CardId.DoublePoints: m.PointsMultiplier *= 2; break;
                    case CardId.ShortSight: m.AimLineScale *= ShortSightScale; break;
                    case CardId.WeakArm: m.PowerScale *= WeakArmScale; break;
                    case CardId.ShakyHands: m.AimWobbleDegrees += ShakyDegrees; break;
                    case CardId.HurryUp: m.TimeBonusSeconds -= HurryUpSeconds; break;
                    case CardId.IceTable: m.RollingScale *= IceRollingScale; break;
                    case CardId.PointThief: m.Thieves.Add(c.By); break;
                }
            }

            return m;
        }
    }

    /// <summary>Случайные карты для выбора с учётом весов редкости (65 / 28 / 7 по умолчанию).</summary>
    public static class CardDraft
    {
        /// <summary>count разных карт: сначала выбирается редкость по весам, затем карта этой редкости.</summary>
        public static List<CardId> Offer(GameRules rules, Random rng, int count)
        {
            var result = new List<CardId>(count);
            var rarities = new[] { CardRarity.Common, CardRarity.Rare, CardRarity.Epic };
            int guard = 0;
            while (result.Count < count && result.Count < CardCatalog.All.Count && guard++ < 1000)
            {
                var rarity = RollRarity(rules, rng, rarities);
                var pool = CardCatalog.All.Where(c => c.Rarity == rarity && !result.Contains(c.Id)).ToList();
                if (pool.Count == 0) continue;
                result.Add(pool[rng.Next(pool.Count)].Id);
            }

            return result;
        }

        public static CardRarity RollRarity(GameRules rules, Random rng, IReadOnlyList<CardRarity> rarities = null)
        {
            rarities ??= new[] { CardRarity.Common, CardRarity.Rare, CardRarity.Epic };
            int total = rarities.Sum(rules.WeightOf);
            if (total <= 0) return CardRarity.Common;
            int roll = rng.Next(total);
            foreach (var r in rarities)
            {
                roll -= rules.WeightOf(r);
                if (roll < 0) return r;
            }

            return rarities[rarities.Count - 1];
        }
    }

    /// <summary>
    /// Карты в матче: руки игроков, выбор перед кругом, розыгрыш перед ударом.
    ///  • перед каждым кругом каждому предлагается CardsOffered карт, он берёт одну (или пропускает);
    ///    если рука полна (HandSize) — новую карту можно взять только вместо старой;
    ///  • перед ударом бьющий играет баффы на себя, остальные — дебаффы на него; всё складывается;
    ///  • после удара сыгранные карты сгорают.
    /// </summary>
    public sealed class MatchCards
    {
        private readonly GameRules _rules;
        private readonly Dictionary<PlayerId, List<CardId>> _hands = new Dictionary<PlayerId, List<CardId>>();
        private readonly Dictionary<PlayerId, List<CardId>> _offers = new Dictionary<PlayerId, List<CardId>>();
        private readonly List<PlayedCard> _active = new List<PlayedCard>();

        public MatchCards(GameRules rules, IEnumerable<PlayerId> players)
        {
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            foreach (var p in players) _hands[p] = new List<CardId>();
        }

        public IReadOnlyList<CardId> Hand(PlayerId player) => _hands.TryGetValue(player, out var h) ? h : (IReadOnlyList<CardId>)Array.Empty<CardId>();
        public bool HandFull(PlayerId player) => Hand(player).Count >= _rules.HandSize;
        public IReadOnlyList<PlayedCard> Active => _active;

        // ------------------------------------------------------------------ выбор перед кругом

        public bool DraftInProgress => _offers.Count > 0;

        /// <summary>Чьи предложения ещё ждут выбора.</summary>
        public IEnumerable<PlayerId> PendingDraft => _offers.Keys;

        public IReadOnlyList<CardId> Offer(PlayerId player) => _offers.TryGetValue(player, out var o) ? o : (IReadOnlyList<CardId>)Array.Empty<CardId>();

        public void StartDraft(Random rng)
        {
            _offers.Clear();
            foreach (var p in _hands.Keys) _offers[p] = CardDraft.Offer(_rules, rng, _rules.CardsOffered);
        }

        /// <summary>Взять карту offerIndex. Если рука полна — replaceIndex: какую карту из руки отдать.</summary>
        public bool Pick(PlayerId player, int offerIndex, int replaceIndex = -1)
        {
            if (!_offers.TryGetValue(player, out var offer) || offerIndex < 0 || offerIndex >= offer.Count) return false;
            var hand = _hands[player];
            if (hand.Count >= _rules.HandSize)
            {
                if (replaceIndex < 0 || replaceIndex >= hand.Count) return false;
                hand.RemoveAt(replaceIndex);
            }

            hand.Add(offer[offerIndex]);
            _offers.Remove(player);
            return true;
        }

        /// <summary>Ничего не брать в этом круге.</summary>
        public bool SkipDraft(PlayerId player) => _offers.Remove(player);

        // ------------------------------------------------------------------ розыгрыш перед ударом

        /// <summary>Может ли игрок сыграть карту на удар shooter: бафф — только сам бьющий, дебафф — только соперник.</summary>
        public bool CanPlay(PlayerId player, CardId card, PlayerId shooter)
        {
            if (!_hands.TryGetValue(player, out var hand) || !hand.Contains(card)) return false;
            var kind = CardCatalog.Get(card).Kind;
            return kind == CardKind.Buff ? player == shooter : player != shooter;
        }

        /// <summary>Есть ли у игрока хоть одна карта, которую можно сыграть на этот удар.</summary>
        public bool HasPlayable(PlayerId player, PlayerId shooter) => Hand(player).Any(c => CanPlay(player, c, shooter));

        public bool Play(PlayerId player, CardId card, PlayerId shooter)
        {
            if (!CanPlay(player, card, shooter)) return false;
            _hands[player].Remove(card);
            _active.Add(new PlayedCard(card, player));
            return true;
        }

        public ShotModifiers Modifiers => ShotModifiers.From(_active);

        /// <summary>Удар сыгран — карты сгорают.</summary>
        public void ClearActive() => _active.Clear();

        /// <summary>Положить карту в руку напрямую (тесты, отладка).</summary>
        public void Give(PlayerId player, CardId card)
        {
            if (_hands.TryGetValue(player, out var hand) && hand.Count < _rules.HandSize) hand.Add(card);
        }
    }
}
