using DrakesCombatTrainer;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace DrakesCombatTrainer.Spike;

/// <summary>One foe attack as the coach sees it. Times are Time.time (seconds of game clock).</summary>
internal sealed class AttackRec
{
    public int FoeId;
    public string Foe = "";
    public string Anim = "";
    public float Start = -1f, End = -1f, Hit = -1f;
    public float Dist;                       // metres from the trainee when the swing started
    public bool Blocked, Parry, DodgeInvuln;
    public float BlockTimer = -1f;           // Humanoid.m_blockTimer read inside BlockAttack: how long the guard had been up
    public float BlockRaisedAt = -1f;        // the probe's own edge of IsBlocking() (cross-check of BlockTimer)
    public float Stamina = -1f, StaminaMax;  // at the moment the hit was blocked (or landed)
    public float DodgeAt = -1f;              // a roll that started during this swing
    public float Damage, Raw, HpAfter;
    public bool Staggered, GuardBroken;      // the trainee staggered within 0.8 s of this hit (after a block = guard broken)
    public bool Written;
}

/// <summary>A stagger of a foe and what the trainee did with the opening.</summary>
internal sealed class StaggerRec
{
    public int FoeId;
    public string Foe = "";
    public float Start, End = -1f;
    public string Cause = "";                // parry, hit, unknown
    public int Hits;
    public float Damage;
    public float FirstHitAfter = -1f;
    /// <summary>When the trainee's first swing started inside the window (0 = already swinging when it began). The punish
    /// call is judged on this, not on the hit landing: a swing's own wind-up isn't the player's slowness.</summary>
    public float FirstSwingAfter = -1f;
}

/// <summary>
/// Spike (b): reads the trainee's (the local player's) timing against every foe near them. Polls what any client can see
/// (InAttack, IsBlocking, InDodge, IsStaggering are animator / owner state of the local player) and hooks the two places
/// only the victim's owner sees: Humanoid.BlockAttack (m_blockTimer, stamina) and Character.RPC_Damage (the hit). Both run
/// on the trainee's own client in multiplayer, because a player always owns their own character.
/// Patches are applied by <see cref="Arm"/> only; unarmed, the probe costs nothing.
/// </summary>
internal sealed class TimingProbe : MonoBehaviour
{
    public static TimingProbe? Instance;
    private static Harmony? _harmony;
    public static string OutFile = "";
    /// <summary>Spike data file (only when armed by the spike flag); the coach arms the probe without it.</summary>
    public static bool WriteFile;

    // live events for the coach (DrakesCombatTrainer.Coach): an attack landed on the trainee, an attack ended, the trainee's
    // guard broke, a foe staggered, the trainee's first hit in that window, the window closed
    public static Action<AttackRec>? Hit, Closed, GuardBroken;
    public static Action<StaggerRec>? FoeStaggered, Punished, StaggerEnded;

    public static readonly List<AttackRec> Attacks = new();
    public static readonly List<StaggerRec> Staggers = new();
    private readonly Dictionary<Character, AttackRec> _open = new();
    private readonly Dictionary<Character, AttackRec> _lastClosed = new();   // a projectile (Troll rock) lands after its swing closed
    public static int DodgeCalls, DodgeEdges;                                            // Player.Dodge really ran (cross-check of the InDodge edge)
    private readonly Dictionary<Character, StaggerRec> _foeStagger = new();
    private readonly HashSet<Character> _wasAttacking = new();
    private bool _wasBlocking, _wasDodging, _wasStaggering, _wasSwinging;
    internal static bool _dodgeCallSeen;
    private float _blockUpAt = -1f;

    private static readonly FieldInfo? CurrentAttack = AccessTools.Field(typeof(Humanoid), "m_currentAttack");
    private static readonly FieldInfo? BlockTimerField = AccessTools.Field(typeof(Humanoid), "m_blockTimer");

