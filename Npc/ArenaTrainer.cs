using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Libs.UI;
using HarmonyLib;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// The Trainer: a stocky, one-eyed, red-bearded old fighter, a head shorter than a player. Built on the Player (Forge/TrainerCreatures.cs) and drawn
/// with his own model (<see cref="TrainerModel"/>). One stands at
/// the spawn stones and one in the arena; the server places both (<see cref="TrainerSpawner"/>). Press E to talk
/// (<see cref="TrainerTalk"/>).
///
/// He can't be hurt and monsters leave him alone, except while he spars with someone: then only that player's hits count,
/// and at <see cref="YieldAt"/> of his health he stops and heals instead of dying.
/// </summary>
public sealed class ArenaTrainer : TrainerBody
{
    public const string PrefabName = "DCT_ArenaTrainer";
    public const string DisplayName = "the Trainer";
    public static float YieldAt = 0.15f;

    private static readonly int KSparWith = "dct_spar".GetStableHashCode();     // player id he is sparring with (0 = none)
    private static readonly int KSparSince = "dct_spar_since".GetStableHashCode();   // when it started (world time ticks)
    internal static readonly int KArena = "dct_arena".GetStableHashCode();      // arena centre (written by the server)
    internal static readonly int KPost = "dct_post".GetStableHashCode();        // where he stands
    private static readonly int KLookDone = "dct_look".GetStableHashCode();

    public static readonly List<ArenaTrainer> Instances = new();

    /// <summary>He is drawn with his own model (<see cref="TrainerModel"/>), not the Player's body.</summary>
    public bool HasModel { get; private set; }

    public bool InArena => transform.position.y > ArenaPlace.InteriorY;

    public override void Awake()
    {
        base.Awake();
        Instances.Add(this);
        // the arena copy needs its floor before its first physics step (a dedicated server builds the pit too)
        // (a fresh spawn has no centre on its ZDO yet: the spawner built the pit just before; don't move it to his feet)
        if (InArena && (ArenaCentre is { } c ? true : !ArenaPit.IsBuilt)) ArenaPit.EnsureAround(ArenaCentre ?? transform.position);
    }

    public override void Start()
    {
        base.Start();
        // his own stocky body: a look only, his collider and reach stay a player's
        if (m_visual != null) HasModel = TrainerModel.Attach(this, m_visual);
        if (m_nview != null && m_nview.IsValid() && m_nview.IsOwner() && !m_nview.GetZDO().GetBool(KLookDone))
        {
            // red hair and beard, weathered skin; saved in the ZDO, so it is set once
            SetLook(0, "Hair6", "Beard10", new Vector3(0.62f, 0.45f, 0.36f), new Vector3(0.75f, 0.2f, 0.06f));
            m_nview.GetZDO().Set(KLookDone, true);
        }
        DrakeWorldMarker.Attach(transform, "!", new Color(1f, 0.85f, 0.2f), HasModel ? 2.25f : 2.2f, 0.9f);
    }

    public override void OnDestroy()
    {
        Instances.Remove(this);
        base.OnDestroy();
    }

    public Vector3? ArenaCentre
    {
        get
        {
            var zdo = m_nview != null && m_nview.IsValid() ? m_nview.GetZDO() : null;
            if (zdo == null) return null;
            var v = zdo.GetVec3(KArena, Vector3.zero);
            return v == Vector3.zero ? null : v;
        }
    }

    public Vector3 Post
    {
        get
        {
            var zdo = m_nview != null && m_nview.IsValid() ? m_nview.GetZDO() : null;
            var v = zdo != null ? zdo.GetVec3(KPost, Vector3.zero) : Vector3.zero;
            return v == Vector3.zero ? transform.position : v;
        }
    }

    public long SparringWith => m_nview != null && m_nview.IsValid() ? m_nview.GetZDO().GetLong(KSparWith, 0L) : 0L;

