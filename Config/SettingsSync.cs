using System;
using System.Linq;
using System.Text;
using HarmonyLib;

namespace DrakesCombatTrainer.Config;

/// <summary>
/// Server sync for the [Synced] settings, built in (no ServerSync): the server sends its values to each player who joins
/// (and again to everyone when its config changes); a client asks once its character spawns, in case it missed that.
/// Clients keep the values in memory only: their own config file is never written. Leaving the server drops them.
/// Sent peer by peer: Valheim 1.0 changed ZRoutedRpc.Everybody, and a compiled-in constant would miss everyone.
/// </summary>
internal static class SettingsSync
{
    public const string RpcSettings = "DCT_Settings", RpcRequest = "DCT_SettingsRequest";

    /// <summary>True when the server's values are in force here.</summary>
    public static bool ServerLocks
    {
        get
        {
            var lockSetting = TrainerSettings.LockConfiguration;
            return lockSetting != null && lockSetting.HasRemote && lockSetting.Remote;
        }
    }

    /// <summary>"Section.Key\tvalue" lines for every synced setting.</summary>
    public static string Payload()
    {
        var sb = new StringBuilder();
        foreach (var kv in TrainerSettings.All) sb.Append(kv.Key).Append('\t').Append(kv.Value.Write()).Append('\n');
        return sb.ToString();
    }

    /// <summary>Takes the server's values (a client).</summary>
    public static int Apply(string payload)
    {
        var n = 0;
        foreach (var line in payload.Split('\n'))
        {
            var tab = line.IndexOf('\t');
            if (tab <= 0 || !TrainerSettings.All.TryGetValue(line.Substring(0, tab), out var s)) continue;
            try { s.Read(line.Substring(tab + 1)); n++; }
            catch (Exception ex) { TrainerPlugin.Log.LogWarning($"Settings from the server: {line.Substring(0, tab)} not read ({ex.Message})."); }
        }
        TrainerPlugin.Log.LogInfo($"Settings from the server: {n} applied (locked={ServerLocks}). {TrainerSettings.Describe()}");
        return n;
    }

    public static void ClearServerValues()
    {
        foreach (var s in TrainerSettings.All.Values) s.Clear();
    }

    private static readonly System.Reflection.MethodInfo? ServerPeerMethod = AccessTools.Method(typeof(ZRoutedRpc), "GetServerPeerID");

    /// <summary>The server's peer id (GetServerPeerID is private in the live game).</summary>
    private static long ServerPeer() => ZRoutedRpc.instance == null || ServerPeerMethod == null ? 0L : (long)ServerPeerMethod.Invoke(ZRoutedRpc.instance, null);

    private static bool IsServer => ZNet.instance != null && ZNet.instance.IsServer();

    /// <summary>Sends the server's values to one player.</summary>
    public static void SendTo(long uid)
    {
        if (!IsServer || ZRoutedRpc.instance == null || uid == 0L) return;
        ZRoutedRpc.instance.InvokeRoutedRPC(uid, RpcSettings, Payload());
    }

    /// <summary>The server's config changed: everyone connected gets the new values.</summary>
    public static void SendToAll()
    {
        if (!IsServer || ZNet.instance == null) return;
        foreach (var peer in ZNet.instance.GetPeers())
            if (peer != null && peer.m_uid != 0L) SendTo(peer.m_uid);
    }

    public static void Hook(BepInEx.Configuration.ConfigFile config)
    {
        config.SettingChanged += (_, e) =>
        {
            if (TrainerSettings.All.ContainsKey(e.ChangedSetting.Definition.Section + "." + e.ChangedSetting.Definition.Key)) SendToAll();
        };
    }

    private static void Register(ZRoutedRpc rpc)
    {
        rpc.Register<string>(RpcSettings, (sender, payload) =>
        {
            if (IsServer) return;                                       // the server has its own file
            if (ZRoutedRpc.instance != null && sender != ServerPeer()) return;
            Apply(payload);
        });
        rpc.Register(RpcRequest, sender => SendTo(sender));
    }

    [HarmonyPatch]
    internal static class Patches
    {
        [HarmonyPatch(typeof(ZNet), "Awake"), HarmonyPostfix]
        private static void Awake()
        {
            ClearServerValues();
            if (ZRoutedRpc.instance != null) Register(ZRoutedRpc.instance);
        }

        [HarmonyPatch(typeof(ZNet), "OnDestroy"), HarmonyPostfix]
        private static void Left() => ClearServerValues();

        /// <summary>A player joined (the server's routed RPC now knows them; ZNet.RPC_PeerInfo adds them here): send the settings.</summary>
        [HarmonyPatch(typeof(ZRoutedRpc), "AddPeer"), HarmonyPostfix]
        private static void Joined(ZNetPeer peer)
        {
            if (IsServer && peer != null) SendTo(peer.m_uid);
        }

        /// <summary>A client asks once its character is in the world (covers a join message it missed).</summary>
        [HarmonyPatch(typeof(Player), nameof(Player.OnSpawned)), HarmonyPostfix]
        private static void Spawned(Player __instance)
        {
            if (__instance != Player.m_localPlayer || IsServer || ZRoutedRpc.instance == null) return;
            ZRoutedRpc.instance.InvokeRoutedRPC(ServerPeer(), RpcRequest);
        }
    }
}
