using System;
using System.Collections.Generic;
using System.Linq;
using DrakesCombatTrainer.Libs.UI;
using DrakesCombatTrainer.Spike;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// The coach in the arena: every foe attack aimed at you gets a call the moment it resolves, rhythm-game style
/// (<see cref="DrakeJudgment"/>), and feeds a score. At the end of the fight you get stars, a rank and a breakdown
/// (<see cref="FightResults"/>), and missions tick (<see cref="Missions"/>).
///
/// The calls come from the timing probe's measurements (spike-proven: the game's own m_blockTimer for parries, the
/// Player.Dodge hook for rolls, IsStaggering edges for guard breaks and punish windows):
/// PERFECT! parry · GOOD block · TOO SOON! guard up far too early (or rolled far too early) · TOO SLOW rolled too late ·
/// DODGE! rolled clear or through · MISS took it unguarded · GUARD BROKEN · PUNISH! / LATE PUNISH / MISSED OPENING.
/// </summary>
internal static class Coach
{
    public enum Call { Perfect, Good, Dodge, TooSoon, TooSlow, Miss, GuardBroken, Punish, LatePunish, MissedOpening }

    public static readonly Dictionary<Call, (string Word, Color Color, int Points, float Defence)> Style = new()
    {
        [Call.Perfect] = ("PERFECT!", new Color(1f, 0.82f, 0.18f), 300, 1f),
        [Call.Dodge] = ("DODGE!", new Color(0.35f, 0.9f, 1f), 250, 0.9f),
        [Call.Good] = ("GOOD", new Color(0.45f, 0.95f, 0.4f), 150, 0.6f),
        [Call.TooSoon] = ("TOO SOON!", new Color(1f, 0.6f, 0.15f), 50, 0.25f),
        [Call.TooSlow] = ("TOO SLOW", new Color(1f, 0.42f, 0.2f), 0, 0.1f),
        [Call.Miss] = ("MISS", new Color(0.95f, 0.2f, 0.2f), 0, 0f),
        [Call.GuardBroken] = ("GUARD BROKEN", new Color(0.75f, 0.45f, 1f), 0, 0f),
        [Call.Punish] = ("PUNISH!", new Color(1f, 0.35f, 0.75f), 200, 0f),
        [Call.LatePunish] = ("LATE PUNISH", new Color(0.85f, 0.55f, 0.8f), 100, 0f),
        [Call.MissedOpening] = ("MISSED OPENING", new Color(0.7f, 0.7f, 0.7f), 0, 0f),
    };

    /// <summary>One fight's tally.</summary>
    internal sealed class FightScore
    {
        public string Label = "";
        public float StartedAt, EndedAt, MaxHealth = 1f, DamageTaken;
        public readonly Dictionary<Call, int> Counts = Enum.GetValues(typeof(Call)).Cast<Call>().ToDictionary(c => c, _ => 0);
        public int Points, Combo, BestCombo, Hits, Defended, BestPunishHits;
        public float DefenceSum;
        public bool Won, Ended;
        public int AttacksJudged => Counts[Call.Perfect] + Counts[Call.Good] + Counts[Call.Dodge] + Counts[Call.TooSoon] + Counts[Call.TooSlow] + Counts[Call.Miss];
        public float Seconds => (Ended ? EndedAt : Time.time) - StartedAt;
        // filled at the end
        public float Grade;
        public int Stars;
        public string Rank = "";
        public bool NewBest;
        public int PreviousBest;
    }

    /// <summary>A punish swing begun within this many seconds of the stagger is "at once": ~0.25 s human reaction + ~0.3 s to
    /// get out of the parry + a little slack.</summary>
    public const float PunishAllowance = 0.7f;

    private static FightScore? _fight;
    private static readonly HashSet<AttackRec> Judged = new();
    private static bool _subscribed;

    public static FightScore? Current => _fight;
    public static FightScore? Last { get; private set; }
    public static string LastCall { get; private set; } = "";
    public static readonly List<string> CallLog = new();

