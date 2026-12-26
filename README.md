# Drakes Combat Trainer

Practice combat and sharpen your PvP and PvE, without touching your real game.

A Trainer stands at the spawn stones. Talk to him (E) and he takes you up to a sealed, lit sparring arena above the
world. In there, your own gear is safe, every fight is graded, and by default nothing you do counts against (or for) your
real progress: no tombstone, no skill loss, no loot, no boss keys.

Out of the box it follows your world's progression, so it never spoils what you haven't reached. A server can open
everything up instead, so veterans can practice freely on a fresh world.

![The Trainer at the spawn stones](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/stones.png)

![The Trainer: a one-eyed old fighter with a red beard, scale armor and his own sword](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/trainer.png)

## In the arena

- **Spar** the Trainer or a Training Bjorn at Twig, Trained, Fighter or Veteran, in the gear era you pick. They fight at
  human speed and leave fair openings to punish.
- **Fight monsters on demand**: nearly every creature of each biome you've unlocked, the big ones included (Troll,
  Abomination, Stone Golem, Lox, Gjall, Morgen, Fallen Valkyrie...), by count and stars.
- **Mix and match**: build a line-up of different monsters (a couple of Boars and a Neck, Draugr with a Wraith...) and
  fight them all at once.
- **Fight the bosses**: Eikthyr, The Elder, Bonemass, Moder, Yagluth, The Queen and Fader, one at a time, once you have
  beaten them (or the next one you're about to face, if the server allows it).
- **3, 2, 1, FIGHT!**: every fight starts with a countdown.
- **Borrow gear and food** for any era you've opened: sword, axe, mace, spear or knife (each with the era's shield),
  atgeir, two-handers or bow, plus the era's armour and meals. Borrowed gear can't leave the arena; your own comes back
  exactly as it was.
- **Practice death**: you drop, he patches you up, and you choose to go again, try something else or go home.
- **Never stuck**: you can always talk to him, even mid-fight ("Yeah?": stop, go home, or keep going). A spar ends by
  itself if it runs too long, if you've left, or if it was left over from a crash or relog.
- **A clean arena**: walk out mid-fight and the monsters and junk you leave behind are cleared once the arena is empty.
  If you log out or leave while others are still fighting, your monsters are cleared on their own. Tombstones are never
  touched.

