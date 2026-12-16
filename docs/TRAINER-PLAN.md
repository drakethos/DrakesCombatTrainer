# Combat Trainer: plan for the full mod (draft, 2026-12-08)

## What we're building

A trainer NPC stands at the spawn stones. Press **E** to talk and a menu opens:
- **Tips**: coach advice from your recorded fights.
- **My progress**: drills passed and what's unlocked.
- **Take me to the arena**.
- later, a few small activities at the stones, such as a quick spar.

The **arena** is a new "dungeon": a colosseum-style pit high above spawn, like vanilla dungeon interiors (y ≈ 5000).
In the arena the trainer is there again, and you can ask for:
- a fight: him, a Bjorn fighter, or any number of monsters you have unlocked by global key, with stars;
- **rental gear and food**: the best tier you've unlocked, in the weapon type you ask for;
- gauntlets with prizes (later);
- the way home.

**Your skills grow and stay.** Death in the arena isn't real:
1. You drop to 0 and a short sequence plays.
2. The trainer laughs: *"Let me patch you up."*
3. You're healed, as a healing potion would.
4. He asks: *try again, something else, or go home?*

There's no tombstone, no skill loss and no trip to the bed.

**The three rules that matter most** (from the user):
1. A disconnect or crash never loses your gear.
2. Nobody can loot your stuff at the stones.
3. Rental gear can't be stolen or carried out of the arena.

## The trainer NPC

- **Body**:
  - a Forge `creature` recipe, `ForgePack/items/arena_trainer.json`, based on `Player` like the Training Bjorn;
  - `components.replace` Player → `ArenaTrainer : Humanoid` (a sibling of `TrainingBjorn`, sharing the look code);
  - red hair and beard (`Beard*` + red `hairColor`);
  - **short and stout**: the visual root scaled to about (1.12, 0.86, 1.12) in `Awake`. Forge's `look.scale` is uniform only, so this one is code;
  - gear: `ArmorPaddedCuirass`, `ArmorPaddedGreaves`, no helmet, and the two-handed sword `THSwordKrom`, all through `m_defaultItems` by name.
- **"!" over his head**: a small camera-facing marker. The pattern is `DrakesServerTeams/Visuals/TeamGrave.cs`. It's a UI
  control, so it goes in **DrakeModsLibs** as a world marker (a README line per the Libs rules); it stays dormant until a
  mod asks for one.
- **E to talk**: the trainer implements `Hoverable` + `Interactable`. That works against the publicized refs, as
  `BoardVikingsCards/Giant/GiantCard.cs` does. Hover text uses the vanilla `[$KEY_Use]` format
  (`DrakesItemShop/Vending/VendingBehaviour.cs`).
- **Menu**: DrakeModsLibs UI. `DrakeWoodActionMenu.Open(title, subtitle, actions)` for the choices, a `UkWindow` for
  longer text (tips, progress). Layout-driven, nothing hand-placed.
- **At the stones**:
  - The server (authority) makes sure one trainer stands near the `StartTemple` location. It finds the stones as in
    `DrakesServerTeams/Core/SpawnStones.cs`, then spawns him if no trainer ZDO is near.
  - He can't be hurt: damage is ignored.
  - Monsters ignore him: `BaseAI.IsEnemy` returns false for him.
  - `TrainerAI` in a new `Idle` mode keeps him standing near his post, facing whoever talks to him.
- **Dependencies**: none beyond BepInExPack. (First planned with DrakeModsLibs and Forge Runtime; the user chose
  standalone, see "Standalone" below.)

## The arena ("dungeon above spawn")

- **Geometry**:
  - Built in code from vanilla prefabs, stripped to static props (no ZNetView, Piece or WearNTear), so it isn't saved,
    can't be taken apart, and costs the world nothing.
  - Every client builds the same pit around a fixed point: spawn X/Z at y = 5000.
  - The pit: stone floor, a round wall, a raised ring for the trainer, the exit gate.
  - Vanilla treats y > 4000 as "inside" (no weather, no map), the same as dungeons.
- **Never touch the real world**: no flattening and no clearing. TestLab's `ArenaBuilder.Flatten` / `ClearArena` are
  test-only.
