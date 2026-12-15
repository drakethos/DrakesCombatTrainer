# DrakesCombatTrainer: design (draft, spike stage)

A player-facing gameplay mod. You place a **training post** and fight a **Training Bjorn** (a sparring partner that
looks like a player) or **training monsters**. A **coach** watches your timing and tells you, with numbers, how to
fight better. It runs in a normal world and in multiplayer. There are no TestLab world wipes, and nobody really dies.

Status: spike only (`Spike/`). Nothing is released and no version changes. The spike results are in
[SPIKE-RESULTS.md](SPIKE-RESULTS.md).

## 1. The opponent: Training Bjorn, a "fake player"

**Recommendation: a creature with the Player's body** (the user's "fake player"). Clone the Player prefab inactive and
swap `Player` for our own **`TrainingBjorn : Humanoid`**. Add our own **`TrainerAI : BaseAI`** (no MonsterAI) and
register the clone as a creature prefab. The evidence is in [SPIKE-RESULTS.md](SPIKE-RESULTS.md#a-the-opponent-a-fake-player-creature).
The Player-prefab "lane player" TestLab uses is ruled out:
- `Player.FixedUpdate` destroys any owned Player that isn't the local one;
- the Player prefab's ZNetView isn't persistent.
So a lane player can't survive an owner change or a save.

What the fake player has to rebuild, because Player has it and Humanoid doesn't:

| | how | spike |
|---|---|---|
| stamina | overrides of `UseStamina` / `HaveStamina` / `GetMaxStamina`, plus regen. Vanilla numbers from the Forge map | works |
| dodge roll + i-frames | `Dodge()` copies `Player.UpdateDodge` (the `"dodge"` trigger gives root motion). `CharacterAnimEvent.DodgeMortal` is forwarded by a postfix; `InDodge` / `IsDodgeInvincible` are overridden; the ZDO `dodgeinv` key is set for other clients | rolls 3.9 m, invulnerable 0.43 s |
| guard from code | `SetBlocking()` sets `m_blocking`; Humanoid's own `UpdateBlock` / `BlockAttack` do the timer, the parry and the ZDO sync | parried your swings 3 of 3 |
| weapon in hand | TrainerAI equips the best weapon from its bag (MonsterAI did this; a BaseAI doesn't) | works |
| look | `VisEquipment` model and colours persist in its ZDO keys. Hair and beard are kept in our own ZDO keys, because Humanoid re-applies them from fields on load | works across a relog |
| run/walk speeds | Character fields copied from Player | works |

- **Brain**: `TrainerAI` runs only on the owner and calls Humanoid directly (`MoveTowards`, `SetLookDir`, `StartAttack`,
  `SetBlocking`, `Dodge`). Phase 1 moves CombatBot's fighter logic in (profiles twig, trained, fighter, veteran, rogue).
- **Built with Asset Forge** (user direction, done): the prefab is the Forge recipe `ForgePack/items/training_bjorn.json`
  (`kind: creature`, `base: Player`, `components.replace` Player → TrainingBjorn, removals, additions, fields), built by
  Forge Runtime. The trainer ships the pack beside its DLL and only declares a dependency on Forge Runtime. See
  [forge-map/README.md](forge-map/README.md).
- **Targets**: lock it to its trainee (the `CombatLanes` FindEnemy/SetTarget idea, keyed on a session tag). Other
  players can't damage it unless they join the bout.
- **No death**: at 10% health it yields and the bout ends; it never drops loot.

## 2. Training monsters

These are vanilla creatures (any prefab, 0–2 stars) spawned by the training post for one bout:
- each is tagged in its ZDO (`dct_session` = session id, `dct_trainee` = player id);
- they are locked onto the trainee (same targeting patch);
- no drops (CharacterDrop cleared on the instance), and no skill gain for the trainee from the fight is optional (config);
- they yield like the Bjorn (no death animation farm);
- they are removed when the bout ends, when the trainee leaves, or **on load** (any ZDO with a `dct_session` that is not live
  is destroyed by its owner). They are never part of the world's real ecology.

## 3. The trainee: no real death

While a bout runs, the trainee's own client (a player always owns their own character) clamps damage in a
`Character.RPC_Damage` postfix:
- a hit that would kill leaves 1 HP and ends the bout as **"you would have died"**;
- the coach shows the killing blow;
- no tombstone, no skill loss, no "no skill drain" buff.

Food and stamina use stay real; they are part of the lesson. Optional: **"restore after bout"** refills health and stamina.

## 4. Slow clock

`CombatClock` holds `Time.timeScale` (Valheim resets it every frame). `timeScale` is **per client**, so:
- **Single player**, or nobody else within 100 m and all bout creatures owned by the trainee: slow motion is allowed
  (0.5x and 0.75x).
- **Otherwise it's off**, and the coach uses telegraph cues instead (an on-screen "NOW" for the parry window, scaled to
  the attack's measured hit delay).
- The server can forbid it (`AllowSlowMotion`, synced config).

## 5. Drills

| Drill | Opponent behaviour | Scored on |
|---|---|---|
| **Parry** | single telegraphed attacks at a steady rhythm, then random rhythm, then mixed attacks | guard raised under 0.25 s before the hit (`m_blockTimer` at `BlockAttack`); early, late, missed |
| **Dodge** | unblockable or heavy attacks (Troll log swing and slam, Bjorn's two-hand slam) | roll start relative to the hit; hit while invulnerable, rolled too early, too late, no roll |
| **Punish** | foe staggers after your parry or stagger build-up | first hit delay after the stagger starts; hits landed inside the window |
| **Stamina** | sustained pressure | blocks made under 30% stamina; guard breaks (staggered right after a block) |
| **Spar** | Training Bjorn, profile twig → veteran | everything above, plus damage traded |

Each drill has three levels: cue shown, cue faded, no cue. A drill is passed at 8 of 10.

## 6. The coach

Source of truth is the per-attack record the spike probe produces (`Spike/TimingProbe.cs`). All of it runs on the
trainee's client:

- **foe attack start**: `Humanoid.InAttack()`, which reads the animator, so it works for creatures owned by another client.
  - The attack name comes from `m_currentAttack.m_attackAnimation` when we own the foe.
  - When another client owns it, it comes from the animator state hash, mapped through `CombatGameData`'s
    attack→animation table.
- **guard**: `Humanoid.m_blockTimer` read in a `BlockAttack` prefix. It is exactly what the game uses for the parry
  (< 0.25 s and the shield's timed-block bonus > 1).
- **the hit**: `Character.RPC_Damage` on the trainee (health before/after, `IsDodgeInvincible()` = rolled through).
- **rolls**: `Player.InDodge()` edges.
- **staggers**: `IsStaggering()` edges, for the trainee (guard broken) and for foes (punish window).
- **stamina**: read at block time.

**Rules** turn these records into at most 3 messages per bout. Each names the attack, the measured number and what to do,
and the worst habit comes first. The rule list and the thresholds are in [SPIKE-RESULTS.md](SPIKE-RESULTS.md#coach-messages).

Rules are data (a JSON rule table: condition over aggregated per-attack stats, plus a message template). Players and
server owners can tune or translate them.

## 7. Multiplayer and saving

- **Bout ownership**: the trainee's client owns the bout. It claims ownership of the Training Bjorn and spawns the
  training monsters itself, so the bot, the clock and the probe are all local.
  - If the trainee disconnects, the bout ends. The new owner sees a ZDO with a dead session: the Bjorn goes back to its
    post and training monsters are deleted.
- **Others**: can watch. They can't hit bout creatures, and bout creatures can't hit them (the SetTarget lock and
  a damage filter on the `dct_session` tag).
- **Saved**: the training post (a piece), the Training Bjorn (it stands at its post, with its profile and looks in the ZDO)
  and the trainee's drill progress (in `Player.m_customData`, so it follows the character to other worlds and servers).
- **Not saved**: bouts, training monsters, slow motion.
- **Dedicated server**: nothing runs on the server except normal ZDO routing. Config sync (AllowSlowMotion, who may place
  posts, max monsters per bout) goes through DrakeModsLibs `DrakeConfigSync`.

## 8. Reuse from DrakesTestLab

| Take | From | How |
|---|---|---|
| bot fighter logic and profiles | `Combat/CombatBot.cs` (BotProfile, FighterStep, NoteHit learning) | split decision from body: `IFighterBody` with a Player body (SetControls) for TestLab and a Humanoid body for the Bjorn |
| hit, block and parry hooks | `Combat/CombatRecorder.cs` | the probe already re-implements the subset the coach needs; merge later (see Libs) |
| targeting lock | `CombatLanes` FindEnemy / SetTarget patches | copy, keyed on the `dct_session` tag instead of lane lists |
| slow clock | `Combat/CombatClock.cs` | as is |
| attack names and timings | `CombatGameData` / `gamedata.json` (attack animation per creature) | readable attack names for coach text ("Troll ground slam" for `Troll/attack`) |
| looks | `CombatLanes.Spawn` (model, hair hash vs name, colours) | done in `TrainingBjorn.SetLook` |
| prefab mapping | Asset Forge (offline reader + Runtime recipe build) | see forge-map/README.md |

Not taken: the arena, runner, lanes, difficulty database, scenario files and world reset. Those are lab tools.

## 9. What goes in DrakeModsLibs

Per the workshop rules (shared or shareable things go in Libs; no bloat for single-mod installs):

- **Use what Libs already has**: the UI Toolkit window and controls (trainer menu, coach panel, drill picker, all
  layout-driven) and `DrakeConfigSync`.
- **Candidate for Libs: a combat timing feed** (`CombatFeed`: attack started, guard state at hit, hit landed,
  roll, stagger, as events).
  - TestLab's recorder and the trainer's coach both need it, and other mods (difficulty, achievements) could subscribe.
  - It must be dormant: its Harmony patches are applied on the first `Subscribe` and removed on the last unsubscribe,
    and a single-mod install that never trains pays nothing.
  - Move it once TestLab adopts it (two consumers). Until then it lives in the trainer, shaped as if it were in Libs.
- **Not Libs: the bot brain.** It is large and only combat mods want it. Libs download size counts as bloat for every
  RenameIt/LockSmith user. Share it as **source** (`DrakesWorkshop/Shared/Combat/*.cs` compiled into TestLab and the
  trainer) instead. **Open question for the user:** shared source folder vs a small `DrakesCombatCore` package.

## 10. Phases

0. **Spike** (this): fake player vs lane player, the timing probe, the Forge map of Player. Done; see the results.
1. **Single-player MVP**:
   - training post piece and Training Bjorn (option A, CombatBot fighter brain on a Humanoid body);
   - parry and dodge drills against the Bjorn and one training monster;
   - no-death clamp, after-bout coach report (the rules in SPIKE-RESULTS), slow motion.
2. **All drills and coach depth**:
   - punish and stamina drills;
   - per-attack learning from `gamedata.json` (which attacks are unblockable);
   - live cues, drill progress saved on the character.
3. **Multiplayer**:
   - bout ownership and hand-off, spectators, damage filter, server config;
   - TestLab virtual peers (`peerJoin`) and a dedicated-server pass;
   - animator-hash attack names for foes owned by another client.
4. **Release prep**: localization, icon, Hexium beta (`vX.Y.Z-beta.N`), pre-release gate. Only on the user's go.