    public static void Arm(string why, bool writeFile = true)
    {
        if (Instance != null) { WriteFile |= writeFile; return; }
        WriteFile = writeFile;
        var go = new GameObject("DCT_TimingProbe");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<TimingProbe>();
        _harmony = new Harmony(TrainerPlugin.Guid + ".probe");
        _harmony.PatchAll(typeof(Probe_BlockAttack));
        _harmony.PatchAll(typeof(Probe_RpcDamage));
        _harmony.PatchAll(typeof(Probe_Dodge));
        var dir = Path.Combine(TrainerPlugin.ConfigDir, "spike");
        Directory.CreateDirectory(dir);
        OutFile = Path.Combine(dir, "timings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".jsonl");
        TrainerPlugin.Log.LogInfo($"Timing probe armed ({why}); writing {OutFile}");
    }

    public static void Disarm()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;
        if (Instance != null) Destroy(Instance.gameObject);
        Instance = null;
    }

    private static Player? Trainee => Player.m_localPlayer;

    private void FixedUpdate()
    {
        var me = Trainee;
        if (me == null || me.IsDead()) return;
        var now = Time.time;

        var blocking = me.IsBlocking();
        if (blocking && !_wasBlocking) _blockUpAt = now;
        _wasBlocking = blocking;

        var dodging = me.InDodge();
        if (dodging && !_wasDodging) DodgeEdges++;
        if (_dodgeCallSeen) { _dodgeCallSeen = false; if (!dodging) dodging = true; }
        if (dodging && !_wasDodging)
            foreach (var rec in _open.Values)
                if (rec.Hit < 0f && rec.DodgeAt < 0f) rec.DodgeAt = now;
        _wasDodging = dodging;

        var swinging = me.InAttack();
        if (swinging && !_wasSwinging)
            foreach (var w in _foeStagger.Values)
                if (w.FirstSwingAfter < 0f) w.FirstSwingAfter = now - w.Start;
        _wasSwinging = swinging;

        var staggering = me.IsStaggering();
        if (staggering && !_wasStaggering)
        {
            var last = Attacks.Where(a => a.Hit >= 0f && now - a.Hit < 0.8f).OrderByDescending(a => a.Hit).FirstOrDefault();
            if (last != null)
            {
                last.Staggered = true; last.GuardBroken = last.Blocked;
                if (last.GuardBroken) GuardBroken?.Invoke(last);
            }
        }
        _wasStaggering = staggering;

        foreach (var c in Character.GetAllCharacters())
        {
            if (c == null || c == me || c.IsPlayer() || c.IsDead() || c.IsTamed()) continue;
            var d = Vector3.Distance(c.transform.position, me.transform.position);
            if (d > 40f) { _wasAttacking.Remove(c); continue; }

            var attacking = c is Humanoid h && h.InAttack();
            var was = _wasAttacking.Contains(c);
            if (attacking && !was)
            {
                if (_open.TryGetValue(c, out var prev) && !_lastClosed.ContainsKey(c)) Close(prev, now);
                var anim = CurrentAttack?.GetValue(c) is Attack atk ? atk.m_attackAnimation : "?";
                var rec = new AttackRec { FoeId = c.GetInstanceID(), Foe = Clean(c.name), Anim = anim, Start = now, Dist = d };
                _open[c] = rec;
                Attacks.Add(rec);
                _wasAttacking.Add(c);
            }
            else if (!attacking && was)
            {
                _wasAttacking.Remove(c);
                if (_open.TryGetValue(c, out var rec)) rec.End = now;
            }

            var st = c.IsStaggering();
            _foeStagger.TryGetValue(c, out var srec);
            if (st && srec == null)
            {
                var cause = Attacks.Any(a => a.FoeId == c.GetInstanceID() && a.Parry && now - a.Hit < 0.6f) ? "parry" : "hit";
                srec = new StaggerRec { FoeId = c.GetInstanceID(), Foe = Clean(c.name), Start = now, Cause = cause, FirstSwingAfter = me.InAttack() ? 0f : -1f };
                _foeStagger[c] = srec;
                Staggers.Add(srec);
                FoeStaggered?.Invoke(srec);
            }
            else if (!st && srec != null)
            {
                srec.End = now;
                _foeStagger.Remove(c);
                Write(StaggerJson(srec));
                StaggerEnded?.Invoke(srec);
            }
        }

        // close swings that ended a while ago (a late hit can still land just after the animation tag ends)
        foreach (var kv in _open.ToList())
            if (kv.Key == null || (kv.Value.End >= 0f && now - kv.Value.End > 0.9f) || now - kv.Value.Start > 6f)
            {
                if (kv.Value.Hit < 0f && kv.Key != null) { _lastClosed[kv.Key] = kv.Value; continue; }   // held back: a projectile may still land
                Close(kv.Value, now);
                _open.Remove(kv.Key!);
            }
    }