- **Foes**:
  - spawned by the session: `SetLevel(stars + 1)`;
  - made fearless and aggressive as in `CombatFoes.Prepare`;
  - locked to their trainee with the FindEnemy/SetTarget idea from `CombatLanes`, gated on the **trainer's own session**
    and on creatures it spawned, never globally;
  - no drops (`CharacterDrop` cleared on the instance).
- **What you can fight**: the creatures unlocked by global keys (`DrakeProgression.IsKeyUnlocked`). The boss → key table
  follows `BossTools.All`; the biome → foe lists are the `cal-<biome>-*` scenario names.
- **Several players**: recommended **one private pit per session** (pits spaced well apart at y = 5000; a session
  claims a free pit in a small ZDO marker). The first version can be one shared pit with locked foes.
  **Not decided yet.**

## Gear: the temporary inventory layer (user's idea, recommended) + the rental tag (fail-safe)

**The layer.** While you're in the arena with rental gear, your real inventory isn't moved or copied anywhere. It just
sits behind a temporary one:

1. **Enter with rentals**:
   - remember which real items were equipped, unequip them, and park the real `Inventory` object and your current foods
     in the session;
   - give the player a fresh temporary `Inventory`, filled from the rental set (`CombatLanes.Equip`-style cloning) and
     equipped;
   - rental food: eat from a clean food state.
2. **Saving always writes the real layer**:
   - a prefix/postfix on `Player.Save` swaps the real inventory, equipped flags and foods back in just for the write, then
     restores the temporary ones;
   - so the character file **never** contains rental items. A disconnect, crash or kill of the game during the arena
     leaves a save that's exactly your real gear;
   - "desync puts you back" falls out of this for free.
3. **Leave** (go home, menu, logout, disconnect, portal or teleport out, leaving the arena area by any route):
   - the temporary inventory is discarded and the real one put back and re-equipped;
   - the food state is restored, so arena food doesn't come home with you;
   - you're placed at the stones.
4. **Login**: if the character spawns in the arena area with no live session (a crash, say), teleport to the stones.
   The inventory is already the real one, because the save never held rentals.

