using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DrakesCombatTrainer.Libs.UI;
using HarmonyLib;
using UnityEngine;
using Move = DrakesCombatTrainer.Combos.Move;

namespace DrakesCombatTrainer;

/// <summary>
/// Grades a combo you perform, move by move, against what the game would have let you do, not against raw key times.
///
/// How Valheim chains attacks (read from the game): the next light swing can only start once the current swing's chain
/// window opens (an animation event); a press up to 0.5 s early is buffered and fires the moment the window opens; and
/// the chain resets to the first swing if the next one starts more than 0.2 s after the last one ended. So a chained
/// swing is judged on how long after its window opened it started (a buffered press scores ~0 s, which is PERFECT), and a
/// press that came so early the buffer forgot it is TOO SOON. A move after a swing or roll is judged from when that
/// finished; after a block, from just after the guard went up. A recorded combo keeps your rhythm: each move is also
/// due no sooner than your recorded gap.
///
/// Nothing here runs until a combo is practised or recorded: the two Harmony patches go in on first use.
/// </summary>
internal sealed class ComboJudge : MonoBehaviour
{
    public enum Call { Perfect, Good, Early, Late, TooSlow, TooSoon, ChainBroken, Wrong, Miss }

    public static readonly Dictionary<Call, (string Word, Color Color, int Points)> Style = new()
    {
        [Call.Perfect] = ("PERFECT", new Color(1f, 0.85f, 0.2f), 100),
        [Call.Good] = ("GOOD", new Color(0.45f, 0.95f, 0.4f), 75),
        [Call.Early] = ("EARLY", new Color(0.4f, 0.8f, 1f), 45),
        [Call.Late] = ("LATE", new Color(1f, 0.62f, 0.18f), 45),
        [Call.TooSlow] = ("TOO SLOW", new Color(1f, 0.45f, 0.15f), 20),
        [Call.TooSoon] = ("TOO SOON!", new Color(0.55f, 0.65f, 1f), 15),
        [Call.ChainBroken] = ("CHAIN BROKEN", new Color(0.85f, 0.35f, 0.9f), 10),
        [Call.Wrong] = ("WRONG MOVE", new Color(0.95f, 0.3f, 0.25f), 0),
        [Call.Miss] = ("MISS", new Color(0.7f, 0.2f, 0.2f), 0),
    };

    // timing windows (seconds late against the moment the move became possible / was due)
    public const float PerfectWithin = 0.10f;
    public const float GoodWithin = 0.22f;
    public const float LateWithin = 0.60f;
    /// <summary>After a block, the next move counts from just after the guard went up.</summary>
    public const float AfterBlock = 0.10f;
    /// <summary>An attempt gives up on the rest when you do nothing for this long.</summary>
    public const float GiveUpAfter = 2.5f;
    /// <summary>A recording ends when you do nothing for this long.</summary>
    public const float RecordIdle = 1.5f;

    internal sealed class Act
    {
        public Move Move;
        public float Start, ChainOpen = -1f, End = -1f;
        public int ChainLevel, ChainLevels = 3, Hits;
        public bool Seen;                      // the animator showed the swing (it enters the attack state a frame or two late)
        public Attack? Attack;
        public float Damage;
    }

    internal sealed class StepResult
    {
        public Move Expected;
        public Move? Did;
        public Call Call;
        public float Error;
        public string Detail = "";
        public Act? Act;
    }

    internal sealed class Result
    {
        public Combos.Combo Combo = null!;
        public List<StepResult> Steps = new();
        public int Percent, Stars, PreviousBest = -1, Swings, SwingsHit, GuardRolls;
        public string Rank = "D";
        public bool NewBest;
        public float Seconds;
        public string Summary => $"combo={Combo.Id} percent={Percent} stars={Stars} rank={Rank} hits={SwingsHit}/{Swings} best={NewBest} " +
                                 $"calls=[{string.Join(",", Steps.Select(s => Style[s.Call].Word))}] errors=[{string.Join(",", Steps.Select(s => s.Error.ToString("0.00")))}] " +
                                 $"moves=[{string.Join(",", Steps.Select(s => s.Act == null ? "-" : $"{Combos.Letter(s.Act.Move)}{s.Act.ChainLevel} win={(s.Act.ChainOpen >= 0f ? (s.Act.ChainOpen - s.Act.Start).ToString("0.00") : "-")} len={(s.Act.End >= 0f ? (s.Act.End - s.Act.Start).ToString("0.00") : "-")} hits={s.Act.Hits}"))}]";
    }

