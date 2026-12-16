using BepInEx;
using BepInEx.Logging;
using DrakesCombatTrainer.Spike;
using HarmonyLib;

namespace DrakesCombatTrainer;

/// <summary>
/// Combat Trainer. A trainer NPC stands at the spawn stones; he takes you up to an arena above them where you fight him, a
/// Bjorn fighter or monsters you have unlocked, and dying there is only practice.
///
/// Forge/TrainerCreatures.cs builds both bodies (the Trainer and the Training Bjorn) when the game loads its prefabs (every client needs the same prefab
/// list). The Harmony patches are cheap type checks that return at once for anything that isn't ours. The timing probe
/// (spike) is only patched in when armed.
/// </summary>
[BepInPlugin(Guid, Name, Version)]
public sealed class TrainerPlugin : BaseUnityPlugin
{
    public const string Guid = "com.drakemods.combattrainer";
    public const string Name = "DrakesCombatTrainer";
    public const string Version = "0.2.0";

    internal static ManualLogSource Log = null!;
    internal static string ConfigDir = "";

    private void Awake()
    {
        Log = Logger;
        ConfigDir = System.IO.Path.Combine(Paths.ConfigPath, "DrakesCombatTrainer");
        global::DrakesCombatTrainer.Config.TrainerSettings.Bind(base.Config);
        global::DrakesCombatTrainer.Config.SettingsSync.Hook(base.Config);
        var h = new Harmony(Guid);
        h.PatchAll(typeof(global::DrakesCombatTrainer.Config.SettingsSync.Patches));             // server sync of the [Synced] settings
        h.PatchAll(typeof(global::DrakesCombatTrainer.Config.ArenaRules.Patches));               // skill gain and kill credit in the arena
        h.PatchAll(typeof(Forge.TrainerCreatures.SceneAwakePatch));   // builds the Trainer and the Training Bjorn (no Forge Runtime)
        h.PatchAll(typeof(TrainerBody_DodgeMortal));
        h.PatchAll(typeof(ArenaTrainer_RpcDamage));
        h.PatchAll(typeof(ArenaTrainer_IsEnemy));
        h.PatchAll(typeof(ArenaTrainer_CheckDeath));
        h.PatchAll(typeof(ArenaSession_CheckDeath));
        h.PatchAll(typeof(ArenaSession_OnDeath));
        h.PatchAll(typeof(ArenaSession_OnSpawned));
        h.PatchAll(typeof(ArenaSession_FindEnemy));
        h.PatchAll(typeof(ArenaSession_SetTarget));
        h.PatchAll(typeof(ArenaSession_NoBuilding));
        h.PatchAll(typeof(RentalLayer_Save));
        h.PatchAll(typeof(RentalLayer_Drop));
        h.PatchAll(typeof(RentalLayer_AddItem));
        h.PatchAll(typeof(RentalLayer_Stands));
        h.PatchAll(typeof(RentalLayer_ItemDropStart));
        h.PatchAll(typeof(RentalLayer_InventoryLoad));
        gameObject.AddComponent<TrainerSpawner>();
        gameObject.AddComponent<ArenaSession>();
        gameObject.AddComponent<ComboJudge>();             // idle (and unpatched) until a combo is practised or recorded
        if (System.IO.File.Exists(System.IO.Path.Combine(ConfigDir, "spike-probe.on")))
            TimingProbe.Arm("spike-probe.on");
    }
}
