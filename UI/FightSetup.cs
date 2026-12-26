using System;
using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Config;
using DrakesCombatTrainer.Libs.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace DrakesCombatTrainer;

/// <summary>
/// The fight setup screen: everything about the next fight on one page, picked from tiles with the game's own icons
/// instead of a chain of menus. Who you fight (the Trainer, a Bjorn fighter, monsters), how good they are, what era their
/// gear (or the monsters) come from, and what you wear: your own kit or borrowed gear of any era you have opened.
/// Built from DrakeModsLibs' UI Toolkit window and controls, sized by its content.
/// </summary>
internal static class FightSetup
{
    public enum Opponent { Trainer, Bjorn, Monsters }

    internal sealed class State
    {
        public Opponent Who = Opponent.Bjorn;
        public string Difficulty = "Fighter";
        public string TheirEra = "";
        public string Biome = "";
        public string Monster = "", MonsterLabel = "";
        public int Count = 1, Stars;
        public bool Borrow;
        public string GearEra = "", Kind = "";
        /// <summary>A mixed fight: kinds of monster with a count each (empty: just <see cref="Monster"/> x <see cref="Count"/>).</summary>
        public List<(string Prefab, string Label, int Count)> Lineup = new();

        public int LineupTotal => Lineup.Sum(e => e.Count);
        public string MonstersText => Lineup.Count > 0 ? string.Join(", ", Lineup.Select(e => $"{e.Count} x {e.Label}")) : $"{Count} x {MonsterLabel}";

        public string Summary => Who switch
        {
            Opponent.Trainer => $"the Trainer ({Difficulty}, {TheirEra} blows)",
            Opponent.Bjorn => $"a Bjorn fighter ({Difficulty}, {TheirEra} kit)",
            _ => $"{MonstersText}{(Stars > 0 ? $" {Stars}*" : "")}",
        } + (Borrow ? $"; you borrow {GearEra}: {Kind}" : "; your own gear");
    }

    public static State Current = new();
    public static State? Last;
    private static UkWindow? _window;
    private static ScrollView? _page;
    private static ArenaTrainer? _trainer;
    public static bool IsOpen => _window != null && _window.IsOpen;

    private static readonly Color Selected = new(0.88f, 0.68f, 0.31f);

    public static void Open(ArenaTrainer trainer)
    {
        _trainer = trainer;
        var p = Player.m_localPlayer;
        Normalise(p);
        _window?.CloseSilent();
        var w = new UkWindow("dct_fight_setup", 1040, UkWindow.DialogLayer, dim: true, draggable: false);
        _window = w;
        w.SetHeader("Set up a fight", "Pick who, how tough, and what everyone wears.");
        _page = ScrollPage.Make(820);
        w.Body.Add(_page);
        Rebuild();
        w.Footer.Add(UkControls.MakeButton("Cancel", () => w.Close(), UkButtonKind.Ghost));
        w.Footer.Add(UkControls.Spacer());
        w.Footer.Add(UkControls.MakeButton("Just gear up", () => { Apply(startFight: false); w.Close(); }, UkButtonKind.Secondary));
        var fight = UkControls.MakeButton("FIGHT!", () => { Apply(startFight: true); w.Close(); }, UkButtonKind.Primary, 180);
        fight.style.fontSize = 20;
        w.Footer.Add(fight);
        w.ShowFooter(true);                        // the Libs window hides its footer until asked
        w.Closed = () => _window = null;
        w.Open();
    }

    public static void Close() => _window?.Close();

