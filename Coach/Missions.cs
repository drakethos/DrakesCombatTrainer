using System;
using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Libs.UI;
using DrakesCombatTrainer.Libs.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace DrakesCombatTrainer;

/// <summary>
/// Little goals that give the arena a path through it. Progress lives on the character (Player.m_customData), so it
/// follows you to any world. A finished mission pops "MISSION COMPLETE" and posts a card.
/// </summary>
internal static class Missions
{
    internal sealed class Mission
    {
        public string Id = "", Title = "", Goal = "";
        /// <summary>Trainer tokens it pays (before TokenRewardPercent).</summary>
        public int Tokens = 3;
        /// <summary>The biome tier it belongs to ("" = the basics); listed once that biome is open to you.</summary>
        public string Biome = "";
    }

    private static readonly Mission[] Basics =
    {
        new() { Id = "first_win", Title = "First Blood", Goal = "Win a fight in the arena." },
        new() { Id = "first_parry", Title = "Steady Shield", Goal = "Land a PERFECT! parry." },
        new() { Id = "combo3", Title = "In the Rhythm", Goal = "Reach a x3 combo." },
        new() { Id = "dodge5", Title = "Light Feet", Goal = "Get 5 DODGE! in one fight." },
        new() { Id = "punisher", Title = "Punisher", Goal = "Land 3 hits while one foe reels." },
        new() { Id = "untouched", Title = "Untouchable", Goal = "Win a fight without losing any health.", Tokens = 6 },
        new() { Id = "beat_trainer", Title = "The Student", Goal = "Make the Trainer yield.", Tokens = 6 },
        new() { Id = "s_rank", Title = "S Rank", Goal = "Earn an S rank.", Tokens = 8 },
        new() { Id = "combo_first", Title = "Muscle Memory", Goal = "Finish a combo practice." },
        new() { Id = "combo_record", Title = "Your Own Style", Goal = "Record a combo of your own." },
        new() { Id = "combo_5star", Title = "Flawless Flow", Goal = "Score five stars on a combo.", Tokens = 6 },
    };

    /// <summary>Four per biome, worth more the further the biome: win against its monsters, take on a crowd of them
    /// keeping half your health, earn an A against them, and beat its boss in practice.</summary>
    private static IEnumerable<Mission> TierMissions()
    {
        for (var i = 0; i < ArenaFoes.Biomes.Length; i++)
        {
            var b = ArenaFoes.Biomes[i];
            var id = TierId(b);
            var step = i * 2;
            yield return new Mission { Id = id + "_win", Biome = b.Name, Tokens = 5 + step, Title = $"{b.Name}: Blooded", Goal = $"Win a fight against {b.Name} monsters." };
            yield return new Mission { Id = id + "_crowd", Biome = b.Name, Tokens = 8 + step, Title = $"{b.Name}: Crowd Control", Goal = $"Beat 3 or more {b.Name} monsters in one fight, keeping half your health." };
            yield return new Mission { Id = id + "_rank", Biome = b.Name, Tokens = 10 + step, Title = $"{b.Name}: Seasoned", Goal = $"Earn an A or S rank against {b.Name} monsters." };
            if (b.Bosses.Length > 0)
                yield return new Mission { Id = id + "_boss", Biome = b.Name, Tokens = 15 + 3 * i, Title = $"{b.Name}: Rematch", Goal = $"Beat {b.Bosses[0].Label} in the arena." };
        }
    }

    private static string TierId(ArenaFoes.Biome b) => "tier_" + b.Name.ToLowerInvariant().Replace(' ', '_');

    public static readonly Mission[] All = Basics.Concat(TierMissions()).ToArray();

    /// <summary>The missions this player can see: the basics and the tiers of every biome open to them.</summary>
    public static List<Mission> Visible(Player? p)
    {
        var open = ArenaFoes.Open(p).Select(b => b.Name).ToHashSet();
        return All.Where(m => m.Biome.Length == 0 || open.Contains(m.Biome)).ToList();
    }

    private const string Key = "DCT_Missions";