    private void LateUpdate()
    {
        var now = Time.time;
        foreach (var kv in _lastClosed.ToList())
            if (kv.Key == null || now - kv.Value.Start > 5f)
            {
                Close(kv.Value, now);
                _lastClosed.Remove(kv.Key!);
                if (kv.Key != null && _open.TryGetValue(kv.Key, out var o) && o == kv.Value) _open.Remove(kv.Key);
            }
    }

    private void Close(AttackRec rec, float now)
    {
        if (rec.Written) return;
        if (rec.End < 0f) rec.End = now;
        rec.Written = true;
        Write(AttackJson(rec));
        Closed?.Invoke(rec);
    }

    // ---- hooks -----------------------------------------------------------------------------------------------------
    internal static (bool on, float timer, float stamina, float staminaMax, bool blocked, bool parry) PendingBlock;

    internal static void OnBlock(Humanoid who, float timer, bool result)
    {
        if (Instance == null || who != Trainee) return;
        var me = (Player)who;
        // the public inventory, not the protected Humanoid.GetCurrentBlocker (publicized at compile time, throws in game)
        var shield = me.GetInventory().GetEquippedItems().FirstOrDefault(i => i.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield) ?? me.GetCurrentWeapon();
        var timedBonus = shield != null ? shield.m_shared.m_timedBlockBonus : 0f;
        PendingBlock = (true, timer, me.GetStamina(), me.GetMaxStamina(), result, result && timedBonus > 1f && timer >= 0f && timer < 0.25f);
    }

    internal static void OnDamage(Character victim, HitData hit, float hpBefore, float raw, bool dodgeInvuln)
    {
        var me = Trainee;
        if (Instance == null || me == null) return;
        var attacker = hit.GetAttacker();
        var now = Time.time;
        if (victim == me)
        {
            var rec = attacker != null && Instance._open.TryGetValue(attacker, out var r) && r.Hit < 0f ? r : null;
            if (rec == null)
            {
                rec = new AttackRec { FoeId = attacker != null ? attacker.GetInstanceID() : 0, Foe = attacker != null ? Clean(attacker.name) : hit.m_hitType.ToString(), Anim = "(no swing seen)", Start = now };
                Attacks.Add(rec);
                if (attacker != null) Instance._open[attacker] = rec;
            }
            rec.Hit = now;
            rec.Raw = raw;
            rec.Damage = Mathf.Max(0f, hpBefore - me.GetHealth());
            rec.HpAfter = me.GetHealth();
            rec.DodgeInvuln = dodgeInvuln;
            rec.BlockRaisedAt = Instance._wasBlocking ? Instance._blockUpAt : -1f;
            var b = PendingBlock;
            if (b.on)
            {
                rec.Blocked = b.blocked; rec.Parry = b.parry; rec.BlockTimer = b.timer; rec.Stamina = b.stamina; rec.StaminaMax = b.staminaMax;
            }
            else { rec.Stamina = me.GetStamina(); rec.StaminaMax = me.GetMaxStamina(); }
            PendingBlock = default;
            Hit?.Invoke(rec);
        }
        else if (attacker == me && Instance._foeStagger.TryGetValue(victim, out var s))
        {
            s.Hits++;
            s.Damage += Mathf.Max(0f, hpBefore - victim.GetHealth());
            if (s.FirstHitAfter < 0f) { s.FirstHitAfter = now - s.Start; Punished?.Invoke(s); }
        }
    }

