using System;
using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Config;
using DrakesCombatTrainer.Libs.UI;
using DrakesCombatTrainer.Libs.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace DrakesCombatTrainer;

/// <summary>
/// Trainer tokens and what they buy. Missions pay tokens (TokenRewardPercent scales them; 0 turns rewards and the shop
/// off). The Trainer trades them for swag: cosmetic hats, capes and clothes, cheap enough to collect; and a few useful
/// things, priced high, that never reach past the biomes you have opened (no spoilers, no skipping progression). Tokens
/// live on the character (Player.m_customData), like mission progress. Names the game doesn't have are left off the list.
/// </summary>
internal static class TrainerShop
{
    internal sealed class Ware
    {
        public string Prefab = "", Label = "", Blurb = "";
        public int Price, Count = 1;
        public bool Swag = true;
        /// <summary>Listed once this biome is open ("" = always).</summary>
        public string Biome = "";
    }

    public static readonly Ware[] Wares =
    {
        // swag: looks, not power
        new() { Prefab = "HelmetYule", Label = "Yule hat", Price = 25, Blurb = "Festive. Smells faintly of mead." },
        new() { Prefab = "HelmetPointyHat", Label = "Pointy hat", Price = 30, Blurb = "Every wizard needs one." },
        new() { Prefab = "HelmetMidsummerCrown", Label = "Midsummer crown", Price = 35, Blurb = "Flowers for the fighter." },
        new() { Prefab = "HelmetHat1", Label = "Hildir's hat", Price = 40, Blurb = "Fashion from the road." },
        new() { Prefab = "HelmetHat5", Label = "Fancy hat", Price = 40, Blurb = "Turn heads in the longhouse." },
        new() { Prefab = "ArmorTunic1", Label = "Fine tunic", Price = 50, Blurb = "Dress for the victory feast." },
        new() { Prefab = "ArmorDress1", Label = "Fine dress", Price = 50, Blurb = "Dress for the victory feast." },
        new() { Prefab = "HelmetOdin", Label = "Hood of Odin", Price = 120, Blurb = "Wear it and they'll whisper." },
        new() { Prefab = "CapeOdin", Label = "Cape of Odin", Price = 150, Blurb = "The arena's finest. Earned, not given." },
        // useful: you'll pay for it
        new() { Prefab = "MeadHealthMinor", Label = "Minor healing mead x3", Count = 3, Price = 60, Swag = false, Blurb = "A swig between rounds." },
        new() { Prefab = "MeadStaminaMinor", Label = "Minor stamina mead x3", Count = 3, Price = 60, Swag = false, Blurb = "Keep swinging." },
        new() { Prefab = "MeadHealthMedium", Label = "Medium healing mead x3", Count = 3, Price = 120, Swag = false, Biome = "Swamp", Blurb = "For the fights that hurt." },
        new() { Prefab = "MeadStaminaMedium", Label = "Medium stamina mead x3", Count = 3, Price = 120, Swag = false, Biome = "Swamp", Blurb = "For the long fights." },
        new() { Prefab = "MeadHealthMajor", Label = "Major healing mead x3", Count = 3, Price = 200, Swag = false, Biome = "Mistlands", Blurb = "The real stuff." },
        new() { Prefab = "Coins", Label = "100 coins", Count = 100, Price = 150, Swag = false, Blurb = "Spend it with the traders." },
    };

    private const string Key = "DCT_Tokens";
    public static int Bought;

    public static bool Enabled => TrainerSettings.TokenRewardPercent.Value > 0;
    public static int Scaled(int tokens) => Mathf.RoundToInt(tokens * TrainerSettings.TokenRewardPercent.Value / 100f);

    public static int Tokens(Player p) => p.m_customData.TryGetValue(Key, out var s) && int.TryParse(s, out var v) ? v : 0;
    public static void SetTokens(Player p, int n) => p.m_customData[Key] = Math.Max(0, n).ToString();

    /// <summary>Pays a mission's tokens (scaled); returns how many were paid.</summary>
    public static int Pay(Player p, int tokens)
    {
        if (!Enabled) return 0;
        var n = Scaled(tokens);
        SetTokens(p, Tokens(p) + n);
        return n;
    }

    /// <summary>What this player may see: wares the game has, within the biomes they have opened.</summary>
    public static List<Ware> Listed(Player? p)
    {
        var open = ArenaFoes.Open(p).Select(b => b.Name).ToHashSet();
        return Wares.Where(w => (w.Biome.Length == 0 || open.Contains(w.Biome)) && Prefab(w) != null).ToList();
    }