**The rental tag** (user's first idea, belt and braces):
- Every rental item carries a custom-data key `DCT_Rental = <session id>`, set through the DrakeModsLibs custom-data /
  tag API, the RenameIt way.
- Any tagged item seen outside a live arena session is destroyed, wherever it is:
  - on drop or spawn (`ItemDrop.Awake`);
  - when an inventory loads (`Inventory.Load`: player, containers);
  - when it's added to a container.
- Rentals can't be dropped (they vanish), put into chests, given away or used as crafting material.
  - This blocks the leaks the layer can't see: another mod moving items, a chest opened inside the arena.

**Your gear and other players**: in the arena your real gear sits in your own save, not in the world, so nobody can
loot it. With bring-your-own-gear there's never a real death in the arena, so no grave either.

**Risk**: mods that add their own equipment slots (extra-slot or quiver mods) keep their own inventories. The layer
won't see those. Leave them out of the first version; it's a compat item for later.

**Rental sets**:
- data files per tier (like TestLab's `game-<biome>-mid` loadouts): weapon type (sword, axe, mace, spear, atgeir, bow,
  knife, two-hander), an armour set and three meals;
- the tier is the highest unlocked by boss keys, and the menu asks which weapon type.

## Practice death

- In a live arena session only, and for the local player only: a prefix on `Character.CheckDeath` / `Player.OnDeath`
  cancels the death (the TestLab `CombatRunner_Player_OnDeath` idea, tightly scoped).
- Health drops to 0 (or 1), and the session's foes stop.
- The trainer plays the laugh emote and line, then applies the healing-potion status effect.
- The menu asks: try again, something else, or go home.

## Status (2026-12-08)

**Phase 1 is built and passes in game** (suite `DrakesCombatTrainer-Trainer`, 4 of 4, drakeCombat, through the queue):
- **The Trainer at the stones**, placed by the server, with the look and gear asked for:
  - red Hair6 + Beard10, built 1.12 × 0.86 × 1.12;
  - padded iron without the helmet, Krom.
- **Talking to him**: the "!" marker (new `DrakeWorldMarker` in DrakeModsLibs) and E to talk, with his menu.
- **The arena pit at y 5000**: tiled stone floor, stone wall, torches. A second Trainer stands in it.
- **Travel**: to the arena and back home, with retries; the inventory is unchanged after the round trip.
- **Fights**: a Bjorn fighter, the Trainer himself (he can't be hurt outside a spar and yields instead of dying), and
  monsters by biome, count and stars.
- **Practice death**: laugh, line, healing mead effect, then "Try again / Something else / Take me home".
- **A login inside the arena** sends you home.

Known items:
- **Spar damage is scaled** (done 2026-12-08): his blows on his sparring partner are capped at a tough foe of the
  furthest biome the player has opened. The raw cap goes 12 in the Meadows, then 30 / 45 / 60 / 80 / 100, up to 120 in
  the Ashlands (`ArenaFoes.SparHit`). In game a Krom blow of 150 raw came in as 12 for a Meadows player.
- **The arena forces its own environment** (done 2026-12-08), like a dungeon interior: an `EnvZone` forcing "Clear".
  The white haze came from the old stretched floor material (now tiled stone) and the open-air fog at y 5000.
- **One shared pit** (user, 2026-12-08): private pits are out of scope until multiplayer is worked out.
- **Libs consumers**: RenameIt, ReskinIt, ItemShop and Forge Bench build against the new Libs. LockSmith and
  Essentials don't build on this Linux box at all (Harmony / game references not resolved). That is unrelated to the
  Libs change, but those two are unverified.

**Phase 2 (rentals) is built and passes in game** (2026-12-08; T-03):
- **The temporary inventory layer.** Your real inventory, equipped marks and food sit untouched behind a borrowed set.
  `Player.Save` always writes the real layer.
- **Rentals per tier and weapon kind**, with the tier's armour and three meals. Every item name was checked against
  the game.
- **Leaks blocked:** rentals can't be dropped, stashed in a chest or put on a stand. A tagged item that turns up in
  the world or in any loaded inventory is removed.
- **Every exit returns your own gear exactly:** quitting while borrowed (a relog in the test), "Give back the
  borrowed gear", and going home. The test checks items, stacks, equipped marks and food each time.

**The arena is sealed** (2026-12-08; T-04):
- your feet are on the visible floor (the tiles were 0.5 m proud);
- the hammer, hoe and cultivator can't place anything;
- an invisible wall rises from the stone wall to 40 m, with an invisible lid on top;
- anyone outside the ring, below the floor or above the lid is put back (foes too).

Side effect: the lid makes the arena count as "Sheltered".

**Phase 3 (coach, scoring, missions) is built and passes in game** (2026-12-09; T-05):
- **Live calls** for each foe attack aimed at you, via `DrakeJudgment` (new in DrakeModsLibs):
  - PERFECT! for a parry, GOOD for a block, DODGE! for a clean roll;
  - TOO SOON! for a guard or roll far too early, TOO SLOW for a late roll, MISS when unguarded;
  - GUARD BROKEN, PUNISH!, LATE PUNISH and MISSED OPENING;
  - a combo counter.
- **Score** per call, times the combo, plus a win bonus for health kept.
- **Results card** after each fight and each practice death: 0–5 stars, a rank from S to D, the points with your
  personal best, and every call counted. The grade is half defence, a quarter health kept, a quarter the win. A loss
  caps at 2 stars.
- **Eight missions** (eleven with combos, 0.1.0), saved on the character, with a MISSION COMPLETE banner and a Missions list in the Trainer's menu.
- **Tips** come from your last graded fight.

In game, holding the shield up from the start against a Bjorn fighter drew TOO SOON! with the real guard times
(1.1–3.6 s early) and GUARD BROKEN twice.

**Deployed to drakeTest for manual play** (2026-12-09): the trainer and the new DrakeModsLibs; drakeTest's own Forge
Runtime kept. The previous Libs is backed up in `~/Modding/Vahleim/backups/drakeTest-before-combattrainer-*`.

### Fight setup, human-speed fighters, fair punish (2026-12-11, T-01..T-06 pass; redeployed to drakeTest)

- **One visual setup screen** (`UI/FightSetup.cs`, a Libs `UkWindow`) replaces the old Pick* sub-menus:
  - opponent tiles: the Trainer, a Bjorn fighter, or Monsters;
  - for fighters: a difficulty (Twig, Trained, Fighter, Veteran), with its reaction time spelled out, and their gear
    era, with an icon row of the kit;
  - for monsters: a biome, monster tiles with trophy icons, how many, and stars;
  - your gear: your own, or borrow by era and weapon kind;
  - FIGHT! / Just gear up / Cancel.
  
  The Trainer's menu is now: Set up a fight, Fight again (last setup), Stop, Give back gear, Tips, Missions, and
  Take me home. The death menu adds "Change the fight...".
- **Human-speed opponents** (`Npc/FighterProfile.cs`): a log-normal reaction time, never under 0.18 s, plus jitter,
  lapses, defence chances and the gap between swings, per difficulty. The AI can't act on your swing until its
  reaction has passed, and a reaction that lands after the hit means a late read. In T-06 the Veteran read a swing in
  0.20 s.
- **Fighter gear eras.** The Bjorn wears the chosen era's kit (`RentalSets.FighterKit`), put on after Humanoid.Start
  so the default gear doesn't override it. Trainer spar damage scales with the chosen era.
- **Fair punish calls.** A punish is timed from when your swing *starts* (`StaggerRec.FirstSwingAfter`), not when it
  lands. Up to 0.7 s (`Coach.PunishAllowance`: reaction plus parry recovery) counts as PUNISH!, and slower is LATE
  PUNISH. Parrying and swinging at once no longer reads as slow.

### Walk animation, monster aggro, arena light (2026-12-11, T-01..T-06 and D-03 pass; redeployed to drakeTest)

- **No more gliding.** The Player prefab's animator starts in the wake-up ("Standing Up") state, and only `Player`
  clears it. `TrainerBody.Awake` now clears `wakeup` itself; before, a fresh Bjorn ran at you for ~1.5 s while playing
  the get-up clip. The slide left at close range is the Player attack's root-motion lunge (vanilla).
- **Monsters hunt you.** Arena foes get `SetHuntPlayer(true)` (raid behaviour: they stay alerted and chase players),
  crypt sleepers are woken, and the setup runs again 0.3 s after spawn.
  - **TestLab caveat:** DrakesTestLab's `CreaturesHostile` test control (default false) blocks every monster alert and
    aggro. Turn it on in a test profile to fight monsters there. D-03 sets `"hostile": 1`.
- **Arena light.** The pit forces its own environment, `DCT_Arena`: "Clear" with a warm, dimmer sun (60 %) at the same
  strength all day, warmer ambient, some cloud and AO. The floor stone uses a slightly darker material copy.
- **D-03** (diagnostic): the Bjorn's animator clip and motion while it closes in, and each monster's
  target/alert/hunt/path state.

### Combo practice, 0.1.0 (2026-12-14; T-07 passes in game, redeployed to drakeTest)

- In game: a buffered L,L,L scored PERFECT x3, 3/3 hits, S; a 2.2 s pause drew CHAIN BROKEN; a heavy for a roll WRONG
  MOVE; a second press 0.02 s after the first TOO SOON!; recording D,L,L kept its gaps. Iron sword: the chain window
  opens 0.84 s into the first swing, 0.69 s into the second.
- Icon: the Photon pipeline like the other suite icons (`branding/out/combattrainer.json`, rendered by
  `photon_press.py` to `out/icons/trainer.*`): the Trainer shot in game (suite P-01) and a small grade card, with the
  title drawn in the PERFECT! style.

- **Combo practice...** in the Trainer's menu: starter combos, a tile builder (Light / Heavy / Block / Dodge) and
  recording your own (ends after 1.5 s idle; your gaps are kept as its rhythm). Up to 8 of your own, saved on the
  character (`DCT_Combos`), bests in `DCT_ComboBest`.
- **The judge** (`Coach/ComboJudge.cs`) reads the game, not key times: a swing starts in the `Humanoid.StartAttack`
  postfix (chain level from `Attack.m_currentAttackCainLevel`), the chain window from `CanStartChainAttack()`, rolls and
  guards from `InDodge` / `IsBlocking` edges, forgotten presses from `Player.m_queuedAttackTimer` running out, and hits
  from a `Character.Damage` prefix. Each move is timed against when it became possible: a chained light from when the
  last swing's window opened, others from the end of the last move, after a guard from guard-up + 0.1 s; a recorded
  rhythm also sets the earliest due time. PERFECT ≤ 0.10 s, GOOD ≤ 0.22, LATE ≤ 0.6, TOO SLOW beyond; EARLY only with a
  rhythm; TOO SOON, CHAIN BROKEN, WRONG MOVE, MISS. Score is the mean of the calls; stars at 25/50/70/85/95 %; S needs
  95 % and every swing landing. The two patches go in on first use (own Harmony id).
- **The Trainer as a dummy** (`TrainerAI.Mode.Dummy`): faces you, keeps within 3 m, never blocks or swings, heals
  instead of yielding. "Stop combo practice" in his menu, or Done on the results card, sends him back.
- Version set to **0.1.0** (csproj, plugin, ForgePack), with `mod.package.props`, README and CHANGELOG. Not released.
  The project still builds through `build-linux.sh` without the shared packaging targets, and the Pre-Release-Check
  will flag the 14 protected-member uses from the `TrainerBody`/`ArenaTrainer` subclasses until the verifier is taught
  subclass access (or they move behind reflection).

## Standalone: no DrakeModsLibs, no Jotunn (2026-12-15)

The user's call for 0.1.0: the Trainer requires neither Libs nor Jotunn, and needs no cross-mod compatibility.
- `tools/vendor_libs.py` copies the Libs source it uses (UI toolkit, `DrakeJudgment`, `DrakeWorldMarker`, `DrakeMessage`,
  `DrakeProgression`, ...) into `Libs/` as namespace `DrakesCombatTrainer.Libs`, so it never clashes with an installed Libs.
  It rewrites the Jotunn calls and fails if any are left.
- `LibsShims/`: inert stand-ins for the cross-mod parts (tab host, integration config) and the Jotunn-free pieces:
  Valheim's Averia fonts found by name, and input blocking like Jotunn's (counted, frees the mouse, two lazy patches).
- The Trainer's menu is the toolkit's `UkActionMenuView` (what the wood menu drew in the new look anyway).
- Release builds compile against the Pfhoenix pre-1.0 stubs: newer members (`BaseAI.m_canBeAlerted`, EnvSetup cloud/AO,
  `SEMan.AddStatusEffect`'s new parameter, `Character.Message`'s new parameter) go through reflection.
- 0.1.1: Forge Runtime embedded too. `Forge/TrainerCreatures.cs` is Forge's creature path cut down to the two bodies
  (clone Player under an inactive holder, swap Player for ArenaTrainer / TrainingBjorn copying the Humanoid fields, remove
  PlayerController/Talker/Skills, add TrainerAI etc., set fields, register in every ZNetScene). The recipes that were
  `ForgePack/items/*.json` are written in code; the pack folder is gone. If another mod already registered a prefab of
  the same name, the Trainer uses that one.
- Dependencies: BepInExPack only.

## Phases

1. **Trainer at the stones + arena + going home safely** (single player first).
   - The NPC with its look and gear, the "!" marker, E-to-talk menu (Tips with placeholder text, Progress, Go to arena).
   - The pit geometry, and teleports to and from it.
   - Login recovery when spawning in the arena with no session.
   - Practice death.
   - Fights: the trainer, a Bjorn fighter (`TrainingBjorn` + `TrainerAI`), and unlocked monsters with stars.
   - Bring-your-own-gear only.
2. **Rental gear**: the temporary layer, the save patch, the tag fail-safe, tier sets and food.
   - TestLab suites prove every exit path: menu, death, logout, relog, a killed game (crash), teleport out, a dropped or
     chested rental.
3. **Coach in the arena**: the probe and coach messages from the spike, tips and progress from real data.
4. **Multiplayer**: private pits, ownership, a dedicated server; then gauntlets and prizes, and stones activities.

## Open questions for the user

- ~~One private pit per player or one shared arena?~~ Decided 2026-12-08: **one shared pit for now**; private pits are out of scope until multiplayer is worked out.
- The trainer's name (placeholder "the Trainer").
- Bring-your-own-gear in the arena: can it be damaged (durability) or not?

## Future (pinned, not started)

Goal throughout: never change the vanilla experience or spoil progression for anyone who doesn't want it; let veterans
practice freely on a new world if they choose.

- **Admin guided access (events).** Admins get a control panel in place of the Trainer's menu: they control a portal or
  the way into the arena for their own events, spawn the monsters, and switch "real mode" on for the event (real deaths,
  real drops). Players in the event only get what the admin opens.
- **Custom drops / loot tables.** For drops, creature-level loot and similar mods (CLLC-style): let those mods (or the
  server) give arena monsters custom drops or their own loot tables, instead of only "normal drops" or "none".
