using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// The local player's time in the arena: getting there and home again, the fights the Trainer sets up, and practice
/// deaths. Phase 1 is bring-your-own-gear only: your inventory is never touched. The rules that keep you safe:
/// <list type="bullet">
/// <item>you always get home: the menu, a practice death's "go home", or a login inside the arena (crash, quit,
/// disconnect) all put you back where you left the stones;</item>
/// <item>dying in the arena isn't real (no tombstone, no skill loss): you are patched up and asked what next;</item>
/// <item>falling out of the pit puts you back in it.</item>
/// </list>
/// Everything is client-side and only about the local player; foes it spawns are locked onto that player.
/// </summary>
internal sealed class ArenaSession : MonoBehaviour
{
    public static ArenaSession? Instance;

    /// <summary>Creatures this session spawned (they only fight the local player, drop nothing, vanish when it ends).</summary>
    public static readonly HashSet<Character> Foes = new();
    public static ArenaTrainer? SparringTrainer;
    public static string LastFightLabel = "";
    private static Action? _lastFight;
    private static bool _fightRunning;
    private static bool _inPracticeDeath;

    /// <summary>Borrow the tier's gear in a weapon kind (in the arena only).</summary>
    public static bool Borrow(string kind)
    {
        var p = Player.m_localPlayer;
        if (p == null || !InArena(p) || !Config.TrainerSettings.AllowBorrowedGear.Value) return false;
        StopFight();
        return RentalLayer.Begin(p, RentalSets.For(p, kind));
    }

    /// <summary>Borrow a specific set (the fight setup screen).</summary>
    public static bool BorrowSet(RentalSets.Set set)
    {
        var p = Player.m_localPlayer;
        if (p == null || !InArena(p) || !Config.TrainerSettings.AllowBorrowedGear.Value) return false;
        StopFight();
        return RentalLayer.Begin(p, set);
    }

    public static void GiveBack()
    {
        var p = Player.m_localPlayer;
        if (p != null) RentalLayer.End(p, "given back");
    }
    public static int PracticeDeaths, FightsWon;

    private const string KeyWins = "DCT_FightsWon";

    private static readonly MethodInfo? SetAlerted = AccessTools.Method(typeof(BaseAI), "SetAlerted", new[] { typeof(bool) });
    private static readonly MethodInfo? MonsterSetTarget = AccessTools.Method(typeof(MonsterAI), "SetTarget", new[] { typeof(Character) });

    private void Awake() => Instance = this;

    // ---- where am I ----------------------------------------------------------------------------------------------
    public static Vector3? Centre(Player p) =>
        ArenaPit.IsBuilt ? ArenaPit.Centre : ArenaPlace.SavedCentre(p);

    public static bool InArena(Player? p)
    {
        if (p == null) return false;
        var c = Centre(p);
        return c != null && ArenaPlace.IsInside(p.transform.position, c.Value);
    }

    public static bool FightRunning => _fightRunning;
    private static float _nextSparCheck;
    public static int Escapes;
    private static float _nextPutBack;

    /// <summary>Below the floor, outside the ring, or above the barrier lid.</summary>
    public static bool OutOfBounds(Vector3 pos, Vector3 centre, float margin)
    {
        var flat = new Vector2(pos.x - centre.x, pos.z - centre.z).magnitude;
        return pos.y < ArenaPlace.Height - 3f || flat > ArenaPlace.Radius - margin || pos.y > ArenaPlace.Height + ArenaPit.BarrierHeight;
    }

    // ---- travel --------------------------------------------------------------------------------------------------
    /// <summary>From the stones: remember where you are, build the pit, step through.</summary>
    public static bool GoToArena(ArenaTrainer from)
    {
        var p = Player.m_localPlayer;
        if (p == null) return false;
        var centre = from.ArenaCentre ?? TrainerSpawner.ArenaCentre;
        if (centre == null) { from.Say("Hm. The arena isn't ready yet. Give me a moment."); return false; }
        ArenaPlace.Remember(p, centre.Value, p.transform.position);
        ArenaPit.EnsureAround(centre.Value);
        var arrive = ArenaPlace.Arrival(centre.Value);
        Instance?.StartCoroutine(Teleport(p, arrive, Quaternion.LookRotation(centre.Value - arrive with { y = arrive.y }), false, "the arena"));
        return true;
    }

