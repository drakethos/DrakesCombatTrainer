using System;
using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Libs.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;
using Move = DrakesCombatTrainer.Combos.Move;

namespace DrakesCombatTrainer;

/// <summary>
/// Combo practice: pick a combo (a starter, one you built from tiles, or one you recorded from your own moves), then do
/// it on the Trainer, who stands in as a dummy. Every move gets a call and the attempt a grade (ComboResults). Built from
/// DrakeModsLibs' UI Toolkit window and controls, sized by its content.
/// </summary>
internal static class ComboScreen
{
    private static UkWindow? _window;
    private static ArenaTrainer? _trainer;
    public static bool IsOpen => _window != null && _window.IsOpen;

    public static string SelectedId = Combos.BuiltIns[0].Id;
    public static bool MatchRhythm = true;
    public static readonly List<Move> Build = new();

    private static readonly Color Selected = new(0.88f, 0.68f, 0.31f);

    public static Color MoveColor(Move m) => m switch
    {
        Move.Light => new Color(0.95f, 0.78f, 0.3f),
        Move.Heavy => new Color(0.95f, 0.45f, 0.25f),
        Move.Block => new Color(0.45f, 0.7f, 1f),
        _ => new Color(0.5f, 0.9f, 0.5f),
    };

    public static void Open(ArenaTrainer? trainer)
    {
        if (trainer != null) _trainer = trainer;
        _window?.CloseSilent();
        var w = new UkWindow("dct_combo_practice", 860, UkWindow.DialogLayer, dim: true, draggable: false);
        _window = w;
        w.SetHeader("Combo practice", "Pick a combo, then do it on the Trainer. Every move is graded.");
        Rebuild();
        w.Footer.Add(UkControls.MakeButton("Close", () => w.Close(), UkButtonKind.Ghost));
        w.Footer.Add(UkControls.Spacer());
        w.Footer.Add(UkControls.MakeButton("Record my moves", () => { w.Close(); Record(); }, UkButtonKind.Secondary));
        var go = UkControls.MakeButton("PRACTICE!", () => { w.Close(); Practice(); }, UkButtonKind.Primary, 180);
        go.style.fontSize = 20;
        w.Footer.Add(go);
        w.ShowFooter(true);                        // the Libs window hides its footer until asked
        w.Closed = () => _window = null;
        w.Open();
    }

    public static void Close() => _window?.Close();

    public static Combos.Combo? SelectedCombo(Player? p) =>
        Combos.All(p).FirstOrDefault(c => c.Id == SelectedId) ?? Combos.BuiltIns[0];

    // ---- the page --------------------------------------------------------------------------------------------------------
    private static void Rebuild()
    {
        var w = _window;
        if (w == null) return;
        var p = Player.m_localPlayer;
        var all = Combos.All(p);
        if (all.All(c => c.Id != SelectedId)) SelectedId = all[0].Id;
        var best = p != null ? Combos.Bests(p) : new Dictionary<string, int>();
        w.Body.Clear();

        w.Body.Add(Heading("Combos"));
        var grid = new VisualElement().Row();
        grid.style.flexWrap = Wrap.Wrap;
        foreach (var c in all) grid.Add(ComboTile(c, c.Id == SelectedId, best));
        w.Body.Add(grid);

        var sel = SelectedCombo(p)!;
        if (sel.HasRhythm)
        {
            var mode = new UkSegmented("Match my rhythm", "As fast as the game allows");
            mode.SetIndex(MatchRhythm ? 0 : 1);
            mode.Changed = i => Set(() => MatchRhythm = i == 0);
            mode.Root.style.marginTop = 4;
            w.Body.Add(mode.Root);
        }
        if (!sel.BuiltIn && p != null)
        {
            var del = UkControls.MakeButton($"Delete \"{sel.Name}\"", () => Set(() => { Combos.RemoveOwn(p, sel.Id); SelectedId = Combos.BuiltIns[0].Id; }), UkButtonKind.Ghost);
            del.style.alignSelf = Align.FlexStart;
            del.style.marginTop = 4;
            w.Body.Add(del);
        }

        w.Body.Add(Heading("Build your own"));
        var moves = new VisualElement().Row();
        foreach (var m in new[] { Move.Light, Move.Heavy, Move.Block, Move.Dodge })
            moves.Add(MoveTile(m, () => Set(() => { if (Build.Count < Combos.MaxSteps) Build.Add(m); })));
        w.Body.Add(moves);
        var strip = new VisualElement().Row();
        strip.style.alignItems = Align.Center;
        strip.style.minHeight = 34;
        if (Build.Count == 0) strip.Add(Note("Click the moves in order. Light swings in a row chain (first, second, third swing)."));
        else Chips(strip, Build, 16);
        w.Body.Add(strip);
        var tools = new VisualElement().Row();
        tools.style.marginTop = 4;
        var undo = UkControls.MakeButton("Undo", () => Set(() => { if (Build.Count > 0) Build.RemoveAt(Build.Count - 1); }), UkButtonKind.Ghost);
        var clear = UkControls.MakeButton("Clear", () => Set(Build.Clear), UkButtonKind.Ghost);
        var save = UkControls.MakeButton("Save combo", () => Set(() =>
        {
            if (p == null || Build.Count < 2) return;
            var c = Combos.AddOwn(p, Build.ToList(), null);
            SelectedId = c.Id;
            Build.Clear();
        }), UkButtonKind.Secondary);
        undo.SetEnabled(Build.Count > 0);
        clear.SetEnabled(Build.Count > 0);
        save.SetEnabled(Build.Count >= 2 && p != null);
        tools.Add(undo);
        tools.Add(clear);
        tools.Add(save);
        w.Body.Add(tools);

        w.Body.Add(Note("Light swings chain: press the next one a moment early and the game holds it for half a second. " +
                        "Press too early and it's forgotten (TOO SOON!); too late and the chain starts over (CHAIN BROKEN)."));
    }

