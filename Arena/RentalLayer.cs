using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// Borrowed gear in the arena, as a temporary layer over your own (the user's design). Your real inventory is never moved,
/// copied or emptied: it is set aside behind a fresh temporary inventory holding the rental set, and your real foods behind
/// rental meals. Three rules keep it safe:
/// <list type="number">
/// <item><b>Saving always writes the real layer.</b> <c>Player.Save</c> swaps your real inventory, its equipped marks and
/// your real foods back in for the write. The character file never holds a rental, so a disconnect, crash or killed game
/// leaves exactly your own gear. "Desync puts you back" falls out of this.</item>
/// <item><b>Leaving ends the layer</b> (going home, any teleport out, logout): rentals are thrown away, your gear and
/// food come back and are re-equipped. Anything else you picked up in the arena comes home with you.</item>
/// <item><b>Rentals are tagged</b> (<see cref="Tag"/> in the item's custom data) and can't leave: they can't be
/// dropped, put in a chest or on a stand, and a tagged item found anywhere outside a live layer is destroyed (drops,
/// loaded inventories).</item>
/// </list>
/// Mods that keep their own extra equipment inventories (extra slots) are not covered yet.
/// </summary>
internal static class RentalLayer
{
    public const string Tag = "DCT_Rental";

    private static readonly FieldInfo InventoryField = AccessTools.Field(typeof(Humanoid), "m_inventory");
    private static readonly FieldInfo FoodsField = AccessTools.Field(typeof(Player), "m_foods");
    private static readonly MethodInfo? UpdateFood = AccessTools.Method(typeof(Player), "UpdateFood", new[] { typeof(float), typeof(bool) });

    private static Player? _player;
    private static Inventory? _real;
    private static Inventory? _temp;
    private static List<ItemDrop.ItemData> _realEquipped = new();
    private static IList? _realFoods;
    private static bool _foodsKept;
    private static float _startedAt;
    public static string SessionId { get; private set; } = "";
    public static string SetLabel { get; private set; } = "";

    public static bool Active => _player != null && _temp != null;
    public static Inventory? TempInventory => _temp;

    public static bool IsRental(ItemDrop.ItemData? item) => item?.m_customData != null && item.m_customData.ContainsKey(Tag);

    /// <summary>Is this tagged item part of the layer that is live right now (on this client)?</summary>
    public static bool IsLive(ItemDrop.ItemData item) =>
        Active && item.m_customData.TryGetValue(Tag, out var id) && id == SessionId;

    // ---- begin / end -------------------------------------------------------------------------------------------------
    /// <summary>Sets your gear and food aside behind the rental set (or swaps the rental set for another one).</summary>
    public static bool Begin(Player p, RentalSets.Set set)
    {
        if (Active) End(p, "swap");
        _player = p;
        _real = (Inventory)InventoryField.GetValue(p);
        _realEquipped = _real.GetEquippedItems().ToList();
        _realFoods = (IList)FoodsField.GetValue(p);
        _startedAt = Time.time;
        SessionId = Guid.NewGuid().ToString("N").Substring(0, 12);
        SetLabel = set.Label;

        p.UnequipAllItems();                               // proper unequip (set effects, visuals); we re-equip on the way out
        _temp = new Inventory("Borrowed", null, _real.GetWidth(), _real.GetHeight()) { m_onChanged = _real.m_onChanged };
        InventoryField.SetValue(p, _temp);
        _foodsKept = !Config.TrainerSettings.BorrowFood.Value;           // off: you keep (and use up) your own meals
        if (!_foodsKept) FoodsField.SetValue(p, Activator.CreateInstance(_realFoods.GetType()));

        foreach (var item in set.Items)
        {
            var data = Make(item.Prefab, item.Count, item.Quality);
            if (data == null) continue;
            if (!_temp.AddItem(data)) continue;
            if (item.Equip) p.EquipItem(data, false);
        }
        foreach (var meal in _foodsKept ? new System.Collections.Generic.List<string>() : set.Meals)
        {
            var food = Make(meal, 1, 1);
            if (food != null) p.EatFood(food);
        }
        UpdateFood?.Invoke(p, new object[] { 0f, true });
        p.SetHealth(p.GetMaxHealth());
        TrainerPlugin.Log.LogInfo($"Rental: {p.GetPlayerName()} borrows {set.Label} (session {SessionId}); own gear set aside ({_real.GetAllItems().Count} items, {_realEquipped.Count} equipped).");
        return true;
    }