    public enum State { Off, Armed, Running, Recording }

    public static ComboJudge? Instance;
    public static State Mode { get; private set; } = State.Off;
    public static Combos.Combo? Combo { get; private set; }
    public static Result? Last { get; private set; }
    public static Combos.Combo? LastRecorded { get; private set; }
    public static event Action<Result>? Finished;
    public static event Action<Combos.Combo?>? Recorded;

    private static readonly List<Act> Acts = new();
    private static readonly List<StepResult> Steps = new();
    internal static IReadOnlyList<StepResult> CurrentSteps => Steps;
    internal static int GuardRolls => _guardRolls;
    private static readonly List<float> Dropped = new();
    private static float _pressAt = -1f, _lastQueued;
    private static bool _wasDodge, _wasBlock;
    private static float _attemptStart;

    private static readonly FieldInfo? CurrentAttackField = AccessTools.Field(typeof(Humanoid), "m_currentAttack");
    private static readonly FieldInfo? ChainLevelField = AccessTools.Field(typeof(Attack), "m_currentAttackCainLevel");
    private static readonly FieldInfo? QueuedAttackField = AccessTools.Field(typeof(Player), "m_queuedAttackTimer");

    private void Awake() => Instance = this;

    // ---- control ---------------------------------------------------------------------------------------------------------
    /// <summary>Waits for your first move, then grades the attempt.</summary>
    public static void Arm(Combos.Combo combo)
    {
        EnsurePatched();
        Combo = combo;
        Reset();
        Mode = State.Armed;
        DrakeJudgment.Show("READY", new Color(1f, 0.9f, 0.6f), $"{combo.Name}: {combo.Chips}", 0, 2.5f, 54f);
        TrainerPlugin.Log.LogInfo($"Combo: armed {combo.Id} ({combo.Chips}{(combo.HasRhythm ? ", your rhythm" : "")}).");
    }

    /// <summary>Records your next moves as a combo of your own (ends after a short pause).</summary>
    public static void StartRecording()
    {
        EnsurePatched();
        Combo = null;
        Reset();
        Mode = State.Recording;
        DrakeJudgment.Show("RECORDING", new Color(0.95f, 0.35f, 0.3f), "Do your combo. Stop for a moment when you're done.", 0, 2.5f, 54f);
        TrainerPlugin.Log.LogInfo("Combo: recording.");
    }

    public static void Stop()
    {
        Mode = State.Off;
        Reset();
    }

    private static void Reset()
    {
        Acts.Clear();
        Steps.Clear();
        Dropped.Clear();
        _pressAt = -1f;
        _lastQueued = 0f;
        _guardRolls = 0;
        var p = Player.m_localPlayer;
        _wasDodge = p != null && p.InDodge();
        _wasBlock = p != null && p.IsBlocking();
    }