    /// <summary>
    /// Why his spar (or combo-practice stand) should end now, or null: it names you but you hold no spar (left over from a
    /// relog or crash: the marker lives on his ZDO), its player isn't in the arena any more, or it ran past MaxSparMinutes.
    /// </summary>
    public string? SparOverReason(Player? local)
    {
        var with = SparringWith;
        if (with == 0L || m_nview == null || !m_nview.IsValid()) return null;
        if (local != null && with == local.GetPlayerID())
        {
            if (ArenaSession.SparringTrainer != this) return "left over from a session that's gone";
            if (!ArenaSession.InArena(local)) return "you left the arena";
        }
        else
        {
            var other = Player.GetAllPlayers().FirstOrDefault(x => x != null && x.GetPlayerID() == with);
            var centre = ArenaCentre;
            if (other == null || centre == null || !ArenaPlace.IsInside(other.transform.position, centre.Value)) return "nobody to spar with";
        }
        var since = m_nview.GetZDO().GetLong(KSparSince, 0L);
        if (since > 0L && ZNet.instance != null &&
            (ZNet.instance.GetTime() - new System.DateTime(since)).TotalMinutes > Config.TrainerSettings.MaxSparMinutes.Value)
            return "time's up";
        return null;
    }

    /// <summary>Tests: makes the spar look <paramref name="minutes"/> old.</summary>
    internal void BackdateSpar(float minutes)
    {
        if (m_nview != null && m_nview.IsValid() && ZNet.instance != null)
            m_nview.GetZDO().Set(KSparSince, (ZNet.instance.GetTime() - System.TimeSpan.FromMinutes(minutes)).Ticks);
    }

    /// <summary>Ends his spar if <see cref="SparOverReason"/> says so; true when it did.</summary>
    public bool ClearStaleSpar(Player? local)
    {
        var why = SparOverReason(local);
        if (why == null) return false;
        TrainerPlugin.Log.LogInfo($"Trainer: spar with {SparringWith} ended: {why}.");
        if (local != null && SparringWith == local.GetPlayerID() && ArenaSession.SparringTrainer == this)
        {
            ArenaSession.StopFight();
            if (ArenaSession.ComboPracticing) ArenaSession.EndCombo();
            Say(why == "time's up" ? "That's enough for one bout. Catch your breath." : "We're done here.");
        }
        SetSparring(null);
        return true;
    }

    /// <summary>The local player starts or ends a spar with him (this client takes ownership to drive him).</summary>
    public void SetSparring(Player? with)
    {
        if (m_nview == null || !m_nview.IsValid()) return;
        if (!m_nview.IsOwner()) m_nview.ClaimOwnership();
        m_nview.GetZDO().Set(KSparWith, with != null ? with.GetPlayerID() : 0L);
        m_nview.GetZDO().Set(KSparSince, with != null && ZNet.instance != null ? ZNet.instance.GetTime().Ticks : 0L);
        var ai = GetComponent<TrainerAI>();
        ai.m_trainee = with;
        ai.m_mode = with != null ? TrainerAI.Mode.Spar : TrainerAI.Mode.Idle;
        if (with == null)
        {
            SetBlocking(false);
            SetHealth(GetMaxHealth());
        }
    }

    /// <summary>Combo practice: he stands in front of the player as a target (hits land, he never answers or yields).</summary>
    public void SetDummy(Player? with)
    {
        SetSparring(with);
        if (with != null) GetComponent<TrainerAI>().m_mode = TrainerAI.Mode.Dummy;
    }

    public bool IsDummy => GetComponent<TrainerAI>() is { m_mode: TrainerAI.Mode.Dummy };

    /// <summary>Whether a hit from <paramref name="attacker"/> may land: only his sparring partner's, only while sparring.</summary>
    internal bool AcceptsHitFrom(Character? attacker) =>
        attacker is Player p && SparringWith != 0L && p.GetPlayerID() == SparringWith;

    /// <summary>The last spar blow: raw before scaling, the target, the biome it was scaled to (tests read it).</summary>
    public static string LastSparHit = "none";
    /// <summary>The era his spar blows are capped at (set by the fight setup; null = the player's furthest).</summary>
    public static string? SparEra;

