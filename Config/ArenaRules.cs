using System;
using HarmonyLib;

namespace DrakesCombatTrainer.Config;

/// <summary>
/// The arena rules that hook the game: no skill gain (BlockSkillGain) and no kill credit for arena foes (BossKillCredit,
/// MonsterKillCredit). An arena foe carries the ZDO bool <see cref="ArenaFoeKey"/>, so a kill is recognised wherever it
/// is processed, even after a relog.
/// </summary>
internal static class ArenaRules
{
    public const string ArenaFoeKey = "DCT_ArenaFoe";
    private static readonly int ArenaFoeHash = ArenaFoeKey.GetStableHashCode();

    /// <summary>Set while an arena foe's death runs with credit off: the kill stat and kill record calls are skipped.</summary>
    private static bool _noCredit;
    private static readonly System.Reflection.FieldInfo? DreamField = AccessTools.Field(typeof(Character), "m_dreamCinematic");
    /// <summary>Set while an arena foe's death runs (credit or not): <see cref="CreditGiven"/> counts the stat calls that went through.</summary>
    private static bool _arenaDeath;
    public static int CreditBlocked, CreditGiven, SkillsBlocked;

    public static void MarkFoe(Character c)
    {
        var nview = c.GetComponent<ZNetView>();
        if (nview != null && nview.IsValid() && nview.IsOwner()) nview.GetZDO().Set(ArenaFoeHash, true);
    }

    public static bool IsArenaFoe(Character c)
    {
        var nview = c.GetComponent<ZNetView>();
        return nview != null && nview.IsValid() && nview.GetZDO().GetBool(ArenaFoeHash);
    }

    [HarmonyPatch]
    internal static class Patches
    {
        [HarmonyPatch(typeof(Player), nameof(Player.RaiseSkill)), HarmonyPrefix]
        private static bool RaiseSkill(Player __instance)
        {
            if (!TrainerSettings.BlockSkillGain.Value || __instance != Player.m_localPlayer || !ArenaSession.InArena(__instance)) return true;
            SkillsBlocked++;
            return false;
        }

        /// <summary>An arena foe dies: with credit off, no world key (progression), no dream, no stats, no kill records.</summary>
        [HarmonyPatch(typeof(Character), "OnDeath"), HarmonyPrefix]
        private static void Dying(Character __instance)
        {
            _noCredit = false;
            _arenaDeath = false;
            if (__instance is Player || !IsArenaFoe(__instance)) return;
            _arenaDeath = true;
            var credit = __instance.IsBoss() ? TrainerSettings.BossKillCredit.Value : TrainerSettings.MonsterKillCredit.Value;
            if (credit) return;
            __instance.m_defeatSetGlobalKey = "";
            DreamField?.SetValue(__instance, "");                  // newer than the build stubs
            _noCredit = true;
            CreditBlocked++;
            TrainerPlugin.Log.LogInfo($"Arena: {Utils.GetPrefabName(__instance.gameObject)} died in the arena: no kill credit.");
        }

        [HarmonyPatch(typeof(Character), "OnDeath"), HarmonyFinalizer]
        private static Exception? Died(Exception? __exception)
        {
            _noCredit = false;
            _arenaDeath = false;
            return __exception;
        }

        [HarmonyPatch(typeof(PlayerProfile), "IncrementStat"), HarmonyPrefix]
        private static bool Stat() => !_noCredit;

        [HarmonyPatch(typeof(PlayerProfile), "IncrementStatEnemy"), HarmonyPrefix]
        private static bool StatEnemy()
        {
            if (_arenaDeath && !_noCredit) CreditGiven++;
            return !_noCredit;
        }

        [HarmonyPatch(typeof(Game), "RegisterKill"), HarmonyPrefix]
        private static bool Kill() => !_noCredit;

        [HarmonyPatch(typeof(Game), "RPC_RegisterKill"), HarmonyPrefix]
        private static bool KillRpc() => !_noCredit;
    }
}