    // ---- watching --------------------------------------------------------------------------------------------------------
    private void Update()
    {
        var p = Player.m_localPlayer;
        if (p == null || Mode == State.Off) return;
        var now = Time.time;

        // the game's attack buffer: a fresh press resets it to 0.5 s; if it runs out with no swing, the press was forgotten
        var queued = QueuedAttackField?.GetValue(p) is float q ? q : 0f;
        if (queued > _lastQueued + 0.01f) _pressAt = now;
        if (_lastQueued > 0f && queued <= 0f && _pressAt >= 0f)
        {
            Dropped.Add(_pressAt);
            _pressAt = -1f;
        }
        _lastQueued = queued;

        // the swing in progress: when its chain window opens, when it ends
        var cur = Acts.LastOrDefault();
        if (cur != null && cur.Move is Move.Light or Move.Heavy && cur.End < 0f)
        {
            if (cur.ChainOpen < 0f && CurrentAttackField?.GetValue(p) is Attack a && (cur.Attack == null || a == cur.Attack) && a.CanStartChainAttack())
                cur.ChainOpen = now;
            if (p.InAttack()) cur.Seen = true;
            else if (cur.Seen || now - cur.Start > 0.5f) cur.End = now;
        }

        var dodge = p.InDodge();
        if (dodge && !_wasDodge)
        {
            if (GuardWasTheRoll(now)) { RetractLast(); _guardRolls++; }
            OnMove(Move.Dodge, now, 0, 0);
        }
        if (!dodge && _wasDodge) Close(Move.Dodge, now);
        _wasDodge = dodge;

        var block = p.IsBlocking();
        if (block && !_wasBlock) OnMove(Move.Block, now, 0, 0);
        if (!block && _wasBlock) Close(Move.Block, now);
        _wasBlock = block;

        var last = Acts.LastOrDefault();
        if (last == null) return;
        var quietSince = last.End >= 0f ? last.End : last.Start;
        if (Mode == State.Running && Combo != null)
        {
            if (Steps.Count >= Combo.Steps.Count && last.End >= 0f && now - last.End > 0.4f) Finish(p);
            else if (now - quietSince > (last.End >= 0f ? GiveUpAfter : GiveUpAfter + 3f)) Finish(p);
        }
        else if (Mode == State.Recording && last.End >= 0f && now - last.End > RecordIdle) FinishRecording(p);
    }

    /// <summary>Rolls that came from the guard (block + jump) in this attempt: the results card suggests the Dodge key.</summary>
    private static int _guardRolls;
    public const float GuardRollWithin = 0.35f;

    /// <summary>
    /// A vanilla roll is guard + jump: the guard comes up first and reads as a Block. When a roll starts with the guard
    /// still up (or just down), the guard was part of the roll, unless the combo asks for a block at that step (or, when
    /// recording, the guard was held longer than a roll's lead-in).
    /// </summary>
    private static bool GuardWasTheRoll(float now)
    {
        var last = Acts.LastOrDefault();
        if (last == null || last.Move != Move.Block || (last.End >= 0f && now - last.End > 0.2f)) return false;
        if (Mode == State.Running && Combo != null)
        {
            var i = Acts.Count - 1;
            return i >= Combo.Steps.Count || Combo.Steps[i] != Move.Block;
        }
        return now - last.Start <= GuardRollWithin;
    }

    private static void RetractLast()
    {
        Acts.RemoveAt(Acts.Count - 1);
        if (Steps.Count > Acts.Count) Steps.RemoveAt(Steps.Count - 1);
    }

    /// <summary>Tests: a guard comes up, then a roll starts (what block + jump does), at made-up times.</summary>
    internal static void SimulateGuardRoll(float guardAt, float rollAt)
    {
        OnMove(Move.Block, guardAt, 0, 0);
        if (GuardWasTheRoll(rollAt)) { RetractLast(); _guardRolls++; }
        OnMove(Move.Dodge, rollAt, 0, 0);
        Close(Move.Dodge, rollAt + 0.6f);
    }

    private static void Close(Move move, float now)
    {
        var a = Acts.LastOrDefault(x => x.Move == move && x.End < 0f);
        if (a != null) a.End = now;
    }

    /// <summary>A swing started (from the StartAttack patch).</summary>
    internal static void OnSwing(Player p, bool secondary)
    {
        if (Mode == State.Off) return;
        var a = CurrentAttackField?.GetValue(p) as Attack;
        var level = a != null && ChainLevelField?.GetValue(a) is int l ? l : 0;
        _pressAt = -1f;                                           // the buffered press became this swing
        OnMove(secondary ? Move.Heavy : Move.Light, Time.time, level, a != null ? Math.Max(1, a.m_attackChainLevels) : 1);
        if (Acts.Count > 0) Acts[Acts.Count - 1].Attack = a;
    }

    /// <summary>One of your blows landed (from the Character.Damage patch).</summary>
    internal static void OnHit(Character target, HitData hit)
    {
        if (Mode == State.Off) return;
        var a = Acts.LastOrDefault(x => x.Move is Move.Light or Move.Heavy);
        if (a == null || (a.End >= 0f && Time.time - a.End > 0.3f)) return;
        a.Hits++;
        a.Damage += hit.GetTotalDamage();
    }

