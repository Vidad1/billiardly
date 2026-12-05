using System;
using System.Collections.Generic;
using System.Linq;

namespace PocketHex.Core
{
    // Terms:
    //  • shot — one cue strike;
    //  • turn — a series of shots by one player until they miss (potted three in a row and missed — that's one turn);
    //  • round — one turn of each player.

    /// <summary>All game cards. The card number goes over the network and into saves, so numbers are never reused.</summary>
    public enum CardId
    {
        // buffs — played by the shooter on themselves
        LongSight = 0,
        ExtraTime = 2,
        MagnetPockets = 3,
        SafetyNet = 4,
        DoublePoints = 5,
        Trajectory = 6,
        BigPockets = 7,
        SteadyHands = 8,
        BallInHand = 9,
        Steal = 10,

        // debuffs — played by the opponents on the shooter
        BlindAim = 100,
        WeakArm = 101,
        ShakyHands = 102,
        HurryUp = 103,
        SkipTurn = 105,
        BrickWall = 106,
        Fog = 107,
        MouseInverse = 108,
        TinyPockets = 109,
        BadAngle = 110,
    }

    public enum CardKind
    {
        Buff,   // green: on yourself, at the start of your turn
        Debuff, // red: on the shooter
    }

    /// <summary>Card definition. Its texts are kept in English and shown in the player's language (Loc).</summary>
    public sealed class CardDefinition
    {
        /// <summary>"Whole game" duration.</summary>
        public const int WholeGame = -1;

        public readonly CardId Id;

        /// <summary>The name in English (the key of its translation; logs and tools).</summary>
        public readonly string EnglishName;

        /// <summary>The name in the player's language.</summary>
        public string Name => Loc.T(EnglishName);

        /// <summary>What the card does, in the player's language, with its numbers.</summary>
        public string Description => CardCatalog.Describe(Id, Value);

        public readonly CardKind Kind;

        /// <summary>How many of the target's turns it lasts: 1, 2…; WholeGame — until the end of the game; 0 — triggers at once.</summary>
        public readonly int Turns;

        /// <summary>Lasts only one shot (not the whole turn).</summary>
        public readonly bool OneShot;

        /// <summary>How many times a player can get this card per game (0 — unlimited). After that it isn't offered.</summary>
        public readonly int MaxPerGame;

        /// <summary>The effect stacks if the card is played again (others can't be played while the first is active).</summary>
        public readonly bool Stacks;

        /// <summary>Effect strength (its meaning depends on the card, see CardTuning.Value). 0 — the card has no number.</summary>
        public readonly float Value;

        /// <summary>Draft weight: 1 — normal frequency, 0.5 — offered half as often, 0 — never offered.</summary>
        public readonly float DraftWeight;

        /// <summary>The card is in the draft (a disabled one isn't offered, but one already taken can be played).</summary>
        public readonly bool Enabled;

        public CardDefinition(CardId id, string name, CardKind kind, int turns,
            bool oneShot = false, int maxPerGame = 0, bool stacks = false, float value = 0f, float draftWeight = 1f, bool enabled = true)
        {
            Id = id;
            EnglishName = name;
            Kind = kind;
            Turns = turns;
            OneShot = oneShot;
            MaxPerGame = maxPerGame;
            Stacks = stacks;
            Value = value;
            DraftWeight = draftWeight;
            Enabled = enabled;
        }

        public string DurationText => OneShot ? Loc.T("1 SHOT") : Turns switch
        {
            WholeGame => Loc.T("WHOLE GAME"),
            0 => Loc.T("INSTANT"),
            _ => $"{Turns} {Loc.Upper(Loc.Plural(Turns, "turn", "turns"))}", // 1 TURN, 2 TURNS (1 ХОД, 2 ХОДА, 5 ХОДОВ)
        };

        public override string ToString() => $"{EnglishName} ({Kind}, {Turns})";
    }