    /// <summary>Keeps every choice inside what this player has opened (eras, biomes, monsters, weapon kinds).</summary>
    public static void Normalise(Player? p)
    {
        var s = Current;
        var eras = RentalSets.Eras(p);
        if (eras.Count == 0) eras.Add("Meadows");
        if (!eras.Contains(s.TheirEra)) s.TheirEra = eras.Last();
        if (!eras.Contains(s.GearEra)) s.GearEra = eras.Last();
        var kinds = RentalSets.KindsFor(s.GearEra);
        if (!kinds.Contains(s.Kind)) s.Kind = kinds.First();
        var biomes = ArenaFoes.Open(p);
        var biome = biomes.FirstOrDefault(b => b.Name == s.Biome) ?? biomes.Last();
        s.Biome = biome.Name;
        var foes = Choices(biome, p);
        if (foes.Count > 0 && foes.All(f => f.Prefab != s.Monster)) { s.Monster = foes[0].Prefab; s.MonsterLabel = foes[0].Label; }
        var diffs = TrainerSettings.Difficulties().ToList();
        if (diffs.All(f => f.Name != s.Difficulty)) s.Difficulty = diffs.FirstOrDefault(f => f.Name == "Fighter")?.Name ?? diffs[0].Name;
        var boss = ArenaFoes.IsBoss(s.Monster);
        s.Count = Mathf.Clamp(s.Count, 1, boss ? 1 : TrainerSettings.MaxMonstersPerFight.Value);
        s.Stars = Mathf.Clamp(s.Stars, 0, boss ? 0 : TrainerSettings.MaxMonsterStars.Value);
        if (!TrainerSettings.AllowBorrowedGear.Value) s.Borrow = false;

        // the line-up: only monsters this player may fight, never past the fight limit
        var open = ArenaFoes.Open(p).SelectMany(b => Choices(b, p)).Where(c => !c.Boss).Select(c => c.Prefab).ToHashSet();
        s.Lineup.RemoveAll(e => !open.Contains(e.Prefab));
        var room = TrainerSettings.MaxMonstersPerFight.Value;
        for (var i = 0; i < s.Lineup.Count; i++)
        {
            var n = Math.Min(s.Lineup[i].Count, room);
            s.Lineup[i] = (s.Lineup[i].Prefab, s.Lineup[i].Label, n);
            room -= n;
        }
        s.Lineup.RemoveAll(e => e.Count <= 0);
    }

    /// <summary>What you may pick in a biome: its monsters the game has, then its boss once open.</summary>
    public static List<(string Prefab, string Label, bool Boss)> Choices(ArenaFoes.Biome biome, Player? p)
    {
        bool Has(string prefab) => ZNetScene.instance == null || ZNetScene.instance.GetPrefab(prefab) != null;
        var list = biome.Foes.Where(f => Has(f.Prefab)).Select(f => (f.Prefab, f.Label, false)).ToList();
        list.AddRange(biome.Bosses.Where(b => Has(b.Prefab) && ArenaFoes.BossOpen(b, p)).Select(b => (b.Prefab, b.Label, true)));
        return list;
    }

    // ---- the page --------------------------------------------------------------------------------------------------------
    private static void Rebuild()
    {
        Fill();
        if (_page != null) ScrollPage.Settle(_page);
    }

    private static void Fill()
    {
        var w = _window;
        if (w == null || _page is not { } page) return;
        var p = Player.m_localPlayer;
        Normalise(p);
        var s = Current;
        page.Clear();

        // who
        page.Add(Heading("Opponent"));
        var who = new VisualElement().Row();
        who.Add(Tile("The Trainer", RentalSets.Icon("THSwordKrom"), s.Who == Opponent.Trainer, () => Set(() => s.Who = Opponent.Trainer), 120));
        who.Add(Tile("Bjorn fighter", RentalSets.Icon(RentalSets.FighterKit(s.TheirEra).Items.FirstOrDefault()?.Prefab ?? "SwordBronze"), s.Who == Opponent.Bjorn, () => Set(() => s.Who = Opponent.Bjorn), 120));
        who.Add(Tile("Monsters", RentalSets.Icon(TrophyFor(s.Monster)) ?? RentalSets.Icon("TrophyBoar"), s.Who == Opponent.Monsters, () => Set(() => s.Who = Opponent.Monsters), 120));
        page.Add(who);

        if (s.Who == Opponent.Monsters) MonsterSection(p, s, page);
        else FighterSection(p, s, page);

        // you
        page.Add(Heading("Your gear"));
        if (!TrainerSettings.AllowBorrowedGear.Value)
        {
            page.Add(Note("Bring your own: this server doesn't lend gear. You fight in what you're wearing."));
            if (RentalLayer.Active) page.Add(Note($"You're wearing borrowed {RentalLayer.SetLabel}: it goes back before the fight."));
            return;
        }
        var mode = new UkSegmented("My own gear", "Borrow gear");
        mode.SetIndex(s.Borrow ? 1 : 0);
        mode.Changed = i => Set(() => s.Borrow = i == 1);
        page.Add(mode.Root);
        if (s.Borrow)
        {
            page.Add(EraPicker(p, s.GearEra, e => Set(() => s.GearEra = e)));
            var kinds = new VisualElement().Row();
            kinds.style.flexWrap = Wrap.Wrap;
            foreach (var k in RentalSets.KindsFor(s.GearEra))
            {
                var first = RentalSets.ForEra(s.GearEra, k).Items.FirstOrDefault()?.Prefab ?? "";
                kinds.Add(Tile(k, RentalSets.Icon(first), s.Kind == k, () => Set(() => s.Kind = k), 104, 44));
            }
            page.Add(kinds);
            page.Add(KitRow(RentalSets.ForEra(s.GearEra, s.Kind), TrainerSettings.BorrowFood.Value
                ? "Plus the era's armour and three meals. It all stays in the arena." : "Plus the era's armour (bring your own food). It all stays in the arena."));
        }
        else if (RentalLayer.Active)
            page.Add(Note($"You're wearing borrowed {RentalLayer.SetLabel}: fighting in your own gear gives it back first."));
    }