    private static void OnMove(Move move, float now, int chainLevel, int chainLevels)
    {
        // a chained swing cuts the previous one short
        var prev = Acts.LastOrDefault();
        if (prev != null && prev.End < 0f && prev.Move is Move.Light or Move.Heavy && move is Move.Light or Move.Heavy) prev.End = now;
        var act = new Act { Move = move, Start = now, ChainLevel = chainLevel, ChainLevels = Math.Max(1, chainLevels) };

        if (Mode == State.Armed)
        {
            Mode = State.Running;
            _attemptStart = now;
        }
        if (Mode == State.Running && Combo != null)
        {
            if (Acts.Count < Combo.Steps.Count)
            {
                var s = JudgeStep(Combo, Acts, act, Dropped);
                Steps.Add(s);
                var (word, color, _) = Style[s.Call];
                DrakeJudgment.Show(word, color, $"{Steps.Count}/{Combo.Steps.Count} {Combos.Short(s.Expected)}  {s.Detail}", 0, 0.9f);
            }
        }
        Acts.Add(act);
    }

    // ---- judging (pure: tests call it with made-up timings) --------------------------------------------------------------
    /// <summary>The chain level a light swing at <paramref name="i"/> should be: lights in a row before it, around the chain.</summary>
    public static int ExpectedChainLevel(IList<Move> steps, int i, int chainLevels)
    {
        var run = 0;
        for (var k = i - 1; k >= 0 && steps[k] == Move.Light; k--) run++;
        return chainLevels > 1 ? run % chainLevels : 0;
    }

    internal static StepResult JudgeStep(Combos.Combo combo, IList<Act> before, Act act, IList<float> dropped)
    {
        var i = before.Count;
        var expected = combo.Steps[i];
        var s = new StepResult { Expected = expected, Did = act.Move, Act = act };
        if (act.Move != expected)
        {
            s.Call = Call.Wrong;
            s.Detail = $"you did {Combos.Short(act.Move)}";
            return s;
        }
        if (i == 0)
        {
            s.Call = Call.Perfect;
            s.Detail = "opener";
            return s;
        }

        var prev = before[i - 1];
        var chained = expected == Move.Light && prev.Move == Move.Light && ExpectedChainLevel(combo.Steps, i, act.ChainLevels) > 0;
        float ready;
        if (chained) ready = prev.ChainOpen >= 0f ? prev.ChainOpen : prev.End >= 0f ? prev.End : act.Start;
        else if (prev.Move == Move.Block) ready = prev.Start + AfterBlock;
        else ready = prev.End >= 0f ? prev.End : act.Start;      // started before the last move ended: it couldn't be sooner
        var due = ready;
        if (combo.HasRhythm) due = Mathf.Max(ready, prev.Start + combo.Rhythm![i]);
        var e = act.Start - due;
        s.Error = e;
        s.Detail = (e >= 0f ? "+" : "") + e.ToString("0.00") + "s";

        if (chained && act.ChainLevel == 0)
        {
            s.Call = Call.ChainBroken;
            s.Detail = "the chain reset: the window had closed";
            return s;
        }
        if (expected is Move.Light or Move.Heavy && dropped.Any(t => t > prev.Start && t < act.Start) && e > PerfectWithin)
        {
            s.Call = Call.TooSoon;
            s.Detail = "pressed before the game would take it (forgotten)";
            return s;
        }
        var (perfect, good) = Config.TrainerSettings.ComboWindows();
        s.Call = e < -good ? Call.Early
               : Mathf.Abs(e) <= perfect ? Call.Perfect
               : Mathf.Abs(e) <= good ? Call.Good
               : e <= LateWithin ? Call.Late
               : Call.TooSlow;
        return s;
    }

    public static int StarsFor(int percent) => percent >= 95 ? 5 : percent >= 85 ? 4 : percent >= 70 ? 3 : percent >= 50 ? 2 : percent >= 25 ? 1 : 0;

