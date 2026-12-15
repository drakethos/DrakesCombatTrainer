# Combat Trainer spike: results (2026-11-25, Forge passes 2026-12-07)

All runs went through `scripts/valheim_queue.py` in the clean Gale profile **drakeCombat**. After each run the mod was
removed from that profile again.

| pass | what | result |
|---|---|---|
| 1 | combat: fighter and trained bots × Greydwarf Brute and Troll, 10 fights; suite O-01 (first prefab version, MonsterAI) | 10 fights logged; O-01 26/27 checks (the miss: MonsterAI did not engage a god-mode player within 14 s) |
| 2 | combat: rogue bot (rolls a lot) × Brute and Troll, fighter × Troll; roll hook and projectile linking added | 7 fights logged; every roll the game started was seen |
| 3 | suite O-01 and O-02: the **fake player** (`TrainingBjorn : Humanoid`, `TrainerAI : BaseAI`) | both tests marked failed. The causes are known; most are test or spike bugs (details in (a)): no sword equipped, the Idle AI lowered the test's guard, the invulnerability check came too late, and `peerOwn` didn't move ownership |
| 4–6 | the Bjorn **built by Forge Runtime** from `ForgePack/items/training_bjorn.json` (`kind: creature`, `components.replace`); test fixes | found and fixed: a Forge type-lookup bug (mod types got lost), a false Forge warning, the i-frame test hit not marked `m_dodgeable`, the Bjorn not moved back into reach |
| **7** | **suite O-01 + O-02, Forge-built Bjorn** | **2/2 passed**, no Forge build problems, no exceptions |

