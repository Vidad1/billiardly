using System;
using System.Collections.Generic;
using System.Linq;

namespace PocketHex.Core
{
    /// <summary>What can be customized on the character and the cue.</summary>
    public enum CosmeticSlot
    {
        Skin,
        Shirt,
        Brows,
        Mustache,
        HairColor,
        Hat,
        Cue,
        HeadShape,
        BodyShape,
    }

    /// <summary>
    /// A cosmetic item. Color — color «#RRGGBB» (for colors), Model — the name of a character model part
    /// (Brows_2, Mustache_4, Hat_Crown…), Special — a special finish (gold, chrome, stripes, hawaii, tuxedo, neon).
    /// Shape — shape: for the head a scale (width, height, depth), for the body (width, arm thickness).
    /// Names are kept in English and shown in the player's language (Loc, by slot: "Shirt::Red"). Price 0 — free.
    /// </summary>
    public sealed class CosmeticItem
    {
        public readonly string Id;
        public readonly CosmeticSlot Slot;
        /// <summary>The name in English (the key of its translation).</summary>
        public readonly string EnglishName;

        /// <summary>The name in the player's language.</summary>
        public string Name => EnglishName.StartsWith("Tone ") ? Loc.F("Tone {0}", EnglishName.Substring(5)) : Loc.Ctx(Slot.ToString(), EnglishName);
        /// <summary>Catalog price (before the balance price multiplier).</summary>
        public readonly int BasePrice;

        /// <summary>Shop price: catalog price × price multiplier (economy balance).</summary>
        public int Price => BasePrice <= 0 ? 0 : Math.Max(1, (int)Math.Round(BasePrice * EconomyRules.PriceMultiplier));
        public readonly string Color;
        public readonly string Model;
        public readonly string Special;
        public readonly float[] Shape;

        public CosmeticItem(string id, CosmeticSlot slot, string name, int price = 0, string color = null, string model = null, string special = null,
            float[] shape = null)
        {
            Id = id;
            Slot = slot;
            EnglishName = name;
            BasePrice = price;
            Color = color;
            Model = model;
            Special = special;
            Shape = shape;
        }

        public bool Free => BasePrice <= 0;
        public override string ToString() => $"{Slot}: {EnglishName}{(Free ? "" : $" ${Price}")}";
    }

    /// <summary>All cosmetics: free and paid (special colors, mustaches, hats, cues).</summary>
    public static class CosmeticCatalog
    {
        public static readonly IReadOnlyList<CosmeticItem> All = Build();

        private static readonly Dictionary<string, CosmeticItem> ById = All.ToDictionary(i => i.Id);

        public static CosmeticItem Get(string id) => id != null && ById.TryGetValue(id, out var item) ? item : null;

        public static IReadOnlyList<CosmeticItem> BySlot(CosmeticSlot slot) => All.Where(i => i.Slot == slot).ToList();

        /// <summary>The default item in a slot (the first free one).</summary>
        public static CosmeticItem Default(CosmeticSlot slot) => All.First(i => i.Slot == slot && i.Free);

