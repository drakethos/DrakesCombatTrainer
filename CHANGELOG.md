# DrakesCombatTrainer

## Unreleased

- **The Trainer has his own model**: a stocky, one-eyed old fighter, a head shorter than you, with a grey-streaked red beard, scale armor,
  battered pauldrons, a red coat and a notched bastard sword, instead of a player with gear thrown on. He has a real
  Valheim player head and face, and uses the player's own animations and Valheim's own materials. It is a look only: his collider, reach and moves are a player's.
- Fixed: long lists (missions, monsters to pick) squeezed their rows on top of each other. They scroll now, and the fight
  setup window is wider.
- **Arena cleanup**: once nobody has been in the arena for ArenaCleanupSeconds (60), leftover monsters, loot, dropped
  items and ragdolls are cleared. Monsters whose player left (walked out, logged out, crashed) are cleared after a short
  grace period, even while others fight. Tombstones, chests, built pieces, players and the Trainer are never touched.
- **Mixed line-ups**: the setup screen can add monsters to a line-up (different kinds, a count each, up to
  MaxMonstersPerFight in all) and send them together. A boss still fights alone.
- **Biome tier missions**: four per opened biome (Blooded, Crowd Control, Seasoned, Rematch), listed by biome.
- **Trainer tokens and shop**: missions pay tokens (more in later biomes; TokenRewardPercent scales them, 0 = off). The
  Trainer's "Trade tokens" sells swag (Yule hat, pointy hat, Midsummer crown, Hildir's hats and fine clothes, Odin's hood
  and cape) and pricey useful things (meads, coins) gated to the biomes you've opened. Not while borrowing gear.

## 0.2.0

Settings, server sync, bosses and full rosters. Defaults keep the vanilla experience: nothing in the arena counts for or
against your real progress, and only what you've reached is open.

- **Settings** (`BepInEx/config/com.drakemods.combattrainer.cfg`), **synced from the server** for everyone who joins and
  live when the server changes them (built in, no ServerSync):
  - progression: monster and gear unlocks (BossProgress or AllUnlocked), boss practice (beaten only, or the next boss
    too), editable biome keys, borrowed gear on or off (off = bring your own), borrowed food;
  - arena rules: no skill gain, monster loot, kill credit for bosses and for regular monsters (separately), real death
    (wake at the stones or the arena, with or without skill loss), PvP in the arena, monsters and stars per fight, spar
    time limit, Trainer difficulties, the Trainer at the stones.
  - Your own: fight countdown, live calls, results card, missions, combo timing.
- **Bosses in the arena**: Eikthyr, The Elder, Bonemass, Moder, Yagluth, The Queen and Fader, one at a time, once beaten.
  By default an arena boss kill gives no world key, no kill stat and no kill record.
- **Full rosters**: nearly every creature of each biome, the big ones included (Troll, Abomination, Stone Golem, Lox,
  Gjall, Morgen, Fallen Valkyrie...). Deer are gone: they never fight.
- **3, 2, 1, FIGHT!** before every fight.
- Every knife kit comes with the era's shield; Swamp and Ashlands gained a knife kit.
- Combo practice: a roll from your guard (block + jump) counts as the roll, not a block; the results card points to the
  Dodge key in Settings > Controls.
- **Never stuck**: talk to the Trainer mid-spar (stop, go home, keep going). A spar ends by itself after MaxSparMinutes,
  when its player has left the arena, or when it was left over from a relog or crash (which used to lock him up).

## 0.1.1

- Fully standalone: Drakes Forge Runtime is no longer needed. The Trainer and the Training Bjorn are built inside the mod.
  BepInExPack is the only dependency.

## 0.1.0

First release.

- The Trainer at the spawn stones and a sealed, lit sparring arena above the world (its own warm light, no sun glare).
- Spar the Trainer or a Training Bjorn (Twig / Fighter / Veteran, gear era of your choice) at human speed, with fair
  punish windows. Fight unlocked monsters by count and stars; they hunt you on arrival.
- Borrowed gear and food on a temporary inventory layer: rentals can't leave the arena, your own gear always comes back.
- Practice death: healed, no tombstone, no skill loss.
- Live calls, a graded results card (stars, S to D rank, personal best), missions and tips.
- **Combo practice**: starter combos, a tile builder and recording your own (with your rhythm). The Trainer stands as a
  dummy; every move is called and the attempt is graded with stars, rank and a best per combo. Three combo missions.
- Needs BepInExPack and Drakes Forge Runtime. No DrakeModsLibs and no Jotunn (the UI it uses is built in).
