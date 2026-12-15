// Copied from DrakeModsLibs UI/DrakeJudgment.cs @ d7577a9 by tools/vendor_libs.py. Edit there, then rerun.
using System.Collections.Generic;
using DrakesCombatTrainer.Libs.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace DrakesCombatTrainer.Libs.UI;

/// <summary>
/// Rhythm-game style call-outs ("PERFECT!", "GOOD", "TOO SOON!", "MISS"): a big outlined word that pops in a little above
/// the crosshair, holds, then floats up and fades, with an optional detail line and combo count under it. A new call
/// replaces the one on screen, like a dance-game judgment. Its own UI Toolkit panel draws above the HUD and never takes
/// clicks. Nothing is created until a mod calls <see cref="Show"/> (no cost for mods that never use it); sizes are layout
/// units at 1080p, so it scales with the screen.
/// </summary>
public static class DrakeJudgment
{
    private const float PopSeconds = 0.12f;
    private const float FloatPx = 40f;

    private static UkScreen? _screen;
    private static VisualElement? _stack;
    private static readonly List<(VisualElement View, float Born, float Life)> Live = new();

    /// <summary>Show a call-out. <paramref name="word"/> is the big text; <paramref name="detail"/> a small line under it;
    /// <paramref name="combo"/> above 1 adds "x3 COMBO". <paramref name="size"/> is the word's height in 1080p pixels.</summary>
    public static void Show(string word, Color color, string? detail = null, int combo = 0, float seconds = 1.1f, float size = 64f)
    {
        if (string.IsNullOrEmpty(word) || (ZNet.instance != null && ZNet.instance.IsDedicated())) return;
        Ensure();
        foreach (var (view, _, _) in Live) view.RemoveFromHierarchy();   // one judgment at a time
        Live.Clear();

        var box = new VisualElement { pickingMode = PickingMode.Ignore };
        box.style.alignItems = Align.Center;
        box.Add(Word(word, color, size));
        if (!string.IsNullOrEmpty(detail)) box.Add(Line(detail!, new Color(1f, 0.96f, 0.88f), size * 0.32f));
        if (combo > 1) box.Add(Line($"x{combo} COMBO", Color.Lerp(color, Color.white, 0.4f), size * 0.38f));
        box.style.scale = new Scale(new Vector3(1.35f, 1.35f, 1f));
        _stack!.Add(box);
        Live.Add((box, Time.unscaledTime, seconds));
    }

    /// <summary>Removes whatever is showing.</summary>
    public static void Clear()
    {
        foreach (var (view, _, _) in Live) view.RemoveFromHierarchy();
        Live.Clear();
    }

    /// <summary>The word on screen now, or "" (tests read it).</summary>
    public static string Current => Live.Count > 0 && Live[0].View.childCount > 0 && Live[0].View[0] is Label l ? l.text : "";

    private static Label Word(string text, Color color, float size)
    {
        var l = UkControls.Text(text, Mathf.RoundToInt(size), color, heading: true, wrap: false);
        l.pickingMode = PickingMode.Ignore;
        l.style.unityFontStyleAndWeight = FontStyle.Bold;
        l.style.unityTextOutlineColor = new Color(0.05f, 0.03f, 0.02f, 0.95f);
        l.style.unityTextOutlineWidth = 0.22f;
        l.style.unityTextAlign = TextAnchor.MiddleCenter;
        return l;
    }

    private static Label Line(string text, Color color, float size)
    {
        var l = UkControls.Text(text, Mathf.Max(14, Mathf.RoundToInt(size)), color, heading: true, wrap: false);
        l.pickingMode = PickingMode.Ignore;
        l.style.unityTextOutlineColor = new Color(0.05f, 0.03f, 0.02f, 0.9f);
        l.style.unityTextOutlineWidth = 0.18f;
        l.style.unityTextAlign = TextAnchor.MiddleCenter;
        l.style.marginTop = 2;
        return l;
    }

    private static void Ensure()
    {
        if (_screen != null) return;
        _screen = UkScreen.Create("drake_judgment", UkScreen.MessageSorting - 1);
        _stack = new VisualElement { pickingMode = PickingMode.Ignore };
        _stack.style.position = Position.Absolute;
        _stack.style.left = _stack.style.right = 0;
        _stack.style.top = new Length(26f, LengthUnit.Percent);      // a little above the crosshair, clear of the HUD
        _stack.style.alignItems = Align.Center;
        _screen.Root.Add(_stack);
        _stack.schedule.Execute(Tick).Every(16);
    }

    private static void Tick()
    {
        var now = Time.unscaledTime;
        for (var i = Live.Count - 1; i >= 0; i--)
        {
            var (view, born, life) = Live[i];
            var t = now - born;
            if (t >= life) { view.RemoveFromHierarchy(); Live.RemoveAt(i); continue; }
            // pop: 1.35 -> 1.0 quickly; then hold; the last 40% floats up and fades
            var pop = Mathf.Clamp01(t / PopSeconds);
            var s = Mathf.Lerp(1.35f, 1f, 1f - (1f - pop) * (1f - pop));
            view.style.scale = new Scale(new Vector3(s, s, 1f));
            var fade = Mathf.InverseLerp(life * 0.6f, life, t);
            view.style.opacity = 1f - fade;
            view.style.translate = new Translate(0f, -FloatPx * fade);
        }
    }
}