        private static List<CosmeticItem> Build()
        {
            var list = new List<CosmeticItem>();

            // skin: a big palette, plus unusual paid ones
            string[] skins =
            {
                "FBE3CF", "F6D2B5", "F2C29B", "EAB38A", "E0A47A", "D3966C", "C98B62", "B97A52",
                "A56A45", "8D5A3C", "774A30", "5E3A26", "4A2E1F", "F7D7C4", "E8C2A8", "D6AE8E",
            };
            for (int i = 0; i < skins.Length; i++) list.Add(new CosmeticItem($"skin_{i + 1}", CosmeticSlot.Skin, $"Tone {i + 1}", color: skins[i]));
            list.Add(new CosmeticItem("skin_alien", CosmeticSlot.Skin, "Alien Green", 800, "8FD96B"));
            list.Add(new CosmeticItem("skin_ocean", CosmeticSlot.Skin, "Ocean Blue", 800, "6FA8E8"));
            list.Add(new CosmeticItem("skin_zombie", CosmeticSlot.Skin, "Zombie", 1000, "9DB08A"));
            list.Add(new CosmeticItem("skin_gold", CosmeticSlot.Skin, "Solid Gold", 2500, "E8B830", special: "gold"));
            list.Add(new CosmeticItem("skin_chrome", CosmeticSlot.Skin, "Chrome", 3000, "D6DCE4", special: "chrome"));
            list.Add(new CosmeticItem("skin_purple", CosmeticSlot.Skin, "Midnight Purple", 800, "8A63C9"));
            list.Add(new CosmeticItem("skin_lava", CosmeticSlot.Skin, "Lava Red", 1200, "D9502E", special: "glow"));

            // shirt
            (string id, string name, string hex)[] shirts =
            {
                ("orange", "Orange", "E8743A"), ("blue", "Blue", "3E6FB8"), ("green", "Green", "3F8C5A"), ("yellow", "Yellow", "E3B23C"),
                ("red", "Red", "C9352B"), ("purple", "Purple", "6E3FA0"), ("teal", "Teal", "2F8A8A"), ("white", "White", "EFE9DE"),
                ("grey", "Grey", "7A7680"), ("black", "Black", "2A2630"),
            };
            foreach (var s in shirts) list.Add(new CosmeticItem($"shirt_{s.id}", CosmeticSlot.Shirt, s.name, color: s.hex));
            list.Add(new CosmeticItem("shirt_sailor", CosmeticSlot.Shirt, "Sailor Stripes", 900, "FFFFFF", special: "stripes"));
            list.Add(new CosmeticItem("shirt_hawaii", CosmeticSlot.Shirt, "Hawaiian", 1200, "FFFFFF", special: "hawaii"));
            list.Add(new CosmeticItem("shirt_tuxedo", CosmeticSlot.Shirt, "Tuxedo", 2000, "FFFFFF", special: "tuxedo"));
            list.Add(new CosmeticItem("shirt_plaid", CosmeticSlot.Shirt, "Lumberjack Plaid", 1100, "FFFFFF", special: "plaid"));
            list.Add(new CosmeticItem("shirt_camo", CosmeticSlot.Shirt, "Camo", 1300, "FFFFFF", special: "camo"));
            list.Add(new CosmeticItem("shirt_gold", CosmeticSlot.Shirt, "Gold Silk", 2500, "E8B830", special: "gold"));

            // brows
            list.Add(new CosmeticItem("brows_arched", CosmeticSlot.Brows, "Arched", model: "Brows_1"));
            list.Add(new CosmeticItem("brows_bushy", CosmeticSlot.Brows, "Bushy", model: "Brows_2"));
            list.Add(new CosmeticItem("brows_angry", CosmeticSlot.Brows, "Angry", model: "Brows_3"));

            // mustache
            list.Add(new CosmeticItem("mustache_none", CosmeticSlot.Mustache, "None"));
            list.Add(new CosmeticItem("mustache_classic", CosmeticSlot.Mustache, "Classic", model: "Mustache_1"));
            list.Add(new CosmeticItem("mustache_pencil", CosmeticSlot.Mustache, "Pencil", model: "Mustache_2"));
            list.Add(new CosmeticItem("mustache_walrus", CosmeticSlot.Mustache, "Walrus", model: "Mustache_3"));
            list.Add(new CosmeticItem("mustache_handlebar", CosmeticSlot.Mustache, "Handlebar", 1200, model: "Mustache_4"));
            list.Add(new CosmeticItem("mustache_fumanchu", CosmeticSlot.Mustache, "Fu Manchu", 1500, model: "Mustache_5"));

            // hair, brow and mustache color
            (string id, string name, string hex)[] hair =
            {
                ("darkbrown", "Dark Brown", "4A3326"), ("black", "Black", "1E1B22"), ("brown", "Brown", "6B4A30"), ("auburn", "Auburn", "8A3A22"),
                ("ginger", "Ginger", "C8642A"), ("blonde", "Blonde", "D9B45A"), ("grey", "Grey", "8E8A90"), ("white", "White", "EDE8E0"),
            };
            foreach (var h in hair) list.Add(new CosmeticItem($"hair_{h.id}", CosmeticSlot.HairColor, h.name, color: h.hex));
            list.Add(new CosmeticItem("hair_pink", CosmeticSlot.HairColor, "Bubblegum Pink", 500, "F07AB4"));
            list.Add(new CosmeticItem("hair_blue", CosmeticSlot.HairColor, "Electric Blue", 500, "3A8CF0"));
            list.Add(new CosmeticItem("hair_green", CosmeticSlot.HairColor, "Toxic Green", 600, "6CE04A"));

            // hats
            list.Add(new CosmeticItem("hat_none", CosmeticSlot.Hat, "None"));
            list.Add(new CosmeticItem("hat_beanie", CosmeticSlot.Hat, "Beanie", model: "Hat_Beanie"));
            list.Add(new CosmeticItem("hat_cap", CosmeticSlot.Hat, "Cap", model: "Hat_Cap"));
            list.Add(new CosmeticItem("hat_fedora", CosmeticSlot.Hat, "Fedora", model: "Hat_Fedora"));
            list.Add(new CosmeticItem("hat_tophat", CosmeticSlot.Hat, "Top Hat", 1000, model: "Hat_TopHat"));
            list.Add(new CosmeticItem("hat_pirate", CosmeticSlot.Hat, "Pirate Hat", 1500, model: "Hat_Pirate"));
            list.Add(new CosmeticItem("hat_beret", CosmeticSlot.Hat, "Beret", 600, model: "Hat_Beret"));
            list.Add(new CosmeticItem("hat_cowboy", CosmeticSlot.Hat, "Cowboy Hat", 1200, model: "Hat_Cowboy"));
            list.Add(new CosmeticItem("hat_wizard", CosmeticSlot.Hat, "Wizard Hat", 1800, model: "Hat_Wizard"));
            list.Add(new CosmeticItem("hat_viking", CosmeticSlot.Hat, "Viking Helmet", 2200, model: "Hat_Viking"));
            list.Add(new CosmeticItem("hat_crown", CosmeticSlot.Hat, "Crown", 2500, model: "Hat_Crown"));

            // cue
            list.Add(new CosmeticItem("cue_classic", CosmeticSlot.Cue, "Classic"));
            list.Add(new CosmeticItem("cue_ebony", CosmeticSlot.Cue, "Ebony", color: "2A2630"));
            list.Add(new CosmeticItem("cue_ivory", CosmeticSlot.Cue, "Ivory", color: "F2EBDC"));
            list.Add(new CosmeticItem("cue_ruby", CosmeticSlot.Cue, "Ruby", 1200, "C9203A"));
            list.Add(new CosmeticItem("cue_neon", CosmeticSlot.Cue, "Neon", 1500, "4CF0C8", special: "neon"));
            list.Add(new CosmeticItem("cue_gold", CosmeticSlot.Cue, "Gold", 2000, "E8B830", special: "gold"));
            list.Add(new CosmeticItem("cue_sapphire", CosmeticSlot.Cue, "Sapphire", 1200, "2A5BD7"));
            list.Add(new CosmeticItem("cue_chrome", CosmeticSlot.Cue, "Chrome", 2200, "D6DCE4", special: "chrome"));

            // head shape: scale (width, height, depth) — the hat, mustache and brows change with the head
            list.Add(new CosmeticItem("head_round", CosmeticSlot.HeadShape, "Round", shape: new[] { 1f, 1f, 1f }));
            list.Add(new CosmeticItem("head_long", CosmeticSlot.HeadShape, "Long", shape: new[] { 0.93f, 1.12f, 0.97f }));
            list.Add(new CosmeticItem("head_wide", CosmeticSlot.HeadShape, "Wide", shape: new[] { 1.12f, 0.93f, 1.04f }));
            list.Add(new CosmeticItem("head_egg", CosmeticSlot.HeadShape, "Egghead", 800, shape: new[] { 0.95f, 1.24f, 1f }));
            list.Add(new CosmeticItem("head_tiny", CosmeticSlot.HeadShape, "Tiny Head", 1000, shape: new[] { 0.8f, 0.8f, 0.8f }));
            list.Add(new CosmeticItem("head_big", CosmeticSlot.HeadShape, "Big Head", 1500, shape: new[] { 1.25f, 1.25f, 1.25f }));

            // figure: body width, arm thickness
            list.Add(new CosmeticItem("body_regular", CosmeticSlot.BodyShape, "Regular", shape: new[] { 1f, 1f }));
            list.Add(new CosmeticItem("body_slim", CosmeticSlot.BodyShape, "Slim", shape: new[] { 0.85f, 0.85f }));
            list.Add(new CosmeticItem("body_broad", CosmeticSlot.BodyShape, "Broad", 900, shape: new[] { 1.18f, 1.1f }));
            list.Add(new CosmeticItem("body_chunky", CosmeticSlot.BodyShape, "Chunky", 1200, shape: new[] { 1.32f, 1.2f }));
            list.Add(new CosmeticItem("body_strong", CosmeticSlot.BodyShape, "Strongman", 1600, shape: new[] { 1.22f, 1.45f }));
            return list;
        }
    }

