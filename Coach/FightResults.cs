using System;
using System.Linq;
using DrakesCombatTrainer.Libs.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace DrakesCombatTrainer;

/// <summary>
/// The card after a fight: stars, a big rank letter, the score (and personal best) and the calls you earned. Built from
/// DrakeModsLibs' UI Toolkit window and controls, sized by its content.
/// </summary>
internal static class FightResults
{
    private static UkWindow? _window;
    public static bool IsOpen => _window != null && _window.IsOpen;
    public static string LastShown = "";

    private static readonly Color StarOn = new(1f, 0.82f, 0.18f);
    private static readonly Color StarOff = new(0.35f, 0.3f, 0.24f);

    public static Color RankColor(string rank) => rank switch
    {
        "S" => new Color(1f, 0.82f, 0.18f),
        "A" => new Color(0.45f, 0.95f, 0.4f),
        "B" => new Color(0.35f, 0.8f, 1f),
        "C" => new Color(1f, 0.6f, 0.15f),
        _ => new Color(0.95f, 0.3f, 0.25f),
    };

    public static void Show(Coach.FightScore f, Action? after)
    {
        _window?.CloseSilent();
        if (!Config.TrainerSettings.ShowResultsCard.Value) { after?.Invoke(); return; }
        var w = new UkWindow("dct_fight_results", 520, UkWindow.DialogLayer, dim: true, draggable: false);
        _window = w;
        w.SetHeader(f.Won ? "Victory!" : "Down, but not out", f.Label);

        // stars and rank
        var top = new VisualElement().Row().Pad(4, 0);
        top.style.justifyContent = Justify.Center;
        var stars = new VisualElement().Row();
        for (var i = 0; i < 5; i++)
        {
            var star = UkControls.Text("★", 46, i < f.Stars ? StarOn : StarOff, heading: true, wrap: false);
            star.style.unityTextOutlineColor = new Color(0f, 0f, 0f, 0.8f);
            star.style.unityTextOutlineWidth = 0.15f;
            stars.Add(star);
        }
        top.Add(stars);
        var rank = UkControls.Text(f.Rank, 72, RankColor(f.Rank), heading: true, wrap: false);
        rank.style.unityFontStyleAndWeight = FontStyle.Bold;
        rank.style.unityTextOutlineColor = new Color(0f, 0f, 0f, 0.9f);
        rank.style.unityTextOutlineWidth = 0.2f;
        rank.style.marginLeft = 28;
        top.Add(rank);
        w.Body.Add(top);

        // score
        var score = UkControls.Text($"{f.Points:N0} points", 26, UkTheme.Gold, heading: true, wrap: false);
        score.style.unityTextAlign = TextAnchor.MiddleCenter;
        w.Body.Add(score);
        var best = f.NewBest ? (f.PreviousBest > 0 ? $"New best! (was {f.PreviousBest:N0})" : "First score on this fight")
                             : $"Best: {f.PreviousBest:N0}";
        var bestLabel = UkControls.Text(best, 15, f.NewBest ? UkTheme.Ok : UkTheme.TextMuted, wrap: false);
        bestLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
        bestLabel.style.marginBottom = 8;
        w.Body.Add(bestLabel);
        w.Body.Add(UkControls.Divider());

        // the calls, in their own colours
        var grid = new VisualElement().Row();
        grid.style.flexWrap = Wrap.Wrap;
        grid.style.justifyContent = Justify.Center;
        grid.style.marginTop = 8;
        foreach (var call in new[] { Coach.Call.Perfect, Coach.Call.Good, Coach.Call.Dodge, Coach.Call.TooSoon, Coach.Call.TooSlow, Coach.Call.Miss,
                                     Coach.Call.GuardBroken, Coach.Call.Punish, Coach.Call.LatePunish, Coach.Call.MissedOpening })
        {
            var n = f.Counts[call];
            if (n == 0 && call is Coach.Call.GuardBroken or Coach.Call.LatePunish or Coach.Call.MissedOpening) continue;
            var (word, color, _, _) = Coach.Style[call];
            var cell = new VisualElement().Column().Pad(4, 10);
            cell.style.alignItems = Align.Center;
            cell.style.minWidth = 110;
            var count = UkControls.Text(n.ToString(), 24, n > 0 ? color : UkTheme.TextMuted, heading: true, wrap: false);
            var name = UkControls.Text(word, 13, n > 0 ? color : UkTheme.TextMuted, wrap: false);
            cell.Add(count);
            cell.Add(name);
            grid.Add(cell);
        }
        w.Body.Add(grid);

        var facts = UkControls.Text($"Best combo x{f.BestCombo}   ·   Health lost {f.DamageTaken:0} of {f.MaxHealth:0}   ·   {f.Seconds:0}s",
            14, UkTheme.TextBody, wrap: true);
        facts.style.unityTextAlign = TextAnchor.MiddleCenter;
        facts.style.marginTop = 6;
        w.Body.Add(facts);

        var go = UkControls.MakeButton("Continue", () => w.Close(), UkButtonKind.Primary);
        w.Footer.Add(UkControls.Spacer());
        w.Footer.Add(go);
        w.ShowFooter(true);                        // the Libs window hides its footer until asked
        w.Closed = () => { _window = null; after?.Invoke(); };
        LastShown = $"stars={f.Stars} rank={f.Rank} points={f.Points} won={f.Won} best={f.NewBest}";
        w.Open();
    }

    public static void Close() => _window?.Close();
}