    public static HashSet<string> Done(Player p) =>
        new((p.m_customData.TryGetValue(Key, out var s) ? s : "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));

    public static bool IsDone(Player p, string id) => Done(p).Contains(id);

    public static void Complete(Player p, string id)
    {
        if (!Config.TrainerSettings.Missions.Value) return;
        var done = Done(p);
        if (!done.Add(id)) return;
        p.m_customData[Key] = string.Join(",", done);
        var m = All.FirstOrDefault(x => x.Id == id);
        var title = m?.Title ?? id;
        var paid = m != null ? TrainerShop.Pay(p, m.Tokens) : 0;
        // after the call that earned it has had its moment (a call on screen is replaced by the next one)
        var goal = (m?.Goal ?? "") + (paid > 0 ? $"  +{paid} Trainer tokens" : "");
        ArenaSession.Instance?.StartCoroutine(Announce(title, goal));
        TrainerPlugin.Log.LogInfo($"Mission complete: {title} ({done.Count}/{All.Length}), +{paid} tokens.");
    }

    private static System.Collections.IEnumerator Announce(string title, string goal)
    {
        yield return new WaitForSecondsRealtime(1.2f);
        DrakeJudgment.Show("MISSION COMPLETE", new Color(1f, 0.85f, 0.3f), title, 0, 2.2f, 56f);
        DrakeMessage.Show(goal, DrakeMessageKind.Success, $"Mission complete: {title}", 5f);
    }

    /// <summary>The biome whose monsters made up the whole of the last fight (null: mixed biomes, the Trainer or a Bjorn).</summary>
    private static ArenaFoes.Biome? FightBiome()
    {
        if (ArenaSession.FightPrefabs.Count == 0) return null;
        return ArenaFoes.Biomes.FirstOrDefault(b =>
            ArenaSession.FightPrefabs.All(x => b.Foes.Any(f => f.Prefab == x) || b.Bosses.Any(f => f.Prefab == x)));
    }

    // ---- what ticks them -----------------------------------------------------------------------------------------------
    public static void OnCall(Player p, Coach.Call call, Coach.FightScore? f)
    {
        if (call == Coach.Call.Perfect) Complete(p, "first_parry");
        if (f == null) return;
        if (f.Combo >= 3) Complete(p, "combo3");
        if (f.Counts[Coach.Call.Dodge] >= 5) Complete(p, "dodge5");
    }

    public static void OnPunishWindow(Player? p, int hits)
    {
        if (p != null && hits >= 3) Complete(p, "punisher");
    }

    public static void OnFightEnded(Player p, Coach.FightScore f)
    {
        if (!f.Won) return;
        Complete(p, "first_win");
        if (f.DamageTaken <= 0.5f) Complete(p, "untouched");
        if (f.Label == "the Trainer") Complete(p, "beat_trainer");
        if (f.Rank == "S") Complete(p, "s_rank");

        if (FightBiome() is not { } b) return;
        var id = TierId(b);
        if (ArenaSession.FightPrefabs.Any(ArenaFoes.IsBoss)) { Complete(p, id + "_boss"); return; }
        Complete(p, id + "_win");
        if (ArenaSession.LastFoeCount >= 3 && f.DamageTaken <= f.MaxHealth * 0.5f) Complete(p, id + "_crowd");
        if (f.Rank is "A" or "S") Complete(p, id + "_rank");
    }

    public static void OnCombo(Player p, ComboJudge.Result r)
    {
        if (r.Steps.All(x => x.Call != ComboJudge.Call.Miss)) Complete(p, "combo_first");
        if (r.Stars >= 5) Complete(p, "combo_5star");
    }

    // ---- the list ------------------------------------------------------------------------------------------------------
    private static UkWindow? _window;
    public static bool IsOpen => _window != null && _window.IsOpen;

    public static void ShowList(Player p)
    {
        _window?.CloseSilent();
        var done = Done(p);
        var list = Visible(p);
        var w = new UkWindow("dct_missions", 560, UkWindow.DialogLayer, dim: true, draggable: false);
        _window = w;
        w.SetHeader("Missions", $"{list.Count(m => done.Contains(m.Id))} of {list.Count} done" +
                                (TrainerShop.Enabled ? $"  ·  {TrainerShop.Tokens(p)} Trainer tokens" : ""));
        var scroll = ScrollPage.Make(700);
        w.Body.Add(scroll);
        var section = "";
        foreach (var m in list)
        {
            if (m.Biome != section || (section == "" && m == list[0]))
            {
                section = m.Biome;
                scroll.Add(UkControls.Text(section.Length == 0 ? "The basics" : section, 15, UkTheme.TextMuted, heading: true, wrap: false));
            }
            var ok = done.Contains(m.Id);
            var row = new VisualElement().Row().Pad(6, 4);
            var mark = UkControls.Text(ok ? "✔" : "○", 22, ok ? UkTheme.Ok : UkTheme.TextMuted, heading: true, wrap: false);
            mark.style.width = 34;
            row.Add(mark);
            var col = new VisualElement().Column();
            col.style.flexGrow = 1;
            col.Add(UkControls.Text(m.Title, 17, ok ? UkTheme.Gold : UkTheme.Text, heading: true, wrap: false));
            col.Add(UkControls.Text(m.Goal, 14, ok ? UkTheme.TextMuted : UkTheme.TextBody));
            row.Add(col);
            if (TrainerShop.Enabled)
            {
                var pay = UkControls.Text($"{TrainerShop.Scaled(m.Tokens)} ◆", 15, ok ? UkTheme.TextMuted : UkTheme.Gold, heading: true, wrap: false);
                pay.style.width = 56;
                row.Add(pay);
            }
            scroll.Add(row);
        }
        ScrollPage.Settle(scroll);
        w.Footer.Add(UkControls.Text("Scroll for more", 14, UkTheme.TextMuted, wrap: false));
        w.Footer.Add(UkControls.Spacer());
        w.Footer.Add(UkControls.MakeButton("Close", () => w.Close(), UkButtonKind.Primary));
        w.ShowFooter(true);                        // the Libs window hides its footer until asked
        w.Closed = () => _window = null;
        w.Open();
    }

    public static void CloseList() => _window?.Close();
}