    /// <summary>A training blow: never more than a tough foe of the furthest biome the player has opened would deal.</summary>
    internal void ScaleSparHit(Player p, HitData hit)
    {
        var raw = hit.GetTotalDamage();
        var era = SparEra ?? ArenaFoes.Furthest(p);
        var target = ArenaFoes.SparHitFor(era);
        if (raw > target && raw > 0f) hit.ApplyModifier(target / raw);
        LastSparHit = $"raw={raw:0} scaledTo={hit.GetTotalDamage():0} tier={era}";
    }

    /// <summary>After a hit landed: yield before dying.</summary>
    internal void CheckYield()
    {
        if (SparringWith == 0L || GetHealth() > GetMaxHealth() * YieldAt) return;
        if (IsDummy) { SetHealth(GetMaxHealth()); return; }       // a practice dummy patches himself up and stands there
        var partner = Player.m_localPlayer;
        SetSparring(null);
        Say("Hah! Enough, enough. You got me.");
        ArenaSession.OnTrainerYielded(partner);
    }

    public void Say(string text, float seconds = 5f)
    {
        if (Chat.instance != null)
            Chat.instance.SetNpcText(gameObject, Vector3.up * (HasModel ? 1.95f : 2.1f), 20f, seconds, DisplayName, text, false);
    }

    public void Laugh()
    {
        if (m_zanim != null) m_zanim.SetTrigger("emote_laugh");
    }

    public override string GetHoverName() => DisplayName;

    public override string GetHoverText() =>
        Localization.instance.Localize($"{DisplayName}\n[<color=yellow><b>$KEY_Use</b></color>] Talk");

    public static ArenaTrainer? Nearest(Vector3 to, float within = 60f) =>
        Instances.Where(t => t != null && (t.transform.position - to).sqrMagnitude < within * within)
            .OrderBy(t => (t.transform.position - to).sqrMagnitude).FirstOrDefault();
}

/// <summary>The Trainer can't be hurt except by his sparring partner; a hit that would drop him low makes him yield.</summary>
[HarmonyPatch(typeof(Character), "RPC_Damage")]
internal static class ArenaTrainer_RpcDamage
{
    private static bool Prefix(Character __instance, HitData hit)
    {
        if (__instance is ArenaTrainer t) return hit != null && t.AcceptsHitFrom(hit.GetAttacker());
        // his blows on his sparring partner are training blows: scaled to the partner's progress (runs on the victim's client)
        if (hit != null && __instance is Player p && hit.GetAttacker() is ArenaTrainer trainer) trainer.ScaleSparHit(p, hit);
        return true;
    }

    private static void Postfix(Character __instance)
    {
        if (__instance is ArenaTrainer t) t.CheckYield();
    }
}

/// <summary>Monsters never pick the Trainer as an enemy, and he never picks anyone on his own (only his sparring partner).</summary>
[HarmonyPatch(typeof(BaseAI), nameof(BaseAI.IsEnemy), typeof(Character), typeof(Character))]
internal static class ArenaTrainer_IsEnemy
{
    private static bool Prefix(Character a, Character b, ref bool __result)
    {
        if (a is not ArenaTrainer && b is not ArenaTrainer) return true;
        // melee hits only land on enemies, so his sparring partner (and only they) count as one while the spar runs
        var t = a as ArenaTrainer ?? (ArenaTrainer)b;
        var other = ReferenceEquals(t, a) ? b : a;
        __result = other is Player p && t.SparringWith != 0L && p.GetPlayerID() == t.SparringWith;
        return false;
    }
}

/// <summary>He never dies: a blow that would drop him to 0 makes him yield (and heal) instead.</summary>
[HarmonyPatch(typeof(Character), "CheckDeath")]
internal static class ArenaTrainer_CheckDeath
{
    private static bool Prefix(Character __instance)
    {
        if (__instance is not ArenaTrainer t || t.GetHealth() > 0f) return true;
        if (t.SparringWith != 0L) t.CheckYield();
        else t.SetHealth(t.GetMaxHealth());
        return false;
    }
}
