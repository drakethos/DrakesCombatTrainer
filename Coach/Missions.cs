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
    }

    public static readonly Mission[] All =
    {
        new() { Id = "first_win", Title = "First Blood", Goal = "Win a fight in the arena." },
        new() { Id = "first_parry", Title = "Steady Shield", Goal = "Land a PERFECT! parry." },
        new() { Id = "combo3", Title = "In the Rhythm", Goal = "Reach a x3 combo." },
        new() { Id = "dodge5", Title = "Light Feet", Goal = "Get 5 DODGE! in one fight." },
        new() { Id = "punisher", Title = "Punisher", Goal = "Land 3 hits while one foe reels." },
        new() { Id = "untouched", Title = "Untouchable", Goal = "Win a fight without losing any health." },
        new() { Id = "beat_trainer", Title = "The Student", Goal = "Make the Trainer yield." },
        new() { Id = "s_rank", Title = "S Rank", Goal = "Earn an S rank." },
        new() { Id = "combo_first", Title = "Muscle Memory", Goal = "Finish a combo practice." },
        new() { Id = "combo_record", Title = "Your Own Style", Goal = "Record a combo of your own." },
        new() { Id = "combo_5star", Title = "Flawless Flow", Goal = "Score five stars on a combo." },
    };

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
        // after the call that earned it has had its moment (a call on screen is replaced by the next one)
        var goal = m?.Goal ?? "";
        ArenaSession.Instance?.StartCoroutine(Announce(title, goal));
        TrainerPlugin.Log.LogInfo($"Mission complete: {title} ({done.Count}/{All.Length}).");
    }

    private static System.Collections.IEnumerator Announce(string title, string goal)
    {
        yield return new WaitForSecondsRealtime(1.2f);
        DrakeJudgment.Show("MISSION COMPLETE", new Color(1f, 0.85f, 0.3f), title, 0, 2.2f, 56f);
        DrakeMessage.Show(goal, DrakeMessageKind.Success, $"Mission complete: {title}", 5f);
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
        var w = new UkWindow("dct_missions", 520, UkWindow.DialogLayer, dim: true, draggable: false);
        _window = w;
        w.SetHeader("Missions", $"{done.Count} of {All.Length} done");
        foreach (var m in All)
        {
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
            w.Body.Add(row);
        }
        w.Footer.Add(UkControls.Spacer());
        w.Footer.Add(UkControls.MakeButton("Close", () => w.Close(), UkButtonKind.Primary));
        w.ShowFooter(true);                        // the Libs window hides its footer until asked
        w.Closed = () => _window = null;
        w.Open();
    }

    public static void CloseList() => _window?.Close();
}
