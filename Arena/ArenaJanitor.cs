using System.Collections.Generic;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// Server only: keeps the arena clean. The pit itself is built locally and saves nothing, so every saved object inside the
/// arena other than a player or the Trainer is something a fight left behind: monsters, loot, dropped items, ragdolls,
/// stray effects. They go
/// <list type="bullet">
/// <item>all of them, once nobody has been in the arena for ArenaCleanupSeconds;</item>
/// <item>an arena foe whose player is no longer in the arena (left, logged out, crashed), after a short grace period, even
/// while others are fighting.</item>
/// </list>
/// </summary>
internal static class ArenaJanitor
{
    public const string FoeOfKey = "DCT_FoeOf";
    private static readonly int FoeOfHash = FoeOfKey.GetStableHashCode();
    private static readonly int ArenaFoeHash = Config.ArenaRules.ArenaFoeKey.GetStableHashCode();
    private static readonly int PlayerPrefab = "Player".GetStableHashCode();
    private static readonly int TrainerPrefab = ArenaTrainer.PrefabName.GetStableHashCode();
    private const float OrphanGrace = 25f;

    private static readonly List<ZDO> Near = new();
    private static readonly Dictionary<ZDOID, float> OrphanSince = new();
    private static float _emptySince = -1f;
    public static int Swept, OrphansSwept;
    public static string LastReport = "not run";

    /// <summary>Who an arena foe belongs to (the player who started the fight).</summary>
    public static void MarkOwner(Character c, Player p)
    {
        var nview = c.GetComponent<ZNetView>();
        if (nview != null && nview.IsValid() && nview.IsOwner()) nview.GetZDO().Set(FoeOfHash, p.GetPlayerID());
    }

    // ZDOMan's sector lookups changed shape in Valheim 1.0 (Vector2s, SimulationDistance); its id table didn't
    private static readonly System.Reflection.FieldInfo? ObjectsById = HarmonyLib.AccessTools.Field(typeof(ZDOMan), "m_objectsByID");
    private const float Every = 15f;
    private static float _next;

    /// <summary>Every saved object inside the arena around <paramref name="centre"/> (the arena is far above the world).</summary>
    private static List<ZDO> Inside(Vector3 centre)
    {
        Near.Clear();
        if (ObjectsById?.GetValue(ZDOMan.instance) is not System.Collections.IDictionary all) return Near;
        foreach (var o in all.Values)
            if (o is ZDO z && z.GetPosition().y > ArenaPlace.InteriorY && ArenaPlace.IsInside(z.GetPosition(), centre)) Near.Add(z);
        return Near;
    }

    /// <summary>Runs every few seconds on the server (from the spawner). <paramref name="force"/>: sweep now if empty (tests).</summary>
    public static void Tick(Vector3 centre, bool force = false)
    {
        if (ZDOMan.instance == null || ZNet.instance == null || !ZNet.instance.IsServer()) return;
        if (!force && Time.time < _next) return;
        _next = Time.time + Every;
        var inside = Inside(centre);
        var players = new HashSet<long>();
        foreach (var z in inside)
            if (z.GetPrefab() == PlayerPrefab) players.Add(z.GetLong(ZDOVars.s_playerID, 0L));

        var now = Time.time;
        if (players.Count == 0)
        {
            if (_emptySince < 0f) _emptySince = now;
            var wait = Config.TrainerSettings.ArenaCleanupSeconds.Value;
            if (wait > 0 && (force || now - _emptySince >= wait))
            {
                var n = 0;
                foreach (var z in inside.ToArray())
                    if (Sweepable(z)) { Destroy(z); n++; }
                if (n > 0) { Swept += n; TrainerPlugin.Log.LogInfo($"Arena cleanup: nobody in the arena; {n} leftover object(s) removed."); }
                LastReport = $"empty swept={n}";
            }
            else LastReport = $"empty for {now - _emptySince:0}s";
            OrphanSince.Clear();
            return;
        }
        _emptySince = -1f;

        // someone is fighting: only foes whose player has gone
        var orphans = 0;
        var seen = new HashSet<ZDOID>();
        foreach (var z in inside.ToArray())
        {
            if (!z.GetBool(ArenaFoeHash)) continue;
            var of = z.GetLong(FoeOfHash, 0L);
            if (of == 0L || players.Contains(of)) continue;
            seen.Add(z.m_uid);
            if (!OrphanSince.TryGetValue(z.m_uid, out var since)) { OrphanSince[z.m_uid] = since = now; if (!force) continue; }
            if (!force && now - since < OrphanGrace) continue;
            Destroy(z);
            orphans++;
        }
        foreach (var id in new List<ZDOID>(OrphanSince.Keys)) if (!seen.Contains(id)) OrphanSince.Remove(id);
        if (orphans > 0) { OrphansSwept += orphans; TrainerPlugin.Log.LogInfo($"Arena cleanup: {orphans} foe(s) whose player left removed."); }
        LastReport = $"players={players.Count} orphansSwept={orphans} waiting={OrphanSince.Count}";
    }

    /// <summary>
    /// Leftovers only: monsters (not players or the Trainer), dropped items, ragdolls and effects. Never a tombstone (a real
    /// death leaves your gear in one), a chest or anything built.
    /// </summary>
    public static bool Sweepable(ZDO z)
    {
        var h = z.GetPrefab();
        if (h == PlayerPrefab || h == TrainerPrefab) return false;
        var prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(h) : null;
        if (prefab == null) return false;
        if (prefab.GetComponent<TombStone>() || prefab.GetComponent<Container>() || prefab.GetComponent<Piece>()) return false;
        if (prefab.GetComponent<Player>()) return false;
        return true;
    }

    private static void Destroy(ZDO z)
    {
        z.SetOwner(ZDOMan.GetSessionID());
        ZDOMan.instance.DestroyZDO(z);
    }
}