    /// <summary>Back to where you left the stones (or the stones Trainer if that was never saved).</summary>
    public static void GoHome()
    {
        var p = Player.m_localPlayer;
        if (p == null) return;
        StopFight();
        RentalLayer.End(p, "going home");
        FightResults.Close();
        ComboResults.Close();
        ComboScreen.Close();
        Missions.CloseList();
        TrainerShop.Close();                  // borrowed gear stays in the arena; your own comes back
        var home = ArenaPlace.SavedHome(p) ?? StonesFallback();
        Instance?.StartCoroutine(Teleport(p, home + Vector3.up * 0.3f, p.transform.rotation, true, "home"));
    }

    /// <summary>
    /// The game refuses a teleport while one is running or within 2 s of the last one: keep asking for a few seconds, and
    /// say in the log whether it took.
    /// </summary>
    private static IEnumerator Teleport(Player p, Vector3 to, Quaternion rot, bool distant, string where)
    {
        for (var i = 0; i < 40 && p != null; i++)
        {
            if (p.TeleportTo(to, rot, distant))
            {
                TrackTeleport(to);
                TrainerPlugin.Log.LogInfo($"Arena: {p.GetPlayerName()} teleports to {where} at {to} (try {i + 1}).");
                yield break;
            }
            yield return new WaitForSeconds(0.25f);
        }
        TrainerPlugin.Log.LogWarning($"Arena: the game would not teleport to {where} at {to} (teleporting={(p != null && p.IsTeleporting())}).");
    }

    // frame time, for the tests' perf readout
    private static readonly float[] Frames = new float[120];
    private static int _frame;
    public static float Fps => Frames.Sum() > 0f ? Frames.Count(f => f > 0f) / Frames.Sum() : 0f;

