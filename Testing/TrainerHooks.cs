using System;
using System.Linq;
using DrakesCombatTrainer.Spike;
using UnityEngine;

namespace DrakesCombatTrainer.Testing;

/// <summary>DrakesTestLab hooks for the Trainer suite (DrakesCombatTrainer-Trainer). Only called by tests.</summary>
internal static class TrainerHooks
{
    private static string Say(string s) { TrainerPlugin.Log.LogInfo("hook: " + s); return s; }

    private static string _invMark = "";

    /// <summary>Teleports the local player next to the spawn stones (the server knows where they are).</summary>
    [TestHook("trainer.goStones")]
    private static string GoStones()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        if (TrainerSpawner.Stones is not { } s)
        {
            if (!ZoneSystem.instance.FindClosestLocation("StartTemple", Vector3.zero, out var loc)) throw new InvalidOperationException("no StartTemple");
            s = loc.m_position;
        }
        var at = s + new Vector3(0f, 0f, -3f);
        var to = at with { y = Mathf.Max(ZoneSystem.instance.GetGroundHeight(at), 30f) + 0.5f };
        if (p.TeleportTo(to, Quaternion.LookRotation(Vector3.back), true)) ArenaSession.TrackTeleport(to);
        return Say($"to stones {s}");
    }

    private static readonly System.Reflection.MethodInfo? UpdateFood = HarmonyLib.AccessTools.Method(typeof(Player), "UpdateFood", new[] { typeof(float), typeof(bool) });

    /// <summary>
    /// A sturdier test character (fights would otherwise end in a second at 25 health): eats three strong meals, the way
    /// TestLab's CombatPrep.Feed does (max health comes from food every frame, so setting it directly does not stick).
    /// </summary>
    [TestHook("trainer.toughen")]
    private static string Toughen()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        p.ClearFood();
        foreach (var name in new[] { "CookedLoxMeat", "BloodPudding", "FishWraps" })
        {
            var prefab = ObjectDB.instance.GetItemPrefab(name);
            if (prefab == null || prefab.GetComponent<ItemDrop>() is not { } drop) continue;
            var food = drop.m_itemData.Clone();
            food.m_dropPrefab = prefab;         // EatFood reads it (TestLab's CombatPrep.Feed does the same)
            p.EatFood(food);
        }
        UpdateFood?.Invoke(p, new object[] { 0f, true });
        p.SetHealth(p.GetMaxHealth());
        return Say($"hp {p.GetHealth():0}/{p.GetMaxHealth():0}");
    }

    // ---- rentals (phase 2) ------------------------------------------------------------------------------------------
    [TestHook("trainer.setKey")]
    private static string SetKey(string key) { ZoneSystem.instance.SetGlobalKey(key); return Say($"key {key} set"); }

    [TestHook("trainer.removeKey")]
    private static string RemoveKey(string key)
    {
        var had = ZoneSystem.instance.GetGlobalKey(key);
        ZoneSystem.instance.RemoveGlobalKey(key);
        return Say($"key {key} removed had={had}");
    }

    /// <summary>Eats a meal (a clone, not from the inventory): the player's own food before borrowing.</summary>
    [TestHook("trainer.eatFood")]
    private static string EatFood(string prefab)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var go = ObjectDB.instance.GetItemPrefab(prefab) ?? throw new InvalidOperationException("no " + prefab);
        var food = go.GetComponent<ItemDrop>().m_itemData.Clone();
        food.m_dropPrefab = go;
        return Say($"ate={p.EatFood(food)}");
    }

    [TestHook("trainer.clearFoods")]
    private static string ClearFoods() { Player.m_localPlayer?.ClearFood(); return Say("foods cleared"); }

    [TestHook("trainer.foods")]
    private static string Foods()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        return Say("foods=[" + string.Join(",", p.GetFoods().Select(f => f.m_item?.m_dropPrefab != null ? f.m_item.m_dropPrefab.name : f.m_name)) + "]");
    }

    [TestHook("trainer.giveBack")]
    private static string GiveBack() { ArenaSession.GiveBack(); return Say($"rental={RentalLayer.Active}"); }

    [TestHook("trainer.borrow")]
    private static string Borrow(string kind) => Say($"borrowed={ArenaSession.Borrow(kind)} set=[{RentalLayer.SetLabel}]");

    /// <summary>The rental layer: active, the set, what is equipped now, whether every item now is tagged, your own gear behind it.</summary>
    [TestHook("trainer.rental")]
    private static string Rental()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var inv = p.GetInventory().GetAllItems();
        var equipped = string.Join(",", p.GetInventory().GetEquippedItems().Select(i => i.m_dropPrefab != null ? i.m_dropPrefab.name : i.m_shared.m_name));
        var own = RentalLayer.RealInventory?.GetAllItems().Select(i => i.m_dropPrefab != null ? i.m_dropPrefab.name : "?") ?? Enumerable.Empty<string>();
        return Say($"active={RentalLayer.Active} set=[{RentalLayer.SetLabel}] equipped=[{equipped}] allTagged={inv.All(RentalLayer.IsRental)} anyTagged={inv.Any(RentalLayer.IsRental)} " +
                   $"ownBehind=[{string.Join(",", own)}]");
    }

    [TestHook("trainer.tryDropRental")]
    private static string TryDropRental()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var item = p.GetInventory().GetAllItems().FirstOrDefault(RentalLayer.IsRental) ?? throw new InvalidOperationException("no rental");
        var dropped = p.DropItem(p.GetInventory(), item, item.m_stack);
        return Say($"dropped={dropped} stillHave={p.GetInventory().ContainsItem(item)}");
    }

    /// <summary>Tries to put a rental into a chest's inventory the way the inventory screen does.</summary>
    [TestHook("trainer.tryStashRental")]
    private static string TryStashRental(GameObject chest)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var container = chest.GetComponentInChildren<Container>() ?? throw new InvalidOperationException("not a chest");
        var item = p.GetInventory().GetAllItems().FirstOrDefault(RentalLayer.IsRental) ?? throw new InvalidOperationException("no rental");
        var moved = container.GetInventory().MoveItemToThis(p.GetInventory(), item, item.m_stack, 0, 0);
        var added = container.GetInventory().AddItem(item.Clone());
        return Say($"moved={moved} added={added} chestTagged={container.GetInventory().GetAllItems().Any(RentalLayer.IsRental)} stillHave={p.GetInventory().ContainsItem(item)}");
    }

    /// <summary>Forces a tagged item into the world (as a leak would): the fail-safe should remove it.</summary>
    [TestHook("trainer.leakDrop")]
    private static string LeakDrop()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var go = ObjectDB.instance.GetItemPrefab("SwordBronze");
        var data = go.GetComponent<ItemDrop>().m_itemData.Clone();
        data.m_dropPrefab = go;
        data.m_customData[RentalLayer.Tag] = "leak";
        ItemDrop.DropItem(data, 1, p.transform.position + p.transform.forward * 2f + Vector3.up, Quaternion.identity);
        return Say("leaked one");
    }

    /// <summary>Tagged items anywhere: your inventory, item drops and chests within 60 m.</summary>
    [TestHook("trainer.rentalAnywhere")]
    private static string RentalAnywhere()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var mine = p.GetInventory().GetAllItems().Count(RentalLayer.IsRental);
        var drops = UnityEngine.Object.FindObjectsOfType<ItemDrop>().Count(d => d != null && RentalLayer.IsRental(d.m_itemData));
        var chests = UnityEngine.Object.FindObjectsOfType<Container>().Where(c => c != null && (c.transform.position - p.transform.position).sqrMagnitude < 3600f)
            .Sum(c => c.GetInventory()?.GetAllItems().Count(RentalLayer.IsRental) ?? 0);
        return Say($"inventory={mine} drops={drops} chests={chests}");
    }

    // ---- arena rules -------------------------------------------------------------------------------------------------
    /// <summary>Where the player stands against the floor you see (tiles are lowered so their top is the arena height).</summary>
    [TestHook("trainer.floor")]
    private static string Floor()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var gap = p.transform.position.y - ArenaPlace.Height;
        return Say($"onFloor={Mathf.Abs(gap) < 0.15f} feetGap={gap:0.00} tileTop={ArenaPit.TileTop:0.00} grounded={p.IsOnGround()}");
    }

    /// <summary>Tries to place a workbench the way the hammer does.</summary>
    [TestHook("trainer.tryBuild")]
    private static string TryBuild()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var piece = ZNetScene.instance.GetPrefab("piece_workbench").GetComponent<Piece>();
        var before = UnityEngine.Object.FindObjectsOfType<CraftingStation>().Length;
        var placed = p.TryPlacePiece(piece);
        return Say($"placed={placed} newStations={UnityEngine.Object.FindObjectsOfType<CraftingStation>().Length - before}");
    }

    /// <summary>Moves the player as if they had got over the wall (dx metres out from the middle) or above the barrier (dy).</summary>
    [TestHook("trainer.escapeTo")]
    private static string EscapeTo(float dx = 0f, float dy = 0f)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var c = ArenaSession.Centre(p) ?? throw new InvalidOperationException("no arena");
        var to = c + new Vector3(dx, dy + 0.5f, 0f);
        p.transform.position = to;
        if (p.GetComponent<Rigidbody>() is { } body) { body.position = to; body.velocity = Vector3.zero; }
        return Say($"moved to {to}");
    }

    [TestHook("trainer.where")]
    private static string Where()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var c = ArenaSession.Centre(p) ?? Vector3.zero;
        var flat = new Vector2(p.transform.position.x - c.x, p.transform.position.z - c.z).magnitude;
        var f = (string n) => HarmonyLib.AccessTools.Field(typeof(Player), n)?.GetValue(p);
        var target = f("m_teleportTargetPos") is Vector3 tp ? tp : Vector3.zero;
        var area = ZNetScene.instance != null && ZNetScene.instance.IsAreaReady(target);
        var floor = ZoneSystem.instance != null && ZoneSystem.instance.FindFloor(target, out var fh);
        return Say($"insideRing={flat < ArenaPlace.Radius && Mathf.Abs(p.transform.position.y - ArenaPlace.Height) < 3f} flat={flat:0.0} y={p.transform.position.y:0.0} escapes={ArenaSession.Escapes} " +
                   $"teleporting={p.IsTeleporting()} timer={f("m_teleportTimer")} distant={f("m_distantTeleport")} target={target} areaReady={area} floor={floor} timeScale={Time.timeScale}");
    }

    /// <summary>Is there something solid between the middle of the pit and the outside, high above the stone wall?</summary>
    [TestHook("trainer.barrier")]
    private static string Barrier()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var c = ArenaSession.Centre(p) ?? throw new InvalidOperationException("no arena");
        var wall = Physics.Raycast(c + Vector3.up * 20f, Vector3.right, out var hitWall, ArenaPlace.Radius + 5f);
        var lid = Physics.Raycast(c + Vector3.up * 10f, Vector3.up, out var hitLid, ArenaPit.BarrierHeight);
        return Say($"wallBlocked={wall} wallHit={(wall ? hitWall.collider.name : "-")} lidBlocked={lid} lidHit={(lid ? hitLid.collider.name : "-")}");
    }

    // ---- coach (phase 3) -------------------------------------------------------------------------------------------
    /// <summary>The coach's call for a made-up attack (pure rule check): parry, blocked + guard time, roll lead, i-frames.</summary>
    [TestHook("trainer.judge")]
    private static string Judge(bool parry = false, bool blocked = false, float timer = -1f, float rollLead = -1f, bool invuln = false, float damage = 20f)
    {
        var r = new AttackRec { Anim = "test", Start = 0f, Hit = 1f, Parry = parry, Blocked = blocked || parry, BlockTimer = timer, DodgeInvuln = invuln, Damage = damage };
        if (rollLead >= 0f) r.DodgeAt = r.Hit - rollLead;
        var (call, detail) = Coach.Judge(r);
        return Say($"call={call} detail=[{detail}]");
    }

    /// <summary>Shows a call on screen (no fight, no score): for screenshots.</summary>
    [TestHook("trainer.coachSay")]
    private static string CoachSay(string call, string detail = "demo")
    {
        Coach.Say((Coach.Call)Enum.Parse(typeof(Coach.Call), call, true), detail);
        return Say($"shown={DrakesCombatTrainer.Libs.UI.DrakeJudgment.Current}");
    }

    [TestHook("trainer.coachState")]
    private static string CoachState()
    {
        var f = Coach.Current;
        var p = Player.m_localPlayer;
        return Say($"fight={(f != null ? f.Label : "-")} points={f?.Points} combo={f?.Combo} calls=[{string.Join(",", Coach.CallLog)}] " +
                   $"results=[{FightResults.LastShown}] resultsOpen={FightResults.IsOpen} missions=[{(p != null ? string.Join(",", Missions.Done(p)) : "")}] missionsOpen={Missions.IsOpen}");
    }

    [TestHook("trainer.closeResults")]
    private static string CloseResults() { FightResults.Close(); return Say("closed"); }

    [TestHook("trainer.closeMissions")]
    private static string CloseMissions() { Missions.CloseList(); return Say("closed"); }

    [TestHook("trainer.fightBjorn")]
    private static string FightBjorn() { ArenaSession.FightBjorn(); return Say($"foes={ArenaSession.Foes.Count}"); }

    /// <summary>The local player finishes the session's foes (a hit they make, so the fight counts as won).</summary>
    [TestHook("trainer.killFoes")]
    private static string KillFoes()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var n = 0;
        foreach (var f in ArenaSession.Foes.ToList())
        {
            if (f == null || f.IsDead()) continue;
            var hit = new HitData { m_point = f.transform.position, m_dir = f.transform.forward * -1f };
            hit.m_damage.m_slash = 99999f;
            hit.SetAttacker(p);
            f.Damage(hit);
            n++;
        }
        return Say($"hit {n}");
    }

    /// <summary>Holds the local player's guard up for a while (the block button held).</summary>
    [TestHook("trainer.holdBlock")]
    private static string HoldBlock(float seconds = 6f)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        ArenaSession.Instance!.StartCoroutine(Hold(p, seconds));
        return Say($"holding {seconds}s");
    }

    private static System.Collections.IEnumerator Hold(Player p, float seconds)
    {
        // PlayerController writes the real (idle) input every physics step before the player updates: switch it off while
        // the test holds the guard, or our "block" always lands a step too late
        var controller = p.GetComponent<PlayerController>();
        if (controller != null) controller.enabled = false;
        var until = Time.time + seconds;
        while (p != null && Time.time < until)
        {
            p.SetControls(Vector3.zero, false, false, false, false, true, true, false, false, false, false, false);
            yield return new WaitForFixedUpdate();
        }
        if (p != null) p.SetControls(Vector3.zero, false, false, false, false, false, false, false, false, false, false, false);
        if (controller != null) controller.enabled = true;
    }

    // ---- fight setup / difficulty -------------------------------------------------------------------------------------
    [TestHook("trainer.judgePunish")]
    private static string JudgePunish(float swingAfter = -1f, float hitAfter = -1f)
    {
        var (call, detail) = Coach.JudgePunish(swingAfter, hitAfter);
        return Say($"call={call} detail=[{detail}]");
    }

    /// <summary>Sets the fight setup screen's choices (as the tiles would) and redraws it if open.</summary>
    [TestHook("trainer.setup")]
    private static string Setup(string who = "", string difficulty = "", string theirEra = "", string biome = "", string monster = "",
                                int count = 0, int stars = -1, string gear = "", string gearEra = "", string kind = "", string lineup = "")
    {
        var s = FightSetup.Current;
        if (who.Length > 0) s.Who = (FightSetup.Opponent)Enum.Parse(typeof(FightSetup.Opponent), who, true);
        if (difficulty.Length > 0) s.Difficulty = difficulty;
        if (theirEra.Length > 0) s.TheirEra = theirEra;
        if (biome.Length > 0) s.Biome = biome;
        if (monster.Length > 0) { s.Monster = monster; s.MonsterLabel = monster; }
        if (count > 0) s.Count = count;
        if (stars >= 0) s.Stars = stars;
        if (gear.Length > 0) s.Borrow = gear.Equals("borrow", StringComparison.OrdinalIgnoreCase);
        if (gearEra.Length > 0) s.GearEra = gearEra;
        if (kind.Length > 0) s.Kind = kind;
        if (lineup.Length > 0)                                   // "Boar:2,Neck:1" (as Add to line-up would build it); "none" clears
        {
            s.Lineup.Clear();
            if (!lineup.Equals("none", StringComparison.OrdinalIgnoreCase))
                foreach (var part in lineup.Split(','))
                {
                    var kv = part.Split(':');
                    s.Monster = kv[0].Trim(); s.MonsterLabel = s.Monster;
                    s.Count = kv.Length > 1 ? int.Parse(kv[1]) : 1;
                    FightSetup.AddToLineup(s);
                }
        }
        FightSetup.Normalise(Player.m_localPlayer);
        if (FightSetup.IsOpen && ArenaTrainer.Instances.FirstOrDefault(t => t != null && t.InArena) is { } tr) FightSetup.Open(tr);
        return Say($"setup=[{s.Summary}] open={FightSetup.IsOpen}");
    }

    [TestHook("trainer.closeSetup")]
    private static string CloseSetup() { FightSetup.Close(); return Say("closed"); }

    /// <summary>The fighter in the fight now: its difficulty, kit, and the reaction times it has used.</summary>
    [TestHook("trainer.foeObject")]
    private static GameObject FoeObject() =>
        ArenaSession.Foes.FirstOrDefault(f => f != null && !f.IsDead())?.gameObject ?? throw new InvalidOperationException("no foe");

    [TestHook("trainer.foeAi")]
    private static string FoeAi()
    {
        var bjorn = ArenaSession.Foes.OfType<TrainingBjorn>().FirstOrDefault();
        TrainerBody? body = bjorn != null ? bjorn : ArenaSession.SparringTrainer;
        if (body == null) return Say("none");
        var ai = body.GetComponent<TrainerAI>();
        var kit = string.Join(",", body.GetInventory().GetEquippedItems().Select(i => i.m_dropPrefab != null ? i.m_dropPrefab.name : "?"));
        return Say($"who={body.GetHoverName()} difficulty={ai.m_profile.Name} kit=[{kit}] lastReaction={ai.LastReaction:0.00} minReaction={FighterProfile.MinReaction:0.00} " +
                   $"reactedTooFast={(ai.LastReaction > 0f && ai.LastReaction < FighterProfile.MinReaction)} lapses={ai.Lapses} lateReads={ai.LateReads} guards={ai.GuardsRaised}");
    }

    private static readonly System.Reflection.FieldInfo? CurrentVel = HarmonyLib.AccessTools.Field(typeof(Character), "m_currentVel");
    private static readonly System.Reflection.FieldInfo? Visual = HarmonyLib.AccessTools.Field(typeof(Character), "m_visual");
    private static readonly System.Reflection.FieldInfo? MoveDir = HarmonyLib.AccessTools.Field(typeof(Character), "m_moveDir");
    private static readonly System.Reflection.FieldInfo? TargetCreature = HarmonyLib.AccessTools.Field(typeof(MonsterAI), "m_targetCreature");

    private static string Clip(Animator? a)
    {
        if (a == null || !a.isActiveAndEnabled) return "-";
        var infos = a.GetCurrentAnimatorClipInfo(0);
        var top = infos.OrderByDescending(i => i.weight).FirstOrDefault();
        var st = a.GetCurrentAnimatorStateInfo(0);
        return $"{(top.clip != null ? top.clip.name : "none")}@{st.normalizedTime:0.00}";
    }

    /// <summary>Diagnostic: how a foe moves and what its animator is told (walking vs gliding).</summary>
    [TestHook("trainer.foeMotion")]
    private static string FoeMotion()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var parts = new System.Collections.Generic.List<string>();
        foreach (var c in ArenaSession.Foes.Where(f => f != null && !f.IsDead()))
        {
            var anim = c.GetComponentInChildren<Animator>();
            var body = c.GetComponent<Rigidbody>();
            var vis = Visual?.GetValue(c) as GameObject;
            var fwd = anim != null && anim.isActiveAndEnabled ? anim.GetFloat("forward_speed") : -99f;
            var side = anim != null && anim.isActiveAndEnabled ? anim.GetFloat("sideway_speed") : -99f;
            var cv = CurrentVel?.GetValue(c) is Vector3 v ? v : Vector3.zero;
            var md = MoveDir?.GetValue(c) is Vector3 m ? m : Vector3.zero;
            parts.Add($"{Utils.GetPrefabName(c.gameObject)}: dist={Vector3.Distance(c.transform.position, p.transform.position):0.0} " +
                      $"anim={(anim != null ? anim.name : "none")} enabled={(anim != null && anim.isActiveAndEnabled)} rootMotion={(anim != null && anim.applyRootMotion)} speed={(anim != null ? anim.speed : 0):0.00} " +
                      $"forward_speed={fwd:0.00} sideway={side:0.00} onGround={c.IsOnGround()} " +
                      $"bodyVel={(body != null ? BodySpeed(body) : -1):0.00} curVel={cv.magnitude:0.00} moveDir={md.magnitude:0.00} " +
                      $"faceDot={(cv.sqrMagnitude > 0.01f ? Vector3.Dot(cv.normalized, c.transform.forward) : 0):0.00} " +
                      $"visualFaceDot={(vis != null ? Vector3.Dot(vis.transform.forward, c.transform.forward) : -9):0.00} visualActive={(vis != null && vis.activeInHierarchy)} " +
                      $"clip={Clip(anim)} attack={c.InAttack()} dodge={c.InDodge()} block={c.IsBlocking()} stagger={c.IsStaggering()} cull={(anim != null ? anim.cullingMode.ToString() : "-")}");
        }
        return Say(parts.Count == 0 ? "none" : string.Join(" | ", parts));
    }

    /// <summary>Diagnostic: what each arena monster is hunting, and whether the game can path from it to you.</summary>
    [TestHook("trainer.foeAggro")]
    private static string FoeAggro()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var parts = new System.Collections.Generic.List<string>();
        foreach (var c in ArenaSession.Foes.Where(f => f != null && !f.IsDead()))
        {
            var ai = c.GetComponent<BaseAI>();
            var target = ai is MonsterAI m ? TargetCreature?.GetValue(m) as Character : null;
            var path = new System.Collections.Generic.List<Vector3>();
            var havePath = ai != null && Pathfinding.instance != null &&
                           Pathfinding.instance.GetPath(c.transform.position, p.transform.position, path, ai.m_pathAgentType, true, true, false);
            parts.Add($"{Utils.GetPrefabName(c.gameObject)}: ai={(ai != null ? ai.GetType().Name : "none")} target={(target != null ? target.GetHoverName() : "none")} " +
                      $"alerted={(ai != null && ai.IsAlerted())} aggravated={(ai != null && ai.IsAggravated())} dist={Vector3.Distance(c.transform.position, p.transform.position):0.0} " +
                      $"hunt={(ai != null && ai.HuntPlayer())} owner={(c.GetComponent<ZNetView>() is { } nv && nv.IsValid() && nv.IsOwner())} sleeping={(ai != null && ai.IsSleeping())} " +
                      $"path={havePath}({path.Count}) agent={(ai != null ? ai.m_pathAgentType.ToString() : "-")} y={c.transform.position.y:0.0} inAttack={c.InAttack()}");
        }
        return Say(parts.Count == 0 ? "none" : string.Join(" | ", parts));
    }

    [TestHook("trainer.fightMonsters")]
    private static string FightMonsters(string prefab, int count = 1)
    {
        try { ArenaSession.FightMonsters(prefab, prefab, count, 0); }
        catch (Exception ex) { TrainerPlugin.Log.LogError("fightMonsters: " + ex); throw; }
        return Say($"foes={ArenaSession.Foes.Count}");
    }

    [TestHook("trainer.perf")]
    private static string Perf() =>
        Say($"fps={ArenaSession.Fps:0} menuOpen={TrainerMenu.IsOpen} trainers={ArenaTrainer.Instances.Count(t => t != null)} pit={ArenaPit.IsBuilt} chars={Character.GetAllCharacters().Count}");

    [TestHook("trainer.status")]
    private static string Status() =>
        Say($"spawner={TrainerSpawner.LastStatus} stones={TrainerSpawner.Stones} trainers={ArenaTrainer.Instances.Count(t => t != null)} " +
            $"stones={ArenaTrainer.Instances.Any(t => t != null && !t.InArena)} arena={ArenaTrainer.Instances.Any(t => t != null && t.InArena)} " +
            $"zdos=[{TrainerSpawner.ZdoSummary}] loaded=[{string.Join("; ", ArenaTrainer.Instances.Where(t => t != null).Select(t => t.transform.position))}]");

    [TestHook("trainer.stonesTrainer")]
    private static GameObject StonesTrainer() =>
        ArenaTrainer.Instances.FirstOrDefault(t => t != null && !t.InArena)?.gameObject ?? throw new InvalidOperationException("no stones trainer");

    [TestHook("trainer.arenaTrainer")]
    private static GameObject ArenaTrainerObj() =>
        ArenaTrainer.Instances.FirstOrDefault(t => t != null && t.InArena)?.gameObject ?? throw new InvalidOperationException("no arena trainer");

    /// <summary>His own model as drawn: size, soles, sword, and that the Player's body, size and collider are untouched.</summary>
    [TestHook("trainer.model")]
    private static string Model(bool arena = false)
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena == arena) ?? throw new InvalidOperationException("no trainer");
        var m = t.GetComponent<TrainerModel>();
        var c = t.GetComponent<CapsuleCollider>();
        var p = ZNetScene.instance.GetPrefab("Player").GetComponent<CapsuleCollider>();
        var same = Mathf.Approximately(c.height, p.height) && Mathf.Approximately(c.radius, p.radius) && c.center == p.center && t.transform.GetChild(0).localScale == ZNetScene.instance.GetPrefab("Player").transform.GetChild(0).localScale;
        return Say(m == null ? "model=False" : $"model=True {m.Report} {m.Measure()} playerBody={same}");
    }

    /// <summary>The Trainer's look and gear as drawn: hair, beard, colours, equipped items, visual scale, hover text, marker.</summary>
    [TestHook("trainer.look")]
    private static string Look(bool arena = false)
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena == arena) ?? throw new InvalidOperationException("no trainer");
        var zdo = t.GetComponent<ZNetView>().GetZDO();
        var items = string.Join(",", t.GetInventory().GetEquippedItems().Select(i => i.m_dropPrefab != null ? i.m_dropPrefab.name : i.m_shared.m_name));
        var marker = t.GetComponentInChildren<DrakesCombatTrainer.Libs.UI.DrakeWorldMarker>() != null;
        var hover = t.GetHoverText().Replace("\n", " | ");
        return Say($"name={t.GetHoverName()} hairZdo={zdo.GetString("dct_hair".GetStableHashCode(), "")} beardZdo={zdo.GetString("dct_beard".GetStableHashCode(), "")} " +
                   $"hairColor={zdo.GetVec3(ZDOVars.s_hairColor, Vector3.zero)} equipped=[{items}] scale={t.transform.GetChild(0).localScale} marker={marker} hover=[{hover}] pos={t.transform.position}");
    }

    /// <summary>The Trainer menu now: open or not, and its rows.</summary>
    [TestHook("trainer.menu")]
    private static string Menu() => Say($"open={TrainerMenu.IsOpen} rows=[{string.Join(" | ", TrainerMenu.LastLabels)}]");

    /// <summary>Hides the game's HUD (health, map, name plates) for README pictures; the Trainer's own windows stay.</summary>
    [TestHook("trainer.hud")]
    private static string HudShown(bool show = true)
    {
        if (Hud.instance == null) throw new InvalidOperationException("no hud");
        Hud.instance.m_userHidden = !show;
        return Say($"hud={show}");
    }

    [TestHook("trainer.closeMenu")]
    private static string CloseMenu() { TrainerMenu.Close(); return Say("closed"); }

    /// <summary>Where the player is and what the arena session is doing.</summary>
    [TestHook("trainer.session")]
    private static string Session()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var heal = p.GetSEMan().GetStatusEffects().Any(se => se.name.StartsWith("Potion_health"));
        return Say($"inArena={ArenaSession.InArena(p)} pitBuilt={ArenaPit.IsBuilt} fightRunning={ArenaSession.FightRunning} foes={ArenaSession.Foes.Count(f => f != null && !f.IsDead())} " +
                   $"fight=[{ArenaSession.LastFightLabel}] practiceDeaths={ArenaSession.PracticeDeaths} wins={ArenaSession.FightsWon} alive={!p.IsDead()} hp={p.GetHealth():0}/{p.GetMaxHealth():0} " +
                   $"healing={heal} pos={p.transform.position} savedCentre={ArenaPlace.SavedCentre(p)} savedHome={ArenaPlace.SavedHome(p)}");
    }

    /// <summary>Straight to the arena without the menu (relog tests).</summary>
    [TestHook("trainer.goArenaNow")]
    private static string GoArenaNow()
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && !x.InArena) ?? throw new InvalidOperationException("no stones trainer");
        return Say($"went={ArenaSession.GoToArena(t)}");
    }

    /// <summary>Hurts the local player (a big number = a practice death in the arena).</summary>
    [TestHook("trainer.hurtMe")]
    private static string HurtMe(float amount = 9999f)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var hit = new HitData { m_point = p.transform.position };
        hit.m_damage.m_blunt = amount;
        p.Damage(hit);
        return Say($"hp now {p.GetHealth():0}");
    }

    /// <summary>The local player hits the arena Trainer (outside a spar: ignored; in a spar: counts, and he yields low).</summary>
    [TestHook("trainer.hitTrainer")]
    private static string HitTrainer(float amount = 50f)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena) ?? throw new InvalidOperationException("no arena trainer");
        var before = t.GetHealth();
        var hit = new HitData { m_point = t.transform.position, m_dir = t.transform.forward * -1f };
        hit.m_damage.m_slash = amount;
        hit.SetAttacker(p);
        t.Damage(hit);
        return Say($"trainer hp {before:0} -> {t.GetHealth():0} sparring={t.SparringWith != 0L}");
    }

    [TestHook("trainer.lastSparHit")]
    private static string LastSparHit() => Say(ArenaTrainer.LastSparHit);

    /// <summary>The environment the game uses now (the arena forces its own).</summary>
    [TestHook("trainer.environment")]
    private static string Environment() =>
        Say($"env={(EnvMan.instance != null ? EnvMan.instance.GetCurrentEnvironment()?.m_name : "-")} forced={ArenaPit.Environment}");

    [TestHook("trainer.trainerState")]
    private static string TrainerState()
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena) ?? throw new InvalidOperationException("no arena trainer");
        return Say($"hp={t.GetHealth():0}/{t.GetMaxHealth():0} sparring={t.SparringWith != 0L} mode={t.GetComponent<TrainerAI>().m_mode} owner={t.GetComponent<ZNetView>().IsOwner()}");
    }

    /// <summary>Remembers the inventory (prefab x stack, equipped) so a later call can check it is unchanged.</summary>
    [TestHook("trainer.invMark")]
    private static string InvMark() { _invMark = InvSig(); return Say("marked " + _invMark); }

    [TestHook("trainer.invSame")]
    private static string InvSame()
    {
        var now = InvSig();
        return Say($"same={now == _invMark} now={now} was={_invMark}");
    }

    private static string InvSig()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        return string.Join(",", p.GetInventory().GetAllItems().OrderBy(i => i.m_gridPos.y * 100 + i.m_gridPos.x)
            .Select(i => $"{(i.m_dropPrefab != null ? i.m_dropPrefab.name : i.m_shared.m_name)}x{i.m_stack}{(i.m_equipped ? "*" : "")}"));
    }

    /// <summary>Rigidbody speed: Unity 6 calls it linearVelocity, the build's older reference stubs velocity.</summary>
    private static float BodySpeed(Rigidbody body) =>
        (HarmonyLib.AccessTools.Property(typeof(Rigidbody), "linearVelocity") ?? HarmonyLib.AccessTools.Property(typeof(Rigidbody), "velocity"))
            ?.GetValue(body) is Vector3 v ? v.magnitude : -1f;

    // ---- settings (Config/) ------------------------------------------------------------------------------------------------
    /// <summary>Sets one of the mod's settings in this game's config (the test world is the server). By key, any section.</summary>
    [TestHook("trainer.config")]
    private static string ConfigSet(string key, string value)
    {
        var entry = Config.TrainerSettings.File.Keys.FirstOrDefault(d => d.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is { } def
            ? Config.TrainerSettings.File[def] : throw new InvalidOperationException($"no setting '{key}'");
        entry.BoxedValue = BepInEx.Configuration.TomlTypeConverter.ConvertToValue(value, entry.SettingType);
        return Say($"{entry.Definition.Key}={entry.BoxedValue} | {Config.TrainerSettings.Describe()}");
    }

    /// <summary>Every setting back to its default, and any server values dropped (tests start and end with this).</summary>
    [TestHook("trainer.configReset")]
    private static string ConfigReset()
    {
        foreach (var def in Config.TrainerSettings.File.Keys.ToList()) { var e = Config.TrainerSettings.File[def]; e.BoxedValue = e.DefaultValue; }
        Config.SettingsSync.ClearServerValues();
        Config.ArenaRules.CreditBlocked = Config.ArenaRules.CreditGiven = Config.ArenaRules.SkillsBlocked = 0;
        ArenaSession.PracticeDeaths = ArenaSession.RealDeaths = ArenaSession.SkillLosses = 0;
        return Say("settings reset | " + Config.TrainerSettings.Describe());
    }

    [TestHook("trainer.configShow")]
    private static string ConfigShow() => Say($"locked={Config.SettingsSync.ServerLocks} | {Config.TrainerSettings.Describe()}");

    /// <summary>What a client does with the server's settings: "Key=value; Key=value" (plus LockConfiguration=lock) applied as received.</summary>
    [TestHook("trainer.asClient")]
    private static string AsClient(string values, string locked = "true")
    {
        var lines = values.Split(';').Select(v => v.Split('=')).Where(kv => kv.Length == 2)
            .Select(kv => (Key: Config.TrainerSettings.All.Keys.FirstOrDefault(k => k.EndsWith("." + kv[0].Trim(), StringComparison.OrdinalIgnoreCase)), Value: kv[1].Trim()))
            .Where(x => x.Key != null).Select(x => x.Key + "\t" + x.Value).ToList();
        lines.Add("1 - Server.LockConfiguration\t" + locked);
        var n = Config.SettingsSync.Apply(string.Join("\n", lines));
        return Say($"applied={n} locked={Config.SettingsSync.ServerLocks} | {Config.TrainerSettings.Describe()}");
    }

    /// <summary>Left the server: its values are dropped.</summary>
    [TestHook("trainer.leaveServer")]
    private static string LeaveServer() { Config.SettingsSync.ClearServerValues(); return Say("server values dropped | " + Config.TrainerSettings.Describe()); }

    /// <summary>What this player may pick: biomes, bosses, gear eras, difficulties, and whether borrowing is offered.</summary>
    [TestHook("trainer.unlocks")]
    private static string Unlocks()
    {
        var p = Player.m_localPlayer;
        return Say($"biomes=[{string.Join(",", ArenaFoes.Open(p).Select(b => b.Name))}] bosses=[{string.Join(",", ArenaFoes.OpenBosses(p).Select(b => b.Prefab))}] " +
                   $"eras=[{string.Join(",", RentalSets.Eras(p))}] difficulties=[{string.Join(",", Config.TrainerSettings.Difficulties().Select(f => f.Name))}] " +
                   $"borrow={Config.TrainerSettings.AllowBorrowedGear.Value}");
    }

    /// <summary>Every monster and boss on the roster the game doesn't have (none expected).</summary>
    [TestHook("trainer.roster")]
    private static string Roster()
    {
        var all = ArenaFoes.Biomes.SelectMany(b => b.Foes.Select(f => f.Prefab).Concat(b.Bosses.Select(x => x.Prefab))).ToList();
        var missing = all.Where(n => ZNetScene.instance.GetPrefab(n) == null).ToList();
        var noTrophy = all.Where(n => RentalSets.Icon(FightSetup.TrophyFor(n)) == null).ToList();
        return Say($"monsters={all.Count} missing=[{string.Join(",", missing)}] noIcon=[{string.Join(",", noTrophy)}]");
    }

    /// <summary>Fights any roster entry (boss or monster) with a count and stars, as the setup screen would.</summary>
    [TestHook("trainer.fight")]
    private static string Fight(string prefab, int count = 1, int stars = 0)
    {
        ArenaSession.FightMonsters(prefab, prefab, count, stars);
        var f = ArenaSession.Foes.FirstOrDefault(c => c != null);
        var drops = f != null && f.GetComponent<CharacterDrop>() is { } d ? d.m_drops.Count : 0;
        return Say($"foes={ArenaSession.Foes.Count} level={(f != null ? f.GetLevel() : 0)} boss={(f != null && f.IsBoss())} " +
                   $"arenaFoe={(f != null && Config.ArenaRules.IsArenaFoe(f))} drops={drops}");
    }

    /// <summary>Kill credit and skill counters since the last configReset.</summary>
    [TestHook("trainer.credit")]
    private static string Credit(string key = "")
    {
        var has = key.Length > 0 && ZoneSystem.instance.GetGlobalKey(key);
        return Say($"blocked={Config.ArenaRules.CreditBlocked} given={Config.ArenaRules.CreditGiven} key={has}");
    }

    /// <summary>Tries to raise a skill (as a hit would) and says whether it went up.</summary>
    [TestHook("trainer.raiseSkill")]
    private static string RaiseSkill(string skill = "Swords")
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var before = Config.ArenaRules.SkillsBlocked;
        p.RaiseSkill((Skills.SkillType)Enum.Parse(typeof(Skills.SkillType), skill, true), 5f);
        return Say($"skillBlocked={Config.ArenaRules.SkillsBlocked > before} inArena={ArenaSession.InArena(p)}");
    }

    /// <summary>Presses E on a Trainer (stones or arena) as the local player: whether his menu opened.</summary>
    [TestHook("trainer.talk")]
    private static string Talk(string where = "stones")
    {
        TrainerMenu.Close();
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena == where.Equals("arena", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"no {where} trainer");
        t.GetComponent<TrainerTalk>().Interact(Player.m_localPlayer, false, false);
        var open = TrainerMenu.IsOpen;
        TrainerMenu.Close();
        return Say($"menuOpen={open}");
    }

    /// <summary>How many Trainers stand at the stones and in the arena.</summary>
    [TestHook("trainer.trainers")]
    private static string Trainers() =>
        Say($"stones={ArenaTrainer.Instances.Count(t => t != null && !t.InArena)} arena={ArenaTrainer.Instances.Count(t => t != null && t.InArena)}");

    /// <summary>The combo timing windows in force (ComboTiming).</summary>
    [TestHook("trainer.comboWindows")]
    private static string ComboWindows()
    {
        var (perfect, good) = Config.TrainerSettings.ComboWindows();
        return Say($"perfect={perfect:0.00} good={good:0.00}");
    }

    /// <summary>A mixed fight, "Boar:2,Neck:1": how many came and of which kinds.</summary>
    [TestHook("trainer.fightLineup")]
    private static string FightLineup(string lineup = "Boar:2,Neck:1", int stars = 0)
    {
        var list = lineup.Split(',').Select(x => x.Split(':')).Select(kv => (kv[0].Trim(), kv[0].Trim(), kv.Length > 1 ? int.Parse(kv[1]) : 1)).ToList();
        ArenaSession.FightLineup(list, stars);
        var kinds = ArenaSession.Foes.Where(c => c != null).GroupBy(c => Utils.GetPrefabName(c.gameObject)).Select(g => $"{g.Key}:{g.Count()}");
        return Say($"foes={ArenaSession.Foes.Count} kinds=[{string.Join(",", kinds.OrderBy(k => k))}] label=[{ArenaSession.LastFightLabel}] " +
                   $"arenaFoes={ArenaSession.Foes.Count(c => c != null && Config.ArenaRules.IsArenaFoe(c))}");
    }

    /// <summary>A foe left behind by a player who has gone (owned by a player id nobody has).</summary>
    [TestHook("trainer.orphanFoe")]
    private static string OrphanFoe(string prefab = "Boar")
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var centre = TrainerSpawner.ArenaCentre ?? throw new InvalidOperationException("no arena");
        var at = ArenaPlace.FoeSpot(centre) + new Vector3(6f, 0f, 0f);
        var go = UnityEngine.Object.Instantiate(ZNetScene.instance.GetPrefab(prefab), at, Quaternion.identity);
        var c = go.GetComponent<Character>();
        Config.ArenaRules.MarkFoe(c);
        c.GetComponent<ZNetView>().GetZDO().Set(ArenaJanitor.FoeOfKey, 987654321L);
        return Say($"orphan={prefab} at={at}");
    }

    /// <summary>Junk on the arena floor: dropped items (and a tombstone stand-in check: tombstones are never swept).</summary>
    [TestHook("trainer.junk")]
    private static string Junk(string prefab = "Wood", int count = 3)
    {
        var centre = TrainerSpawner.ArenaCentre ?? throw new InvalidOperationException("no arena");
        var item = ObjectDB.instance.GetItemPrefab(prefab);
        for (var i = 0; i < count; i++)
            UnityEngine.Object.Instantiate(item, ArenaPlace.FoeSpot(centre) + new Vector3(i - count / 2f, 1f, -3f), Quaternion.identity);
        return Say($"junk={count}x{prefab}");
    }

    /// <summary>Runs the arena cleanup now (force: skip the waits) and counts what is left in the arena.</summary>
    [TestHook("trainer.janitor")]
    private static string Janitor(bool force = true)
    {
        var centre = TrainerSpawner.ArenaCentre ?? throw new InvalidOperationException("no arena");
        ArenaJanitor.Tick(centre, force);
        int chars = 0, items = 0, players = 0, trainers = 0;
        foreach (var c in Character.GetAllCharacters())
        {
            if (!ArenaPlace.IsInside(c.transform.position, centre) || c.transform.position.y < ArenaPlace.InteriorY) continue;
            if (c is Player) players++;
            else if (c.GetComponent<ArenaTrainer>()) trainers++;
            else if (!c.IsDead()) chars++;
        }
        foreach (var d in UnityEngine.Object.FindObjectsByType<ItemDrop>(FindObjectsSortMode.None))
            if (d != null && ArenaPlace.IsInside(d.transform.position, centre) && d.transform.position.y > ArenaPlace.InteriorY) items++;
        return Say($"report=[{ArenaJanitor.LastReport}] monsters={chars} items={items} players={players} trainers={trainers} " +
                   $"swept={ArenaJanitor.Swept} orphansSwept={ArenaJanitor.OrphansSwept}");
    }

    /// <summary>Trainer tokens: set them (set >= 0) and say how many.</summary>
    [TestHook("trainer.tokens")]
    private static string Tokens(int set = -1)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        if (set >= 0) TrainerShop.SetTokens(p, set);
        return Say($"tokens={TrainerShop.Tokens(p)} enabled={TrainerShop.Enabled}");
    }

    /// <summary>Opens the shop (open=true) and lists what it sells this player.</summary>
    [TestHook("trainer.shop")]
    private static string Shop(bool open = true, bool close = false)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        if (close) TrainerShop.Close();
        else if (open) TrainerShop.Open(p, ArenaTrainer.Instances.FirstOrDefault(t => t != null));
        var all = TrainerShop.Wares.Select(w => w.Prefab);
        var listed = TrainerShop.Listed(p).Select(w => w.Prefab).ToList();
        return Say($"open={TrainerShop.IsOpen} listed=[{string.Join(",", listed)}] missing=[{string.Join(",", all.Where(x => !listed.Contains(x)))}]");
    }

    /// <summary>Buys a ware: why not, or bought; tokens after and how many of the item you carry.</summary>
    [TestHook("trainer.buy")]
    private static string Buy(string prefab = "HelmetYule")
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var w = TrainerShop.Wares.First(x => x.Prefab == prefab);
        var why = TrainerShop.Buy(p, w);
        var have = p.GetInventory().GetAllItems().Where(i => i.m_dropPrefab != null && i.m_dropPrefab.name == prefab).Sum(i => i.m_stack);
        return Say($"result=[{why ?? "bought"}] tokens={TrainerShop.Tokens(p)} have={have}");
    }

    /// <summary>Takes a bought item back out of the pack (tests put the character back).</summary>
    [TestHook("trainer.dropItem")]
    private static string DropItem(string prefab = "HelmetYule")
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        foreach (var i in p.GetInventory().GetAllItems().Where(i => i.m_dropPrefab != null && i.m_dropPrefab.name == prefab).ToList())
        { if (p.IsItemEquiped(i)) p.UnequipItem(i, false); p.GetInventory().RemoveItem(i); }
        return Say("removed");
    }

    /// <summary>Missions: which of the visible ones are done (prefix filters), and forgets them (forget=true).</summary>
    [TestHook("trainer.missions")]
    private static string MissionsState(string prefix = "tier_", bool forget = false)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        if (forget) p.m_customData["DCT_Missions"] = string.Join(",", Missions.Done(p).Where(x => !x.StartsWith(prefix)));
        var visible = Missions.Visible(p);
        var done = Missions.Done(p).Where(x => x.StartsWith(prefix)).OrderBy(x => x);
        return Say($"visible={visible.Count} tiers=[{string.Join(",", visible.Select(m => m.Biome).Where(b => b.Length > 0).Distinct())}] done=[{string.Join(",", done)}]");
    }

    /// <summary>Completes a mission (as earning it would): whether it counted.</summary>
    [TestHook("trainer.completeMission")]
    private static string CompleteMission(string id = "first_win")
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        Missions.Complete(p, id);
        return Say($"done={Missions.IsDone(p, id)}");
    }

    /// <summary>Forgets a mission (tests put the character back).</summary>
    [TestHook("trainer.forgetMission")]
    private static string ForgetMission(string id = "first_win")
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        var left = Missions.Done(p).Where(x => x != id).ToList();
        p.m_customData["DCT_Missions"] = string.Join(",", left);
        return Say($"done={Missions.IsDone(p, id)}");
    }

    [TestHook("trainer.clearCalls")]
    private static string ClearCalls() { DrakesCombatTrainer.Libs.UI.DrakeJudgment.Clear(); return Say("cleared"); }

    /// <summary>A skill's level; with set >= 0 it is set first (and No skill drain removed, so a death can cost skill).</summary>
    [TestHook("trainer.skill")]
    private static string Skill(string skill = "Swords", float set = -1f)
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        if (set >= 0f)
        {
            p.GetSkills().CheatResetSkill(skill);
            if (set > 0f) p.GetSkills().CheatRaiseSkill(skill, set, false);
            HarmonyLib.AccessTools.Method(typeof(Player), "ClearHardDeath")?.Invoke(p, null);   // No skill drain over
        }
        var type = (Skills.SkillType)Enum.Parse(typeof(Skills.SkillType), skill, true);
        return Say($"level={p.GetSkills().GetSkillLevel(type):0.0}");
    }

    /// <summary>Where you are after a death, and the death counters.</summary>
    [TestHook("trainer.afterDeath")]
    private static string AfterDeath()
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        return Say($"inArena={ArenaSession.InArena(p)} realDeaths={ArenaSession.RealDeaths} skillLosses={ArenaSession.SkillLosses} " +
                   $"practiceDeaths={ArenaSession.PracticeDeaths} health={p.GetHealth() / p.GetMaxHealth():0.00} rental={RentalLayer.Active} " +
                   $"softDeath={p.GetSEMan().HaveStatusEffect("SoftDeath".GetStableHashCode())}");
    }

    [TestHook("trainer.pvp")]
    private static string Pvp(string set = "")
    {
        var p = Player.m_localPlayer ?? throw new InvalidOperationException("no player");
        if (set.Length > 0) p.SetPVP(bool.Parse(set));
        return Say($"pvp={p.IsPVPEnabled()} inArena={ArenaSession.InArena(p)}");
    }

    // ---- countdown, spar limits, guard rolls ----------------------------------------------------------------------------
    /// <summary>Starts the fight set up on the setup screen as its FIGHT! button does (with the countdown).</summary>
    [TestHook("trainer.startSetup")]
    private static string StartSetup()
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena) ?? throw new InvalidOperationException("no arena trainer");
        FightSetup.Normalise(Player.m_localPlayer);
        FightSetup.Start(FightSetup.Current, t);
        return Say($"countingDown={ArenaSession.CountingDown} foes={ArenaSession.Foes.Count} fight={ArenaSession.FightRunning}");
    }

    [TestHook("trainer.fightState")]
    private static string FightState() =>
        Say($"countingDown={ArenaSession.CountingDown} foes={ArenaSession.Foes.Count} fight={ArenaSession.FightRunning} sparring={ArenaSession.SparringTrainer != null}");

    /// <summary>The menu the Trainer showed last (its buttons).</summary>
    [TestHook("trainer.menuLabels")]
    private static string MenuLabels() => Say($"open={TrainerMenu.IsOpen} labels=[{string.Join("|", TrainerMenu.LastLabels)}]");

    /// <summary>Makes the arena Trainer's spar look <paramref name="minutes"/> old (MaxSparMinutes).</summary>
    [TestHook("trainer.ageSpar")]
    private static string AgeSpar(float minutes)
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena) ?? throw new InvalidOperationException("no arena trainer");
        t.BackdateSpar(minutes);
        return Say($"aged {minutes} min");
    }

    /// <summary>A spar left on the Trainer's ZDO by a session that's gone (what a relog mid-fight leaves).</summary>
    [TestHook("trainer.leftoverSpar")]
    private static string LeftoverSpar()
    {
        var t = ArenaTrainer.Instances.FirstOrDefault(x => x != null && x.InArena) ?? throw new InvalidOperationException("no arena trainer");
        ArenaSession.StopFight();
        t.SetSparring(Player.m_localPlayer);                    // marked, but no session of ours holds it
        return Say($"sparring={t.SparringWith != 0L} ours={ArenaSession.SparringTrainer == t}");
    }

    /// <summary>Guard up, then a roll (block + jump) at made-up times, in an armed combo: how the step was read.</summary>
    [TestHook("trainer.guardRoll")]
    private static string GuardRoll(string combo = "roll_in", float lead = 0.15f)
    {
        var c = Combos.BuiltIns.First(x => x.Id == combo);
        ComboJudge.Arm(c);
        var t = Time.time;
        ComboJudge.SimulateGuardRoll(t, t + lead);
        var steps = ComboJudge.CurrentSteps;
        var r = $"steps={steps.Count} moves=[{string.Join(",", steps.Select(x => $"{x.Did}:{x.Call}"))}] guardRolls={ComboJudge.GuardRolls}";
        ComboJudge.Stop();
        return Say(r);
    }
}
