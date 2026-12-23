using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Libs.UI;
using DrakesCombatTrainer.Libs.UI.Toolkit;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// What the Trainer says and offers, in the DrakeMods UI toolkit's action menu (copied from DrakeModsLibs into Libs/: it
/// sizes to its rows and handles Esc). Speech goes in his speech bubble, like Haldor's.
/// </summary>
internal static class TrainerMenu
{
    private static UkActionMenuView? _menu;
    private static UkActionMenuView Menu => _menu ??= new UkActionMenuView();

    /// <summary>The labels of the menu that is open now (tests read this).</summary>
    public static IReadOnlyList<string> LastLabels { get; private set; } = new List<string>();
    public static bool IsOpen => _menu != null && _menu.IsOpen;

    /// <summary>A final choice: close the menu, then act (the Libs menu stays open after a click, for submenus).</summary>
    private static System.Action Do(System.Action act) => () =>
    {
        Menu.Close(true);
        try { act(); }
        catch (System.Exception ex) { TrainerPlugin.Log.LogError("Trainer menu: " + ex); }
    };

    /// <summary>A step into a submenu: errors logged (the Libs menu swallows them).</summary>
    private static System.Action Step(System.Action act) => () =>
    {
        try { act(); }
        catch (System.Exception ex) { TrainerPlugin.Log.LogError("Trainer menu: " + ex); }
    };

    public static void Close() { if (_menu != null) _menu.Close(true); }

    public static void Open(ArenaTrainer t)
    {
        if (t.InArena) OpenArena(t);
        else OpenStones(t);
    }

    private static void Show(string title, string? subtitle, List<DrakeMenuAction> actions, string cancel = "Goodbye")
    {
        LastLabels = actions.Select(a => a.Label).Concat(new[] { cancel }).ToList();
        Menu.Open(title, subtitle, actions, cancel, null, true);
    }

    private static void OpenStones(ArenaTrainer t)
    {
        var p = Player.m_localPlayer;
        Show(ArenaTrainer.DisplayName, "Short of leg, long of beard. He looks you over.", new List<DrakeMenuAction>
        {
            new("Take me to the arena", Do(() => { if (ArenaSession.GoToArena(t)) t.Say("Up you go. Mind the drop."); })),
            new("Any tips?", Do(() => Tips(t))),
            new("How am I doing?", Do(() => Progress(t, p))),
            new("Missions", Do(() => { if (p != null) Missions.ShowList(p); })),
        }.Concat(TrainerShop.Enabled ? new[] { new DrakeMenuAction("Trade tokens", Do(() => { if (p != null) TrainerShop.Open(p, t); })) } : System.Array.Empty<DrakeMenuAction>()).ToList());
    }

    private static void OpenArena(ArenaTrainer t)
    {
        // one page sets up the fight (who, how tough, what era, what you wear): no chain of menus
        var actions = new List<DrakeMenuAction> { new("Set up a fight...", Do(() => FightSetup.Open(t))) };
        if (FightSetup.Last is { } last) actions.Add(new DrakeMenuAction($"Fight again: {last.Summary}", Do(() => { FightSetup.Current = last; FightSetup.Start(last, t); })));
        actions.Add(new DrakeMenuAction("Combo practice...", Do(() => ComboScreen.Open(t))));
        if (ArenaSession.FightRunning) actions.Insert(0, new DrakeMenuAction("Stop the fight", Do(() => { ArenaSession.StopFight(); t.Say("Fine. Catch your breath."); })));
        if (ArenaSession.ComboPracticing) actions.Insert(0, new DrakeMenuAction("Stop combo practice", Do(() => { ArenaSession.EndCombo(); t.Say("Good work. Back to my post."); })));
        if (RentalLayer.Active)
            actions.Add(new DrakeMenuAction("Give back the borrowed gear", Do(() => { ArenaSession.GiveBack(); t.Say("Your own kit, as you left it."); })));
        actions.Add(new DrakeMenuAction("Any tips?", Do(() => Tips(t))));
        actions.Add(new DrakeMenuAction("Missions", Do(() => { if (Player.m_localPlayer is { } me) Missions.ShowList(me); })));
        if (TrainerShop.Enabled) actions.Add(new DrakeMenuAction("Trade tokens", Do(() => { if (Player.m_localPlayer is { } me) TrainerShop.Open(me, t); })));
        actions.Add(new DrakeMenuAction("Take me home", Do(ArenaSession.GoHome)));
        Show(ArenaTrainer.DisplayName, "What'll it be?", actions);
    }

