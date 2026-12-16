using System.Collections.Generic;
using System.Linq;

namespace DrakesCombatTrainer;

/// <summary>
/// What the Trainer lends: per biome tier, a choice of weapon kinds plus that tier's armour and three meals (the kind of kit
/// TestLab's "game-&lt;biome&gt;-mid" loadouts use). You get the best tier you have opened (<see cref="ArenaFoes"/>), in the
/// weapon kind you ask for. Items a game version lacks are skipped.
/// </summary>
internal static class RentalSets
{
    internal sealed class Item
    {
        public string Prefab = "";
        public int Count = 1, Quality = 2;
        public bool Equip = true;
        public Item(string prefab, int count = 1, bool equip = true, int quality = 2) { Prefab = prefab; Count = count; Equip = equip; Quality = quality; }
    }

    internal sealed class Set
    {
        public string Label = "";
        public List<Item> Items = new();
        public List<string> Meals = new();
    }

    private sealed class Tier
    {
        public string Biome = "";
        public (string Kind, Item[] Items)[] Weapons = System.Array.Empty<(string, Item[])>();
        public Item[] Armour = System.Array.Empty<Item>();
        public string[] Meals = System.Array.Empty<string>();
    }

    private static Item I(string prefab, int count = 1, bool equip = true) => new(prefab, count, equip);

    private static readonly Tier[] Tiers =
    {
        new() { Biome = "Meadows",
            Weapons = new[] { ("Club and shield", new[] { I("Club"), I("ShieldWood") }), ("Axe and shield", new[] { I("AxeFlint"), I("ShieldWood") }),
                              ("Spear and shield", new[] { I("SpearFlint"), I("ShieldWood") }), ("Knife and shield", new[] { I("KnifeFlint"), I("ShieldWood") }),
                              ("Bow", new[] { I("Bow"), I("ArrowFlint", 60) }) },
            Armour = new[] { I("ArmorRagsChest"), I("ArmorRagsLegs") },
            Meals = new[] { "CookedMeat", "Raspberry", "Honey" } },
        new() { Biome = "Black Forest",
            Weapons = new[] { ("Sword and shield", new[] { I("SwordBronze"), I("ShieldBronzeBuckler") }), ("Axe and shield", new[] { I("AxeBronze"), I("ShieldBronzeBuckler") }),
                              ("Mace and shield", new[] { I("MaceBronze"), I("ShieldBronzeBuckler") }), ("Spear and shield", new[] { I("SpearBronze"), I("ShieldBronzeBuckler") }),
                              ("Atgeir", new[] { I("AtgeirBronze") }), ("Knife and shield", new[] { I("KnifeCopper"), I("ShieldBronzeBuckler") }), ("Bow", new[] { I("BowFineWood"), I("ArrowBronze", 60) }) },
            Armour = new[] { I("HelmetBronze"), I("ArmorBronzeChest"), I("ArmorBronzeLegs"), I("CapeDeerHide") },
            Meals = new[] { "DeerStew", "MinceMeatSauce", "QueensJam" } },
        new() { Biome = "Swamp",
            Weapons = new[] { ("Sword and shield", new[] { I("SwordIron"), I("ShieldBanded") }), ("Axe and shield", new[] { I("AxeIron"), I("ShieldBanded") }),
                              ("Mace and shield", new[] { I("MaceIron"), I("ShieldBanded") }), ("Spear and shield", new[] { I("SpearElderbark"), I("ShieldBanded") }),
                              ("Knife and shield", new[] { I("KnifeChitin"), I("ShieldBanded") }), ("Atgeir", new[] { I("AtgeirIron") }), ("Two-handed axe", new[] { I("Battleaxe") }), ("Bow", new[] { I("BowHuntsman"), I("ArrowIron", 60) }) },
            Armour = new[] { I("HelmetIron"), I("ArmorIronChest"), I("ArmorIronLegs"), I("CapeTrollHide") },
            Meals = new[] { "Sausages", "TurnipStew", "BlackSoup" } },
        new() { Biome = "Mountain",
            Weapons = new[] { ("Sword and shield", new[] { I("SwordSilver"), I("ShieldSilver") }), ("Mace and shield", new[] { I("MaceSilver"), I("ShieldSilver") }),
                              ("Spear and shield", new[] { I("SpearWolfFang"), I("ShieldSilver") }), ("Atgeir", new[] { I("AtgeirIron") }),
                              ("Knife and shield", new[] { I("KnifeSilver"), I("ShieldSilver") }), ("Two-handed axe", new[] { I("Battleaxe") }), ("Bow", new[] { I("BowDraugrFang"), I("ArrowObsidian", 60) }) },
            Armour = new[] { I("HelmetDrake"), I("ArmorWolfChest"), I("ArmorWolfLegs"), I("CapeWolf") },
            Meals = new[] { "OnionSoup", "Eyescream", "WolfMeatSkewer" } },
        new() { Biome = "Plains",
            Weapons = new[] { ("Sword and shield", new[] { I("SwordBlackmetal"), I("ShieldBlackmetal") }), ("Axe and shield", new[] { I("AxeBlackMetal"), I("ShieldBlackmetal") }),
                              ("Mace and shield", new[] { I("MaceNeedle"), I("ShieldBlackmetal") }), ("Atgeir", new[] { I("AtgeirBlackmetal") }),
                              ("Knife and shield", new[] { I("KnifeBlackMetal"), I("ShieldBlackmetal") }), ("Two-handed axe", new[] { I("BattleaxeCrystal") }), ("Bow", new[] { I("BowDraugrFang"), I("ArrowNeedle", 60) }) },
            Armour = new[] { I("HelmetPadded"), I("ArmorPaddedCuirass"), I("ArmorPaddedGreaves"), I("CapeLinen") },
            Meals = new[] { "LoxPie", "BloodPudding", "FishWraps" } },
        new() { Biome = "Mistlands",
            Weapons = new[] { ("Sword and shield", new[] { I("SwordMistwalker"), I("ShieldCarapace") }), ("Axe and shield", new[] { I("AxeJotunBane"), I("ShieldCarapace") }),
                              ("Spear and shield", new[] { I("SpearCarapace"), I("ShieldCarapace") }), ("Atgeir", new[] { I("AtgeirHimminAfl") }),
                              ("Knife and shield", new[] { I("KnifeSkollAndHati"), I("ShieldCarapace") }), ("Two-handed sword", new[] { I("THSwordKrom") }), ("Bow", new[] { I("BowSpineSnap"), I("ArrowCarapace", 60) }) },
            Armour = new[] { I("HelmetCarapace"), I("ArmorCarapaceChest"), I("ArmorCarapaceLegs"), I("CapeFeather") },
            Meals = new[] { "MisthareSupreme", "Salad", "MushroomOmelette" } },
        new() { Biome = "Ashlands",
            Weapons = new[] { ("Sword and shield", new[] { I("SwordNiedhogg"), I("ShieldFlametal") }), ("Axe and shield", new[] { I("AxeBerzerkr"), I("ShieldFlametal") }),
                              ("Knife and shield", new[] { I("KnifeSkollAndHati"), I("ShieldFlametal") }), ("Two-handed sword", new[] { I("THSwordSlayer") }), ("Bow", new[] { I("BowAshlands"), I("ArrowCharred", 60) }) },
            Armour = new[] { I("HelmetFlametal"), I("ArmorFlametalChest"), I("ArmorFlametalLegs"), I("CapeAsh") },
            Meals = new[] { "ScorchingMedley", "MashedMeat", "SparklingShroomshake" } },
    };

