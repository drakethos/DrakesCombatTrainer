using DrakesCombatTrainer;
using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DrakesCombatTrainer.Spike;

/// <summary>DrakesTestLab finds methods marked with an attribute named <c>TestHookAttribute</c>. No reference to DrakesTestLab.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestHookAttribute : Attribute
{
    public string Name { get; }
    public TestHookAttribute(string name) => Name = name;
}

/// <summary>Spike hooks: the TestLab suite DrakesCombatTrainer-Spike calls these. Debug tooling for the spike only.</summary>
internal static class SpikeHooks
{
    private static string Say(string s) { TrainerPlugin.Log.LogInfo("hook: " + s); return s; }

    private static readonly FieldInfo? Blocking = AccessTools.Field(typeof(Character), "m_blocking");
    private static readonly FieldInfo? VisRight = AccessTools.Field(typeof(VisEquipment), "m_rightItem");
    private static readonly FieldInfo? VisLeft = AccessTools.Field(typeof(VisEquipment), "m_leftItem");

    [TestHook("trainer.armProbe")]
    private static string ArmProbe()
    {
        TimingProbe.Arm("test hook");
        return TimingProbe.OutFile;
    }

    /// <summary>How the prefab was built and how the two options' prefabs are set up for saving.</summary>
    [TestHook("trainer.prefabInfo")]
    private static string PrefabInfo()
    {
        var zs = ZNetScene.instance;
        var p = TrainingBjornPrefab.Prefab;
        var player = zs?.GetPrefab("Player");
        var playerNv = player != null ? player.GetComponent<ZNetView>() : null;
        var comps = p != null ? string.Join(",", p.GetComponents<Component>().Select(c => c.GetType().Name)) : "-";
        var tb = p != null ? p.GetComponent<TrainingBjorn>() : null;
        return Say($"built={p != null} registered={p != null} persistent={(p != null && p.GetComponent<ZNetView>().m_persistent)} by=Forge " +
               $"components=[{comps}] name={tb?.m_name} health={tb?.m_health} defaultItems=[{(tb != null ? string.Join(",", tb.m_defaultItems.Select(i => i != null ? i.name : "null")) : "")}] " +
               $"walk={tb?.m_walkSpeed} run={tb?.m_runSpeed} maxStamina={tb?.m_maxStamina} eye={(tb != null && tb.m_eye != null)} " +
               $"playerPrefabPersistent={(playerNv != null && playerNv.m_persistent)}");
    }

    [TestHook("trainer.spawnBjorn")]
    private static GameObject SpawnBjorn(float dx = 0f, float dz = 6f)
    {
        var me = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var prefab = TrainingBjornPrefab.Prefab ?? throw new InvalidOperationException("prefab not built (is Forge Runtime installed and the pack deployed?)");
        var pos = me.transform.position + me.transform.right * dx + me.transform.forward * dz;
        if (ZoneSystem.instance != null) pos.y = ZoneSystem.instance.GetGroundHeight(pos) + 0.2f;
        var go = UnityEngine.Object.Instantiate(prefab, pos, Quaternion.LookRotation(-me.transform.forward));
        return go;
    }

    /// <summary>What the live Training Bjorns look like now (count, ZDO, gear, AI, stamina, block and roll state).</summary>
    [TestHook("trainer.bjornState")]
    private static string BjornState()
    {
        var all = TrainingBjornPrefab.All();
        if (all.Count == 0) return Say("count=0");
        var b = all[0];
        var nv = b.GetComponent<ZNetView>();
        var zdo = nv != null && nv.IsValid() ? nv.GetZDO() : null;
        var items = string.Join(",", b.GetInventory().GetEquippedItems().Select(i => i.m_dropPrefab != null ? i.m_dropPrefab.name : i.m_shared.m_name));
        var vis = b.GetComponent<VisEquipment>();
        var ai = b.GetComponent<TrainerAI>();
        return Say($"count={all.Count} name={b.GetHoverName()} isPlayer={b.IsPlayer()} type={b.GetType().Name} ai={(ai != null ? ai.GetType().Name + "/" + ai.m_mode : "-")} zdo={zdo != null} persistent={zdo?.Persistent} " +
               $"prefabHashOk={(zdo != null && zdo.GetPrefab() == TrainingBjornPrefab.PrefabName.GetStableHashCode())} owner={(nv != null && nv.IsOwner())} " +
               $"hp={b.GetHealth():0}/{b.GetMaxHealth():0} stamina={b.GetStamina():0}/{b.GetMaxStamina():0} equipped=[{items}] visRight={(vis != null ? VisRight?.GetValue(vis) : "-")} visLeft={(vis != null ? VisLeft?.GetValue(vis) : "-")} " +
               $"blocking={b.IsBlocking()} blockTimer={b.BlockTimer:0.00} zdoBlocking={(zdo != null && zdo.GetBool(ZDOVars.s_isBlockingHash))} inAttack={b.InAttack()} inDodge={b.InDodge()} invuln={b.IsDodgeInvincible()} " +
               $"swings={ai?.Swings} dodges={ai?.Dodges} guards={ai?.GuardsRaised} hitDelayGuess={ai?.m_hitDelayGuess:0.00} hitsTaken={b.HitsTaken} hitsWhileInvuln={b.HitsWhileInvuln}");
    }