    /// <summary>Gives the rentals back: your own inventory, equipment and food return. Anything you picked up comes along.</summary>
    public static void End(Player? p, string why)
    {
        if (!Active || _player == null || _real == null || _temp == null) return;
        p = _player;
        var keep = _temp.GetAllItems().Where(i => !IsRental(i)).ToList();    // picked up in the arena: yours
        p.UnequipAllItems();
        InventoryField.SetValue(p, _real);
        // real foods: what was left when you went in, less the time you spent inside (no free food time)
        var elapsed = Time.time - _startedAt;
        foreach (var f in _foodsKept ? Enumerable.Empty<object>() : _realFoods!.Cast<object>())
        {
            var t = AccessTools.Field(f.GetType(), "m_time");
            if (t != null) t.SetValue(f, Math.Max(0f, (float)t.GetValue(f) - elapsed));
        }
        FoodsField.SetValue(p, _realFoods);
        foreach (var item in _realEquipped)
            if (_real.ContainsItem(item)) p.EquipItem(item, false);
        foreach (var item in keep)
            if (!_real.AddItem(item)) ItemDrop.DropItem(item, item.m_stack, p.transform.position + p.transform.forward + Vector3.up, Quaternion.identity);
        UpdateFood?.Invoke(p, new object[] { 0f, true });
        if (p.GetHealth() > p.GetMaxHealth()) p.SetHealth(p.GetMaxHealth());
        TrainerPlugin.Log.LogInfo($"Rental: borrowed gear returned ({why}); own gear back ({_real.GetAllItems().Count} items, {_realEquipped.Count} re-equipped, {keep.Count} found items kept).");
        _player = null; _real = null; _temp = null; _realFoods = null; _realEquipped = new(); SessionId = ""; SetLabel = "";
    }

    /// <summary>
    /// The player the layer belonged to is gone (logout, relog, quit to menu). Nothing to restore: saving always wrote the
    /// real layer, so the character that loads next has its own gear. Just forget the rental state.
    /// </summary>
    public static void Discard(string why)
    {
        if (_player == null && _temp == null) return;
        TrainerPlugin.Log.LogInfo($"Rental: layer dropped ({why}); the saved character already holds its own gear.");
        _player = null; _real = null; _temp = null; _realFoods = null; _realEquipped = new(); SessionId = ""; SetLabel = "";
    }

    private static ItemDrop.ItemData? Make(string prefabName, int count, int quality)
    {
        var prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefabName) : null;
        if (prefab == null || prefab.GetComponent<ItemDrop>() is not { } drop) { TrainerPlugin.Log.LogWarning($"Rental: no item '{prefabName}'"); return null; }
        var data = drop.m_itemData.Clone();
        data.m_dropPrefab = prefab;
        data.m_quality = Math.Max(1, quality);
        data.m_stack = Math.Max(1, Math.Min(count, data.m_shared.m_maxStackSize));
        data.m_durability = data.GetMaxDurability();
        data.m_customData = new Dictionary<string, string>(data.m_customData ?? new()) { [Tag] = SessionId };
        return data;
    }

    // ---- save: always the real layer ---------------------------------------------------------------------------------
    internal static bool SwapRealInForSave(Player p)
    {
        if (!Active || p != _player) return false;
        InventoryField.SetValue(p, _real);
        foreach (var item in _realEquipped) item.m_equipped = true;       // saved as you wore it when you went in
        FoodsField.SetValue(p, _realFoods);
        return true;
    }

    internal static void SwapTempBackAfterSave(Player p, IList tempFoods)
    {
        foreach (var item in _realEquipped) item.m_equipped = false;
        InventoryField.SetValue(p, _temp);
        FoodsField.SetValue(p, tempFoods);
    }

    internal static IList CurrentFoods(Player p) => (IList)FoodsField.GetValue(p);

    /// <summary>Your own gear while the layer is up (tests and the menu read it).</summary>
    public static Inventory? RealInventory => _real;
}

