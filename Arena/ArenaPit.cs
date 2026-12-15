using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// The arena pit: a colosseum-style ring high above spawn. Every process (clients and a dedicated server) builds the same
/// geometry locally from vanilla prefabs with everything networked or interactive stripped off (no ZNetView, Piece,
/// WearNTear or game scripts), so it is not saved, can't be taken apart, sends nothing over the network and never touches
/// the real world. It is rebuilt after every world load, the first time something needs it.
/// </summary>
internal static class ArenaPit
{
    private static GameObject? _root;
    private static Vector3 _centre;

    public static bool IsBuilt => _root != null;
    /// <summary>How far a floor tile's top stood above its origin (the tiles are lowered by it).</summary>
    public static float TileTop;
    public const float BarrierHeight = 40f;
    public static Vector3 Centre => _centre;

    /// <summary>Builds the pit around <paramref name="centre"/> unless it already stands there.</summary>
    public static void EnsureAround(Vector3 centre)
    {
        centre.y = ArenaPlace.Height;
        if (_root != null && (_centre - centre).sqrMagnitude < 1f) return;
        if (ZNetScene.instance == null) return;
        if (_root != null) Object.Destroy(_root);
        _centre = centre;
        _root = new GameObject("DCT_ArenaPit");
        _root.transform.position = centre;
        try
        {
            BuildFloor();
            BuildWall();
            BuildLights();
            BuildEnvironment();
            BuildBarrier();
            TrainerPlugin.Log.LogInfo($"Arena pit built at {centre}.");
        }
        catch (System.Exception ex)
        {
            TrainerPlugin.Log.LogError("Arena pit: " + ex);
        }
    }

