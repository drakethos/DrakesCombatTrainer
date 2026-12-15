using System.Globalization;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// Where the arena is. Like a vanilla dungeon interior it sits high above the world: the spawn stones' X/Z at
/// <see cref="Height"/>. The server finds the stones and writes the centre onto both Trainers' ZDOs; a player remembers
/// it (and where to go home to) in their own character data when they travel, so a login inside the arena can always be
/// sent home even before any Trainer has loaded.
/// </summary>
internal static class ArenaPlace
{
    public const float Height = 5000f;
    /// <summary>Above this the game treats you as indoors (no weather, no map), same as its dungeons.</summary>
    public const float InteriorY = 4000f;
    public const float Radius = 22f;          // pit floor radius (inside the wall)
    public const float WallHeight = 6f;

    private const string KeyCentre = "DCT_ArenaCentre";
    private const string KeyHome = "DCT_ArenaHome";

    /// <summary>Where you stand when you arrive (back to the Trainer's ring, facing the middle).</summary>
    public static Vector3 Arrival(Vector3 centre) => centre + new Vector3(0f, 0.3f, -Radius + 6f);

    /// <summary>The arena Trainer's post: at the edge, facing the middle.</summary>
    public static Vector3 TrainerPost(Vector3 centre) => centre + new Vector3(-3f, 0.1f, -Radius + 3f);

    /// <summary>Where fights start: the far side of the pit.</summary>
    public static Vector3 FoeSpot(Vector3 centre) => centre + new Vector3(0f, 0.3f, 6f);

    /// <summary>Is <paramref name="pos"/> in the arena (high up and over the pit), given its centre?</summary>
    public static bool IsInside(Vector3 pos, Vector3 centre)
    {
        if (pos.y < InteriorY) return false;
        var flat = new Vector2(pos.x - centre.x, pos.z - centre.z);
        return flat.magnitude < Radius + 40f;
    }

    public static Vector3? SavedCentre(Player p) => Read(p, KeyCentre);
    public static Vector3? SavedHome(Player p) => Read(p, KeyHome);

    public static void Remember(Player p, Vector3 centre, Vector3 home)
    {
        p.m_customData[KeyCentre] = Write(centre);
        p.m_customData[KeyHome] = Write(home);
    }

    private static Vector3? Read(Player p, string key)
    {
        if (!p.m_customData.TryGetValue(key, out var s)) return null;
        var parts = s.Split(';');
        if (parts.Length != 3) return null;
        return float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
               && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
               && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z)
            ? new Vector3(x, y, z)
            : null;
    }

    private static string Write(Vector3 v) =>
        string.Join(";", v.x.ToString("0.##", CultureInfo.InvariantCulture), v.y.ToString("0.##", CultureInfo.InvariantCulture), v.z.ToString("0.##", CultureInfo.InvariantCulture));
}