/// <summary>Saving writes the real layer, never the rentals (see <see cref="RentalLayer"/>).</summary>
[HarmonyPatch(typeof(Player), nameof(Player.Save))]
internal static class RentalLayer_Save
{
    private static void Prefix(Player __instance, out IList? __state)
    {
        __state = null;
        if (!RentalLayer.Active) return;
        var tempFoods = RentalLayer.CurrentFoods(__instance);
        if (RentalLayer.SwapRealInForSave(__instance)) __state = tempFoods;
    }

    private static Exception? Finalizer(Exception? __exception, Player __instance, IList? __state)
    {
        if (__state != null) RentalLayer.SwapTempBackAfterSave(__instance, __state);
        return __exception;
    }
}

/// <summary>Rentals can't be dropped (they belong to the arena).</summary>
[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.DropItem))]
internal static class RentalLayer_Drop
{
    private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item, ref bool __result)
    {
        if (!RentalLayer.IsRental(item)) return true;
        if (__instance == Player.m_localPlayer) DrakesCombatTrainer.Libs.Patches.CharacterMessageInvoker.Show(__instance, MessageHud.MessageType.Center, "Borrowed gear stays with you in the arena.", 0, null);
        __result = false;
        return false;
    }
}

/// <summary>Rentals can't go into any other inventory (chests, carts, another player's): only the live layer holds them.</summary>
[HarmonyPatch]
internal static class RentalLayer_AddItem
{
    private static IEnumerable<MethodBase> TargetMethods() =>
        typeof(Inventory).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(m => (m.Name == "AddItem" || m.Name == "MoveItemToThis") && m.GetParameters().Any(p => p.ParameterType == typeof(ItemDrop.ItemData)));

    private static bool Prefix(Inventory __instance, MethodBase __originalMethod, object[] __args)
    {
        var item = __args.OfType<ItemDrop.ItemData>().FirstOrDefault();
        if (!RentalLayer.IsRental(item)) return true;
        if (RentalLayer.Active && __instance == RentalLayer.TempInventory && RentalLayer.IsLive(item!)) return true;
        TrainerPlugin.Log.LogInfo($"Rental: refused moving borrowed {item!.m_shared.m_name} into '{__instance.GetName()}'.");
        return false;      // AddItem/MoveItemToThis return false (or nothing): it stays where it was
    }
}

/// <summary>... nor onto an item stand or armour stand.</summary>
[HarmonyPatch]
internal static class RentalLayer_Stands
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var t in new[] { typeof(ItemStand), typeof(ArmorStand) })
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (m.Name == "UseItem" && m.ReturnType == typeof(bool)) yield return m;
    }

    private static bool Prefix(object[] __args, ref bool __result)
    {
        if (!RentalLayer.IsRental(__args.OfType<ItemDrop.ItemData>().FirstOrDefault())) return true;
        __result = true;   // "handled": nothing happens
        return false;
    }
}

/// <summary>A tagged item lying in the world is destroyed by its owner (it can only be a leak).</summary>
[HarmonyPatch(typeof(ItemDrop), "Start")]
internal static class RentalLayer_ItemDropStart
{
    private static void Postfix(ItemDrop __instance)
    {
        if (!RentalLayer.IsRental(__instance.m_itemData)) return;
        var nview = __instance.GetComponent<ZNetView>();
        if (nview == null || !nview.IsValid() || !nview.IsOwner()) return;
        TrainerPlugin.Log.LogInfo("Rental: a borrowed item turned up in the world; removed.");
        ZNetScene.instance.Destroy(__instance.gameObject);
    }
}

/// <summary>A tagged item in any loaded inventory (your character, a chest) can only be a leak: removed.</summary>
[HarmonyPatch(typeof(Inventory), nameof(Inventory.Load), typeof(ZPackage))]
internal static class RentalLayer_InventoryLoad
{
    private static void Postfix(Inventory __instance)
    {
        var leaks = __instance.GetAllItems().Where(RentalLayer.IsRental).ToList();
        if (leaks.Count == 0) return;
        foreach (var item in leaks) __instance.RemoveItem(item);
        TrainerPlugin.Log.LogInfo($"Rental: removed {leaks.Count} borrowed item(s) found in '{__instance.GetName()}'.");
    }
}
