using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DrakesCombatTrainer.Spike;
using HarmonyLib;
using UnityEngine;
using Move = DrakesCombatTrainer.Combos.Move;

namespace DrakesCombatTrainer.Testing;

/// <summary>DrakesTestLab hooks for combo practice, plus the portrait camera the mod icon was shot with. Only tests call these.</summary>
internal static class ComboHooks
{
    private static string Say(string s) { TrainerPlugin.Log.LogInfo("hook: " + s); return s; }

    private static readonly FieldInfo? QueuedAttack = AccessTools.Field(typeof(Player), "m_queuedAttackTimer");
    private static readonly FieldInfo? QueuedSecond = AccessTools.Field(typeof(Player), "m_queuedSecondAttackTimer");
    private static readonly MethodInfo? PlayerDodge = AccessTools.Method(typeof(Player), "Dodge", new[] { typeof(Vector3) });

    private static ArenaTrainer? Trainer() => ArenaTrainer.Instances.FirstOrDefault(t => t != null && t.InArena);

    /// <summary>Practises a combo given as letters ("L,L,D"); an optional rhythm ("0,0.5,0.4") makes it a recorded-style one.</summary>
    [TestHook("trainer.comboPractice")]
    private static string Practice(string steps, string rhythm = "", string id = "test")
    {
        var moves = Combos.ParseList(steps);
        if (moves.Count == 0) throw new InvalidOperationException("no moves in '" + steps + "'");
        var c = new Combos.Combo { Id = id, Name = "Test combo", Steps = moves };
        if (rhythm.Length > 0)
            c.Rhythm = rhythm.Split(',').Select(g => float.Parse(g, CultureInfo.InvariantCulture)).ToList();
        ArenaSession.PracticeCombo(Trainer(), c);
        return Say($"armed {c.Chips} rhythm={c.HasRhythm} dummy={Trainer()?.IsDummy}");
    }

    [TestHook("trainer.comboRecord")]
    private static string Record()
    {
        ArenaSession.RecordCombo(Trainer());
        return Say($"recording dummy={Trainer()?.IsDummy}");
    }