    public static void BeginFight(string label, Player p)
    {
        if (!_subscribed)
        {
            _subscribed = true;
            TimingProbe.Hit += OnHit;
            TimingProbe.Closed += OnClosed;
            TimingProbe.GuardBroken += r => Say(Call.GuardBroken, "guard broken: roll the heavy ones");
            TimingProbe.Punished += OnPunished;
            TimingProbe.StaggerEnded += OnStaggerEnded;
        }
        TimingProbe.Arm("coach", writeFile: false);
        FightResults.Close();                      // the last fight's card goes when the next fight starts
        Judged.Clear();
        CallLog.Clear();
        _fight = new FightScore { Label = label, StartedAt = Time.time, MaxHealth = Mathf.Max(1f, p.GetMaxHealth()) };
    }

    /// <summary>The fight ended (won, or a practice death): grade it, save a best, tick missions, show the results.</summary>
    public static FightScore? EndFight(bool won, Action? afterResults = null)
    {
        var f = _fight;
        _fight = null;
        if (f == null || f.Ended) { afterResults?.Invoke(); return null; }
        f.Ended = true;
        f.EndedAt = Time.time;
        f.Won = won;
        Grade(f);
        var p = Player.m_localPlayer;
        if (p != null)
        {
            var key = "DCT_Best_" + f.Label.Replace(' ', '_');
            f.PreviousBest = p.m_customData.TryGetValue(key, out var s) && int.TryParse(s, out var v) ? v : 0;
            if (f.Points > f.PreviousBest) { p.m_customData[key] = f.Points.ToString(); f.NewBest = f.PreviousBest > 0 || f.Points > 0; }
            Missions.OnFightEnded(p, f);
        }
        Last = f;
        TrainerPlugin.Log.LogInfo($"Coach: {f.Label} {(won ? "won" : "lost")}: {f.Points} pts, {f.Stars}★ rank {f.Rank} (grade {f.Grade:0.00}; " +
                                  string.Join(", ", f.Counts.Where(c => c.Value > 0).Select(c => $"{c.Key} {c.Value}")) + ")");
        FightResults.Show(f, afterResults);
        return f;
    }

    /// <summary>The fight was called off (Stop the fight, going home): no grade.</summary>
    public static void Abandon() => _fight = null;

    /// <summary>
    /// Stars and rank. Defence (how well you met the attacks aimed at you) counts half, health kept a quarter, the win a
    /// quarter. A clean win without a single attack faced counts as perfect defence. A loss caps at 2 stars.
    /// </summary>
    public static void Grade(FightScore f)
    {
        var faced = f.AttacksJudged + f.Counts[Call.GuardBroken];
        var defence = faced > 0 ? f.DefenceSum / faced : (f.Won ? 1f : 0f);
        var health = 1f - Mathf.Clamp01(f.DamageTaken / f.MaxHealth);
        f.Grade = 0.5f * defence + 0.25f * health + 0.25f * (f.Won ? 1f : 0f);
        f.Stars = Mathf.Clamp(Mathf.RoundToInt(f.Grade * 5f), 0, 5);
        if (!f.Won) f.Stars = Mathf.Min(f.Stars, 2);
        f.Rank = f.Grade >= 0.92f ? "S" : f.Grade >= 0.8f ? "A" : f.Grade >= 0.65f ? "B" : f.Grade >= 0.5f ? "C" : "D";
        if (f.Won) f.Points += 500 + Mathf.RoundToInt(500f * health);
        f.Points = Mathf.Max(0, f.Points);
    }

    // ---- calls ---------------------------------------------------------------------------------------------------------
    /// <summary>The call for an attack that landed on you (pure: tests feed it records).</summary>
    public static (Call Call, string Detail) Judge(AttackRec r)
    {
        if (r.DodgeInvuln) return (Call.Dodge, "rolled through it");
        if (r.Parry) return (Call.Perfect, "parry");
        if (r.Blocked)
        {
            if (r.BlockTimer >= 0.6f) return (Call.TooSoon, $"shield up {r.BlockTimer:0.0}s early: raise it later to parry");
            return (Call.Good, r.BlockTimer >= 0f ? $"blocked, {r.BlockTimer - 0.25f:0.00}s from a parry" : "blocked");
        }
        if (r.DodgeAt >= 0f && r.Hit >= 0f)
        {
            var lead = r.Hit - r.DodgeAt;
            if (lead < 0.1f) return (Call.TooSlow, $"rolled {lead:0.00}s before the hit: go sooner");
            if (lead > 0.5f) return (Call.TooSoon, $"rolled {lead:0.0}s early: the roll ended first");
            return (Call.Miss, "the roll didn't clear it");
        }
        return (Call.Miss, r.Damage > 0f ? $"-{r.Damage:0} health" : "no guard, no roll");
    }

