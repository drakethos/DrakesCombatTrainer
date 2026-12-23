using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;

namespace DrakesCombatTrainer.Config;

public enum UnlockMode { BossProgress, AllUnlocked }
public enum ComboTiming { Strict, Normal, Relaxed }
public enum BossPractice { BeatenOnly, NextBoss }
public enum DeathRespawn { Stones, Arena }

/// <summary>
/// The Combat Trainer's settings (BepInEx/config/com.drakemods.combattrainer.cfg). Synced settings come from the server
/// while you are connected to one (see <see cref="SettingsSync"/>); display settings are always your own.
/// </summary>
internal static class TrainerSettings
{
    /// <summary>A setting the server decides: while connected (and the server locks its settings) its value wins.</summary>
    internal interface ISynced
    {
        string Write();
        void Read(string text);
        void Clear();
        object? Current { get; }
    }

    internal sealed class Synced<T> : ISynced
    {
        public readonly ConfigEntry<T> Entry;
        internal T? Remote;
        internal bool HasRemote;
        public Synced(ConfigEntry<T> entry) { Entry = entry; All[entry.Definition.Section + "." + entry.Definition.Key] = this; }
        public T Value => HasRemote && SettingsSync.ServerLocks ? Remote! : Entry.Value;
        public object? Current => Value;
        public static implicit operator T(Synced<T> s) => s.Value;

        public string Write() => TomlTypeConverter.ConvertToString(Entry.Value, typeof(T));
        public void Read(string text) { Remote = (T)TomlTypeConverter.ConvertToValue(text, typeof(T)); HasRemote = true; }
        public void Clear() { HasRemote = false; Remote = default; }
    }

    /// <summary>Every synced setting by "Section.Key" (what the server sends).</summary>
    internal static readonly Dictionary<string, ISynced> All = new();

    // ---- server ----------------------------------------------------------------------------------------------------
    public static Synced<bool> LockConfiguration = null!;

    // ---- progression -----------------------------------------------------------------------------------------------
    public static Synced<UnlockMode> MonsterUnlock = null!, GearUnlock = null!;
    public static Synced<string> BiomeKeys = null!;
    public static Synced<bool> AllowBorrowedGear = null!, BorrowFood = null!;

    // ---- arena -----------------------------------------------------------------------------------------------------
    public static Synced<bool> BlockSkillGain = null!, MonstersDropLoot = null!, BossKillCredit = null!, MonsterKillCredit = null!;
    public static Synced<int> MaxMonstersPerFight = null!, MaxMonsterStars = null!, MaxSparMinutes = null!, ArenaCleanupSeconds = null!, TokenRewardPercent = null!;
    public static Synced<string> TrainerDifficulties = null!;
    public static Synced<bool> StonesTrainer = null!, RealDeath = null!, DeathSkillLoss = null!, ArenaPvp = null!;
    public static Synced<BossPractice> BossPracticeMode = null!;
    public static Synced<DeathRespawn> DeathRespawnAt = null!;

    // ---- display (yours) ---------------------------------------------------------------------------------------------
    public static ConfigEntry<bool> ShowLiveCalls = null!, ShowResultsCard = null!, Missions = null!;
    public static ConfigEntry<ComboTiming> ComboTimingWindow = null!;
    public static ConfigEntry<int> FightCountdown = null!;

    public const string DefaultBiomeKeys =
        "Black Forest=defeated_eikthyr, Swamp=defeated_gdking, Mountain=defeated_bonemass, Plains=defeated_dragon, " +
        "Mistlands=defeated_goblinking, Ashlands=defeated_queen";

    public static ConfigFile File = null!;