    // ---- output ----------------------------------------------------------------------------------------------------
    private static string Clean(string n) => n.Replace("(Clone)", "").Trim();

    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static string AttackJson(AttackRec r)
    {
        var sb = new StringBuilder("{\"kind\":\"attack\"");
        void S(string k, string v) => sb.Append(",\"").Append(k).Append("\":\"").Append(v.Replace("\"", "'")).Append('"');
        void N(string k, float v) => sb.Append(",\"").Append(k).Append("\":").Append(F(v));
        void B(string k, bool v) => sb.Append(",\"").Append(k).Append("\":").Append(v ? "true" : "false");
        N("t", r.Start); sb.Append(",\"foeId\":").Append(r.FoeId); S("foe", r.Foe); S("anim", r.Anim); N("dist", r.Dist);
        N("swing", r.End - r.Start);
        N("hitAfter", r.Hit >= 0f ? r.Hit - r.Start : -1f);
        B("blocked", r.Blocked); B("parry", r.Parry); N("blockTimer", r.BlockTimer);
        N("blockUpBeforeHit", r.BlockRaisedAt >= 0f && r.Hit >= 0f ? r.Hit - r.BlockRaisedAt : -1f);
        N("dodgeAfterStart", r.DodgeAt >= 0f ? r.DodgeAt - r.Start : -1f);
        N("dodgeBeforeHit", r.DodgeAt >= 0f && r.Hit >= 0f ? r.Hit - r.DodgeAt : -1f);
        B("dodgeInvuln", r.DodgeInvuln);
        N("stamina", r.Stamina); N("staminaMax", r.StaminaMax);
        N("raw", r.Raw); N("damage", r.Damage); N("hpAfter", r.HpAfter);
        B("staggered", r.Staggered); B("guardBroken", r.GuardBroken);
        return sb.Append('}').ToString();
    }

    private static string StaggerJson(StaggerRec s) =>
        $"{{\"kind\":\"foeStagger\",\"t\":{F(s.Start)},\"foeId\":{s.FoeId},\"foe\":\"{s.Foe}\",\"cause\":\"{s.Cause}\",\"window\":{F(s.End - s.Start)},\"hits\":{s.Hits},\"damage\":{F(s.Damage)},\"firstHitAfter\":{F(s.FirstHitAfter)}}}";

    private static void Write(string line)
    {
        if (!WriteFile) return;
        try { File.AppendAllText(OutFile, line + "\n"); } catch (Exception ex) { TrainerPlugin.Log.LogWarning("probe write: " + ex.Message); }
        TrainerPlugin.Log.LogInfo("DCT probe " + line);
    }

    internal static float BlockTimerOf(Humanoid h) => BlockTimerField != null ? (float)BlockTimerField.GetValue(h) : -1f;
}

[HarmonyPatch(typeof(Humanoid), "BlockAttack")]
internal static class Probe_BlockAttack
{
    private static void Prefix(Humanoid __instance, out float __state) => __state = TimingProbe.BlockTimerOf(__instance);

    private static void Postfix(Humanoid __instance, bool __result, float __state) => TimingProbe.OnBlock(__instance, __state, __result);
}

[HarmonyPatch(typeof(Character), "RPC_Damage")]
internal static class Probe_RpcDamage
{
    private static void Prefix(Character __instance, HitData hit, out (float hp, float raw, bool inv) __state)
    {
        TimingProbe.PendingBlock = default;
        __state = (__instance.GetHealth(), hit != null ? hit.GetTotalDamage() : 0f, __instance.IsDodgeInvincible());
        if (__instance is TrainingBjorn tb) { tb.HitsTaken++; if (__state.inv) tb.HitsWhileInvuln++; TrainerPlugin.Log.LogInfo($"Bjorn RPC_Damage: invuln={__state.inv} hp={__state.hp:0} raw={__state.raw:0} hits={tb.HitsTaken}"); }
    }

    private static void Postfix(Character __instance, HitData hit, (float hp, float raw, bool inv) __state)
    {
        if (hit != null) TimingProbe.OnDamage(__instance, hit, __state.hp, __state.raw, __state.inv);
    }
}

/// <summary>Cross-check: Player.Dodge is where a roll really starts (UpdateDodge calls it once the queued roll is allowed).</summary>
[HarmonyPatch(typeof(Player), "Dodge")]
internal static class Probe_Dodge
{
    private static void Postfix(Player __instance)
    {
        if (__instance != Player.m_localPlayer) return;
        TimingProbe.DodgeCalls++;
        TimingProbe._dodgeCallSeen = true;
        TrainerPlugin.Log.LogInfo($"DCT probe dodge call #{TimingProbe.DodgeCalls} (InDodge edges so far {TimingProbe.DodgeEdges}) inDodge={__instance.InDodge()}");
    }
}