    /// <summary>
    /// The floor: one invisible slab carries the collision (cheap, no seams to trip on) and real stone floor tiles, stripped
    /// to visuals, make the look (a stretched material on a primitive renders as a white glare in Valheim's shaders).
    /// </summary>
    private static void BuildFloor()
    {
        var size = ArenaPlace.Radius * 2f + 10f;
        var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        slab.name = "floor";
        slab.layer = LayerMask.NameToLayer("static_solid");
        slab.transform.SetParent(_root!.transform, false);
        slab.transform.localPosition = new Vector3(0f, -1f, 0f);       // top face at the centre's height
        slab.transform.localScale = new Vector3(size, 2f, size);
        Object.Destroy(slab.GetComponent<MeshRenderer>());

        var tile = ZNetScene.instance.GetPrefab("stone_floor_2x2");
        if (tile == null) { TrainerPlugin.Log.LogWarning("Arena pit: no stone_floor_2x2"); return; }
        // a tile's top is above its origin: lower every tile by that much, so the floor you see is the floor you stand on
        var probe = Place(tile, Vector3.zero, Quaternion.identity);
        var top = probe.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds.max.y).DefaultIfEmpty(_root!.transform.position.y).Max()
                  - _root!.transform.position.y;
        Object.Destroy(probe);
        TileTop = top;
        var reach = ArenaPlace.Radius + 1.5f;
        for (var x = -reach; x <= reach; x += 2f)
            for (var z = -reach; z <= reach; z += 2f)
            {
                if (x * x + z * z > reach * reach) continue;
                var t = Place(tile, new Vector3(x, -top, z), Quaternion.identity);
                ToneDown(t);
                foreach (var c in t.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);   // the slab is the ground
            }
    }

    private static void BuildWall()
    {
        var prefab = ZNetScene.instance.GetPrefab("stone_wall_4x2");
        if (prefab == null) { TrainerPlugin.Log.LogWarning("Arena pit: no stone_wall_4x2"); return; }
        const float width = 4f, height = 2f;
        var r = ArenaPlace.Radius + 0.6f;
        var count = Mathf.CeilToInt(2f * Mathf.PI * r / (width * 0.95f));
        var rows = Mathf.CeilToInt(ArenaPlace.WallHeight / height);
        for (var i = 0; i < count; i++)
        {
            var a = i * Mathf.PI * 2f / count;
            var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            var rot = Quaternion.LookRotation(-dir);                     // face the middle
            for (var row = 0; row < rows; row++)
                Place(prefab, dir * r + Vector3.up * (row * height), rot);
        }
    }

    private static void BuildLights()
    {
        var torch = ZNetScene.instance.GetPrefab("piece_groundtorch");
        for (var i = 0; i < 8; i++)
        {
            var a = (i + 0.5f) * Mathf.PI * 2f / 8f;
            var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            var at = dir * (ArenaPlace.Radius - 1.2f);
            if (torch != null)
            {
                var t = Place(torch, at, Quaternion.LookRotation(-dir));
                foreach (Transform child in t.GetComponentsInChildren<Transform>(true))
                    if (child.name.StartsWith("_enabled")) child.gameObject.SetActive(true);   // the flame (Fireplace would switch it on)
            }
            var light = new GameObject("light").AddComponent<Light>();
            light.transform.SetParent(_root!.transform, false);
            light.transform.localPosition = at + Vector3.up * 2.6f;
            light.type = LightType.Point;
            light.range = 16f;
            light.intensity = 1.3f;
            light.color = new Color(1f, 0.72f, 0.42f);
        }
    }

    /// <summary>
    /// Nobody gets out except through the Trainer: an invisible wall from the stone wall up to <see cref="BarrierHeight"/>
    /// and an invisible lid over the top, so there is nothing to climb, jump or stack over. (Building is refused in the arena
    /// too, and <see cref="ArenaSession"/> puts anyone who still ends up outside back in.)
    /// </summary>
    private static void BuildBarrier()
    {
        var solid = LayerMask.NameToLayer("static_solid");
        var r = ArenaPlace.Radius + 0.6f;
        const int count = 48;
        var width = 2f * Mathf.PI * r / count * 1.15f;
        for (var i = 0; i < count; i++)
        {
            var a = i * Mathf.PI * 2f / count;
            var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            var box = new GameObject("barrier") { layer = solid };
            box.transform.SetParent(_root!.transform, false);
            box.transform.localPosition = dir * r + Vector3.up * (BarrierHeight / 2f);
            box.transform.localRotation = Quaternion.LookRotation(dir);
            box.AddComponent<BoxCollider>().size = new Vector3(width, BarrierHeight, 1.2f);
        }
        var lid = new GameObject("lid") { layer = solid };
        lid.transform.SetParent(_root!.transform, false);
        lid.transform.localPosition = Vector3.up * BarrierHeight;
        lid.AddComponent<BoxCollider>().size = new Vector3(r * 2f + 4f, 1f, r * 2f + 4f);
    }

    /// <summary>The weather inside the pit: forced while the local player stands in it, like a dungeon's.</summary>
    public static string Environment = ArenaEnv;

    public const string ArenaEnv = "DCT_Arena";

    /// <summary>
    /// The pit's own light: "Clear" with the midday glare taken off (a lower, warm sun at the same strength all day, softer
    /// ambient, some cloud), so the pale stone doesn't blow out and the torches read. Registered once per EnvMan.
    /// </summary>
    internal static void EnsureArenaEnvironment()
    {
        var env = EnvMan.instance;
        if (env == null || env.m_environments.Any(e => e != null && e.m_name == ArenaEnv)) return;
        var clear = env.m_environments.FirstOrDefault(e => e != null && e.m_name == "Clear");
        if (clear == null) { Environment = "Clear"; return; }
        var a = clear.Clone();
        a.m_name = ArenaEnv;
        a.m_default = false;
        var sun = new Color(1f, 0.84f, 0.66f) * 0.8f;                     // late-afternoon gold, dimmed
        a.m_sunColorMorning = a.m_sunColorDay = a.m_sunColorEvening = sun;
        a.m_lightIntensityDay = clear.m_lightIntensityDay * 0.6f;
        var amb = Color.Lerp(clear.m_ambColorDay, new Color(0.62f, 0.52f, 0.42f), 0.6f) * 0.95f;
        a.m_ambColorDay = amb;
        // cloud opacity and AO are newer than the build's reference stubs: set by name, skipped if missing
        var cloud = Mathf.Max(GetF(clear, "m_cloudOpacityDay", 0f), 0.55f);
        foreach (var f in new[] { "m_cloudOpacityMorning", "m_cloudOpacityDay", "m_cloudOpacityEvening" }) SetF(a, f, cloud);
        a.m_fogDensityMorning = a.m_fogDensityDay = a.m_fogDensityEvening = Mathf.Min(clear.m_fogDensityDay, 0.002f);
        SetF(a, "m_aoIntensityDay", Mathf.Max(GetF(clear, "m_aoIntensityDay", 0f), 1f));
        env.m_environments.Add(a);
        Environment = ArenaEnv;
        TrainerPlugin.Log.LogInfo($"Arena light registered (sun {clear.m_lightIntensityDay:0.00} -> {a.m_lightIntensityDay:0.00}).");
    }

    /// <summary>
    /// Like a vanilla dungeon interior, the pit forces its own environment while you are in it (EnvZone, m_force), so the
    /// outdoor sky's fog and haze at this height don't wash the arena out. EnvZone only acts for the local player.
    /// </summary>
    private static void BuildEnvironment()
    {
        var go = new GameObject("environment");
        var layer = LayerMask.NameToLayer("character_trigger");
        if (layer >= 0) go.layer = layer;
        go.transform.SetParent(_root!.transform, false);
        go.transform.localPosition = new Vector3(0f, ArenaPlace.WallHeight, 0f);
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(ArenaPlace.Radius * 2f + 30f, 60f, ArenaPlace.Radius * 2f + 30f);
        EnsureArenaEnvironment();
        var zone = go.AddComponent<EnvZone>();
        zone.m_environment = Environment;
        zone.m_force = true;
    }

    private static readonly Dictionary<Material, Material> Toned = new();

    /// <summary>The floor stone a shade darker (one shared copy per material), so it doesn't glare in the sun.</summary>
    private static void ToneDown(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (var i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || !m.HasProperty("_Color")) continue;
                if (!Toned.TryGetValue(m, out var dark))
                {
                    dark = new Material(m) { name = m.name + " (arena)" };
                    dark.color = m.color * new Color(0.86f, 0.83f, 0.79f, 1f);
                    Toned[m] = dark;
                }
                mats[i] = dark;
            }
            r.sharedMaterials = mats;
        }
    }

    /// <summary>A static copy of a vanilla prefab: instantiated inactive, game scripts and network parts removed, then shown.</summary>
    private static GameObject Place(GameObject prefab, Vector3 localPos, Quaternion rot)
    {
        var holder = new GameObject("hold");
        holder.SetActive(false);
        var go = Object.Instantiate(prefab, holder.transform);
        foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true).Reverse())
            if (mb != null) Object.DestroyImmediate(mb);
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true))
            Object.DestroyImmediate(rb);
        go.transform.SetParent(_root!.transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot;
        Object.Destroy(holder);
        return go;
    }

    private static Material? MaterialOf(string prefabName)
    {
        var prefab = ZNetScene.instance.GetPrefab(prefabName);
        return prefab != null ? prefab.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null) : null;
    }

    /// <summary>Drops the pit (world unload, tests).</summary>
    public static void Clear()
    {
        if (_root != null) Object.Destroy(_root);
        _root = null;
    }

    private static float GetF(object o, string field, float fallback) =>
        HarmonyLib.AccessTools.Field(o.GetType(), field)?.GetValue(o) is float v ? v : fallback;

    private static void SetF(object o, string field, float value) =>
        HarmonyLib.AccessTools.Field(o.GetType(), field)?.SetValue(o, value);
}
