using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Libs.Progression;

namespace DrakesCombatTrainer;

/// <summary>
/// What you may fight in the arena: each biome's monsters, open once its gate key is set (meadows always). A server that
/// renames its boss keys is honoured through DrakeModsLibs' progression rules (<see cref="DrakeProgression.IsKeyUnlocked"/>).
/// </summary>
internal static class ArenaFoes
{
    internal sealed class Biome
    {
        public string Name = "";
        public string? Key;                  // null = always open
        public float SparHit;                // the Trainer's blow in a spar, before armour: about a tough local foe's
        public (string Prefab, string Label)[] Foes = System.Array.Empty<(string, string)>();
    }

    public static readonly Biome[] Biomes =
    {
        new() { Name = "Meadows", SparHit = 12, Key = null, Foes = new[] { ("Boar", "Boar"), ("Neck", "Neck"), ("Greyling", "Greyling"), ("Deer", "Deer") } },
        new() { Name = "Black Forest", SparHit = 30, Key = "defeated_eikthyr", Foes = new[] { ("Greydwarf", "Greydwarf"), ("Greydwarf_Elite", "Greydwarf Brute"), ("Greydwarf_Shaman", "Greydwarf Shaman"), ("Skeleton", "Skeleton"), ("Troll", "Troll") } },
        new() { Name = "Swamp", SparHit = 45, Key = "defeated_gdking", Foes = new[] { ("Draugr", "Draugr"), ("Draugr_Elite", "Draugr Elite"), ("Blob", "Blob"), ("Wraith", "Wraith"), ("Abomination", "Abomination") } },
        new() { Name = "Mountain", SparHit = 60, Key = "defeated_bonemass", Foes = new[] { ("Wolf", "Wolf"), ("Ulv", "Ulv"), ("Fenring", "Fenring"), ("Fenring_Cultist", "Cultist"), ("StoneGolem", "Stone Golem") } },
        new() { Name = "Plains", SparHit = 80, Key = "defeated_dragon", Foes = new[] { ("Goblin", "Fuling"), ("GoblinBrute", "Fuling Berserker"), ("GoblinShaman", "Fuling Shaman"), ("BlobTar", "Growth"), ("Lox", "Lox") } },
        new() { Name = "Mistlands", SparHit = 100, Key = "defeated_goblinking", Foes = new[] { ("Seeker", "Seeker"), ("SeekerBrute", "Seeker Soldier"), ("Tick", "Tick"), ("Dverger", "Dvergr") } },
        new() { Name = "Ashlands", SparHit = 120, Key = "defeated_queen", Foes = new[] { ("Charred_Melee", "Charred Warrior"), ("Asksvin", "Asksvin"), ("BlobLava", "Lava Blob"), ("Morgen", "Morgen") } },
    };

    public static bool IsOpen(Biome b, Player? p) => b.Key == null || DrakeProgression.IsKeyUnlocked(b.Key, p);

    public static List<Biome> Open(Player? p) => Biomes.Where(b => IsOpen(b, p)).ToList();

    /// <summary>How hard the Trainer hits you in a spar: by the furthest biome you have opened (his Krom would one-shot a new player).</summary>
    public static float SparHit(Player? p) => Open(p).LastOrDefault()?.SparHit ?? 12f;

    public static float SparHitFor(string era) => Biomes.FirstOrDefault(b => b.Name == era)?.SparHit ?? 12f;

    /// <summary>The highest biome you have opened (its name), for the Trainer's progress talk.</summary>
    public static string Furthest(Player? p) => Open(p).LastOrDefault()?.Name ?? "Meadows";
}