    /// <summary>
    /// Tunable numbers of one card (balance). Defaults are in CardCatalog.Defaults;
    /// in the game they are replaced by the asset Resources/Balance/CardBalance (Inspector) or by Developer mode.
    /// </summary>
    [Serializable]
    public sealed class CardTuning
    {
        public CardId card;
        [UnityEngine.Tooltip("Card strength 1–10 (the agreed balance). Reference only: the draft weight is usually 1.5 − 0.125·rating.")]
        [UnityEngine.Range(1, 10)] public int rating = 5;
        [UnityEngine.Tooltip("Offered in drafts. A disabled card is never offered (one already taken can still be played).")]
        public bool enabled = true;
        [UnityEngine.Tooltip("Draft frequency: 1 — normal, 0.5 — half as often, 2 — twice as often. Default = 1.5 − 0.125 × rating.")]
        [UnityEngine.Min(0f)] public float draftWeight = 1f;
        [UnityEngine.Tooltip("How many of the target's turns it lasts. −1 — whole game, 0 — instant (Skip Turn).")]
        [UnityEngine.Min(-1)] public int turns = 1;
        [UnityEngine.Tooltip("Lasts only one shot, not the whole turn.")]
        public bool oneShot;
        [UnityEngine.Tooltip("How many times a player can get this card per game. 0 — no limit.")]
        [UnityEngine.Min(0)] public int maxPerGame;
        [UnityEngine.Tooltip("Playing it again stacks (×2). Otherwise a second one can't be played while the first is active.")]
        public bool stacks;
        [UnityEngine.Tooltip("Effect strength. Long Sight — how many times longer the line is; Extra Time / Hurry Up — seconds; " +
                             "Weak Arm — fraction of shot power (0.5 = 50% weaker); Shaky Hands — wobble size, degrees; " +
                             "Double Points — score multiplier; Magnet Pockets — pocket pull, m/s²; Big / Tiny Pockets — pocket size change (0.3 = 30%). Unused by the others.")]
        public float value;

        public CardTuning Clone() => (CardTuning)MemberwiseClone();
    }

    /// <summary>The card set: 10 buffs and 10 debuffs. Numbers come from CardTuning (Defaults by default).</summary>
    public static class CardCatalog
    {
        /// <summary>Default balance (if there is no asset — e.g. in tests).</summary>
        public static IReadOnlyList<CardTuning> Defaults => new[]
        {
            // rating X/10 from the user's tier list (2026-12-03, Card Tier List); the draft weight follows it: weight = 1.5 − 0.125·rating
            T(CardId.LongSight, 5, turns: CardDefinition.WholeGame, maxPerGame: 2, stacks: true, value: 2f), // also cancels Blind Aim
            T(CardId.ExtraTime, 5, turns: CardDefinition.WholeGame, maxPerGame: 2, stacks: true, value: 5f),
            T(CardId.MagnetPockets, 9, turns: 1, oneShot: true, value: 4f),
            T(CardId.SafetyNet, 8, turns: CardDefinition.WholeGame, maxPerGame: 1),
            T(CardId.DoublePoints, 9, turns: 1, oneShot: true, value: 2f),
            T(CardId.BlindAim, 6, turns: 1),
            T(CardId.WeakArm, 6, turns: 1, value: 0.5f),
            T(CardId.ShakyHands, 7, turns: 1, value: 2.5f),
            T(CardId.HurryUp, 6, turns: CardDefinition.WholeGame, maxPerGame: 2, stacks: true, value: 3f),
            T(CardId.SkipTurn, 9, turns: 0),
            T(CardId.BrickWall, 5, turns: 1),
            T(CardId.Trajectory, 8, turns: 1, oneShot: true),
            T(CardId.BigPockets, 7, turns: 1, oneShot: true, value: 0.3f),
            T(CardId.SteadyHands, 6, turns: 1),                 // removes Weak Arm, Blind Aim, Shaky Hands and Mouse Inverse for the turn
            T(CardId.BallInHand, 8, turns: 1, oneShot: true),
            T(CardId.Steal, 7, turns: 0),
            T(CardId.Fog, 7, turns: 1),
            T(CardId.MouseInverse, 5, turns: 1),
            T(CardId.TinyPockets, 8, turns: 1, value: 0.2f),
            T(CardId.BadAngle, 7, turns: 1),                    // every debuff lasts the whole turn (none is one shot)
        };

        /// <summary>Draft weight from a 1–10 rating: the stronger the card, the rarer it is (3 → 1.125, 5 → 0.875, 8 → 0.5).</summary>
        public static float WeightForRating(int rating) => Math.Max(0.1f, 1.5f - 0.125f * rating);