    /// <summary>Appearance: one item per slot (fields are for JsonUtility).</summary>
    [Serializable]
    public sealed class Appearance
    {
        public string skin = "skin_3";
        public string shirt = "shirt_orange";
        public string brows = "brows_arched";
        public string mustache = "mustache_classic";
        public string hairColor = "hair_darkbrown";
        public string hat = "hat_none";
        public string cue = "cue_classic";
        public string headShape = "head_round";
        public string bodyShape = "body_regular";

        public string Get(CosmeticSlot slot) => slot switch
        {
            CosmeticSlot.Skin => skin,
            CosmeticSlot.Shirt => shirt,
            CosmeticSlot.Brows => brows,
            CosmeticSlot.Mustache => mustache,
            CosmeticSlot.HairColor => hairColor,
            CosmeticSlot.Hat => hat,
            CosmeticSlot.HeadShape => headShape,
            CosmeticSlot.BodyShape => bodyShape,
            _ => cue,
        };

        public void Set(CosmeticSlot slot, string id)
        {
            switch (slot)
            {
                case CosmeticSlot.Skin: skin = id; break;
                case CosmeticSlot.Shirt: shirt = id; break;
                case CosmeticSlot.Brows: brows = id; break;
                case CosmeticSlot.Mustache: mustache = id; break;
                case CosmeticSlot.HairColor: hairColor = id; break;
                case CosmeticSlot.Hat: hat = id; break;
                case CosmeticSlot.HeadShape: headShape = id; break;
                case CosmeticSlot.BodyShape: bodyShape = id; break;
                default: cue = id; break;
            }
        }