    private static TrainingBjorn One() => TrainingBjornPrefab.All().FirstOrDefault() ?? throw new InvalidOperationException("no bjorn");

    /// <summary>Drive mode for the TrainerAI: idle, spar, defendparry, defenddodge. The trainee is the local player.</summary>
    [TestHook("trainer.bjornMode")]
    private static string BjornMode(string mode)
    {
        var b = One();
        var ai = b.GetComponent<TrainerAI>();
        ai.m_mode = (TrainerAI.Mode)Enum.Parse(typeof(TrainerAI.Mode), mode, true);
        ai.m_trainee = Player.m_localPlayer;
        b.SetBlocking(false);
        return Say("mode=" + ai.m_mode);
    }

    /// <summary>Code raises or lowers the guard directly (AI idle), the way TrainerAI does.</summary>
    [TestHook("trainer.bjornBlock")]
    private static string BjornBlock(bool on)
    {
        var b = One();
        b.GetComponent<TrainerAI>().m_mode = TrainerAI.Mode.Hold;
        b.SetBlocking(on);
        return Say($"blocking={b.IsBlocking()}");
    }

    /// <summary>Code swings: Humanoid.StartAttack at the local player.</summary>
    [TestHook("trainer.bjornSwing")]
    private static string BjornSwing(bool secondary = false)
    {
        var b = One();
        b.GetComponent<TrainerAI>().m_mode = TrainerAI.Mode.Hold;
        b.SetBlocking(false);
        var me = Player.m_localPlayer;
        if (me != null) b.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(me.transform.position - b.transform.position, Vector3.up));
        var before = b.GetStamina();
        var ok = b.StartAttack(me, secondary);
        return Say($"started={ok} stamina={before:0}->{b.GetStamina():0}");
    }

    /// <summary>Code rolls sideways.</summary>
    [TestHook("trainer.bjornDodge")]
    private static string BjornDodge()
    {
        var b = One();
        b.GetComponent<TrainerAI>().m_mode = TrainerAI.Mode.Hold;
        var before = b.GetStamina();
        var ok = b.Dodge(b.transform.right);
        return Say($"started={ok} stamina={before:0}->{b.GetStamina():0}");
    }

    public static string IFrameResult = "not run";

    /// <summary>Rolls, then 0.2 s later sends a real 40-slash hit from the local player: inside the window it must do nothing.</summary>
    [TestHook("trainer.dodgeAndHit")]
    private static string DodgeAndHit(float delay = 0.2f)
    {
        var b = One();
        b.GetComponent<TrainerAI>().m_mode = TrainerAI.Mode.Hold;
        IFrameResult = "pending";
        if (!b.Dodge(b.transform.right)) return Say("started=False");
        TimingProbe.Instance!.StartCoroutine(HitLater(b, delay));
        return Say("started=True");
    }

    private static System.Collections.IEnumerator HitLater(TrainingBjorn b, float delay)
    {
        yield return new WaitForSeconds(delay);
        var before = b.GetHealth();
        var inv = b.IsDodgeInvincible();
        var hit = new HitData { m_point = b.transform.position, m_dir = b.transform.forward * -1f };
        hit.m_damage.m_slash = 40f;
        hit.m_dodgeable = true;   // weapon swings set this; RPC_Damage only skips dodgeable hits during i-frames
        if (Player.m_localPlayer != null) hit.SetAttacker(Player.m_localPlayer);
        b.Damage(hit);
        yield return new WaitForSeconds(0.3f);
        IFrameResult = $"invulnAtHit={inv} hp={before:0}->{b.GetHealth():0} ignored={b.GetHealth() >= before - 0.5f}";
        TrainerPlugin.Log.LogInfo("i-frame check: " + IFrameResult);
    }

    [TestHook("trainer.iframeResult")]
    private static string IFrame() => Say(IFrameResult);

    /// <summary>Puts the Bjorn 2 m in front of the local player, facing them (after rolls carried it away).</summary>
    [TestHook("trainer.bjornComeHere")]
    private static string BjornComeHere(float distance = 2f)
    {
        var b = One();
        var me = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var pos = me.transform.position + me.transform.forward * distance;
        if (ZoneSystem.instance != null) pos.y = ZoneSystem.instance.GetGroundHeight(pos) + 0.1f;
        var rot = Quaternion.LookRotation(-me.transform.forward);
        b.transform.SetPositionAndRotation(pos, rot);
        if (b.GetComponent<Rigidbody>() is { } body)
        {
            body.position = pos;      // the body wins over the transform on the next physics step
            body.rotation = rot;
            body.velocity = Vector3.zero;
        }
        return Say($"placed {distance:0.0} m in front");
    }

    /// <summary>Who owns the Bjorn's ZDO now: the uid, whether it is this game, and whether ZNet counts that uid as connected.</summary>
    [TestHook("trainer.bjornOwner")]
    private static string BjornOwner()
    {
        var zdo = One().GetComponent<ZNetView>().GetZDO();
        var owner = zdo.GetOwner();
        var at = One().transform.position;
        var peers = ZNet.instance != null
            ? string.Join("; ", ZNet.instance.GetPeers().Select(p => $"{p.m_playerName}#{p.m_uid} ref=({p.GetRefPos().x:0},{p.GetRefPos().z:0}) distToBjorn={Vector3.Distance(p.GetRefPos(), at):0}m"))
            : "-";
        return Say($"owner={owner} mine={owner == ZDOMan.GetSessionID()} connected={(ZNet.instance != null && ZNet.instance.IsConnected(owner))} ownerPeerFound={(ZNet.instance?.GetPeer(owner) != null)} peers=[{peers}]");
    }

    [TestHook("trainer.dodgeReport")]
    private static string DodgeReport()
    {
        var b = One();
        return Say($"moved={b.LastDodgeMoved:0.00} inDodgeSeconds={b.LastDodgeInDodgeSeconds:0.00} invulnSeconds={b.LastDodgeInvulnSeconds:0.00} mortalEvent={b.LastDodgeMortalEvent} invulnSeen={b.LastDodgeInvulnSeen} stillInDodge={b.InDodge()}");
    }

    [TestHook("trainer.lastBjornBlock")]
    private static string LastBjornBlock() => Say(One().LastBlock);

    [TestHook("trainer.bjornHurt")]
    private static string BjornHurt()
    {
        var b = One();
        return Say($"hurt={b.GetHealth() < b.GetMaxHealth() - 0.5f} hp={b.GetHealth():0}/{b.GetMaxHealth():0}");
    }

    [TestHook("trainer.healBjorn")]
    private static string HealBjorn()
    {
        var b = One();
        b.SetHealth(b.GetMaxHealth());
        return Say($"hp={b.GetHealth():0}");
    }

    /// <summary>Model, hair, beard and colours (hair/beard are item prefab names, e.g. Hair5 / Beard3).</summary>
    [TestHook("trainer.setLook")]
    private static string SetLook(int model, string hair, string beard)
    {
        One().SetLook(model, hair, beard, new Vector3(0.55f, 0.4f, 0.3f), new Vector3(0.8f, 0.25f, 0.1f));
        return LookState();
    }

    /// <summary>The look as the ZDO carries it and as VisEquipment draws it (m_current* = what is on screen).</summary>
    [TestHook("trainer.lookState")]
    private static string LookState()
    {
        var b = One();
        var vis = b.GetComponent<VisEquipment>();
        var zdo = b.GetComponent<ZNetView>().GetZDO();
        var cur = typeof(VisEquipment).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(f => f.Name.StartsWith("m_current") && (f.Name.Contains("Model") || f.Name.Contains("Hair") || f.Name.Contains("Beard")))
            .Select(f => f.Name + "=" + f.GetValue(vis));
        return Say($"zdoModel={zdo.GetInt(ZDOVars.s_modelIndex)} zdoHair={zdo.GetInt(ZDOVars.s_hairItem)} zdoBeard={zdo.GetInt(ZDOVars.s_beardItem)} " +
                   $"hair5={"Hair5".GetStableHashCode()} beard3={"Beard3".GetStableHashCode()} zdoSkin={zdo.GetVec3(ZDOVars.s_skinColor, Vector3.zero)} zdoHairColor={zdo.GetVec3(ZDOVars.s_hairColor, Vector3.zero)} " +
                   $"owner={b.GetComponent<ZNetView>().IsOwner()} {string.Join(" ", cur)}");
    }

    [TestHook("trainer.killBjorn")]
    private static string KillBjorn()
    {
        var b = One();
        var hit = new HitData { m_point = b.transform.position };
        hit.m_damage.m_damage = 99999f;
        b.Damage(hit);
        return Say("sent");
    }

    /// <summary>What the probe saw: per foe the attacks (anim, hit time), blocks, parries, dodges.</summary>
    [TestHook("trainer.probeSummary")]
    private static string ProbeSummary()
    {
        var groups = TimingProbe.Attacks.GroupBy(a => a.Foe).Select(g =>
            $"{g.Key}: attacks={g.Count()} hits={g.Count(a => a.Hit >= 0f)} blocked={g.Count(a => a.Blocked)} parried={g.Count(a => a.Parry)} " +
            $"anims=[{string.Join(",", g.Select(a => a.Anim).Distinct())}] hitAfter=[{string.Join(",", g.Where(a => a.Hit >= 0f).Select(a => (a.Hit - a.Start).ToString("0.00")))}]");
        return Say($"armed={TimingProbe.Instance != null} " + string.Join(" | ", groups) + $" | foeStaggers={TimingProbe.Staggers.Count}");
    }

    [TestHook("trainer.removeBjorns")]
    private static int RemoveBjorns()
    {
        var all = TrainingBjornPrefab.All();
        foreach (var b in all) ZNetScene.instance.Destroy(b.gameObject);
        return all.Count;
    }
}