        private static CardTuning T(CardId card, int rating, int turns, bool oneShot = false, int maxPerGame = 0, bool stacks = false, float value = 0f) =>
            new CardTuning { card = card, rating = rating, draftWeight = WeightForRating(rating), turns = turns, oneShot = oneShot, maxPerGame = maxPerGame, stacks = stacks, value = value };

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
        /// Apply a balance. Cards missing from the list (or null) take the default values.
        /// Online everyone must have the same balance — otherwise matches diverge.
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
            var (name, kind) = t.card switch
            {
                CardId.LongSight => ("Long Sight", CardKind.Buff),
                CardId.ExtraTime => ("Extra Time", CardKind.Buff),
                CardId.MagnetPockets => ("Magnet Pockets", CardKind.Buff),
                CardId.SafetyNet => ("Safety Net", CardKind.Buff),
                CardId.DoublePoints => ("Double Points", CardKind.Buff),
                CardId.BlindAim => ("Blind Aim", CardKind.Debuff),
                CardId.WeakArm => ("Weak Arm", CardKind.Debuff),
                CardId.ShakyHands => ("Shaky Hands", CardKind.Debuff),
                CardId.HurryUp => ("Hurry Up", CardKind.Debuff),
                CardId.SkipTurn => ("Skip Turn", CardKind.Debuff),
                CardId.BrickWall => ("Brick Wall", CardKind.Debuff),
                CardId.Trajectory => ("Trajectory", CardKind.Buff),
                CardId.BigPockets => ("Big Pockets", CardKind.Buff),
                CardId.SteadyHands => ("Steady Hands", CardKind.Buff),
                CardId.BallInHand => ("Ball in Hand", CardKind.Buff),
                CardId.Steal => ("Steal", CardKind.Buff),
                CardId.Fog => ("Fog", CardKind.Debuff),
                CardId.MouseInverse => ("Mouse Inverse", CardKind.Debuff),
                CardId.TinyPockets => ("Tiny Pockets", CardKind.Debuff),
                CardId.BadAngle => ("Bad Angle", CardKind.Debuff),
                _ => (t.card.ToString(), CardKind.Buff),
            };
            return new CardDefinition(t.card, name, kind, t.turns, t.oneShot, t.maxPerGame, t.stacks, t.value, t.draftWeight, t.enabled);
        }

        /// <summary>What a card does, in the player's language, with its number (v — CardTuning.value).</summary>
        public static string Describe(CardId card, float v) => card switch
        {
            CardId.LongSight => Loc.F("Your aim line is {0} as long.", Times(v)),
            CardId.ExtraTime => Loc.F("+{0:0.#} seconds for every shot.", v),
            CardId.MagnetPockets => Loc.T("Pockets pull in nearby balls. Not on the break."),
            CardId.SafetyNet => Loc.T("No penalty when the cue ball drops."),
            CardId.DoublePoints => Math.Abs(v - 2f) < 0.01f ? Loc.T("Balls you pot are worth double.") : Loc.F("Balls you pot are worth x{0:0.#}.", v),
            CardId.BlindAim => Loc.T("The shooter has no aim line."),
            CardId.WeakArm => Loc.F("Shooter's shots are {0:0}% weaker.", Math.Round((1f - v) * 100f)),
            CardId.ShakyHands => Loc.T("Shooter's aim wobbles."),
            CardId.HurryUp => Loc.F("Shooter gets {0:0.#} seconds less per shot.", v),
            CardId.SkipTurn => Loc.T("The shooter skips this turn."),
            CardId.BrickWall => Loc.T("Block one pocket with a wall."),
            CardId.Trajectory => Loc.T("Your aim line also shows where the object ball goes."),
            CardId.BigPockets => Loc.F("All pockets grow {0:0}% wider.", Math.Round(v * 100f)),
            CardId.SteadyHands => Loc.T("Cancels Weak Arm, Blind Aim, Shaky Hands and Mouse Inverse this turn."),
            CardId.BallInHand => Loc.T("Place the cue ball anywhere on the table."),
            CardId.Steal => Loc.T("Take a random card from an opponent. You may still play a card."),
            CardId.Fog => Loc.T("Thick fog over the table. From above it's even thicker."),
            CardId.MouseInverse => Loc.T("The mouse turns the cue the other way."),
            CardId.TinyPockets => Loc.F("All pockets get {0:0}% narrower.", Math.Round(v * 100f)),
            CardId.BadAngle => Loc.T("The shooter can't walk off their side of the table."),
            _ => "",
        };