    private static void Set(Action change)
    {
        change();
        Rebuild();
    }

    // ---- building blocks -----------------------------------------------------------------------------------------------
    /// <summary>A combo card: name, its moves as coloured chips, your best. A Button, so it works with tests' "click".</summary>
    private static Button ComboTile(Combos.Combo c, bool on, Dictionary<string, int> best)
    {
        var b = new Button(() => Set(() => SelectedId = c.Id)) { text = c.Name };
        b.style.width = 262;
        b.style.minHeight = 92;
        b.style.marginRight = 8;
        b.style.marginBottom = 8;
        b.style.paddingTop = 6;
        b.style.paddingLeft = b.style.paddingRight = 8;
        b.style.flexDirection = FlexDirection.Column;
        b.style.alignItems = Align.FlexStart;
        b.style.backgroundColor = on ? UkTheme.Active : UkTheme.Raised;
        var border = on ? Selected : UkTheme.LineSoft;
        b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = border;
        b.style.borderTopWidth = b.style.borderBottomWidth = b.style.borderLeftWidth = b.style.borderRightWidth = on ? 2 : 1;
        b.style.borderTopLeftRadius = b.style.borderTopRightRadius = b.style.borderBottomLeftRadius = b.style.borderBottomRightRadius = UkTheme.Radius + 2;
        b.style.color = on ? UkTheme.Gold : UkTheme.Text;
        b.style.fontSize = 16;
        b.style.unityTextAlign = TextAnchor.UpperLeft;
        UkFonts.ApplyHeading(b);
        var pad = new VisualElement();                    // the Button draws its name at the top; the rest goes below it
        pad.style.height = 24;
        b.Add(pad);
        var chips = new VisualElement().Row();
        chips.style.flexWrap = Wrap.Wrap;
        Chips(chips, c.Steps, 12);
        b.Add(chips);
        var pct = best.TryGetValue(c.Id, out var v) ? v : best.TryGetValue(c.Id + "~fast", out var f) ? f : -1;
        var line = pct >= 0 ? $"Best {pct}%  {new string('★', ComboJudge.StarsFor(pct))}" : "Not tried yet";
        if (c.HasRhythm) line += "  ·  your rhythm";
        var lab = UkControls.Text(line, 13, pct >= 0 ? UkTheme.Gold : UkTheme.TextMuted, wrap: false);
        lab.style.marginTop = 4;
        b.Add(lab);
        return b;
    }

    private static Button MoveTile(Move m, Action add)
    {
        var b = new Button(add) { text = Combos.Short(m) };
        b.style.flexDirection = FlexDirection.Column;
        b.style.alignItems = Align.Center;
        b.style.justifyContent = Justify.FlexStart;
        b.style.width = 104;
        b.style.height = 92;
        b.style.marginRight = 8;
        b.style.paddingTop = 6;
        b.style.backgroundColor = UkTheme.Raised;
        var c = MoveColor(m);
        b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = c * new Color(1f, 1f, 1f, 0.7f);
        b.style.borderTopWidth = b.style.borderBottomWidth = b.style.borderLeftWidth = b.style.borderRightWidth = 1;
        b.style.borderBottomWidth = 3;
        b.style.borderTopLeftRadius = b.style.borderTopRightRadius = b.style.borderBottomLeftRadius = b.style.borderBottomRightRadius = UkTheme.Radius + 2;
        b.style.color = c;
        b.style.fontSize = 15;
        b.style.unityTextAlign = TextAnchor.LowerCenter;
        UkFonts.ApplyHeading(b);
        var tile = UkControls.IconTile(RentalSets.Icon(MoveIcon(m)), 48);
        tile.style.marginBottom = 4;
        b.Insert(0, tile);
        return b;
    }