    private static void FighterSection(Player? p, State s, VisualElement body)
    {
        body.Add(Heading("Difficulty"));
        var names = TrainerSettings.Difficulties().Select(f => f.Name).ToArray();
        var diff = new UkSegmented(names);
        diff.SetIndex(Array.IndexOf(names, s.Difficulty));
        diff.Changed = i => Set(() => s.Difficulty = names[i]);
        body.Add(diff.Root);
        var prof = FighterProfile.Get(s.Difficulty);
        body.Add(Note($"{prof.Blurb}  Reacts in about {prof.Reaction:0.00}s (never under {FighterProfile.MinReaction:0.00}s), parries {prof.Parry:P0} of what it reads."));

        body.Add(Heading(s.Who == Opponent.Trainer ? "Hits like a foe of" : "Their gear"));
        body.Add(EraPicker(p, s.TheirEra, e => Set(() => s.TheirEra = e)));
        if (s.Who == Opponent.Bjorn) body.Add(KitRow(RentalSets.FighterKit(s.TheirEra), null));
        else body.Add(Note($"He keeps his own sword and scale armor; his blows are held to what a tough {s.TheirEra} foe deals ({ArenaFoes.SparHitFor(s.TheirEra):0} raw)."));
    }

    private static void MonsterSection(Player? p, State s, VisualElement body)
    {
        body.Add(Heading("Biome"));
        var biomes = ArenaFoes.Open(p).Select(b => b.Name).ToArray();
        var seg = new UkSegmented(biomes);
        seg.SetIndex(Math.Max(0, Array.IndexOf(biomes, s.Biome)));
        seg.Changed = i => Set(() => { s.Biome = biomes[i]; s.Monster = ""; });
        body.Add(seg.Root);

        var biome = ArenaFoes.Biomes.First(b => b.Name == s.Biome);
        var grid = new VisualElement().Row();
        grid.style.flexWrap = Wrap.Wrap;
        foreach (var (prefab, label, boss) in Choices(biome, p))
            grid.Add(Tile(boss ? $"★ {label}" : label, RentalSets.Icon(TrophyFor(prefab)), s.Monster == prefab, () => Set(() => { s.Monster = prefab; s.MonsterLabel = label; }), 104, 48));
        body.Add(grid);
        if (ArenaFoes.IsBoss(s.Monster))
        {
            body.Add(Note(TrainerSettings.BossKillCredit.Value
                ? $"{s.MonsterLabel}, one at a time. A kill here counts like the real thing."
                : $"{s.MonsterLabel}, one at a time. A practice kill: no key, no trophy, no kill record."));
            return;
        }

        var row = new VisualElement().Row();
        row.style.marginTop = 6;
        row.Add(Label("How many", 16));
        var count = new UkStepper(1, TrainerSettings.MaxMonstersPerFight.Value, s.Count);
        count.Changed = v => s.Count = v;                     // no rebuild: the stepper shows its own value
        count.Root.style.marginLeft = 10;
        count.Root.style.marginRight = 30;
        row.Add(count.Root);
        if (TrainerSettings.MaxMonsterStars.Value > 0)
        {
            row.Add(Label("Stars", 16));
            var stars = new UkSegmented(new[] { "None", "★", "★★" }.Take(TrainerSettings.MaxMonsterStars.Value + 1).ToArray());
            stars.SetIndex(s.Stars);
            stars.Changed = i => s.Stars = i;
            stars.Root.style.marginLeft = 10;
            stars.Root.style.width = 260;              // a segmented control in a row needs a width, or it squeezes to one letter
            row.Add(stars.Root);
        }
        body.Add(row);

        // mix and match: add the pick to a line-up (different monsters in one fight)
        var max = TrainerSettings.MaxMonstersPerFight.Value;
        var lineRow = new VisualElement().Row();
        lineRow.style.marginTop = 6;
        lineRow.style.flexWrap = Wrap.Wrap;
        var add = UkControls.MakeButton(s.Lineup.Count == 0 ? "+ Add to line-up" : "+ Add", () => Set(() => AddToLineup(s)), UkButtonKind.Secondary);
        add.SetEnabled(s.LineupTotal < max && s.Monster.Length > 0);
        lineRow.Add(add);
        foreach (var e in s.Lineup.ToList())
        {
            var chip = UkControls.MakeButton($"{e.Count} x {e.Label}  ✕", () => Set(() => s.Lineup.Remove(e)), UkButtonKind.Ghost);
            chip.style.marginLeft = 6;
            lineRow.Add(chip);
        }
        if (s.Lineup.Count > 0)
        {
            var clear = UkControls.MakeButton("Clear", () => Set(() => s.Lineup.Clear()), UkButtonKind.Ghost);
            clear.style.marginLeft = 6;
            lineRow.Add(clear);
        }
        body.Add(lineRow);
        body.Add(Note(s.Lineup.Count > 0
            ? $"FIGHT! sends your line-up ({s.LineupTotal} of {max}). Click one to take it out."
            : $"Mix it up: pick a monster and how many, add it, then pick another (up to {max} in all)."));
    }