Raw data: [spike-data/](spike-data/) (the probe's JSONL, plus per-attack tables made with `tools/analyze_timings.py`).

## (a) The opponent: a "fake player" creature

**Recommendation: the fake player, built by Asset Forge.** Forge Runtime clones the Player prefab and replaces `Player`
with our own `TrainingBjorn : Humanoid`. It adds our own `TrainerAI : BaseAI` and registers the clone as a creature
prefab, all from the recipe `ForgePack/items/training_bjorn.json` (see [forge-map/README.md](forge-map/README.md)).
The lane player (option B) is ruled out by the game's code:
- `Player.FixedUpdate` destroys every owned Player that is not `m_localPlayer` ("Destroying old local player").
- So a lane player dies as soon as another client takes ownership, or as soon as it is loaded from a save.
- The Player prefab's ZNetView is also not persistent (`playerPrefabPersistent=False`, type `Prioritized`, read in game).

What Player gives that Humanoid lacks, and what the spike did about it:

| need | how the fake player gets it | status |
|---|---|---|
| body, rig, animations, gear on the body | the cloned Player prefab keeps the animator, ZSyncAnimation, VisEquipment, colliders and FootStep. Removed: Player, PlayerController, Talker, Skills | ✅ pass 7: **built by Forge** (`Player` replaced by `TrainingBjorn`, PlayerController/Talker/Skills removed, TrainerAI and CharacterDrop added); swings `swing_longsword` with the sword in hand |
| networked object | normal creature path: ZNetView + ZSyncTransform + ZSyncAnimation, prefab registered in `ZNetScene.Awake` on every client | ✅ ZDO valid, our prefab hash, owner = spawner. Forge registers it through Jotunn's `AddPrefab` |
| saved with the world | `m_persistent = true`. Gear is re-given by `Humanoid.Start` (`m_defaultItems`) on every load | ✅ pass 7: still there after a relog, gear back. `m_defaultItems` is set **by name** in the recipe |
| **guard (block / parry)** | Humanoid already has `UpdateBlock` / `BlockAttack` (`m_blockTimer`, timed-block bonus, ZDO `isBlocking`). We set `m_blocking` (what `Player.SetControls` sets) through `SetBlocking()` | ✅ pass 7: `IsBlocking`, the timer runs, `zdoBlocking=True` (what other clients read) |
| **stamina** | Character's stamina hooks are no-ops for creatures. `TrainingBjorn` overrides `UseStamina` / `HaveStamina` / `GetMaxStamina` and adds regen. Vanilla numbers (base 50, regen 6/s after 1 s, roll 15) are set in the recipe, from the [Forge map](forge-map/Player-fields.txt) | ✅ pass 7: a roll costs 15 (50→35) and stamina is back to full within 3.5 s. Parries cost 0, as in vanilla (*perfect block stamina drain* is 0 on the Player prefab) |
| **dodge roll + invulnerability** | Player-only. `TrainingBjorn.Dodge()` repeats `Player.UpdateDodge`: same checks, `"dodge"` animator trigger, 15 stamina, invulnerable until the roll animation's `DodgeMortal` event. That event only talks to Player, so a Harmony postfix forwards it (0.6 s fallback). `InDodge` / `IsDodgeInvincible` are overridden; the ZDO `dodgeinv` key is written for other clients | ✅ pass 7: the roll **moved 3.9 m**, was in dodge for 0.92 s and **invulnerable for 0.44 s**, closed by the forwarded `DodgeMortal` event. A real hit **0.2 s into the roll did nothing (300→300)**; one at 0.75 s landed (300→260). The game only skips damage for hits marked `m_dodgeable` (weapon swings are; the first test hit wasn't) |
| run / walk speeds | Character fields copied from the Player component (`m_walkSpeed`, `m_runSpeed`, ...) | ✅ (it walks and runs to its target) |
| AI driven by our code | `TrainerAI : BaseAI` runs only on the owner (`base.UpdateAI`) and calls `MoveTowards`, `SetLookDir`, `StartAttack`, `SetBlocking` and `Dodge` directly. The spike brain reads the trainee's swing, learns its hit delay, and parries or rolls | ✅ pass 7: **parried your sword 3 times out of 3** (`m_blockTimer` 0.06–0.10 s; a parried hit still cost it about 4 health, probably because creatures have no Blocking skill); in dodge mode it rolled 3 times against 3 swings; sparring: 5 hits with the **bronze sword**, 0.44 s after the swing started. TrainerAI equips the weapon itself, because a BaseAI doesn't (MonsterAI did) |
| look (model, hair, beard, colours) | `VisEquipment` model index and colours live in its ZDO keys and survive a save as they are. Hair and beard are **re-applied by `Humanoid.SetupVisEquipment` from `m_hairItem` / `m_beardItem` on every load**, so the Bjorn keeps them in its own ZDO keys (`dct_hair`, `dct_beard`) and sets the fields in `Awake` | ✅ pass 7: model, hair, beard and colours are written to the ZDO and drawn, and they come back **after a relog**. The drawn hair hash isn't `Hair5`, probably the bronze helmet's hair variant (not checked) |
| hit by the player (PvP-style swing) | ordinary creature damage path (`RPC_Damage` to the owner) | ✅ pass 7: your sword swing (TestLab `attack`) took 300 → 263 |
| hit by and visible to a second client | TestLab virtual peer: her `RPC_Damage`, and her taking ownership (`peerOwn`). Our copy then renders as a remote object from the ZDO | ✅ pass 7: the second client's hit landed (300 → 281). **Ownership went to her and stayed** (her peer uid, 1.5 s later still hers). Our copy then ran as a non-owner: not destroyed (a Player would be), the AI stopped, the look drawn from the ZDO. The earlier misses were a test bug: `peerOwn` without `"peer"` hands the object to yourself |
| death | Humanoid `OnDeath` with the Player prefab's death effects | ✅ pass 7: killed through `Damage`: it died and was removed, with no errors or exceptions |

Caveats:
- **Virtual peer ≠ second game.** TestLab's peer shares this game's objects, so "visible to a second client" is proven only
  as far as the remote code path goes: a non-owner `VisEquipment` and `IsBlocking` read the ZDO. A real two-PC (or
  dedicated-server) check stays on the Phase 3 list.
