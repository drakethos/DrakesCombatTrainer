using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// Server only (the host in single player): makes sure one Trainer stands at the spawn stones and one in the arena above
/// them. It finds the stones (the StartTemple location), writes the arena centre and each Trainer's post onto its ZDO, and
/// spawns a missing Trainer once his zone is loaded. Runs every few seconds; everything else about him is ordinary creature
/// behaviour (saved with the world, synced to clients).
/// </summary>
internal sealed class TrainerSpawner : MonoBehaviour
{
    private const float Every = 5f;
    private float _next;
    private readonly List<ZDO> _zdos = new();
    private int _scan;
    private bool _scanning;

    public static Vector3? Stones { get; private set; }
    public static string ZdoSummary = "";
    public static Vector3? ArenaCentre => Stones is { } s ? new Vector3(s.x, ArenaPlace.Height, s.z) : null;
    private static string _status = "not run";
    public static string LastStatus
    {
        get => _status;
        set { if (value != _status) TrainerPlugin.Log.LogInfo("Trainer spawner: " + value); _status = value; }
    }

    /// <summary>The Trainer's spot at the stones: in the open inside the ring, facing the middle.</summary>
    public static Vector3 StonesPost(Vector3 stones) => stones + new Vector3(2.5f, 0f, -3.5f);   // inside the ring, in the open (by a standing stone he was hidden)

    private ZNet? _world;

    private void Update()
    {
        if (ZNet.instance != _world) { _world = ZNet.instance; Stones = null; _scanning = false; }   // a new world: find its stones again
        if (Time.time < _next) return;
        if (ZNet.instance == null || !ZNet.instance.IsServer() || ZoneSystem.instance == null || ZDOMan.instance == null || ZNetScene.instance == null) return;
        var prefab = ZNetScene.instance.GetPrefab(ArenaTrainer.PrefabName);
        if (prefab == null) { LastStatus = "no trainer prefab (is Forge Runtime installed?)"; _next = Time.time + Every; return; }

        if (Stones == null)
        {
            if (!ZoneSystem.instance.FindClosestLocation("StartTemple", Vector3.zero, out var loc)) { LastStatus = "no StartTemple location"; _next = Time.time + Every; return; }
            Stones = loc.m_position;
            LastStatus = $"stones found at {Stones}";
        }

        // all Trainer ZDOs in the world, a slice per frame (the same iterative scan the game uses for portals)
        if (!_scanning) { _zdos.Clear(); _scan = 0; _scanning = true; }
        if (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(ArenaTrainer.PrefabName, _zdos, ref _scan)) return;
        _scanning = false;
        _next = Time.time + Every;

        ZdoSummary = string.Join("; ", _zdos.Select(z => $"{z.m_uid.ID}@{z.GetPosition()}"));
        var stones = Stones.Value;
        var centre = ArenaCentre!.Value;
        ZDO? atStones = null, inArena = null;
        foreach (var z in _zdos)
        {
            var p = z.GetPosition();
            if (p.y > ArenaPlace.InteriorY) inArena ??= z;
            else if (Flat(p, stones) < 40f) atStones ??= z;
        }

        var stonesPost = StonesPost(stones);
        stonesPost.y = ZoneSystem.instance.GetGroundHeight(stonesPost);
        var arenaPost = ArenaPlace.TrainerPost(centre);
        LastStatus = $"stones={(atStones != null)} arena={(inArena != null)} at {stones}";
        if (Config.TrainerSettings.StonesTrainer.Value) Ensure(atStones, prefab, stonesPost, stones, centre);
        else if (atStones != null)                                    // turned off: the one at the stones goes
        {
            atStones.SetOwner(ZDOMan.GetSessionID());
            ZDOMan.instance.DestroyZDO(atStones);
            TrainerPlugin.Log.LogInfo("Trainer at the stones removed (StonesTrainer is off).");
        }
        Ensure(inArena, prefab, arenaPost, centre, centre);
        ArenaJanitor.Tick(centre);                                   // leftover monsters and junk
    }

    private static void Ensure(ZDO? existing, GameObject prefab, Vector3 post, Vector3 faceTo, Vector3 centre)
    {
        if (existing != null)
        {
            if (existing.GetVec3(ArenaTrainer.KArena, Vector3.zero) == Vector3.zero) existing.Set(ArenaTrainer.KArena, centre);
            if (existing.GetVec3(ArenaTrainer.KPost, Vector3.zero) == Vector3.zero) existing.Set(ArenaTrainer.KPost, post);
            return;
        }
        if (!ZoneSystem.instance.IsZoneLoaded(post)) return;      // wait until someone is near (his body needs the zone)
        if (post.y > ArenaPlace.InteriorY) ArenaPit.EnsureAround(centre);
        var look = faceTo - post;
        look.y = 0f;
        var go = Instantiate(prefab, post, look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity);
        var nview = go.GetComponent<ZNetView>();
        if (nview != null && nview.IsValid())
        {
            nview.GetZDO().Set(ArenaTrainer.KArena, centre);
            nview.GetZDO().Set(ArenaTrainer.KPost, post);
        }
        TrainerPlugin.Log.LogInfo($"Trainer placed at {post}.");
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