![The Trainer's menu in the arena](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/arena-menu.png)

![Setting up a fight](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/fight-setup.png)

![The Elder in the arena](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/boss.png)

## Graded

- **Live calls** on defence and offence: PERFECT parries, blocks, clean rolls, TOO SOON / TOO SLOW, GUARD BROKEN,
  PUNISH! and LATE PUNISH.
- **A results card** after each fight: 0 to 5 stars, a rank from S to D, your best, and every call counted.
- **Missions** saved on your character, and tips from your last fight. Each biome you've opened adds its own tier of
  missions (win against its monsters, handle a crowd of them, earn an A, beat its boss in a rematch).
- **Trainer tokens**: missions pay tokens, worth more in the later biomes. Trade them with the Trainer for swag (hats,
  capes, fine clothes, Odin's hood and cape) or, for a lot, something useful (meads, coins), never anything past the
  biomes you've reached.

![The results card](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/results.png)

![Missions](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/missions.png)

![The Trainer's stash: trade tokens for swag and meads](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/shop.png)

## Combo practice

Ask the Trainer for **Combo practice...** and pick a combo:
- a starter (full chain, strike and roll out, guard then answer, heavy opener, roll in);
- one you **build** from Light, Heavy, Block and Dodge tiles;
- or one you **record** by doing it: your rhythm is kept, and you can practice it at your own pace or as fast as the
  game allows.

The Trainer stands in as a dummy and every move gets a call: PERFECT, GOOD, EARLY, LATE, TOO SLOW, TOO SOON (a press so
early the game forgot it), CHAIN BROKEN (the chain started over) or WRONG MOVE. Calls are judged against the moment the
game would actually let the move start, so a buffered press that fires the instant the chain opens is PERFECT. The
attempt gets a percentage, stars, a rank (S needs every swing to land) and your best per combo.

![Combo practice](https://raw.githubusercontent.com/drakethos/DrakesCombatTrainer/main/docs/screenshots/combo.png)

Rolling from your guard (block + jump) counts as a roll. Tip: you can also set a separate **Dodge** key in
Settings > Controls.

## Settings

All settings are in `BepInEx/config/com.drakemods.combattrainer.cfg`.

**On a server**, the arena and progression settings come from the server's file for everyone who joins, and update live
when the server changes them. This is built in (no ServerSync needed) and is on while `LockConfiguration` is on. The
display settings are always each player's own.

### Progression (synced)

| Setting | Default | What it does |
|---|---|---|
| MonsterUnlock | BossProgress | Which monsters and bosses you can fight. BossProgress: a biome's monsters once the boss before it is beaten (Meadows always). AllUnlocked: everything. |
| GearUnlock | BossProgress | Which gear eras you can borrow (and the Bjorn fighter wears). BossProgress or AllUnlocked. |
| BossPractice | BeatenOnly | BeatenOnly: a boss once you've beaten it. NextBoss: also the next boss you haven't beaten yet, to practice before the real fight. |
| BiomeKeys | the vanilla boss keys | Which world key opens each biome (`Biome=key` pairs; an empty key opens it). For worlds or mods that rename boss keys. |
| AllowBorrowedGear | on | Off: bring your own gear. |
| BorrowFood | on | Borrowed gear comes with three of the era's meals. Off: you keep (and use up) your own food. |

### Arena rules (synced)

| Setting | Default | What it does |
|---|---|---|
| BlockSkillGain | off | No skill gain while in the arena. |
| MonstersDropLoot | off | Off: arena monsters and bosses drop nothing. On: they drop their normal loot. |
| BossKillCredit | off | On: a boss killed in the arena counts like a real kill (its world key, the boss kill stat, its kill records). |
| MonsterKillCredit | off | On: a regular monster killed in the arena counts in your kill stats and records. |
| RealDeath | off | Off: a practice death (patched up where you fell). On: the death counts, as set below. No tombstone either way: your own gear always comes back. |
| DeathRespawn | Stones | With RealDeath: wake up at the spawn stones (the fight ends, borrowed gear goes back) or at the arena's entrance. |
| DeathSkillLoss | on | With RealDeath: skill loss exactly like a real death (none during No skill drain, which follows each death). |
| ArenaPvp | off | PvP turns on by itself in the arena and goes back to what you had when you leave. |
| MaxMonstersPerFight | 5 | Most monsters in one fight (1 to 10). Bosses are always one at a time. |
| MaxMonsterStars | 2 | Highest star level offered (0 to 2). |
| MaxSparMinutes | 10 | The longest one spar (or combo-practice session) lasts before the Trainer calls it. |
| ArenaCleanupSeconds | 60 | Once nobody has been in the arena this long, leftover monsters, loot and dropped items are cleared. Monsters whose player left go sooner. 0 = never. |
| TokenRewardPercent | 100 | Trainer tokens paid for missions (200 = double). 0 = no tokens and no shop. |
| TrainerDifficulties | all | Which difficulties are offered (Twig, Trained, Fighter, Veteran). |
| StonesTrainer | on | The Trainer stands at the spawn stones. Off: no Trainer there (and so no way into the arena). |

### Your own display (not synced)

| Setting | Default | What it does |
|---|---|---|
| FightCountdown | 3 | Seconds of 3, 2, 1 before a fight (0 = start at once). |
| ShowLiveCalls | on | The coach's calls on screen. |
| ShowResultsCard | on | The results card after a fight. |
| Missions | on | Missions can be completed. |
| ComboTiming | Normal | How close to the ideal moment a combo press must be: Strict, Normal or Relaxed. |

## Requirements

BepInExPack Valheim (your mod manager installs it). Nothing else: the UI and the creatures it needs are built in, with no
Jotunn and no other DrakeMods. Valheim 1.0.