- **Pre-release gate will flag it.** The fake player overrides protected members (`Awake`, `BlockAttack`) and
  reads protected fields (`m_nview`, `m_zanim`, `m_animator`, `m_body`, `m_blocking`, `m_hairItem`, `m_beardItem`).
  - That is legal from a subclass, and the game runs it, but `Verify-ValheimApiRefs` reports all 11 as "NOT PUBLIC"
    because it doesn't know about inheritance.
  - `m_blockTimer` is truly **private** and is read by reflection.
  - Before any release, either teach the checker about family access from a subclass (a workshop tool change), or move
    those reads to AccessTools.
- **Precedent** (from memory, not checked for this report):
  - Several Valheim mods ship human NPCs built this way, a cloned Player body as a Humanoid with its own AI (for
    example the NPC packs that come with the big monster-overhaul mods).
  - Vanilla itself has humanoid creatures with player-style gear and blocking logic (Dvergr), but on their own rig.

## (b) Can the coach read the player's timing? Yes

`Spike/TimingProbe.cs`. Its patches are applied only when armed. Every read below runs on the trainee's own client,
which owns the player character in multiplayer too:

| read | source | check |
|---|---|---|
| foe swing starts, attack name | `Humanoid.InAttack()` (animator tag, so it also works for foes owned by another client) + `m_currentAttack.m_attackAnimation` (owner only) | hit delays are tight per attack (spread ≤ 0.06 s, below) |
| guard time at the hit | `Humanoid.m_blockTimer` read in a `BlockAttack` prefix: the value the game itself uses for the parry | parry counts match TestLab's recorder run for run (1/1/0 Brute, 2/2/… Troll) |
| hit landed, damage | `Character.RPC_Damage` prefix/postfix on the trainee | block counts match TestLab's recorder (3/3 Brute; Troll 12 vs 13) |
| rolls | **`Player.Dodge` postfix**: 29/29 rolls the bot tried were seen. Polling `InDodge()` caught only **10 of 29**: the animator often had not entered the dodge state on the polled frame. Use the hook, not polling | ✅ pass 2 |
| roll invulnerability at the hit | `IsDodgeInvincible()` in the `RPC_Damage` prefix (the game's own check comes first there) | no hit landed inside i-frames in these fights; the game skips damage for those. A roll that avoids a hit shows as "no hit" plus a roll |
| staggers | `IsStaggering()` edges, trainee (after a block = guard broken) and foe (punish window), plus the trainee's hits inside the window | 16 foe staggers, all from parries |
| stamina at the block | `GetStamina()` in the `BlockAttack` postfix | ✅ |
| projectiles | the Troll's rock lands after its swing record closes. Swings with no hit are held 5 s and linked to a late hit from the same attacker | pass 2: `throw` linked, hit 1.16 s after the swing starts |

Measured per attack (both passes; the full tables are in [spike-data](spike-data/)):

| foe / attack | swings | hit after swing start | unguarded / blocked / parried damage | notes |
|---|---|---|---|---|
| Greydwarf Brute / `attack` | 24 | **0.65–0.68 s** | 6–7 / 0 / 0 | parries had the guard up 0.04–0.20 s |
| Troll / `punch` | 52 | **1.11–1.15 s** | 15–29 (avg 25) / 5–10 / 1–2 | 10 parries; 12 of 13 plain blocks had the guard up 0.28–0.90 s (too early) |
| Troll / `swing_logh` (side log) | 11 | **1.25–1.28 s** | 18–28 / – / 1 | hit from 7.6 m |
| Troll / `swing_logv` (overhead log) | 10 | **1.46–1.52 s** | 3–39 / 13 / 2–3 | blocked once at 97/118 stamina, guard broken anyway; hit from 8.2 m |
| Troll / `throw` (rock) | 2 | 1.16 s | 18–19 | linked after the fix |
| Troll / `attack` (ground slam) | 7 | never landed | – | all out of reach |
| Troll / unattributed | 10 | – | ~21 (raw 130) | credited to the Troll but matching none of its attacks (probably felled debris). The coach must say "unattributed" and not blame the guard |

Roll timing:
- **Troll punch**: rolls that cleared it started 0.90–1.12 s into the wind-up. The one starting at 1.12 s (0.01 s before
  the hit) was hit.
- **Troll side log**: a roll 0.76 s early was hit; one at 1.14 s cleared.
- **Brute**: clear rolls and hit rolls started at the same time (0.48–0.56 s). Timing alone doesn't explain Brute
  rolls, so the probe should add the **roll direction** relative to the swing (next step).

Punish windows:
- a parry staggers the Brute for 2.04–2.06 s and the Troll for 2.92–2.98 s;
- three Troll windows lasted 5.66–5.68 s with 5 hits each (cause not confirmed; probably a second stagger chained);
- first player hit in the window: 0.54–0.80 s → 3 hits; 1.24–1.88 s → 2 hits.

<a id="coach-messages"></a>
## Coach messages the data supports

Each message comes from one rule over the per-attack records; the numbers are from these runs:

1. **Guard too early.** "You raised your shield 0.54–0.90 s before the Troll's punch landed (9 of 23 blocks). A parry
   needs under 0.25 s. The punch lands 1.13 s after the wind-up starts; raise it at about 0.9 s."
   *Rule:* blocked, not parried, `blockTimer` ≥ 0.25, three or more times per attack type.
2. **Parry pays.** "Your parries against the Troll's punch cost you 1–2 health; plain blocks cost 5–10; unguarded
   punches cost 25 on average." *Rule:* damage by outcome per attack, once you have one parry and three or more
   blocks or hits.
3. **Not defending at all.** "The Troll's punch hit you 18 times with no block or roll, 25 health on average. It always lands
   1.11–1.15 s after the wind-up: time enough to block." *Rule:* unguarded hits ≥ 3 per attack, with a hit-delay spread
   under 0.1 s.
4. **Block the wrong attack.** "The Troll's overhead log swing broke your guard at 97 of 118 stamina. It isn't your
   stamina: a buckler can't hold that hit. Parry it (it lands at 1.5 s, later than the punch) or roll."
   *Rule:* guard broken while stamina > 50%, by attack.
5. **Punish faster.** "Your parry left the Troll staggered for 3.0 s. Your first hit came 1.5 s in, so you landed 2 hits.
   When you went in within 0.8 s you landed 3 (154–163 damage)." *Rule:* foe stagger, first hit after > 1.0 s.
6. **Roll timing (late).** "You rolled 0.01 s before the Troll's punch landed and were hit. Your clean rolls started
   0.9–1.1 s into the wind-up." *Rule:* hit while a roll started < 0.05 s before the hit.
7. **Roll timing (early).** "You rolled 0.76 s before the Troll's side log swing landed; the roll was over before the
   hit. Wait until about 1.1 s." *Rule:* hit with no invulnerability, roll started > 0.5 s before the hit.
8. **Distance is not safety.** "The Troll's log swings hit you from 7.6 m and 8.2 m. Stepping back to 6 m isn't out of
   reach (log reach 9–10 m)." *Rule:* hit at distance > 6 m, with the reach from `gamedata.json`.
9. **Different foe, different clock.** "The Brute's swing lands 0.66 s after it starts, almost twice as fast as the
   Troll's punch (1.13 s). Your Troll timing will be late here." *Rule:* foe changed and the median hit delay differs
   by > 0.3 s.

Not yet supported, so not in the list:
- "Roll sideways, not back" needs the roll direction (Brute data).
- "Don't block with low stamina": no low-stamina guard break happened. The lowest blocks were at 20–29 of 118 stamina
  and held.

## Next steps (Phase 1 inputs)

- Probe: record the roll direction; get attack names from the animator state hash when another client owns the foe.
- Fake player: move CombatBot's fighter logic into `TrainerAI` (profiles twig → veteran), add the yield-instead-of-die
  rule, and lock targets to the trainee.
- Tooling: teach `verify_valheim_api_refs.py` that protected members used from a subclass are fine, or use AccessTools
  in the mod.
