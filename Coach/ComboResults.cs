using System.Linq;
using DrakesCombatTrainer.Libs.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace DrakesCombatTrainer;

/// <summary>
/// The card after a combo attempt: stars, rank and score, then every move with its call, its timing and whether the swing
/// landed. Again (same combo, armed at once), Change combo, or Done. Built from DrakeModsLibs' UI Toolkit.
/// </summary>
internal static class ComboResults
{
    private static UkWindow? _window;
    public static bool IsOpen => _window != null && _window.IsOpen;
    public static string LastShown = "";

    private static readonly Color StarOn = new(1f, 0.82f, 0.18f);
    private static readonly Color StarOff = new(0.35f, 0.3f, 0.24f);

    public static void Show(ComboJudge.Result r)
    {
        _window?.CloseSilent();
        var w = new UkWindow("dct_combo_results", 600, UkWindow.DialogLayer, dim: true, draggable: false);
        _window = w;
        w.SetHeader(r.Stars >= 5 ? "Flawless!" : r.Percent >= 70 ? "Nicely done" : "Again!", r.Combo.Name);

        var top = new VisualElement().Row().Pad(4, 0);
        top.style.justifyContent = Justify.Center;
        top.style.alignItems = Align.Center;
        for (var i = 0; i < 5; i++)
        {
            var star = UkControls.Text("★", 42, i < r.Stars ? StarOn : StarOff, heading: true, wrap: false);
            star.style.unityTextOutlineColor = new Color(0f, 0f, 0f, 0.8f);
            star.style.unityTextOutlineWidth = 0.15f;
            top.Add(star);
        }
        var rank = UkControls.Text(r.Rank, 64, FightResults.RankColor(r.Rank), heading: true, wrap: false);
        rank.style.unityFontStyleAndWeight = FontStyle.Bold;
        rank.style.unityTextOutlineColor = new Color(0f, 0f, 0f, 0.9f);
        rank.style.unityTextOutlineWidth = 0.2f;
        rank.style.marginLeft = 24;
        top.Add(rank);
        w.Body.Add(top);

        var score = UkControls.Text($"{r.Percent}%", 30, UkTheme.Gold, heading: true, wrap: false);
        score.style.unityTextAlign = TextAnchor.MiddleCenter;
        w.Body.Add(score);
        var best = r.NewBest ? (r.PreviousBest >= 0 ? $"New best! (was {r.PreviousBest}%)" : "First score on this combo") : $"Best: {r.PreviousBest}%";
        var bestLabel = UkControls.Text(best + (r.Swings > 0 ? $"   ·   {r.SwingsHit} of {r.Swings} swings landed" : ""), 15,
                                        r.NewBest ? UkTheme.Ok : UkTheme.TextMuted, wrap: false);
        bestLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
        bestLabel.style.marginBottom = 8;
        w.Body.Add(bestLabel);
        w.Body.Add(UkControls.Divider());

        // move by move
        for (var i = 0; i < r.Steps.Count; i++)
        {
            var s = r.Steps[i];
            var (word, color, points) = ComboJudge.Style[s.Call];
            var row = new VisualElement().Row().Pad(3, 6);
            row.style.alignItems = Align.Center;
            var n = UkControls.Text($"{i + 1}", 15, UkTheme.TextMuted, heading: true, wrap: false);
            n.style.width = 26;
            row.Add(n);
            var chipBox = new VisualElement();
            chipBox.style.width = 92;
            chipBox.style.alignItems = Align.FlexStart;
            chipBox.Add(ComboScreen.Chip(s.Expected, 13));
            row.Add(chipBox);
            var call = UkControls.Text(word, 18, color, heading: true, wrap: false);
            call.style.width = 160;
            row.Add(call);
            var timing = s.Act != null && s.Call is not ComboJudge.Call.Wrong && i > 0 ? (s.Error >= 0f ? "+" : "") + s.Error.ToString("0.00") + "s" : "";
            var detail = s.Call switch
            {
                ComboJudge.Call.Wrong or ComboJudge.Call.ChainBroken or ComboJudge.Call.TooSoon or ComboJudge.Call.Miss => s.Detail,
                _ => timing,
            };
            var d = UkControls.Text(detail, 14, UkTheme.TextBody);
            d.style.flexGrow = 1;
            d.style.flexShrink = 1;
            row.Add(d);
            if (s.Act != null && s.Did is Combos.Move.Light or Combos.Move.Heavy)
            {
                var hit = s.Act.Hits > 0;
                var h = UkControls.Text(hit ? $"HIT {s.Act.Damage:0}" : "whiff", 14, hit ? UkTheme.Ok : UkTheme.TextMuted, heading: true, wrap: false);
                h.style.width = 84;
                h.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(h);
            }
            else row.Add(new VisualElement { style = { width = 84 } });
            w.Body.Add(row);
        }

        var tip = Tip(r);
        if (tip.Length > 0)
        {
            var t = UkControls.Text(tip, 14, UkTheme.TextMuted);
            t.style.marginTop = 8;
            w.Body.Add(t);
        }
        if (r.GuardRolls > 0)
        {
            var t = UkControls.Text(DodgeKeyTip, 14, UkTheme.TextMuted);
            t.style.marginTop = 6;
            w.Body.Add(t);
        }

        w.Footer.Add(UkControls.MakeButton("Done", () => { w.Close(); ArenaSession.EndCombo(); }, UkButtonKind.Ghost));
        w.Footer.Add(UkControls.Spacer());
        w.Footer.Add(UkControls.MakeButton("Change combo", () => { w.Close(); ComboJudge.Stop(); ComboScreen.Open(null); }, UkButtonKind.Secondary));
        var again = UkControls.MakeButton("Again", () => { w.Close(); ComboJudge.Arm(r.Combo); }, UkButtonKind.Primary, 150);
        again.style.fontSize = 19;
        w.Footer.Add(again);
        w.ShowFooter(true);                        // the Libs window hides its footer until asked
        w.Closed = () => _window = null;
        LastShown = r.Summary + $" guardRolls={r.GuardRolls}";
        w.Open();
    }

    public const string DodgeKeyTip =
        "Tip: you rolled from your guard (block + jump), which counts as a roll here. You can roll without guarding: " +
        "set a Dodge key in Settings > Controls.";

    /// <summary>One line on what cost the most.</summary>
    private static string Tip(ComboJudge.Result r)
    {
        var worst = r.Steps.Select(s => s.Call).Where(c => c is not ComboJudge.Call.Perfect and not ComboJudge.Call.Good)
            .GroupBy(c => c).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        return worst switch
        {
            ComboJudge.Call.TooSoon => "Your press came so early the game forgot it. Press the next swing as the blade comes through, not right after you start.",
            ComboJudge.Call.ChainBroken => "The chain started over: the next swing has to come right after the last one, or the game resets to the first swing.",
            ComboJudge.Call.TooSlow or ComboJudge.Call.Late => "There's a gap. Press the next move a moment early: the game holds it and fires it the instant it can.",
            ComboJudge.Call.Early => "You're ahead of your own rhythm. Wait for the beat you recorded.",
            ComboJudge.Call.Wrong => "A move came out different. Slow down and get the order right first; speed comes after.",
            ComboJudge.Call.Miss => "The combo stopped short. Keep going to the last move, even when one goes wrong.",
            _ => r.Swings > r.SwingsHit ? "Clean timing. Now make every swing land: stand closer." : "",
        };
    }

    public static void Close() => _window?.Close();
}