    public static string RankFor(int percent, int swings, int swingsHit) =>
        percent >= 95 && swingsHit == swings ? "S" : percent >= 85 ? "A" : percent >= 70 ? "B" : percent >= 50 ? "C" : "D";

    // ---- the end ---------------------------------------------------------------------------------------------------------
    private static void Finish(Player p)
    {
        var combo = Combo!;
        while (Steps.Count < combo.Steps.Count)
        {
            var call = Dropped.Any(t => Acts.Count == 0 || t > Acts.Last().Start) && combo.Steps[Steps.Count] is Move.Light or Move.Heavy ? Call.TooSoon : Call.Miss;
            Steps.Add(new StepResult { Expected = combo.Steps[Steps.Count], Call = call, Detail = call == Call.Miss ? "never came" : "pressed too early: forgotten" });
            Dropped.Clear();
        }
        var r = new Result { Combo = combo, Steps = Steps.ToList(), Seconds = (Acts.LastOrDefault()?.End ?? Time.time) - _attemptStart, GuardRolls = _guardRolls };
        r.Percent = Mathf.RoundToInt((float)r.Steps.Average(s => Style[s.Call].Points));
        var swings = r.Steps.Where(s => s.Act != null && s.Did is Move.Light or Move.Heavy).ToList();
        r.Swings = swings.Count;
        r.SwingsHit = swings.Count(s => s.Act!.Hits > 0);
        r.Stars = StarsFor(r.Percent);
        r.Rank = RankFor(r.Percent, r.Swings, r.SwingsHit);
        r.PreviousBest = Combos.RecordBest(p, combo.Id, r.Percent);
        r.NewBest = r.Percent > r.PreviousBest;
        Last = r;
        Mode = State.Off;
        TrainerPlugin.Log.LogInfo("Combo: " + r.Summary);
        Missions.OnCombo(p, r);
        Finished?.Invoke(r);
    }

    private static void FinishRecording(Player p)
    {
        Mode = State.Off;
        var moves = Acts.Take(Combos.MaxSteps).ToList();
        if (moves.Count < 2)
        {
            DrakeJudgment.Show("TOO SHORT", new Color(1f, 0.6f, 0.2f), "A combo needs at least two moves. Try again.", 0, 1.6f);
            LastRecorded = null;
            Recorded?.Invoke(null);
            return;
        }
        var rhythm = moves.Select((a, k) => k == 0 ? 0f : a.Start - moves[k - 1].Start).ToList();
        var c = Combos.AddOwn(p, moves.Select(a => a.Move).ToList(), rhythm);
        LastRecorded = c;
        DrakeJudgment.Show("RECORDED", new Color(0.45f, 0.95f, 0.4f), $"{c.Name}: {c.Chips}", 0, 1.8f);
        TrainerPlugin.Log.LogInfo($"Combo: recorded {c.Id} {c.Chips} rhythm=[{string.Join(",", rhythm.Select(g => g.ToString("0.00")))}]");
        Missions.Complete(p, "combo_record");
        Recorded?.Invoke(c);
    }

    // ---- patches, in on first use ----------------------------------------------------------------------------------------
    private static bool _patched;

    private static void EnsurePatched()
    {
        if (_patched) return;
        _patched = true;
        var h = new Harmony(TrainerPlugin.Guid + ".combo");
        h.PatchAll(typeof(ComboJudge_StartAttack));
        h.PatchAll(typeof(ComboJudge_Damage));
    }
}

[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
internal static class ComboJudge_StartAttack
{
    private static void Postfix(Humanoid __instance, bool secondaryAttack, bool __result)
    {
        if (__result && ComboJudge.Mode != ComboJudge.State.Off && __instance is Player p && p == Player.m_localPlayer)
            ComboJudge.OnSwing(p, secondaryAttack);
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.Damage))]
internal static class ComboJudge_Damage
{
    private static void Prefix(Character __instance, HitData hit)
    {
        if (ComboJudge.Mode == ComboJudge.State.Off || hit == null || Player.m_localPlayer == null || __instance == Player.m_localPlayer) return;
        if (hit.GetAttacker() == Player.m_localPlayer) ComboJudge.OnHit(__instance, hit);
    }
}