    /// <summary>Adds the picked monster and count to the line-up (merged with the same kind; never past the fight limit).</summary>
    public static void AddToLineup(State s)
    {
        if (s.Monster.Length == 0 || ArenaFoes.IsBoss(s.Monster)) return;
        var room = TrainerSettings.MaxMonstersPerFight.Value - s.LineupTotal;
        var n = Math.Min(s.Count, room);
        if (n <= 0) return;
        var i = s.Lineup.FindIndex(e => e.Prefab == s.Monster);
        if (i >= 0) s.Lineup[i] = (s.Monster, s.MonsterLabel, s.Lineup[i].Count + n);
        else s.Lineup.Add((s.Monster, s.MonsterLabel, n));
    }

    // ---- building blocks -----------------------------------------------------------------------------------------------
    private static void Set(Action change)
    {
        change();
        Rebuild();
    }

    private static VisualElement EraPicker(Player? p, string current, Action<string> pick)
    {
        var eras = RentalSets.Eras(p).ToArray();
        var seg = new UkSegmented(eras);
        seg.SetIndex(Math.Max(0, Array.IndexOf(eras, current)));
        seg.Changed = i => pick(eras[i]);
        return seg.Root;
    }

    /// <summary>A row of item icons: what a kit holds.</summary>
    private static VisualElement KitRow(RentalSets.Set kit, string? note)
    {
        var col = new VisualElement().Column();
        var row = new VisualElement().Row();
        row.style.marginTop = 6;
        foreach (var item in kit.Items)
        {
            var tile = UkControls.IconTile(RentalSets.Icon(item.Prefab), 46);
            tile.style.marginRight = 6;
            row.Add(tile);
        }
        col.Add(row);
        if (note != null) col.Add(Note(note));
        return col;
    }

    /// <summary>A picture tile you click to choose (a Button, so it works with the keyboard and with tests' "click").</summary>
    private static Button Tile(string label, Sprite? icon, bool on, Action pick, float width, float iconSize = 60)
    {
        var b = new Button(pick) { text = label };
        b.style.flexDirection = FlexDirection.Column;
        b.style.alignItems = Align.Center;
        b.style.justifyContent = Justify.FlexStart;     // icon at the top; the Button draws its label along the bottom
        b.style.width = width;
        b.style.height = iconSize + 40;
        b.style.marginRight = 8;
        b.style.marginBottom = 8;
        b.style.paddingTop = 6;
        b.style.backgroundColor = on ? UkTheme.Active : UkTheme.Raised;
        var border = on ? Selected : UkTheme.LineSoft;
        b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = border;
        b.style.borderTopWidth = b.style.borderBottomWidth = b.style.borderLeftWidth = b.style.borderRightWidth = on ? 2 : 1;
        b.style.borderTopLeftRadius = b.style.borderTopRightRadius = b.style.borderBottomLeftRadius = b.style.borderBottomRightRadius = UkTheme.Radius + 2;
        b.style.color = on ? UkTheme.Gold : UkTheme.TextBody;
        b.style.fontSize = 14;
        b.style.whiteSpace = WhiteSpace.Normal;
        b.style.unityTextAlign = TextAnchor.LowerCenter;
        UkFonts.ApplyHeading(b);
        var tile = UkControls.IconTile(icon, iconSize);
        tile.style.marginBottom = 4;
        b.Insert(0, tile);
        return b;
    }