        private static string Times(float v) => Math.Abs(v - 2f) < 0.01f ? Loc.T("twice") : Math.Abs(v - 3f) < 0.01f ? Loc.T("three times") : Loc.F("{0:0.#}x", v);
    }

    /// <summary>An active card effect: on whom, who played it, how many of the target's turns are left.</summary>
    public sealed class CardEffect
    {
        public CardId Card;
        public PlayerId Target;
        public PlayerId By;

        /// <summary>Target's turns left (CardDefinition.WholeGame — until the end of the game).</summary>
        public int TurnsLeft;

        /// <summary>For Brick Wall — the pocket number.</summary>
        public int Pocket = -1;

        public CardDefinition Definition => CardCatalog.Get(Card);
        public bool Permanent => TurnsLeft == CardDefinition.WholeGame;
    }

    /// <summary>
    /// Sum of all effects on a player's turn. They stack: multipliers multiply, bonuses add up.
    /// </summary>
    public sealed class ShotModifiers
    {
        public float PowerScale = 1f;

        /// <summary>Aim line length; 0 — no line (Blind Aim).</summary>
        public float AimLineScale = 1f;

        public float AimWobbleDegrees;
        public float TimeBonusSeconds;
        public int PointsMultiplier = 1;
        public bool FoulShield;
        public bool MagnetPockets;

        /// <summary>Pockets blocked by a wall (bits 0..5).</summary>
        public int WallMask;

        /// <summary>Pocket pull, m/s² (Magnet Pockets; 0 — none).</summary>
        public float MagnetPull;

        /// <summary>Pocket width multiplier: Big Pockets above 1, Tiny Pockets below 1.</summary>
        public float PocketScale = 1f;

        /// <summary>The aim line also shows the object ball's path (Trajectory).</summary>
        public bool Trajectory;

        /// <summary>The shooter places the cue ball before the shot (Ball in Hand).</summary>
        public bool BallInHand;

        /// <summary>Fog over the table (Fog).</summary>
        public bool Fog;

        /// <summary>The mouse and the aim keys turn the cue the other way (Mouse Inverse).</summary>
        public bool InvertAim;

        /// <summary>Bad Angle: the only table side (0..3, see SeatLayout.SideOf) the shooter may shoot from; −1 — any.</summary>
        public int AllowedSide = -1;

        public static readonly ShotModifiers None = new ShotModifiers();

        // Effect strength comes from the card balance (CardTuning.value), see CardCatalog.
        public static float LongSightScale => CardCatalog.Get(CardId.LongSight).Value;
        public static float ExtraTimeSeconds => CardCatalog.Get(CardId.ExtraTime).Value;
        public static float WeakArmScale => CardCatalog.Get(CardId.WeakArm).Value;
        public const float MinPowerScale = 0.1f;
        public static float ShakyDegrees => CardCatalog.Get(CardId.ShakyHands).Value;
        public static float HurryUpSeconds => CardCatalog.Get(CardId.HurryUp).Value;

        public static ShotModifiers From(IEnumerable<CardEffect> effects)
        {
            var m = new ShotModifiers();
            bool blind = false, longSight = false;
            if (effects == null) return m;
            var list = effects as ICollection<CardEffect> ?? effects.ToList();
            bool steady = list.Any(e => e.Card == CardId.SteadyHands); // Steady Hands cancels these four
            bool big = false, tiny = false;
            foreach (var e in list)
            {
                if (steady && Steadied(e.Card)) continue;
                switch (e.Card)
                {
                    case CardId.LongSight: m.AimLineScale *= LongSightScale; longSight = true; break;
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
                    case CardId.Trajectory: m.Trajectory = true; break;
                    case CardId.BigPockets: big = true; break;
                    case CardId.TinyPockets: tiny = true; break;
                    case CardId.BallInHand: m.BallInHand = true; break;
                    case CardId.Fog: m.Fog = true; break;
                    case CardId.MouseInverse: m.InvertAim = true; break;
                    case CardId.BadAngle when e.Pocket >= 0: m.AllowedSide = e.Pocket; break;
                }
            }

            if (blind && !longSight) m.AimLineScale = 0f; // Long Sight cancels Blind Aim
            // Big and Tiny Pockets together cancel out: the pockets stay their normal size
            if (big && !tiny) m.PocketScale *= 1f + CardCatalog.Get(CardId.BigPockets).Value;
            if (tiny && !big) m.PocketScale *= Math.Max(0.5f, 1f - CardCatalog.Get(CardId.TinyPockets).Value);
            m.PowerScale = Math.Max(MinPowerScale, m.PowerScale);
            return m;
        }

        /// <summary>Debuffs that Steady Hands removes and blocks.</summary>
        public static bool Steadied(CardId card) =>
            card == CardId.WeakArm || card == CardId.BlindAim || card == CardId.ShakyHands || card == CardId.MouseInverse;
    }

    /// <summary>
    /// Random cards to choose from: buffs and debuffs equally (when choosing 1 of 2 — one buff and one debuff),
    /// no repeats, in random order.
    /// </summary>
    /// <summary>Draft variety: a card that was just offered to a player comes up less often for them for a while.</summary>
    [Serializable]
    public sealed class DraftVariety
    {
        [UnityEngine.Tooltip("Weight multiplier for a card right after it was offered to the player (0.35 — about three times rarer next time; 1 — no effect).")]
        [UnityEngine.Range(0f, 1f)] public float repeatPenalty = 0.35f;
        [UnityEngine.Tooltip("How fast a penalized card recovers: its multiplier is multiplied by this on every new offer, up to 1.")]
        [UnityEngine.Min(1f)] public float recovery = 1.6f;
        [UnityEngine.Tooltip("Weight multiplier for a card the player already holds (0.2 — five times rarer to get a second copy; 1 — no effect).")]
        [UnityEngine.Range(0f, 1f)] public float inHandPenalty = 0.2f;

        public DraftVariety Clone() => (DraftVariety)MemberwiseClone();
    }

    public static class CardDraft
    {
        private static DraftVariety _variety = new DraftVariety();

        /// <summary>Current draft variety settings (from the CardBalance asset; defaults without it).</summary>
        public static DraftVariety Variety => _variety;

        public static void Configure(DraftVariety variety) => _variety = variety?.Clone() ?? new DraftVariety();

        /// <param name="allowed">Which cards can still be offered to this player (per-game limit); null — all.</param>
        /// <param name="weightScale">Extra per-card weight multiplier (draft variety); null — 1 for every card.</param>
        public static List<CardId> Offer(Random rng, int count, Func<CardId, bool> allowed = null, Func<CardId, float> weightScale = null)
        {
            // cards disabled in the balance or with zero weight are never offered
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
                int k = WeightedIndex(rng, pool, weightScale);
                result.Add(pool[k]);
                pool.RemoveAt(k);
            }

            // on-screen order is random
            for (int i = result.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (result[i], result[j]) = (result[j], result[i]);
            }

            return result;
        }

        /// <summary>A random index weighted by the card's DraftWeight: weight 0.4 is offered 2.5 times less often than weight 1.</summary>
        private static int WeightedIndex(Random rng, IReadOnlyList<CardId> pool, Func<CardId, float> weightScale)
        {
            double W(CardId id) => CardCatalog.Get(id).DraftWeight * (weightScale != null ? Math.Max(0.01f, weightScale(id)) : 1f);
            double total = 0;
            foreach (var id in pool) total += W(id);
            double roll = rng.NextDouble() * total;
            for (int i = 0; i < pool.Count; i++)
            {
                roll -= W(pool[i]);
                if (roll < 0) return i;
            }
            return pool.Count - 1;
        }
    }

    /// <summary>
    /// Cards in a match.
    ///  • Draft — before the game and then every DraftEveryRounds rounds: for each empty slot the player
    ///    picks 1 of CardsOffered random cards (can't skip). A player who spent no cards skips the draft.
    ///  • At the start of a turn the shooter plays a buff on themselves, the opponents a debuff on them (each — at most one card).
    ///  • An effect lasts TurnsLeft of the target's turns (or the whole game) and stacks with others. Identical cards
    ///    stack only for Extra Time, Hurry Up and Long Sight; for the rest the second can't be played while the first is active.
    ///  • Some cards a player can get only a limited number of times per game (MaxPerGame) — after that they aren't offered.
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

        /// <summary>Draft in this round: the first one and then every DraftEveryRounds (1, 3, 5… for 2).</summary>
        public bool IsDraftRound(int round) => round == 1 || (round - 1) % _rules.DraftEveryRounds == 0;

        // ------------------------------------------------------------------ draft

        public bool DraftInProgress => _offers.Count > 0;

        /// <summary>Whose picks aren't finished yet (in turn order).</summary>
        public IEnumerable<PlayerId> PendingDraft => _order.Where(_offers.ContainsKey);

        public IReadOnlyList<CardId> Offer(PlayerId player) => _offers.TryGetValue(player, out var o) ? o : (IReadOnlyList<CardId>)Array.Empty<CardId>();

        /// <summary>How many more cards the player picks in this draft (including the current one).</summary>
        public int PicksLeft(PlayerId player) => _picksLeft.TryGetValue(player, out var n) ? n : 0;

        /// <summary>How many picks the player had in total in this draft.</summary>
        public int PicksTotal(PlayerId player) => _picksTotal.TryGetValue(player, out var n) ? n : 0;

        private readonly Dictionary<PlayerId, int> _picksTotal = new Dictionary<PlayerId, int>();

        // how many times the player has already received a card (for the per-game limit)
        private readonly Dictionary<(PlayerId, CardId), int> _received = new Dictionary<(PlayerId, CardId), int>();

        public int TimesReceived(PlayerId player, CardId card) => _received.TryGetValue((player, card), out var n) ? n : 0;

        /// <summary>Can the card still be offered to the player: for limited cards — until received MaxPerGame times.</summary>
        public bool CanReceive(PlayerId player, CardId card)
        {
            int max = CardCatalog.Get(card).MaxPerGame;
            return max <= 0 || TimesReceived(player, card) < max;
        }

        // draft variety: per-player weight multipliers of recently offered cards (1 — normal)
        private readonly Dictionary<(PlayerId, CardId), float> _variety = new Dictionary<(PlayerId, CardId), float>();

        /// <summary>The tutorial: hand-picked offers for a player (null from it — a normal random offer).</summary>
        public Func<PlayerId, List<CardId>> ScriptedOffer { get; set; }

        /// <summary>The players' scores (set by the game): used to help whoever is far behind.</summary>
        public Func<PlayerId, int> ScoreOf { get; set; }

        /// <summary>Behind the leader by more than this many points — Double Points comes up more often.</summary>
        public const int CatchUpGap = 4;

        public const float CatchUpBonus = 1.2f; // +20 % to Double Points' draft weight

        /// <summary>×1.2 for Double Points when the player trails the best score by more than 4 points, otherwise ×1.</summary>
        public float CatchUpScale(PlayerId player)
        {
            if (ScoreOf == null) return 1f;
            int best = _order.Max(p => ScoreOf(p));
            return best - ScoreOf(player) > CatchUpGap ? CatchUpBonus : 1f;
        }

        /// <summary>The player's current draft weight multiplier for a card (below 1 — it was offered recently).</summary>
        public float VarietyScale(PlayerId player, CardId card) => _variety.TryGetValue((player, card), out var v) ? v : 1f;

        /// <param name="newDeal">The first offer of a draft: older penalties recover only here, so within one deal a card
        /// already offered stays rare (a repeat in the next pick of the same deal was common when it recovered every offer).</param>
        private List<CardId> NewOffer(PlayerId player, Random rng, bool newDeal)
        {
            var v = CardDraft.Variety;
            if (newDeal)
                foreach (var key in _variety.Keys.Where(k => k.Item1.Equals(player)).ToList())
                    _variety[key] = Math.Min(1f, _variety[key] * v.recovery);
            float trailing = CatchUpScale(player);
            var hand = _hands[player];
            var offer = ScriptedOffer?.Invoke(player) ?? CardDraft.Offer(rng, _rules.CardsOffered, c => CanReceive(player, c),
                c => VarietyScale(player, c) * (c == CardId.DoublePoints ? trailing : 1f) * (hand.Contains(c) ? v.inHandPenalty : 1f));
            // the cards just offered get a fresh penalty
            foreach (var c in offer) _variety[(player, c)] = VarietyScale(player, c) * v.repeatPenalty;
            return offer;
        }

        /// <summary>
        /// Start a draft: everyone gets a pick per empty slot. A player who spent no cards (full hand) skips.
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
                _offers[p] = NewOffer(p, rng, true);
            }
        }

        /// <summary>Take card offerIndex from the current offer; if slots remain — a new offer at once.</summary>
        public bool Pick(PlayerId player, int offerIndex)
        {
            if (!_offers.TryGetValue(player, out var offer) || offerIndex < 0 || offerIndex >= offer.Count) return false;
            var card = offer[offerIndex];
            _hands[player].Add(card);
            _received[(player, card)] = TimesReceived(player, card) + 1;
            int left = --_picksLeft[player];
            if (left > 0 && !HandFull(player)) _offers[player] = NewOffer(player, _rng ?? new Random(), false);
            else
            {
                _offers.Remove(player);
                _picksLeft.Remove(player);
            }

            return true;
        }

        // ------------------------------------------------------------------ playing

        /// <summary>This is the break (the first shot of the match): Magnet Pockets can't be played on it — the rack scatters toward the pockets anyway.</summary>
        public bool BreakShot { get; set; }

        /// <summary>Can the player play a card on shooter's turn: a buff — on themselves (or a teammate), a debuff — only on an opponent.</summary>
        /// <summary>
        /// Which kind of card the open window takes now (null — any): first the opponents play debuffs,
        /// then the shooter (and teammates) answer with buffs.
        /// </summary>
        public CardKind? WindowKind { get; set; }

        public bool CanPlay(PlayerId player, CardId card, PlayerId shooter)
        {
            if (_playedThisTurn.Contains(player)) return false; // at most one card per turn
            if (WindowKind.HasValue && CardCatalog.Get(card).Kind != WindowKind.Value) return false;
            if (card == CardId.MagnetPockets && BreakShot) return false;
            if (!_hands.TryGetValue(player, out var hand) || !hand.Contains(card)) return false;
            var kind = CardCatalog.Get(card).Kind;
            // a buff — on yourself, or (team mode) on a teammate who is shooting; a debuff — only on an opponent
            if (kind == CardKind.Buff ? player != shooter && !IsTeammate(player, shooter) : player == shooter) return false;
            if (kind == CardKind.Debuff && IsTeammate(player, shooter)) return false; // no debuffs on your own team
            if (ShotModifiers.Steadied(card) && _effects.Any(e => e.Target == shooter && e.Card == CardId.SteadyHands)) return false;
            if (card == CardId.Steal && (!StealVictims(player).Any() || _stoleThisTurn.Contains(player))) return false; // one Steal per turn
            // Only Extra Time, Hurry Up and Long Sight stack. Other identical effects don't:
            // a second x2, a second Weak Arm etc. can't be played while the first is active.
            return CardCatalog.Get(card).Stacks || !_effects.Any(e => e.Target == shooter && e.Card == card);
        }

        public bool HasPlayable(PlayerId player, PlayerId shooter) => Hand(player).Any(c => CanPlay(player, c, shooter));

        private readonly HashSet<PlayerId> _playedThisTurn = new HashSet<PlayerId>();

        /// <summary>Start of a turn: everyone may play one card again.</summary>
        public void StartTurn()
        {
            _playedThisTurn.Clear();
            _stoleThisTurn.Clear();
        }

        private readonly HashSet<PlayerId> _stoleThisTurn = new HashSet<PlayerId>();

        /// <summary>
        /// Another shot in the same turn (the shooter potted a ball): the shooter's side may play one more buff before it.
        /// Debuffs stay once per turn (the window that opens after a pot takes buffs only). One-shot buffs are gone after
        /// the shot they were played for, so they never stack this way; a per-turn effect can't be played twice anyway.
        /// </summary>
        public void StartShot(PlayerId shooter)
        {
            _playedThisTurn.Remove(shooter);
            foreach (var p in _order)
                if (IsTeammate(p, shooter)) _playedThisTurn.Remove(p);
        }

        /// <summary>The player already played a card this turn (more than one per turn isn't allowed).</summary>
        public bool PlayedThisTurn(PlayerId player) => _playedThisTurn.Contains(player);

        /// <summary>Play a card on shooter's turn. pocket — the pocket for Brick Wall (0..5), the table side for Bad Angle (0..3).</summary>
        public bool Play(PlayerId player, CardId card, PlayerId shooter, int pocket = -1)
        {
            if (!CanPlay(player, card, shooter)) return false;
            if (card == CardId.BrickWall && (pocket < 0 || pocket > 5)) return false;
            if (card == CardId.BadAngle && (pocket < 0 || pocket > 3)) return false;
            _hands[player].Remove(card);
            // Steal doesn't use up the turn's card: after stealing the player may still play one (the stolen one too)
            if (card != CardId.Steal) _playedThisTurn.Add(player);
            else _stoleThisTurn.Add(player);

            var def = CardCatalog.Get(card);
            _plays++;
            if (card == CardId.Steal)
            {
                // the same "random" on every copy of the game: the seed and the play counter are shared
                var rng = new Random(unchecked(StealSeed * 7919 + _plays * 104729));
                var victims = StealVictims(player).ToList();
                var victim = victims[rng.Next(victims.Count)];
                var victimHand = _hands[victim];
                var loot = victimHand.Where(c => Stealable(player, c)).ToList();
                var stolen = loot[rng.Next(loot.Count)];
                victimHand.Remove(stolen);
                _hands[player].Add(stolen);
                _received[(player, stolen)] = TimesReceived(player, stolen) + 1; // counts toward the card's per-game limit
                LastStolen = stolen;
                _lastPlayed = new CardEffect { Card = card, Target = victim, By = player, TurnsLeft = 0 };
                return true;
            }

            if (card == CardId.SteadyHands)
                _effects.RemoveAll(e => e.Target == shooter && ShotModifiers.Steadied(e.Card));

            if (card == CardId.SkipTurn)
            {
                _skipPending.Add(shooter);
                _lastPlayed = new CardEffect { Card = card, Target = shooter, By = player, TurnsLeft = 0 };
                return true;
            }

            _lastPlayed = new CardEffect { Card = card, Target = shooter, By = player, TurnsLeft = def.Turns, Pocket = pocket };
            // Hurry Up on someone with Extra Time (or the other way round) cancels one of those instead of adding a second icon
            var opposite = card == CardId.HurryUp ? CardId.ExtraTime : card == CardId.ExtraTime ? CardId.HurryUp : (CardId?)null;
            int cancel = opposite.HasValue ? _effects.FindIndex(e => e.Target == shooter && e.Card == opposite.Value) : -1;
            if (cancel >= 0) _effects.RemoveAt(cancel);
            else _effects.Add(_lastPlayed);
            return true;
        }

        private CardEffect _lastPlayed;
        private int _plays;

        /// <summary>Shared seed for Steal (the draft seed: online it's the same everywhere).</summary>
        public int StealSeed { get; set; }

        /// <summary>The card the last Steal took.</summary>
        public CardId LastStolen { get; private set; }

        /// <summary>Opponents (not teammates) who hold a card the thief could still use.</summary>
        public IEnumerable<PlayerId> StealVictims(PlayerId thief) =>
            _order.Where(p => !p.Equals(thief) && !IsTeammate(thief, p) && _hands[p].Any(c => Stealable(thief, c)));

        /// <summary>
        /// Would the card be of any use to the thief (never another Steal): limited cards (Safety Net ×1, Extra Time ×2…) only while the thief
        /// is under the per-game limit, and a lasting non-stacking effect (Safety Net) not while it is already on the thief.
        /// </summary>
        public bool Stealable(PlayerId thief, CardId card)
        {
            if (card == CardId.Steal) return false; // a Steal can't be stolen (no chains of thefts)
            if (!CanReceive(thief, card)) return false;
            var def = CardCatalog.Get(card);
            return def.Stacks || !_effects.Any(e => e.Target == thief && e.Card == card && e.Permanent);
        }

        /// <summary>Team of each player in team mode (null — everyone for themselves).</summary>
        public Func<PlayerId, int> TeamOf { get; set; }

        public bool IsTeammate(PlayerId a, PlayerId b) => TeamOf != null && !a.Equals(b) && TeamOf(a) == TeamOf(b);

        /// <summary>The last card played (for messages).</summary>
        public CardEffect LastPlayed => _lastPlayed;

        /// <summary>Must the player skip the turn (Skip Turn was played). Reset by calling EndTurn.</summary>
        public bool SkipPending(PlayerId player) => _skipPending.Contains(player);

        /// <summary>Put an effect on a player directly (debug and tests — the game plays cards with <see cref="Play"/>).</summary>
        public void AddEffect(CardEffect effect) => _effects.Add(effect);

        /// <summary>Effects active on the player's turn.</summary>
        public IEnumerable<CardEffect> EffectsOn(PlayerId player) => _effects.Where(e => e.Target == player);

        public ShotModifiers ModifiersFor(PlayerId player) => ShotModifiers.From(EffectsOn(player));

        /// <summary>The player's shot was played: "one shot" effects (Magnet Pockets, Double Points) are removed.</summary>
        public void EndShot(PlayerId player) => _effects.RemoveAll(e => e.Target == player && e.Definition.OneShot);

        /// <summary>The player's turn ended: their temporary effects lose a turn, expired ones are removed.</summary>
        public void EndTurn(PlayerId player)
        {
            _skipPending.Remove(player);
            foreach (var e in _effects.Where(e => e.Target == player && !e.Permanent)) e.TurnsLeft--;
            _effects.RemoveAll(e => e.Target == player && !e.Permanent && e.TurnsLeft <= 0);
        }

        /// <summary>Put a card straight into the hand (tests, debugging).</summary>
        public void Give(PlayerId player, CardId card)
        {
            if (_hands.TryGetValue(player, out var hand) && hand.Count < _rules.HandSize) hand.Add(card);
        }
    }
}