        /// <summary>The slot's item (unknown id — the default item).</summary>
        public CosmeticItem Item(CosmeticSlot slot) => CosmeticCatalog.Get(Get(slot)) is { } item && item.Slot == slot ? item : CosmeticCatalog.Default(slot);

        public Appearance Clone() => (Appearance)MemberwiseClone();

        /// <summary>A random look (for bots): mostly free items, sometimes a paid one.</summary>
        public static Appearance Random(Random rng, double paidChance = 0.15)
        {
            var a = new Appearance();
            foreach (CosmeticSlot slot in Enum.GetValues(typeof(CosmeticSlot)))
            {
                var items = CosmeticCatalog.BySlot(slot).Where(i => i.Free || rng.NextDouble() < paidChance).ToList();
                a.Set(slot, items[rng.Next(items.Count)].Id);
            }

            return a;
        }
    }

    /// <summary>
    /// Player profile (stored locally): money, bought items, appearance.
    /// Starting money and the win reward come from the economy balance ($10 by default; a win pays $100–$1000, see EconomyRules.WinRewardAgainst); money is spent on cosmetics and roulette.
    /// </summary>
    [Serializable]
    public sealed class PlayerProfile
    {
        /// <summary>Money in a new profile and the win reward — from the economy balance.</summary>
        public static int StartMoney => EconomyRules.StartMoney;
        public static int WinReward => EconomyRules.WinReward;

        public int money = StartMoney;
        public List<string> owned = new List<string>();
        public Appearance look = new Appearance();
        public int wins;
        public string nickname = "";

        public const int MaxNameLength = 16;

        /// <summary>Nickname for online play: letters, digits, space, «_» and «-», no longer than 16 characters.</summary>
        public static string CleanName(string raw, string fallback = "Player")
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in raw ?? "")
            {
                if (sb.Length >= MaxNameLength) break;
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-' || (c == ' ' && sb.Length > 0 && sb[sb.Length - 1] != ' '))
                    sb.Append(c);
            }

            var name = sb.ToString().Trim();
            return name.Length > 0 ? name : fallback;
        }

        /// <summary>Does the player own the item (free ones — everyone does).</summary>
        public bool Owns(CosmeticItem item) => item != null && (item.Free || owned.Contains(item.Id));

        /// <summary>Buy an item: there is enough money and it isn't bought yet.</summary>
        public bool TryBuy(CosmeticItem item)
        {
            if (item == null || Owns(item) || money < item.Price) return false;
            money -= item.Price;
            owned.Add(item.Id);
            return true;
        }

        /// <summary>Equip an item (only a bought or free one).</summary>
        public bool Equip(CosmeticItem item)
        {
            if (!Owns(item)) return false;
            look.Set(item.Slot, item.Id);
            return true;
        }

        public bool TrySpend(int amount)
        {
            if (amount <= 0 || money < amount) return false;
            money -= amount;
            return true;
        }

        /// <summary>Add (or take) money: never below 0, never past int.MaxValue (no overflow into a negative balance).</summary>
        public void Add(int amount) => money = (int)Math.Max(0L, Math.Min(int.MaxValue, (long)money + amount));
    }
}