    /// <summary>
    /// Plays presses on a timeline, the way the keys would: "L@0,L@0.35,H@1.4,D@2.2,B@2.8:0.5" (move @ seconds from now,
    /// a block held for :seconds). A light/heavy press fills the game's 0.5 s attack buffer, exactly as the key does; a
    /// dodge goes through the game's own dodge (it queues it the same way).
    /// </summary>
    [TestHook("trainer.comboInput")]
    private static string Input(string script)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var items = new List<(Move Move, float At, float Hold)>();
        foreach (var part in script.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var at = part.Split('@');
            var move = Combos.Parse(at[0]) ?? throw new InvalidOperationException("unknown move '" + at[0] + "'");
            var tail = at.Length > 1 ? at[1].Split(':') : new[] { "0" };
            items.Add((move, float.Parse(tail[0], CultureInfo.InvariantCulture), tail.Length > 1 ? float.Parse(tail[1], CultureInfo.InvariantCulture) : 0.4f));
        }
        ArenaSession.Instance!.StartCoroutine(Play(p, items.OrderBy(i => i.At).ToList()));
        return Say($"playing {items.Count} presses over {items.Max(i => i.At):0.00}s");
    }

    private static IEnumerator Play(Player p, List<(Move Move, float At, float Hold)> items)
    {
        var t0 = Time.time;
        foreach (var (move, at, hold) in items)
        {
            while (Time.time - t0 < at) yield return null;
            if (p == null) yield break;
            switch (move)
            {
                case Move.Light: QueuedAttack?.SetValue(p, 0.5f); QueuedSecond?.SetValue(p, 0f); break;
                case Move.Heavy: QueuedSecond?.SetValue(p, 0.5f); QueuedAttack?.SetValue(p, 0f); break;
                case Move.Dodge:
                    var back = -p.transform.forward;
                    back.y = 0f;
                    PlayerDodge?.Invoke(p, new object[] { back.normalized });
                    break;
                case Move.Block: ArenaSession.Instance!.StartCoroutine(HoldBlock(p, hold)); break;
            }
        }
    }

    private static IEnumerator HoldBlock(Player p, float seconds)
    {
        var controller = p.GetComponent<PlayerController>();
        if (controller != null) controller.enabled = false;           // it would write "not blocking" every physics step
        var until = Time.time + seconds;
        while (p != null && Time.time < until)
        {
            p.SetControls(Vector3.zero, false, false, false, false, true, true, false, false, false, false, false);
            yield return new WaitForFixedUpdate();
        }
        if (p != null) p.SetControls(Vector3.zero, false, false, false, false, false, false, false, false, false, false, false);
        if (controller != null) controller.enabled = true;
    }

    [TestHook("trainer.comboState")]
    private static string State()
    {
        var rec = ComboJudge.LastRecorded;
        return Say($"mode={ComboJudge.Mode} screen={ComboScreen.IsOpen} resultsOpen={ComboResults.IsOpen} dummy={Trainer()?.IsDummy} " +
                   $"last=[{ComboJudge.Last?.Summary ?? "none"}] recorded=[{(rec != null ? rec.Chips + " rhythm=" + string.Join(",", rec.Rhythm!.Select(g => g.ToString("0.00"))) : "none")}] " +
                   $"own={(Player.m_localPlayer is { } p ? Combos.Own(p).Count : 0)}");
    }

    /// <summary>The judge on made-up timings (seconds). prevMove/move as letters; chainOpen/prevEnd -1 = never.</summary>
    [TestHook("trainer.comboJudge")]
    private static string Judge(string steps, float prevStart, float chainOpen, float prevEnd, float start, int chainLevel = 1,
                                string rhythm = "", string dropped = "")
    {
        var moves = Combos.ParseList(steps);
        if (moves.Count < 2) throw new InvalidOperationException("need two moves");
        var c = new Combos.Combo { Id = "judge", Steps = moves };
        if (rhythm.Length > 0) c.Rhythm = rhythm.Split(',').Select(g => float.Parse(g, CultureInfo.InvariantCulture)).ToList();
        var prev = new ComboJudge.Act { Move = moves[0], Start = prevStart, ChainOpen = chainOpen, End = prevEnd, ChainLevels = 3 };
        var act = new ComboJudge.Act { Move = moves[1], Start = start, ChainLevel = chainLevel, ChainLevels = 3 };
        var drop = dropped.Length > 0 ? dropped.Split(',').Select(g => float.Parse(g, CultureInfo.InvariantCulture)).ToList() : new List<float>();
        var s = ComboJudge.JudgeStep(c, new List<ComboJudge.Act> { prev }, act, drop);
        return Say($"call={ComboJudge.Style[s.Call].Word} error={s.Error:0.00} detail={s.Detail}");
    }

    [TestHook("trainer.closeComboResults")]
    private static string CloseResults() { ComboResults.Close(); return Say("closed"); }

    [TestHook("trainer.closeComboScreen")]
    private static string CloseScreen() { ComboScreen.Close(); return Say("closed"); }

    [TestHook("trainer.endCombo")]
    private static string End() { ArenaSession.EndCombo(); return Say($"ended dummy={Trainer()?.IsDummy}"); }

    /// <summary>Picks a combo on the screen by id and rebuilds it (the tiles carry names, which can repeat).</summary>
    [TestHook("trainer.comboBuild")]
    private static string Build(string steps)
    {
        ComboScreen.Build.Clear();
        ComboScreen.Build.AddRange(Combos.ParseList(steps));
        if (ComboScreen.IsOpen) ComboScreen.Open(null);
        return Say($"build={string.Join(",", ComboScreen.Build.Select(Combos.Letter))}");
    }

    // ---- the icon's portrait -------------------------------------------------------------------------------------------
    /// <summary>
    /// Photographs the arena Trainer on a flat key colour (magenta), only his own layers in view, mid-swing: frames are
    /// written to BepInEx/config/DrakesCombatTrainer/portraits/. Yaw is the camera's angle around him from his front.
    /// </summary>
    [TestHook("trainer.portrait")]
    private static string Portrait(string name = "trainer", int frames = 8, float interval = 0.12f, float yaw = 35f,
                                   float distance = 3.4f, float height = 1.25f, float fov = 34f, bool swing = true, int size = 1024, bool arena = true, string act = "")
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena == arena) ?? ArenaTrainer.Instances.FirstOrDefault(x => x != null) ?? throw new InvalidOperationException("no trainer");
        ArenaSession.Instance!.StartCoroutine(Shoot(t, name, frames, interval, yaw, distance, height, fov, swing, size, act));
        var dir = Path.Combine(TrainerPlugin.ConfigDir, "portraits");
        return Say($"shooting {frames} frames to {dir}");
    }

    private static IEnumerator Shoot(ArenaTrainer t, string name, int frames, float interval, float yaw, float distance, float height,
                                     float fov, bool swing, int size, string act)
    {
        var ai = t.GetComponent<TrainerAI>();
        var before = ai.m_mode;
        ai.m_mode = TrainerAI.Mode.Hold;
        var dir = Path.Combine(TrainerPlugin.ConfigDir, "portraits");
        Directory.CreateDirectory(dir);

        var go = new GameObject("dct_portrait_cam");
        var cam = go.AddComponent<Camera>();
        cam.enabled = false;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(1f, 0f, 1f, 1f);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 50f;
        var mask = 0;
        foreach (var r in t.GetComponentsInChildren<Renderer>(true)) mask |= 1 << r.gameObject.layer;
        cam.cullingMask = mask;
        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);

        var start = Time.time;
        if (swing) t.StartAttack(null, act == "heavy");
        else if (act == "block") t.SetBlocking(true);
        else if (act == "roll") t.Dodge(t.transform.forward);
        for (var i = 0; i < frames; i++)
        {
            while (Time.time < start + i * interval) yield return null;
            yield return new WaitForEndOfFrame();
            var centre = t.transform.position + Vector3.up * height;
            var around = Quaternion.AngleAxis(yaw, Vector3.up) * t.transform.forward;
            go.transform.position = centre + around * distance;
            go.transform.LookAt(centre);
            cam.Render();
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(dir, $"{name}-{i:00}.png"), tex.EncodeToPNG());
        }
        cam.targetTexture = null;
        UnityEngine.Object.Destroy(rt);
        UnityEngine.Object.Destroy(tex);
        UnityEngine.Object.Destroy(go);
        if (t != null) { ai.m_mode = before; if (act == "block") t.SetBlocking(false); }
        Say($"portrait done: {frames} frames ({name})");
    }
}