    private static Vector3 StonesFallback()
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && !x.InArena);
        if (t != null) return t.transform.position + t.transform.forward * 2f;
        if (TrainerSpawner.Stones is { } s) return s;
        var y = ZoneSystem.instance != null ? ZoneSystem.instance.GetGroundHeight(Vector3.zero) : 40f;
        return new Vector3(0f, Mathf.Max(y, 30f), 0f);
    }

    // ---- fights ------------------------------------------------------------------------------------------------
    /// <summary>Spar with the Trainer at a difficulty; his blows land like a tough foe of <paramref name="era"/> (null: your furthest).</summary>
    public static void FightTrainer(ArenaTrainer trainer, string difficulty = "Fighter", string? era = null)
    {
        var p = Player.m_localPlayer;
        if (p == null) return;
        StopFight();
        SparringTrainer = trainer;
        ArenaTrainer.SparEra = era;
        trainer.SetSparring(p);
        trainer.GetComponent<TrainerAI>().m_profile = FighterProfile.Get(difficulty);
        trainer.Say(difficulty == "Twig" ? "Gently, then." : difficulty == "Veteran" ? "No holding back. Ready?" : "Show me what you've got!");
        Begin("the Trainer", () => FightTrainer(trainer, difficulty, era));
    }

    /// <summary>A Bjorn fighter at a difficulty, wearing an era's kit (null: your furthest era).</summary>
    public static void FightBjorn() => FightBjorn("Fighter", null);

    public static void FightBjorn(string difficulty, string? era)
    {
        var p = Player.m_localPlayer;
        var centre = p != null ? Centre(p) : null;
        var prefab = TrainingBjornPrefab.Prefab;
        if (p == null || centre == null || prefab == null) return;
        StopFight();
        var at = ArenaPlace.FoeSpot(centre.Value);
        var go = Instantiate(prefab, at, Quaternion.LookRotation(p.transform.position - at with { y = at.y }));
        var bjorn = go.GetComponent<TrainingBjorn>();
        var ai = go.GetComponent<TrainerAI>();
        ai.m_trainee = p;
        ai.m_mode = TrainerAI.Mode.Spar;
        ai.m_profile = FighterProfile.Get(difficulty);
        bjorn.PendingKit = RentalSets.FighterKit(era ?? ArenaFoes.Furthest(p));   // put on after its Start (default gear first)
        if (go.GetComponent<Character>() is { } bc) { Config.ArenaRules.MarkFoe(bc); ArenaJanitor.MarkOwner(bc, p); }
        Foes.Add(bjorn);
        Begin("a Bjorn fighter", () => FightBjorn(difficulty, era));
    }

    public static void FightMonsters(string prefabName, string label, int count, int stars) =>
        FightLineup(new List<(string Prefab, string Label, int Count)> { (prefabName, label, count) }, stars);

    /// <summary>
    /// A mixed fight: several kinds of monster at once (the setup screen's line-up), with one star level for all. At most
    /// MaxMonstersPerFight in all; a boss fights alone (the first one listed, no stars).
    /// </summary>
    public static void FightLineup(IList<(string Prefab, string Label, int Count)> lineup, int stars)
    {
        var p = Player.m_localPlayer;
        var centre = p != null ? Centre(p) : null;
        if (p == null || centre == null || ZNetScene.instance == null) return;
        var picks = lineup.Where(e => e.Count > 0 && ZNetScene.instance.GetPrefab(e.Prefab) != null).ToList();
        if (picks.Count == 0) return;
        var bossPick = picks.FirstOrDefault(e => ArenaFoes.IsBoss(e.Prefab));
        if (bossPick.Prefab != null) { picks = new() { (bossPick.Prefab, bossPick.Label, 1) }; stars = 0; }
        stars = Mathf.Clamp(stars, 0, Config.TrainerSettings.MaxMonsterStars.Value);

        // at most MaxMonstersPerFight in all, taken in line-up order
        var room = Config.TrainerSettings.MaxMonstersPerFight.Value;
        var spawn = new List<(GameObject Prefab, string Label, int Count)>();
        foreach (var e in picks)
        {
            var n = Mathf.Min(e.Count, room);
            if (n <= 0) break;
            spawn.Add((ZNetScene.instance.GetPrefab(e.Prefab), e.Label, n));
            room -= n;
        }
        StopFight();
        var spot = ArenaPlace.FoeSpot(centre.Value);
        var total = spawn.Sum(e => e.Count);
        var i = 0;
        foreach (var (prefab, _, n) in spawn)
            for (var k = 0; k < n; k++, i++)
            {
                var a = (i - (total - 1) / 2f) * 0.5f;
                var at = spot + new Vector3(Mathf.Sin(a) * 4f, 0f, Mathf.Cos(a) * 1.5f);
                var go = Instantiate(prefab, at, Quaternion.LookRotation(p.transform.position - at with { y = at.y }));
                if (go.GetComponent<Character>() is not { } c) continue;
                if (stars > 0) c.SetLevel(stars + 1);
                Prepare(c, p);
                Foes.Add(c);
            }
        var what = string.Join(", ", spawn.Select(e => $"{e.Count} × {e.Label}")) + (stars > 0 ? $" ({stars}★)" : "");
        var again = spawn.Select(e => (Utils.GetPrefabName(e.Prefab), e.Label, e.Count)).ToList();
        LastFoeCount = total;
        Begin(what, () => FightLineup(again, stars), again.Select(e => e.Item1));
    }

    /// <summary>Fearless and already hunting you; no loot unless MonstersDropLoot; marked as an arena foe (kill credit).</summary>
    private static void Prepare(Character c, Player target)
    {
        if (!Config.TrainerSettings.MonstersDropLoot.Value && c.GetComponent<CharacterDrop>() is { } drop) drop.m_drops.Clear();
        Config.ArenaRules.MarkFoe(c);
        ArenaJanitor.MarkOwner(c, target);
        var ai = c.GetComponent<BaseAI>();
        if (ai == null) return;
        ai.m_afraidOfFire = false;
        ai.m_avoidFire = false;
        if (ai is MonsterAI m)
        {
            m.m_fleeIfLowHealth = 0f;
            m.m_fleeIfNotAlerted = false;
            m.m_fleeIfHurtWhenTargetCantBeReached = false;
        }
        Hunt(ai, target);
        Instance?.StartCoroutine(HuntAgain(ai, target));   // once more after its Start (which reads its saved state back)
    }

    private static readonly MethodInfo? MonsterWakeup = AccessTools.Method(typeof(MonsterAI), "Wakeup");

    /// <summary>SEMan.AddStatusEffect(se, resetTime): live Valheim added a trailing short parameter the build's stubs lack, so
    /// it is called by reflection with defaults for whatever comes after resetTime.</summary>
    private static void AddStatusEffect(SEMan sem, StatusEffect se)
    {
        var m = typeof(SEMan).GetMethods().FirstOrDefault(x => x.Name == "AddStatusEffect" && x.GetParameters() is { Length: >= 2 } ps
                                                               && ps[0].ParameterType == typeof(StatusEffect) && ps[1].ParameterType == typeof(bool));
        if (m == null) return;
        var args = m.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : (pi.ParameterType.IsValueType ? System.Activator.CreateInstance(pi.ParameterType) : null)).ToArray();
        args[0] = se; args[1] = true;
        m.Invoke(sem, args);
    }

    private static readonly int AlwaysHostile = "DrakeMods_AlwaysHostile".GetStableHashCode();
    private static readonly System.Reflection.FieldInfo? PassiveAggressive = AccessTools.Field(typeof(BaseAI), "m_passiveAggresive");
    private static readonly System.Reflection.FieldInfo? Aggravatable = AccessTools.Field(typeof(BaseAI), "m_aggravatable");
    private static readonly MethodInfo? SetAggravated = typeof(BaseAI).GetMethods().FirstOrDefault(m => m.Name == "SetAggravated" && m.GetParameters().Length == 2);
    private static readonly System.Reflection.FieldInfo? CanBeAlerted = HarmonyLib.AccessTools.Field(typeof(BaseAI), "m_canBeAlerted");

    /// <summary>
    /// The game only alerts a monster once it has seen you inside its alert range, and drops the alert again when it
    /// hasn't attacked for a while; crypt monsters (skeletons) even spawn asleep. A raid's "hunt player" keeps it alerted
    /// and chasing players, which is what an arena fight wants.
    /// </summary>
    private static void Hunt(BaseAI ai, Player target)
    {
        if (ai == null || target == null) return;
        // m_canBeAlerted is newer than the build's reference stubs, so it goes through reflection (null-safe)
        var couldAlert = CanBeAlerted?.GetValue(ai) as bool? ?? true;
        CanBeAlerted?.SetValue(ai, true);                  // some prefabs ship with it off; an arena foe must notice you
        // an arena foe fights whatever the world says: "passive enemies" only lets passive-aggressive or aggravated
        // monsters sense and pick targets, and TestLab's calm-creatures control skips anything flagged always hostile
        try
        {
            var nview = ai.GetComponent<ZNetView>();
            if (nview != null && nview.IsValid() && nview.IsOwner()) nview.GetZDO().Set(AlwaysHostile, true);
            PassiveAggressive?.SetValue(ai, true);
            Aggravatable?.SetValue(ai, true);
            if (SetAggravated != null && !ai.IsAggravated())
                SetAggravated.Invoke(ai, new[] { (object)true, System.Enum.ToObject(SetAggravated.GetParameters()[1].ParameterType, 0) });
        }
        catch (Exception ex) { TrainerPlugin.Log.LogError($"Arena: could not make {Utils.GetPrefabName(ai.gameObject)} always hostile: {ex}"); }
        ai.SetHuntPlayer(true);
        if (ai is MonsterAI m && m.IsSleeping()) MonsterWakeup?.Invoke(m, null);
        SetAlerted?.Invoke(ai, new object[] { true });
        if (ai is MonsterAI) MonsterSetTarget?.Invoke(ai, new object[] { target });
        var nv = ai.GetComponent<ZNetView>();
        TrainerPlugin.Log.LogInfo($"Arena: {Utils.GetPrefabName(ai.gameObject)} hunts you: hunt={ai.HuntPlayer()} alerted={ai.IsAlerted()} " +
                                  $"sleeping={ai.IsSleeping()} owner={(nv != null && nv.IsValid() && nv.IsOwner())} enabled={ai.enabled} canBeAlerted(prefab)={couldAlert} setAlertedFound={SetAlerted != null} aggravated={ai.IsAggravated()}");
    }

    private static IEnumerator HuntAgain(BaseAI ai, Player target)
    {
        yield return new WaitForSeconds(0.3f);
        if (ai != null && target != null) Hunt(ai, target);
    }

    /// <summary>The monsters (prefab names) the current or last fight sent at you; empty for the Trainer or a Bjorn.</summary>
    public static readonly HashSet<string> FightPrefabs = new();
    /// <summary>How many monsters the last monster fight sent.</summary>
    public static int LastFoeCount;

    private static void Begin(string label, Action again, IEnumerable<string>? prefabs = null)
    {
        FightPrefabs.Clear();
        if (prefabs != null) FightPrefabs.UnionWith(prefabs);
        if (Player.m_localPlayer is { } me) Coach.BeginFight(label, me);
        LastFightLabel = label;
        _lastFight = again;
        _fightRunning = true;
        TrainerPlugin.Log.LogInfo($"Arena: fight starts: {label}.");
    }

    public static void TryAgain() { if (_lastFight is { } again) WithCountdown(again); }

    // ---- 3, 2, 1, FIGHT! ----------------------------------------------------------------------------------------------
    private static Coroutine? _countdown;
    public static bool CountingDown => _countdown != null;

    /// <summary>
    /// Counts down (FightCountdown seconds; 0 = none) and then starts the fight: monsters spawn and the Trainer squares up
    /// on FIGHT!, not before. Stopping or going home cancels it.
    /// </summary>
    public static void WithCountdown(Action start)
    {
        CancelCountdown();
        var seconds = Config.TrainerSettings.FightCountdown.Value;
        if (seconds <= 0 || Instance == null) { start(); return; }
        _countdown = Instance.StartCoroutine(CountDown(seconds, start));
    }

    private static IEnumerator CountDown(int seconds, Action start)
    {
        for (var n = seconds; n > 0; n--)
        {
            Libs.UI.DrakeJudgment.Show(n.ToString(), new Color(1f, 0.85f, 0.35f), n == seconds ? "Get ready" : null, 0, 0.9f, 96f);
            yield return new WaitForSeconds(1f);
        }
        _countdown = null;
        Libs.UI.DrakeJudgment.Show("FIGHT!", new Color(1f, 0.4f, 0.25f), null, 0, 0.9f, 96f);
        start();
    }

    private static void CancelCountdown()
    {
        if (_countdown != null && Instance != null) Instance.StopCoroutine(_countdown);
        _countdown = null;
    }

    /// <param name="abandonCoach">false when the fight is about to be graded (a practice death).</param>
    public static void StopFight(bool abandonCoach = true)
    {
        CancelCountdown();
        if (abandonCoach) Coach.Abandon();
        if (ComboJudge.Mode != ComboJudge.State.Off) ComboJudge.Stop();
        foreach (var f in Foes.ToList())
            if (f != null && f.GetComponent<ZNetView>() is { } nv && nv.IsValid() && nv.IsOwner()) ZNetScene.instance.Destroy(f.gameObject);
        Foes.Clear();
        if (SparringTrainer != null) SparringTrainer.SetSparring(null);
        SparringTrainer = null;
        _fightRunning = false;
    }

    // ---- combo practice ------------------------------------------------------------------------------------------
    /// <summary>Combo practice: the Trainer (when there is one here) stands in as a dummy; the judge waits for your first move.</summary>
    public static void PracticeCombo(ArenaTrainer? trainer, Combos.Combo combo)
    {
        var p = Player.m_localPlayer;
        if (p == null) return;
        StopFight();
        HookComboEvents();
        if (trainer != null && trainer.InArena) { trainer.SetDummy(p); SparringTrainer = trainer; }
        ComboJudge.Arm(combo);
    }

    public static void RecordCombo(ArenaTrainer? trainer)
    {
        var p = Player.m_localPlayer;
        if (p == null) return;
        StopFight();
        HookComboEvents();
        if (trainer != null && trainer.InArena) { trainer.SetDummy(p); SparringTrainer = trainer; }
        ComboJudge.StartRecording();
    }

    /// <summary>Done practising: the judge stops and the Trainer goes back to his post.</summary>
    public static void EndCombo()
    {
        ComboJudge.Stop();
        if (SparringTrainer != null && SparringTrainer.IsDummy) { SparringTrainer.SetSparring(null); SparringTrainer = null; }
    }

    public static bool ComboPracticing => ComboJudge.Mode != ComboJudge.State.Off || ComboResults.IsOpen ||
                                          (SparringTrainer != null && SparringTrainer.IsDummy);

    private static bool _comboHooked;

    private static void HookComboEvents()
    {
        if (_comboHooked) return;
        _comboHooked = true;
        ComboJudge.Finished += r => Instance?.StartCoroutine(ShowComboResults(r));
        ComboJudge.Recorded += ComboScreen.OnRecorded;
    }

    private static IEnumerator ShowComboResults(ComboJudge.Result r)
    {
        yield return new WaitForSecondsRealtime(0.7f);       // the last call has its moment first
        ComboResults.Show(r);
    }

    /// <summary>The Trainer gave up: you won.</summary>
    internal static void OnTrainerYielded(Player? p)
    {
        SparringTrainer = null;
        Won(p);
    }

    private static void Won(Player? p)
    {
        _fightRunning = false;
        FightsWon++;
        if (p != null)
        {
            var n = p.m_customData.TryGetValue(KeyWins, out var s) && int.TryParse(s, out var v) ? v : 0;
            p.m_customData[KeyWins] = (n + 1).ToString();
        }
        TrainerPlugin.Log.LogInfo($"Arena: fight won: {LastFightLabel}.");
        Coach.EndFight(true);
        var t = ArenaTrainer.Nearest(p != null ? p.transform.position : Vector3.zero);
        if (t != null && t != SparringTrainer) t.Say("Well fought! Again?");
    }

    public static int TotalWins(Player p) =>
        p.m_customData.TryGetValue(KeyWins, out var s) && int.TryParse(s, out var v) ? v : 0;

    // ---- practice death ---------------------------------------------------------------------------------------------
    /// <summary>Called instead of dying in the arena: stop the fight, the Trainer laughs and patches you up, then asks.</summary>
    internal static void PracticeDeath(Player p)
    {
        if (_inPracticeDeath) { p.SetHealth(Mathf.Max(p.GetHealth(), 1f)); return; }
        _inPracticeDeath = true;
        if (Config.TrainerSettings.RealDeath.Value) { RealDeath(p); return; }
        PracticeDeaths++;
        p.SetHealth(1f);
        TrainerPlugin.Log.LogInfo($"Arena: practice death ({LastFightLabel}).");
        Instance?.StartCoroutine(PatchUp(p));
    }

    private static IEnumerator PatchUp(Player p)
    {
        StopFight(abandonCoach: false);           // graded below, once you're patched up
        var t = ArenaTrainer.Nearest(p.transform.position);
        if (t != null)
        {
            t.Laugh();
            t.Say("Hah! Down you go. Let me patch you up.");
        }
        yield return new WaitForSeconds(1.5f);
        if (p != null)
        {
            var se = ObjectDB.instance != null ? ObjectDB.instance.GetStatusEffect("Potion_health_major".GetStableHashCode()) : null;
            if (se != null) AddStatusEffect(p.GetSEMan(), se);
            else p.SetHealth(p.GetMaxHealth());
        }
        yield return new WaitForSeconds(1.5f);
        _inPracticeDeath = false;
        Coach.EndFight(false, () => { if (p != null && t != null) TrainerMenu.OpenAfterDeath(t); });
    }

    public static bool InPracticeDeath => _inPracticeDeath;

    // ---- real death (RealDeath) ---------------------------------------------------------------------------------------
    public static int RealDeaths, SkillLosses;
    private static readonly MethodInfo? HardDeath = AccessTools.Method(typeof(Player), "HardDeath");
    private static readonly System.Reflection.FieldInfo? TimeSinceDeath = AccessTools.Field(typeof(Player), "m_timeSinceDeath");

    /// <summary>
    /// A death that counts: skill loss exactly as the game does it (DeathSkillLoss): only after the last death's No skill
    /// drain has run out, all skills gone under the "skills reset on death" world modifier, and the No skill drain timer
    /// starts again. Then you wake up at the stones or at the arena's entrance (DeathRespawn). No tombstone: your own gear
    /// always comes back.
    /// </summary>
    private static void RealDeath(Player p)
    {
        RealDeaths++;
        p.SetHealth(1f);
        if (Config.TrainerSettings.DeathSkillLoss.Value)
        {
            if (HardDeath == null || (bool)HardDeath.Invoke(p, null))
            {
                if (SkillsResetOnDeath()) p.GetSkills().Clear();
                else p.GetSkills().OnDeath();
                SkillLosses++;
            }
            TimeSinceDeath?.SetValue(p, 0f);                         // No skill drain, as after any death
        }
        TrainerPlugin.Log.LogInfo($"Arena: real death ({LastFightLabel}); wakes at {Config.TrainerSettings.DeathRespawnAt.Value}, skill loss={Config.TrainerSettings.DeathSkillLoss.Value}.");
        Instance?.StartCoroutine(WakeUp(p));
    }

    private static IEnumerator WakeUp(Player p)
    {
        StopFight();
        var t = ArenaTrainer.Nearest(p.transform.position);
        if (t != null) t.Say("That one counted. Up you get.");
        yield return new WaitForSeconds(1.5f);
        if (p != null)
        {
            p.SetHealth(p.GetMaxHealth());
            if (Config.TrainerSettings.DeathRespawnAt.Value == Config.DeathRespawn.Stones) GoHome();
            else if (Centre(p) is { } c)
            {
                var back = ArenaPlace.Arrival(c);
                p.transform.position = back;
                if (p.GetComponent<Rigidbody>() is { } body) { body.position = back; body.velocity = Vector3.zero; }
                Physics.SyncTransforms();
            }
        }
        _inPracticeDeath = false;
    }

    private static bool SkillsResetOnDeath()
    {
        try { return ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey((GlobalKeys)Enum.Parse(typeof(GlobalKeys), "DeathSkillsReset")); }
        catch { return false; }                                      // a game without that world modifier
    }

    // ---- PvP in the arena (ArenaPvp) ------------------------------------------------------------------------------------
    private static bool _pvpForced, _pvpWas;

    private static void UpdatePvp(Player p, bool inside)
    {
        var want = inside && Config.TrainerSettings.ArenaPvp.Value;
        if (want && !_pvpForced) { _pvpWas = p.IsPVPEnabled(); _pvpForced = true; p.SetPVP(true); }
        else if (want && !p.IsPVPEnabled()) p.SetPVP(true);
        else if (!want && _pvpForced) { _pvpForced = false; p.SetPVP(_pvpWas); }
    }

    // ---- teleports that never finish ------------------------------------------------------------------------------
    // The game ends a teleport only once every network object in the target zone has an instance (ZNetScene.IsAreaReady).
    // One object that never gets one (another mod destroying it the wrong way, say) leaves you in the teleport tunnel for
    // good. The game puts you at the target after 2 s, so for our own teleports: after 12 s, end it ourselves.
    private static Vector3? _teleportTarget;
    private static float _teleportSince;
    private static readonly FieldInfo? Teleporting = AccessTools.Field(typeof(Player), "m_teleporting");
    private static readonly FieldInfo? TeleportTimer = AccessTools.Field(typeof(Player), "m_teleportTimer");
    private static readonly FieldInfo? TeleportTargetPos = AccessTools.Field(typeof(Player), "m_teleportTargetPos");
    private static readonly FieldInfo? TempCurrentObjects = AccessTools.Field(typeof(ZNetScene), "m_tempCurrentObjects");

    /// <summary>Remembers a teleport the Trainer started, so <see cref="UnstickTeleport"/> may finish it.</summary>
    internal static void TrackTeleport(Vector3 to)
    {
        _teleportTarget = to;
        _teleportSince = Time.time;
    }

    private static void UnstickTeleport(Player p)
    {
        if (_teleportTarget is not { } to) return;
        if (!p.IsTeleporting()) { _teleportTarget = null; return; }
        if (Time.time - _teleportSince < 12f) return;
        _teleportTarget = null;
        if (TeleportTargetPos?.GetValue(p) is not Vector3 target || (target - to).sqrMagnitude > 1f || Teleporting == null) return;
        Teleporting.SetValue(p, false);
        TeleportTimer?.SetValue(p, 0f);
        TrainerPlugin.Log.LogWarning($"Arena: the teleport to {to} never finished (the game waits for every object in the zone); " +
                                     $"ended it. Objects without an instance: {Uninstanced(to)}");
    }

    /// <summary>Network objects in the zone of <paramref name="at"/> that have no instance (what holds a teleport).</summary>
    private static string Uninstanced(Vector3 at)
    {
        try
        {
            var scene = ZNetScene.instance;
            if (scene == null) return "?";
            scene.IsAreaReady(at);                              // fills m_tempCurrentObjects with the zone's objects
            if (TempCurrentObjects?.GetValue(scene) is not List<ZDO> zdos) return "?";
            var missing = zdos.Where(z => z != null && scene.FindInstance(z) == null).Take(8)
                              .Select(z => $"{(scene.GetPrefab(z.GetPrefab()) is { } pf ? pf.name : "hash " + z.GetPrefab())} at {z.GetPosition()}");
            return string.Join("; ", missing);
        }
        catch (Exception ex) { return "? " + ex.Message; }
    }

    // ---- every frame -------------------------------------------------------------------------------------------
    private void Update()
    {
        Frames[_frame++ % Frames.Length] = Time.unscaledDeltaTime;
        var p = Player.m_localPlayer;
        if (p == null) return;
        UnstickTeleport(p);
        if (Time.time >= _nextSparCheck)                       // a Trainer stuck in a spar nobody is in (or too long) lets go
        {
            _nextSparCheck = Time.time + 2f;
            foreach (var t in ArenaTrainer.Instances.ToList())
                if (t != null && t.SparringWith != 0L && t.GetComponent<ZNetView>() is { } nv && nv.IsValid() && nv.IsOwner()) t.ClearStaleSpar(p);
        }
        var centre = Centre(p);
        if (centre == null) return;

        // you can't get out except through the Trainer: below the floor, outside the ring or above the barrier = put back
        var pos = p.transform.position;
        if (ArenaPlace.IsInside(pos, centre.Value) && !p.IsTeleporting() && OutOfBounds(pos, centre.Value, 0.4f) && Time.time >= _nextPutBack)
        {
            _nextPutBack = Time.time + 1f;
            ArenaPit.EnsureAround(centre.Value);
            var back = ArenaPlace.Arrival(centre.Value);
            // a short hop in a zone that is already loaded: move, no teleport (a teleport can hang, see UnstickTeleport)
            p.transform.position = back;
            if (p.GetComponent<Rigidbody>() is { } body) { body.position = back; body.velocity = Vector3.zero; }
            Physics.SyncTransforms();
            Escapes++;
            TrainerPlugin.Log.LogWarning($"Arena: player out of bounds at {pos}, put back.");
        }
        foreach (var f in Foes)
            if (f != null && !f.IsDead() && OutOfBounds(f.transform.position, centre.Value, 1f))
            {
                var spot = ArenaPlace.FoeSpot(centre.Value);
                f.transform.position = spot;
                if (f.GetComponent<Rigidbody>() is { } body) { body.position = spot; body.velocity = Vector3.zero; }
            }

        if (_fightRunning)
        {
            Foes.RemoveWhere(f => f == null || f.IsDead());
            if (Foes.Count == 0 && SparringTrainer == null && !_inPracticeDeath) Won(p);
        }

        if (!p.IsTeleporting()) UpdatePvp(p, InArena(p));

        // left the arena some other way (teleported out, another mod): end the fight, give the borrowed gear back
        if (!InArena(p) && !p.IsTeleporting())
        {
            if (_fightRunning || Foes.Count > 0) StopFight();
            if (RentalLayer.Active) RentalLayer.End(p, "left the arena");
        }
    }

    // ---- login inside the arena -------------------------------------------------------------------------------------
    /// <summary>
    /// A fresh spawn inside the arena means the game was left while you were there (quit, crash, disconnect). There is no
    /// session to come back to, so go home. Your inventory was never touched, so there is nothing to restore.
    /// </summary>
    internal static void OnLocalSpawned(Player p)
    {
        RentalLayer.Discard("new character spawned");     // a layer from before belongs to a player that no longer exists
        foreach (var t in ArenaTrainer.Instances.ToList())  // a spar from before (quit mid-fight) would lock him up
            if (t != null) t.ClearStaleSpar(p);
        if (p.transform.position.y < ArenaPlace.InteriorY) return;
        var centre = ArenaPlace.SavedCentre(p);
        // high up but not over our arena: a vanilla dungeon interior (or another mod's): not ours to touch
        if (centre == null || !ArenaPlace.IsInside(p.transform.position, centre.Value)) return;
        TrainerPlugin.Log.LogInfo("Arena: logged in inside the arena with no session: sending home.");
        ArenaPit.EnsureAround(centre.Value);    // stand on something until the teleport lands
        Instance?.StartCoroutine(SendHomeSoon());
    }

    private static IEnumerator SendHomeSoon()
    {
        yield return null;
        GoHome();
    }
}

