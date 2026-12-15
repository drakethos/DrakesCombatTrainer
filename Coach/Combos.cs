using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DrakesCombatTrainer;

/// <summary>
/// Combos to practise: a list of moves (light, heavy, block, dodge), built-in starters plus your own. Your own are either
/// built from tiles ("as fast as the game lets you") or recorded from your moves, which also keeps your rhythm (the gap
/// before each move) so you can practise matching it. Kept on the character (Player.m_customData), like missions.
/// </summary>
internal static class Combos
{
    public enum Move { Light, Heavy, Block, Dodge }

    internal sealed class Combo
    {
        public string Id = "", Name = "";
        public List<Move> Steps = new();
        /// <summary>Recorded combos only: seconds from the previous move's start to this one's (index 0 unused).</summary>
        public List<float>? Rhythm;
        public bool BuiltIn;

        public string Chips => string.Join(" › ", Steps.Select(Short));
        public bool HasRhythm => Rhythm != null && Rhythm.Count == Steps.Count;
    }

    public const int MaxOwn = 8;
    public const int MaxSteps = 10;
    private const string KeyOwn = "DCT_Combos";
    private const string KeyBest = "DCT_ComboBest";

    public static string Short(Move m) => m switch { Move.Light => "Light", Move.Heavy => "Heavy", Move.Block => "Block", _ => "Dodge" };
    public static string Letter(Move m) => m switch { Move.Light => "L", Move.Heavy => "H", Move.Block => "B", _ => "D" };

    public static Move? Parse(string s) => s.Trim().ToUpperInvariant() switch
    {
        "L" or "LIGHT" => Move.Light,
        "H" or "HEAVY" => Move.Heavy,
        "B" or "BLOCK" => Move.Block,
        "D" or "DODGE" => Move.Dodge,
        _ => null,
    };

    public static List<Move> ParseList(string s) =>
        s.Split(new[] { ',', ' ', '>' }, StringSplitOptions.RemoveEmptyEntries).Select(Parse).Where(m => m != null).Select(m => m!.Value).ToList();

    public static readonly Combo[] BuiltIns =
    {
        new() { Id = "chain3", Name = "Full chain", BuiltIn = true, Steps = { Move.Light, Move.Light, Move.Light } },
        new() { Id = "chain_out", Name = "Strike and roll out", BuiltIn = true, Steps = { Move.Light, Move.Light, Move.Dodge } },
        new() { Id = "counter", Name = "Guard, then answer", BuiltIn = true, Steps = { Move.Block, Move.Light, Move.Light } },
        new() { Id = "heavy_open", Name = "Heavy opener", BuiltIn = true, Steps = { Move.Heavy, Move.Light, Move.Light } },
        new() { Id = "roll_in", Name = "Roll in, strike", BuiltIn = true, Steps = { Move.Dodge, Move.Light, Move.Light, Move.Light } },
    };

    // ---- your own --------------------------------------------------------------------------------------------------------
    public static List<Combo> Own(Player p)
    {
        var list = new List<Combo>();
        if (!p.m_customData.TryGetValue(KeyOwn, out var raw) || raw.Length == 0) return list;
        foreach (var line in raw.Split('\n'))
        {
            var parts = line.Split('|');
            if (parts.Length < 3) continue;
            var steps = ParseList(parts[2]);
            if (steps.Count == 0) continue;
            var c = new Combo { Id = parts[0], Name = parts[1], Steps = steps };
            if (parts.Length > 3 && parts[3].Length > 0)
            {
                var gaps = parts[3].Split(',').Select(g => float.TryParse(g, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f).ToList();
                if (gaps.Count == steps.Count) c.Rhythm = gaps;
            }
            list.Add(c);
        }
        return list;
    }

    public static List<Combo> All(Player? p) => BuiltIns.Concat(p != null ? Own(p) : new List<Combo>()).ToList();

    private static void SaveOwn(Player p, List<Combo> own) =>
        p.m_customData[KeyOwn] = string.Join("\n", own.Select(c =>
            $"{c.Id}|{c.Name.Replace("|", "/").Replace("\n", " ")}|{string.Join(",", c.Steps.Select(Letter))}|" +
            (c.HasRhythm ? string.Join(",", c.Rhythm!.Select(g => g.ToString("0.000", CultureInfo.InvariantCulture))) : "")));

    /// <summary>Adds one of your own (the oldest goes when you already have the most). Returns the saved combo.</summary>
    public static Combo AddOwn(Player p, List<Move> steps, List<float>? rhythm)
    {
        var own = Own(p);
        while (own.Count >= MaxOwn) own.RemoveAt(0);
        var n = 1;
        while (own.Any(c => c.Id == $"mine{n}")) n++;
        var name = rhythm != null ? $"Recorded #{n}" : $"My combo #{n}";
        var c = new Combo { Id = $"mine{n}", Name = name, Steps = steps.Take(MaxSteps).ToList(), Rhythm = rhythm != null && rhythm.Count == steps.Count ? rhythm : null };
        own.Add(c);
        SaveOwn(p, own);
        return c;
    }

    public static void RemoveOwn(Player p, string id)
    {
        var own = Own(p);
        own.RemoveAll(c => c.Id == id);
        SaveOwn(p, own);
        var best = Bests(p);
        if (best.Remove(id)) SaveBests(p, best);
    }

    // ---- personal bests (percent) ----------------------------------------------------------------------------------------
    public static Dictionary<string, int> Bests(Player p)
    {
        var d = new Dictionary<string, int>();
        if (!p.m_customData.TryGetValue(KeyBest, out var raw)) return d;
        foreach (var kv in raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var i = kv.IndexOf('=');
            if (i > 0 && int.TryParse(kv.Substring(i + 1), out var v)) d[kv.Substring(0, i)] = v;
        }
        return d;
    }

    private static void SaveBests(Player p, Dictionary<string, int> d) =>
        p.m_customData[KeyBest] = string.Join(";", d.Select(kv => $"{kv.Key}={kv.Value}"));

    /// <summary>Records a score; returns the previous best (-1: none).</summary>
    public static int RecordBest(Player p, string id, int percent)
    {
        var d = Bests(p);
        var before = d.TryGetValue(id, out var b) ? b : -1;
        if (percent > before) { d[id] = percent; SaveBests(p, d); }
        return before;
    }
}
