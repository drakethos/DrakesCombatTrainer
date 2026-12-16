using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Config;
using DrakesCombatTrainer.Libs.Progression;

namespace DrakesCombatTrainer;

/// <summary>
/// What you may fight in the arena: each biome's monsters (the big ones last: Troll, Abomination...) and its boss.
/// With MonsterUnlock = BossProgress a biome's monsters open once its gate key is set (Meadows always; the keys come
/// from BiomeKeys, and a server that renames them is honoured through <see cref="DrakeProgression.IsKeyUnlocked"/>),
/// and a boss once you have beaten it. Names the game doesn't have are skipped when the screen is built.
/// </summary>
internal static class ArenaFoes
{
    internal sealed class Biome
    {
        public string Name = "";
        public string? Key;                  // null = always open (the default; BiomeKeys can change it)
        public float SparHit;                // the Trainer's blow in a spar, before armour: about a tough local foe's
        public (string Prefab, string Label)[] Foes = System.Array.Empty<(string, string)>();
        public (string Prefab, string Label, string Key)[] Bosses = System.Array.Empty<(string, string, string)>();
    }

    public static readonly Biome[] Biomes =
    {
        new() { Name = "Meadows", SparHit = 12, Key = null,
                Foes = new[] { ("Boar", "Boar"), ("Neck", "Neck"), ("Greyling", "Greyling") },
                Bosses = new[] { ("Eikthyr", "Eikthyr", "defeated_eikthyr") } },
        new() { Name = "Black Forest", SparHit = 30, Key = "defeated_eikthyr",
                Foes = new[] { ("Greydwarf", "Greydwarf"), ("Greydwarf_Elite", "Greydwarf Brute"), ("Greydwarf_Shaman", "Greydwarf Shaman"),
                               ("Skeleton", "Skeleton"), ("Skeleton_Poison", "Rancid Remains"), ("Ghost", "Ghost"), ("Bjorn", "Bear"), ("Troll", "Troll") },
                Bosses = new[] { ("gd_king", "The Elder", "defeated_gdking") } },
        new() { Name = "Swamp", SparHit = 45, Key = "defeated_gdking",
                Foes = new[] { ("Draugr", "Draugr"), ("Draugr_Ranged", "Draugr Archer"), ("Draugr_Elite", "Draugr Elite"), ("Blob", "Blob"),
                               ("BlobElite", "Oozer"), ("Leech", "Leech"), ("Surtling", "Surtling"), ("Wraith", "Wraith"), ("Abomination", "Abomination") },
                Bosses = new[] { ("Bonemass", "Bonemass", "defeated_bonemass") } },
        new() { Name = "Mountain", SparHit = 60, Key = "defeated_bonemass",
                Foes = new[] { ("Wolf", "Wolf"), ("Ulv", "Ulv"), ("Bat", "Bat"), ("Hatchling", "Drake"), ("Fenring", "Fenring"),
                               ("Fenring_Cultist", "Cultist"), ("StoneGolem", "Stone Golem") },
                Bosses = new[] { ("Dragon", "Moder", "defeated_dragon") } },
        new() { Name = "Plains", SparHit = 80, Key = "defeated_dragon",
                Foes = new[] { ("Goblin", "Fuling"), ("GoblinArcher", "Fuling Archer"), ("GoblinShaman", "Fuling Shaman"), ("GoblinBrute", "Fuling Berserker"),
                               ("Deathsquito", "Deathsquito"), ("BlobTar", "Growth"), ("Unbjorn", "Vile"), ("Lox", "Lox") },
                Bosses = new[] { ("GoblinKing", "Yagluth", "defeated_goblinking") } },
        new() { Name = "Mistlands", SparHit = 100, Key = "defeated_goblinking",
                Foes = new[] { ("Seeker", "Seeker"), ("SeekerBrood", "Seeker Brood"), ("Tick", "Tick"), ("Dverger", "Dvergr"), ("DvergerMage", "Dvergr Mage"),
                               ("SeekerBrute", "Seeker Soldier"), ("Gjall", "Gjall") },
                Bosses = new[] { ("SeekerQueen", "The Queen", "defeated_queen") } },
        new() { Name = "Ashlands", SparHit = 120, Key = "defeated_queen",
                Foes = new[] { ("Charred_Melee", "Charred Warrior"), ("Charred_Archer", "Charred Marksman"), ("Charred_Mage", "Charred Warlock"),
                               ("Charred_Twitcher", "Charred Twitcher"), ("Asksvin", "Asksvin"), ("Volture", "Volture"), ("BlobLava", "Lava Blob"),
                               ("Morgen", "Morgen"), ("FallenValkyrie", "Fallen Valkyrie") },
                Bosses = new[] { ("Fader", "Fader", "defeated_fader") } },
    };

    private static bool KeyDone(string? key, Player? p) => key == null || DrakeProgression.IsKeyUnlocked(key, p);

    /// <summary>Open under <paramref name="mode"/>: everything, or its gate key (BiomeKeys) is set.</summary>
    public static bool IsOpen(Biome b, Player? p, UnlockMode mode) =>
        mode == UnlockMode.AllUnlocked || KeyDone(TrainerSettings.KeyFor(b.Name, b.Key), p);

    public static bool IsOpen(Biome b, Player? p) => IsOpen(b, p, TrainerSettings.MonsterUnlock.Value);

    public static List<Biome> Open(Player? p) => Biomes.Where(b => IsOpen(b, p)).ToList();

    public static List<Biome> Open(Player? p, UnlockMode mode) => Biomes.Where(b => IsOpen(b, p, mode)).ToList();

    /// <summary>
    /// A boss you may fight: everything unlocked, or you have beaten it in the world, or (BossPractice = NextBoss) it is
    /// the first boss in order you haven't beaten yet.
    /// </summary>
    public static bool BossOpen((string Prefab, string Label, string Key) boss, Player? p) =>
        TrainerSettings.MonsterUnlock.Value == UnlockMode.AllUnlocked || KeyDone(boss.Key, p) ||
        (TrainerSettings.BossPracticeMode.Value == BossPractice.NextBoss && NextBoss(p) == boss.Prefab);

    /// <summary>The first boss in order you haven't beaten (null: all beaten).</summary>
    public static string? NextBoss(Player? p) =>
        Biomes.SelectMany(b => b.Bosses).FirstOrDefault(x => !KeyDone(x.Key, p)).Prefab;

    /// <summary>Every boss you may fight now, in order.</summary>
    public static List<(string Prefab, string Label, string Key)> OpenBosses(Player? p) =>
        Biomes.SelectMany(b => b.Bosses).Where(x => BossOpen(x, p)).ToList();

    public static bool IsBoss(string prefab) => Biomes.Any(b => b.Bosses.Any(x => x.Prefab == prefab));

    /// <summary>How hard the Trainer hits you in a spar: by the furthest biome you have opened (his Krom would one-shot a new player).</summary>
    public static float SparHit(Player? p) => Open(p).LastOrDefault()?.SparHit ?? 12f;

    public static float SparHitFor(string era) => Biomes.FirstOrDefault(b => b.Name == era)?.SparHit ?? 12f;

    /// <summary>The highest biome you have opened (its name), for the Trainer's progress talk.</summary>
    public static string Furthest(Player? p) => Open(p).LastOrDefault()?.Name ?? "Meadows";
}