    /// <summary>The picture for a move: your own weapon for swings, a shield for the guard, a cape for the roll.</summary>
    private static string MoveIcon(Move m)
    {
        var weapon = Player.m_localPlayer?.GetCurrentWeapon();
        var name = weapon != null && weapon.m_dropPrefab != null && weapon.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Shield ? weapon.m_dropPrefab.name : "SwordIron";
        return m switch
        {
            Move.Light => name,
            Move.Heavy => name,
            Move.Block => "ShieldBanded",
            _ => "CapeDeerHide",
        };
    }

    /// <summary>Moves as coloured chips with arrows between them.</summary>
    public static void Chips(VisualElement row, IList<Move> moves, int size)
    {
        for (var i = 0; i < moves.Count; i++)
        {
            if (i > 0)
            {
                var arrow = UkControls.Text("›", size + 2, UkTheme.TextMuted, wrap: false);
                arrow.style.marginLeft = arrow.style.marginRight = 3;
                row.Add(arrow);
            }
            row.Add(Chip(moves[i], size));
        }
    }

    public static VisualElement Chip(Move m, int size)
    {
        var c = MoveColor(m);
        var chip = new VisualElement();
        chip.style.backgroundColor = c * new Color(0.32f, 0.32f, 0.32f, 1f);
        chip.style.borderTopColor = chip.style.borderBottomColor = chip.style.borderLeftColor = chip.style.borderRightColor = c;
        chip.style.borderTopWidth = chip.style.borderBottomWidth = chip.style.borderLeftWidth = chip.style.borderRightWidth = 1;
        chip.style.borderTopLeftRadius = chip.style.borderTopRightRadius = chip.style.borderBottomLeftRadius = chip.style.borderBottomRightRadius = 4;
        chip.style.paddingLeft = chip.style.paddingRight = 6;
        chip.style.paddingTop = chip.style.paddingBottom = 1;
        chip.style.marginBottom = 2;
        chip.Add(UkControls.Text(Combos.Short(m).ToUpperInvariant(), size, c, heading: true, wrap: false));
        return chip;
    }

    private static Label Heading(string text)
    {
        var l = UkControls.Text(text.ToUpperInvariant(), 13, UkTheme.TextMuted, heading: true, wrap: false);
        l.style.marginTop = 12;
        l.style.marginBottom = 6;
        l.style.letterSpacing = 1.5f;
        return l;
    }

    private static Label Note(string text)
    {
        var l = UkControls.Text(text, 14, UkTheme.TextMuted);
        l.style.marginTop = 4;
        return l;
    }

    // ---- go ------------------------------------------------------------------------------------------------------------
    /// <summary>The combo as it will be judged: a recorded one without its rhythm when you asked for "as fast as you can".</summary>
    public static Combos.Combo AsPractised(Combos.Combo c) =>
        c.HasRhythm && !MatchRhythm ? new Combos.Combo { Id = c.Id + "~fast", Name = c.Name + " (fast)", Steps = c.Steps.ToList() } : c;

    public static void Practice()
    {
        var p = Player.m_localPlayer;
        if (p == null) return;
        var combo = AsPractised(SelectedCombo(p)!);
        ArenaSession.PracticeCombo(_trainer, combo);
        _trainer?.Say(combo.Steps.Count >= 4 ? "A long one. Breathe, then go." : "Whenever you're ready. I'll stand still.");
    }

    public static void Record()
    {
        ArenaSession.RecordCombo(_trainer);
        _trainer?.Say("Go on, show me. Pause when you're done.");
    }

    /// <summary>After a recording: back to the screen with your new combo picked.</summary>
    internal static void OnRecorded(Combos.Combo? c)
    {
        if (c != null) { SelectedId = c.Id; MatchRhythm = true; }
        ArenaSession.Instance?.StartCoroutine(ReopenSoon());
    }

    private static System.Collections.IEnumerator ReopenSoon()
    {
        yield return new WaitForSecondsRealtime(1.4f);
        Open(null);
    }
}