    public static void Bind(ConfigFile c)
    {
        File = c;
        const string sync = " [Synced from the server]";
        LockConfiguration = new(c.Bind("1 - Server", "LockConfiguration", true,
            "On a server: when on, every [Synced] setting comes from the server's config for everyone who joins." + sync));

        MonsterUnlock = new(c.Bind("2 - Progression", "MonsterUnlock", UnlockMode.BossProgress,
            "Which monsters and bosses you can fight. BossProgress: a biome's monsters open once its boss before is beaten " +
            "(Meadows always), and a boss once you have beaten it. AllUnlocked: everything." + sync));
        BossPracticeMode = new(c.Bind("2 - Progression", "BossPractice", BossPractice.BeatenOnly,
            "Which bosses you can practice (with MonsterUnlock = BossProgress). BeatenOnly: a boss once you have beaten it. " +
            "NextBoss: also the next boss you haven't beaten yet, to practice before the real fight." + sync));
        GearUnlock = new(c.Bind("2 - Progression", "GearUnlock", UnlockMode.BossProgress,
            "Which eras of borrowed gear (and the Bjorn fighter's kit) are offered. BossProgress or AllUnlocked." + sync));
        BiomeKeys = new(c.Bind("2 - Progression", "BiomeKeys", DefaultBiomeKeys,
            "The world key that opens each biome, as Biome=key pairs (for worlds or mods that rename boss keys)." + sync));
        AllowBorrowedGear = new(c.Bind("2 - Progression", "AllowBorrowedGear", true,
            "Let players borrow the Trainer's gear. Off: bring your own (your own gear only)." + sync));
        BorrowFood = new(c.Bind("2 - Progression", "BorrowFood", true,
            "Borrowed gear comes with three of the era's meals." + sync));

        BlockSkillGain = new(c.Bind("3 - Arena", "BlockSkillGain", false,
            "No skill gain while in the arena (practice doesn't level you up)." + sync));
        MonstersDropLoot = new(c.Bind("3 - Arena", "MonstersDropLoot", false,
            "Arena monsters and bosses drop their loot and trophies." + sync));
        BossKillCredit = new(c.Bind("3 - Arena", "BossKillCredit", false,
            "A boss killed in the arena counts like a real kill: its world key (progression), the boss kill stat, " +
            "its dream and kill records. Off: an arena boss counts for nothing." + sync));
        MonsterKillCredit = new(c.Bind("3 - Arena", "MonsterKillCredit", false,
            "A regular monster killed in the arena counts in your kill stats and kill records. Off: it counts for nothing." + sync));
        MaxMonstersPerFight = new(c.Bind("3 - Arena", "MaxMonstersPerFight", 5,
            new ConfigDescription("Most monsters in one fight." + sync, new AcceptableValueRange<int>(1, 10))));
        MaxMonsterStars = new(c.Bind("3 - Arena", "MaxMonsterStars", 2,
            new ConfigDescription("Highest star level offered for monsters." + sync, new AcceptableValueRange<int>(0, 2))));
        MaxSparMinutes = new(c.Bind("3 - Arena", "MaxSparMinutes", 10,
            new ConfigDescription("The longest one spar with the Trainer (or a combo-practice session) lasts before he calls it." + sync,
                new AcceptableValueRange<int>(1, 60))));
        ArenaCleanupSeconds = new(c.Bind("3 - Arena", "ArenaCleanupSeconds", 60,
            new ConfigDescription("Once nobody has been in the arena this long, everything left in it (monsters, loot, dropped items) is " +
                "cleared. Monsters whose player has left are cleared sooner, even while others fight. 0 = never." + sync,
                new AcceptableValueRange<int>(0, 3600))));
        TokenRewardPercent = new(c.Bind("3 - Arena", "TokenRewardPercent", 100,
            new ConfigDescription("Missions pay Trainer tokens, spent at the Trainer on cosmetic swag and a few pricey useful things " +
                "(nothing past the biomes you have opened). 100 = normal, 200 = double, 0 = no tokens and no shop." + sync,
                new AcceptableValueRange<int>(0, 500))));
        TrainerDifficulties = new(c.Bind("3 - Arena", "TrainerDifficulties", string.Join(", ", FighterProfile.All.Select(f => f.Name)),
            "Which difficulties the Trainer and the Bjorn fighter offer (comma-separated)." + sync));
        StonesTrainer = new(c.Bind("3 - Arena", "StonesTrainer", true,
            "The Trainer stands at the spawn stones. Off: no Trainer there (and so no way into the arena)." + sync));
        RealDeath = new(c.Bind("3 - Arena", "RealDeath", false,
            "Dying in the arena counts. Off: a practice death (the Trainer patches you up where you fell). On: you wake up " +
            "where DeathRespawn says, with skill loss if DeathSkillLoss. No tombstone either way: your own gear always comes back." + sync));
        DeathRespawnAt = new(c.Bind("3 - Arena", "DeathRespawn", DeathRespawn.Stones,
            "With RealDeath: where you wake up. Stones (the fight ends, borrowed gear goes back) or Arena (back at the arena's entrance)." + sync));
        DeathSkillLoss = new(c.Bind("3 - Arena", "DeathSkillLoss", true,
            "With RealDeath: an arena death costs skill like a real one (not while you have No skill drain, which you get afterwards)." + sync));
        ArenaPvp = new(c.Bind("3 - Arena", "ArenaPvp", false,
            "PvP turns on by itself in the arena (players can fight each other there) and goes back to what you had when you leave." + sync));

        ShowLiveCalls = c.Bind("4 - Display", "ShowLiveCalls", true, "Show the coach's calls (PERFECT!, GOOD...) on screen.");
        ShowResultsCard = c.Bind("4 - Display", "ShowResultsCard", true, "Show the results card after a fight.");
        Missions = c.Bind("4 - Display", "Missions", true, "Missions can be completed.");
        FightCountdown = c.Bind("4 - Display", "FightCountdown", 3,
            new ConfigDescription("Seconds of 3, 2, 1... before a fight starts (0 = start at once).", new AcceptableValueRange<int>(0, 10)));
        ComboTimingWindow = c.Bind("4 - Display", "ComboTiming", ComboTiming.Normal,
            "How close to the ideal moment a combo press must be for PERFECT and GOOD. Strict, Normal or Relaxed.");
    }

    // ---- what the rest of the mod asks ----------------------------------------------------------------------------------

    /// <summary>The key that opens <paramref name="biome"/> (null: always open).</summary>
    public static string? KeyFor(string biome, string? fallback)
    {
        foreach (var pair in BiomeKeys.Value.Split(','))
        {
            var kv = pair.Split('=');
            if (kv.Length == 2 && kv[0].Trim().Equals(biome, StringComparison.OrdinalIgnoreCase))
                return kv[1].Trim().Length == 0 ? null : kv[1].Trim();
        }
        return fallback;
    }

    public static IEnumerable<FighterProfile> Difficulties()
    {
        var names = TrainerDifficulties.Value.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = FighterProfile.All.Where(f => names.Contains(f.Name)).ToList();
        return list.Count > 0 ? list : FighterProfile.All;
    }

    /// <summary>The combo timing windows for <see cref="ComboTimingWindow"/>: (perfect, good) in seconds.</summary>
    public static (float Perfect, float Good) ComboWindows() => ComboTimingWindow.Value switch
    {
        ComboTiming.Strict => (0.07f, 0.16f),
        ComboTiming.Relaxed => (0.14f, 0.30f),
        _ => (0.10f, 0.22f),
    };

    internal static string Describe() =>
        string.Join(" ", All.Select(kv => $"{kv.Key.Split('.').Last()}={Format(kv.Value.Current)}"));

    private static string Format(object? v) => v == null ? "" : v is IFormattable f ? f.ToString(null, CultureInfo.InvariantCulture) : v.ToString();
}