    private static void OnHit(AttackRec r)
    {
        if (_fight == null || r.Anim.StartsWith("(") || !Judged.Add(r)) return;      // "(no swing seen)": not a foe swing (debris)
        _fight.DamageTaken += r.Damage;
        _fight.Hits += r.Damage > 0f ? 1 : 0;
        var (call, detail) = Judge(r);
        Say(call, detail);
    }

    private static void OnClosed(AttackRec r)
    {
        if (_fight == null || r.Hit >= 0f || r.DodgeAt < 0f || !Judged.Add(r)) return;
        Say(Call.Dodge, "rolled clear");
    }

    /// <summary>
    /// The punish call (pure). Judged on when your swing STARTED: its wind-up and your parry recovery aren't slowness. A
    /// swing begun within <see cref="PunishAllowance"/> (a human reaction plus getting out of the parry) counts as at once.
    /// Without a recorded swing start, the hit time less a typical wind-up stands in.
    /// </summary>
    public static (Call, string) JudgePunish(float swingAfter, float hitAfter)
    {
        var started = swingAfter >= 0f ? swingAfter : Mathf.Max(0f, hitAfter - 0.45f);
        if (started <= PunishAllowance)
            return (Call.Punish, started <= 0.05f ? "already swinging: double damage while it reels" : $"swung {started:0.00}s after it reeled: double damage");
        return (Call.LatePunish, $"you swung {started:0.0}s after it reeled: go the moment it staggers");
    }

    private static void OnPunished(StaggerRec s)
    {
        if (_fight == null) return;
        var (call, detail) = JudgePunish(s.FirstSwingAfter, s.FirstHitAfter);
        Say(call, detail);
    }

    private static void OnStaggerEnded(StaggerRec s)
    {
        if (_fight == null) return;
        _fight.BestPunishHits = Math.Max(_fight.BestPunishHits, s.Hits);
        _fight.Points += 50 * s.Hits;
        if (s.Hits == 0) Say(Call.MissedOpening, $"it reeled {s.End - s.Start:0.0}s and you didn't hit");
        else Missions.OnPunishWindow(Player.m_localPlayer, s.Hits);
    }

    /// <summary>Shows a call, scores it and keeps the combo (defences in a row).</summary>
    public static void Say(Call call, string detail)
    {
        var f = _fight;
        var (word, color, points, defence) = Style[call];
        var defensive = call is Call.Perfect or Call.Good or Call.Dodge;
        var breaks = call is Call.TooSoon or Call.TooSlow or Call.Miss or Call.GuardBroken;
        if (f != null)
        {
            f.Counts[call]++;
            if (call is not (Call.Punish or Call.LatePunish or Call.MissedOpening)) f.DefenceSum += defence;
            if (defensive) { f.Combo++; f.Defended++; f.BestCombo = Math.Max(f.BestCombo, f.Combo); }
            if (breaks) f.Combo = 0;
            f.Points += Mathf.RoundToInt(points * (1f + 0.1f * Math.Min(f.Combo, 10)));
        }
        LastCall = word;
        CallLog.Add(word);
        if (Config.TrainerSettings.ShowLiveCalls.Value) DrakeJudgment.Show(word, color, detail, f?.Combo ?? 0);
        var p = Player.m_localPlayer;
        if (p != null) Missions.OnCall(p, call, f);
        TrainerPlugin.Log.LogInfo($"Coach: {word} ({detail}){(f != null && f.Combo > 1 ? $" x{f.Combo}" : "")}");
    }
}