    private static Tier TierFor(Player? p)
    {
        var furthest = ArenaFoes.Open(p, Config.TrainerSettings.GearUnlock.Value).LastOrDefault()?.Name ?? "Meadows";
        return Tiers.FirstOrDefault(t => t.Biome == furthest) ?? Tiers[0];
    }

    public static string TierName(Player? p) => TierFor(p).Biome;

    /// <summary>The weapon kinds on offer for this player's tier.</summary>
    public static List<string> Kinds(Player? p) => TierFor(p).Weapons.Select(w => w.Kind).ToList();

    /// <summary>The full set for a weapon kind: weapon (+ shield or arrows), the tier's armour, its three meals.</summary>
    public static Set For(Player? p, string kind)
    {
        var tier = TierFor(p);
        var weapon = tier.Weapons.FirstOrDefault(w => w.Kind == kind);
        if (weapon.Items == null) weapon = tier.Weapons[0];
        var set = new Set { Label = $"{tier.Biome}: {weapon.Kind}" };
        set.Items.AddRange(weapon.Items);
        set.Items.AddRange(tier.Armour);
        set.Meals.AddRange(tier.Meals);
        return set;
    }

    // ---- by era (the fight setup screen) --------------------------------------------------------------------------
    /// <summary>The eras (biome tiers) this player has opened, Meadows first.</summary>
    public static List<string> Eras(Player? p)
    {
        var open = ArenaFoes.Open(p, Config.TrainerSettings.GearUnlock.Value).Select(b => b.Name).ToHashSet();
        return Tiers.Where(t => open.Contains(t.Biome)).Select(t => t.Biome).ToList();
    }

    private static Tier Era(string era) => Tiers.FirstOrDefault(t => t.Biome == era) ?? Tiers[0];

    public static List<string> KindsFor(string era) => Era(era).Weapons.Select(w => w.Kind).ToList();

    public static Set ForEra(string era, string kind)
    {
        var tier = Era(era);
        var weapon = tier.Weapons.FirstOrDefault(w => w.Kind == kind);
        if (weapon.Items == null) weapon = tier.Weapons[0];
        var set = new Set { Label = $"{tier.Biome}: {weapon.Kind}" };
        set.Items.AddRange(weapon.Items);
        set.Items.AddRange(tier.Armour);
        set.Meals.AddRange(tier.Meals);
        return set;
    }

    /// <summary>A sparring partner's kit for an era: its sword-and-shield (or first) weapon set and the era's armour.</summary>
    public static Set FighterKit(string era)
    {
        var tier = Era(era);
        var weapon = tier.Weapons.FirstOrDefault(w => w.Kind.StartsWith("Sword"));
        if (weapon.Items == null) weapon = tier.Weapons[0];
        var set = new Set { Label = $"{tier.Biome} kit" };
        set.Items.AddRange(weapon.Items.Where(i => !i.Prefab.StartsWith("Arrow")));
        set.Items.AddRange(tier.Armour);
        return set;
    }

    /// <summary>An item's inventory icon (null when the game has no such item).</summary>
    public static UnityEngine.Sprite? Icon(string prefab)
    {
        var go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
        var drop = go != null ? go.GetComponent<ItemDrop>() : null;
        return drop != null && drop.m_itemData.m_shared.m_icons.Length > 0 ? drop.m_itemData.GetIcon() : null;
    }

    /// <summary>Every prefab name the sets use (tests check them against the game).</summary>
    public static IEnumerable<string> AllPrefabs() =>
        Tiers.SelectMany(t => t.Weapons.SelectMany(w => w.Items.Select(i => i.Prefab)).Concat(t.Armour.Select(a => a.Prefab)).Concat(t.Meals)).Distinct();
}