/// <summary>The local player's death in the arena is a practice death.</summary>
[HarmonyPatch(typeof(Character), "CheckDeath")]
internal static class ArenaSession_CheckDeath
{
    private static bool Prefix(Character __instance)
    {
        if (__instance is not Player p || p != Player.m_localPlayer || p.GetHealth() > 0f || !ArenaSession.InArena(p)) return true;
        ArenaSession.PracticeDeath(p);
        return false;
    }
}

/// <summary>Belt and braces: if anything still calls OnDeath for the local player in the arena, it is a practice death too.</summary>
[HarmonyPatch(typeof(Player), "OnDeath")]
internal static class ArenaSession_OnDeath
{
    private static bool Prefix(Player __instance)
    {
        if (__instance != Player.m_localPlayer || !ArenaSession.InArena(__instance)) return true;
        ArenaSession.PracticeDeath(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.OnSpawned))]
internal static class ArenaSession_OnSpawned
{
    private static void Postfix(Player __instance)
    {
        if (__instance == Player.m_localPlayer) ArenaSession.OnLocalSpawned(__instance);
    }
}

/// <summary>Arena foes only ever pick the local player (the one who started the fight).</summary>
[HarmonyPatch(typeof(BaseAI), "FindEnemy")]
internal static class ArenaSession_FindEnemy
{
    private static bool Prefix(BaseAI __instance, ref Character? __result)
    {
        if (ArenaSession.Foes.Count == 0) return true;
        var self = __instance.GetComponent<Character>();
        if (self == null || !ArenaSession.Foes.Contains(self)) return true;
        __result = Player.m_localPlayer;
        return false;
    }
}

/// <summary>... and never switch to anyone else (another player's hit, a passing creature).</summary>
[HarmonyPatch(typeof(MonsterAI), "SetTarget", typeof(Character))]
internal static class ArenaSession_SetTarget
{
    private static void Prefix(MonsterAI __instance, ref Character attacker)
    {
        if (ArenaSession.Foes.Count == 0 || Player.m_localPlayer == null) return;
        var self = __instance.GetComponent<Character>();
        if (self != null && ArenaSession.Foes.Contains(self)) attacker = Player.m_localPlayer;
    }
}

/// <summary>Nothing is built in the arena (hammer, hoe, cultivator all place through here).</summary>
[HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
internal static class ArenaSession_NoBuilding
{
    private static bool Prefix(Player __instance, ref bool __result)
    {
        if (__instance != Player.m_localPlayer || !ArenaSession.InArena(__instance)) return true;
        DrakesCombatTrainer.Libs.Patches.CharacterMessageInvoker.Show(__instance, MessageHud.MessageType.Center, "Nothing gets built in my arena.", 0, null);
        __result = false;
        return false;
    }
}