    private static GameObject? Prefab(Ware w) => ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(w.Prefab) : null;

    /// <summary>Buys <paramref name="w"/> into your own inventory. Returns why not, or null when bought.</summary>
    public static string? Buy(Player p, Ware w)
    {
        if (!Enabled) return "The shop is closed on this server.";
        if (RentalLayer.Active) return "Give back the borrowed gear first: it goes in your own pack.";
        if (Tokens(p) < w.Price) return $"You need {w.Price - Tokens(p)} more tokens.";
        if (Prefab(w) is not { } go || go.GetComponent<ItemDrop>() is not { } drop) return "Out of stock.";
        var inv = p.GetInventory();
        var left = w.Count;
        var made = new List<ItemDrop.ItemData>();
        while (left > 0)
        {
            var data = drop.m_itemData.Clone();
            data.m_dropPrefab = go;
            data.m_quality = 1;
            data.m_stack = Math.Min(left, Math.Max(1, data.m_shared.m_maxStackSize));
            data.m_durability = data.GetMaxDurability();
            left -= data.m_stack;
            made.Add(data);
        }
        if (!made.All(d => inv.CanAddItem(d, d.m_stack))) return "Your pack is full.";
        foreach (var d in made) inv.AddItem(d);
        SetTokens(p, Tokens(p) - w.Price);
        Bought++;
        TrainerPlugin.Log.LogInfo($"Trainer shop: {p.GetPlayerName()} bought {w.Label} for {w.Price} tokens ({Tokens(p)} left).");
        return null;
    }

    // ---- the window ----------------------------------------------------------------------------------------------------
    private static UkWindow? _window;
    public static bool IsOpen => _window != null && _window.IsOpen;
    public static string LastShown = "";

    public static void Open(Player p, ArenaTrainer? t)
    {
        _window?.CloseSilent();
        var w = new UkWindow("dct_shop", 620, UkWindow.DialogLayer, dim: true, draggable: false);
        _window = w;
        Fill(w, p, t);
        w.Footer.Add(UkControls.Text("Scroll for more", 14, UkTheme.TextMuted, wrap: false));
        w.Footer.Add(UkControls.Spacer());
        w.Footer.Add(UkControls.MakeButton("Close", () => w.Close(), UkButtonKind.Primary));
        w.ShowFooter(true);
        w.Closed = () => _window = null;
        w.Open();
    }

    private static void Fill(UkWindow w, Player p, ArenaTrainer? t)
    {
        w.Body.Clear();
        var wares = Listed(p);
        LastShown = string.Join(",", wares.Select(x => x.Prefab));
        w.SetHeader("The Trainer's stash", $"You have {Tokens(p)} Trainer tokens. Finish missions to earn more.");
        var scroll = ScrollPage.Make(700);
        w.Body.Add(scroll);
        foreach (var (title, swag) in new[] { ("Swag", true), ("Useful (if you can afford it)", false) })
        {
            var group = wares.Where(x => x.Swag == swag).ToList();
            if (group.Count == 0) continue;
            scroll.Add(UkControls.Text(title, 15, UkTheme.TextMuted, heading: true, wrap: false));
            foreach (var ware in group)
            {
                var row = new VisualElement().Row().Pad(6, 4);
                row.style.alignItems = Align.Center;
                var icon = UkControls.IconTile(RentalSets.Icon(ware.Prefab), 44);
                icon.style.marginRight = 10;
                row.Add(icon);
                var col = new VisualElement().Column();
                col.style.flexGrow = 1;
                col.Add(UkControls.Text(ware.Label, 17, UkTheme.Text, heading: true, wrap: false));
                col.Add(UkControls.Text(ware.Blurb, 14, UkTheme.TextBody));
                row.Add(col);
                var afford = Tokens(p) >= ware.Price;
                var buy = UkControls.MakeButton($"{ware.Price} ◆", () =>
                {
                    var why = Buy(p, ware);
                    if (why != null) { DrakeMessage.Show(why, DrakeMessageKind.Warning, "Trainer", 3f); return; }
                    t?.Say(ware.Swag ? "Looks good on you." : "Spend it wisely.");
                    DrakeMessage.Show(ware.Label, DrakeMessageKind.Success, "Bought", 3f);
                    Fill(w, p, t);
                }, afford ? UkButtonKind.Primary : UkButtonKind.Ghost);
                buy.style.width = 90;
                row.Add(buy);
                scroll.Add(row);
            }
        }
        ScrollPage.Settle(scroll);
    }

    public static void Close() => _window?.Close();
}