    /// <summary>E on him mid-spar (or mid combo practice): "Yeah?" Stop, go home, or carry on.</summary>
    public static void OpenSparring(ArenaTrainer t)
    {
        var actions = new List<DrakeMenuAction>();
        if (ArenaSession.ComboPracticing) actions.Add(new("Stop combo practice", Do(() => { ArenaSession.EndCombo(); t.Say("Good work. Back to my post."); })));
        else actions.Add(new("Stop the fight", Do(() => { ArenaSession.StopFight(); t.SetSparring(null); t.Say("Fine. Catch your breath."); })));
        actions.Add(new("Take me home", Do(ArenaSession.GoHome)));
        Show(ArenaTrainer.DisplayName, "Yeah?", actions, "Keep going");
    }

    /// <summary>After a practice death: again, something else, or home.</summary>
    public static void OpenAfterDeath(ArenaTrainer t)
    {
        var again = ArenaSession.LastFightLabel.Length > 0 ? $"Try again ({ArenaSession.LastFightLabel})" : "Try again";
        Show(ArenaTrainer.DisplayName, "Back on your feet. Again?", new List<DrakeMenuAction>
        {
            new(again, Do(ArenaSession.TryAgain)),
            new("Change the fight...", Do(() => FightSetup.Open(t))),
            new("Something else", Step(() => OpenArena(t))),
            new("Take me home", Do(ArenaSession.GoHome)),
        }, "Not now");
    }






    private static void Tips(ArenaTrainer t)
    {
        // from your last graded fight first: the habit that cost the most
        if (Coach.Last is { } last && last.AttacksJudged > 0)
        {
            var c = last.Counts;
            string? advice = null;
            var worst = new[] { (Coach.Call.TooSoon, c[Coach.Call.TooSoon]), (Coach.Call.TooSlow, c[Coach.Call.TooSlow]),
                                (Coach.Call.Miss, c[Coach.Call.Miss]), (Coach.Call.GuardBroken, c[Coach.Call.GuardBroken]),
                                (Coach.Call.MissedOpening, c[Coach.Call.MissedOpening]) }.OrderByDescending(x => x.Item2).First();
            if (worst.Item2 > 0)
                advice = worst.Item1 switch
                {
                    Coach.Call.TooSoon => $"{worst.Item2} times your guard or roll came far too early. Wait for the swing to come down, then raise it.",
                    Coach.Call.TooSlow => $"{worst.Item2} rolls came too late. Roll as the weapon starts down, not when it lands.",
                    Coach.Call.Miss => $"You took {worst.Item2} blows with no guard at all. Every swing deserves an answer.",
                    Coach.Call.GuardBroken => $"Your guard broke {worst.Item2} times. Some blows you can't hold: roll those.",
                    _ => $"{worst.Item2} times a foe reeled and you didn't hit it. That's double damage left on the table.",
                };
            else if (c[Coach.Call.Good] > c[Coach.Call.Perfect])
                advice = "Your blocks hold. Now raise the shield a breath later and they become parries.";
            if (advice != null) { t.Say(advice, 9f); return; }
        }
        // phase 3 brings tips from your own recorded fights (the coach); until then, the basics
        string[] tips =
        {
            "Raise your shield just before the blow lands. Too early and it's only a block.",
            "A parried foe staggers. Hit it then: it takes double damage.",
            "Some blows you can't block. Roll through them instead.",
            "Watch your stamina. An empty bar means a broken guard.",
            "Every foe has its own rhythm. A Troll's punch lands much later than a Brute's swing.",
        };
        t.Say(tips[Random.Range(0, tips.Length)], 8f);
    }

    private static void Progress(ArenaTrainer t, Player? p)
    {
        if (p == null) return;
        var wins = ArenaSession.TotalWins(p);
        var visible = Missions.Visible(p);
        var done = Missions.Done(p);
        var missions = visible.Count(m => done.Contains(m.Id));
        var tokens = TrainerShop.Enabled ? $" You've {TrainerShop.Tokens(p)} tokens to spend." : "";
        t.Say($"You've won {wins} fight{(wins == 1 ? "" : "s")} in my arena and finished {missions} of {visible.Count} missions. You've made it as far as the {ArenaFoes.Furthest(p)}.{tokens}", 8f);
    }
}