    private static Label Heading(string text)
    {
        var l = UkControls.Text(text.ToUpperInvariant(), 13, UkTheme.TextMuted, heading: true, wrap: false);
        l.style.marginTop = 12;
        l.style.marginBottom = 6;
        l.style.letterSpacing = 1.5f;
        return l;
    }

    private static Label Label(string text, int size) => UkControls.Text(text, size, UkTheme.TextBody, wrap: false);

    private static Label Note(string text)
    {
        var l = UkControls.Text(text, 14, UkTheme.TextMuted);
        l.style.marginTop = 4;
        return l;
    }

    /// <summary>The trophy that pictures a monster (most are "Trophy" + its prefab; a few differ).</summary>
    public static string TrophyFor(string prefab) => prefab switch
    {
        "Greydwarf_Elite" => "TrophyGreydwarfBrute",
        "Greydwarf_Shaman" => "TrophyGreydwarfShaman",
        "Troll" => "TrophyFrostTroll",
        "Draugr_Elite" => "TrophyDraugrElite",
        "StoneGolem" => "TrophySGolem",
        "Fenring_Cultist" => "TrophyCultist",
        "BlobTar" => "TrophyGrowth",
        "Dverger" => "TrophyDvergr",
        "Charred_Melee" => "TrophyCharredMelee",
        "BlobLava" => "TrophyBlob",
        "Greyling" => "TrophyGreydwarf",
        "gd_king" => "TrophyTheElder",
        "GoblinKing" => "TrophyGoblinKing",
        "Bonemass" => "TrophyBonemass",
        "Skeleton_Poison" => "TrophySkeletonPoison",
        "Draugr_Ranged" => "TrophyDraugr",
        "BlobElite" => "TrophyBlob",
        "GoblinArcher" => "TrophyGoblin",
        "GoblinBrute" => "TrophyGoblinBrute",
        "Charred_Archer" => "TrophyCharredArcher",
        "Charred_Mage" => "TrophyCharredMage",
        "Charred_Twitcher" => "TrophyCharredMelee",
        "SeekerBrute" => "TrophySeekerBrute",
        "DvergerMage" => "TrophyDvergr",
        "Unbjorn" => "TrophyBjornUndead",
        "Dragon" => "TrophyDragonQueen",
        "Bat" => "TrophyHatchling",              // no trophy of its own
        "SeekerBrood" => "TrophySeeker",         // no trophy of its own
        _ => "Trophy" + prefab,
    };

    // ---- go ------------------------------------------------------------------------------------------------------------
    /// <summary>Puts the gear choice into effect, then (unless just gearing up) starts the fight.</summary>
    public static void Apply(bool startFight)
    {
        var p = Player.m_localPlayer;
        if (p == null || _trainer == null) return;
        Normalise(p);
        var s = Current;
        if (s.Borrow)
        {
            var set = RentalSets.ForEra(s.GearEra, s.Kind);
            if (!RentalLayer.Active || RentalLayer.SetLabel != set.Label) ArenaSession.BorrowSet(set);
        }
        else if (RentalLayer.Active) ArenaSession.GiveBack();
        if (!startFight) { _trainer.Say(s.Borrow ? "There. Don't scratch it, and it stays here." : "Your own kit, then."); return; }
        Last = new State { Who = s.Who, Difficulty = s.Difficulty, TheirEra = s.TheirEra, Biome = s.Biome, Monster = s.Monster, MonsterLabel = s.MonsterLabel,
                           Count = s.Count, Stars = s.Stars, Borrow = s.Borrow, GearEra = s.GearEra, Kind = s.Kind, Lineup = s.Lineup.ToList() };
        Start(s, _trainer);
    }

    /// <summary>Starts the fight after the countdown (FightCountdown).</summary>
    public static void Start(State s, ArenaTrainer trainer) => ArenaSession.WithCountdown(() =>
    {
        switch (s.Who)
        {
            case Opponent.Trainer: ArenaSession.FightTrainer(trainer, s.Difficulty, s.TheirEra); break;
            case Opponent.Bjorn: ArenaSession.FightBjorn(s.Difficulty, s.TheirEra); trainer.Say("Here he comes!"); break;
            default:
                if (s.Lineup.Count > 0 && !ArenaFoes.IsBoss(s.Monster)) ArenaSession.FightLineup(s.Lineup, s.Stars);   // a boss pick: the boss, alone
                else ArenaSession.FightMonsters(s.Monster, s.MonsterLabel, s.Count, s.Stars);
                trainer.Say("Here they come!");
                break;
        }
    });
}
