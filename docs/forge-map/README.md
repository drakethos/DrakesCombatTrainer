# Mapping the fake player with Asset Forge

The user's direction (2026-11-25): use Asset Forge's technology to map game internals the way Forge Runtime maps
everything, instead of a hand-rolled prefab clone.

## How Forge maps the game today

| layer | what it does | where |
|---|---|---|
| **Offline reader** (`Forge/Valheim`, `Forge/Probe`) | reads the player's own install (asset bundles), with no game running: prefab tree, scripts, every serialized field with its vanilla value, materials, meshes | `dotnet run --project Forge/Probe -- Player --fields` → [Player-fields.txt](Player-fields.txt) |
| **Recipe format** (`Forge/Format`) | an item, piece or reskin as JSON: `base` (a vanilla prefab, by name), `look`, `fields` (`{Component: {path: value}}`), `components.remove` / `components.add`, behaviours, effects | `ItemRecipe` |
| **Runtime build** (`Forge/Runtime`) | finds `base` by name (`ForgeApi.ExtraPrefab` for a host mod's own prefabs, else Jotunn), clones it (`CustomItem` / `CustomPiece`), removes and adds components (`ComponentChanges`: a type name is resolved across Unity, Valheim and **every loaded mod**), sets fields by path (`FieldSetter`, which remembers originals so a hot reload can reset), then calls the host's `OnBuilt` hook | `ForgeRegistry.Register` |

The offline map of `Player` already answers the spike's guesswork:
- **scripts**: PlayerController, Player, ZNetView, ZSyncTransform, ZSyncAnimation, Talker, VisEquipment, Skills,
  FootStep. These are the components the in-game spike found, with no launch needed.
- **numbers to copy into the fake player**: base stamina 50, stamina regen 6/s after 1 s, dodge stamina 15, block
  stamina drain 10, **perfect-block (parry) drain 0**, walk 1.6, run 7, health 100.
- **ZNetView**: `Persistent = False`, type Prioritized, so a Player object is never saved (this is why option B dies).
- **VisEquipment** already has NPC look fields (`Npc hair chance`, `Hair prefab prefix/count`, beard as well): vanilla
  supports randomised hair and beards on non-player users of the rig.

## The Training Bjorn as a Forge recipe (built and tested 2026-12-07)

Forge Runtime had neither `kind: creature` nor `components.replace` (both marked **NEW**); both are now added to Forge.
The live recipe is [`ForgePack/items/training_bjorn.json`](../../ForgePack/items/training_bjorn.json):

```json
{
  "id": "DCT_TrainingBjorn",
  "kind": "creature",                                   // NEW kind: clone + register in ZNetScene (no ObjectDB item, no piece table)
  "base": "Player",
  "name": "Training Bjorn",
  "components": {
    "replace": { "Player": "TrainingBjorn" },           // NEW: swap a component for a subclass of a shared base type, copying the
                                                        //      shared base fields (Character, Humanoid). Remove+add would lose them.
    "remove": [ "PlayerController", "Talker", "Skills" ],
    "add": [ { "type": "TrainerAI" }, { "type": "CharacterDrop" } ]   // types from DrakesCombatTrainer.dll, found by Resolve()
  },
  "fields": {
    "TrainingBjorn": {
      "m_name": "Training Bjorn", "m_faction": "ForestMonsters", "m_health": 300,
      "m_maxStamina": 50, "m_staminaRegen": 6, "m_staminaRegenDelay": 1, "m_dodgeStamina": 15,
      "m_defaultItems": [ "SwordBronze", "ShieldBronzeBuckler", "HelmetBronze", "ArmorBronzeChest", "ArmorBronzeLegs" ]
    },
    "TrainerAI": { "m_viewRange": 30, "m_hearRange": 30, "m_pathAgentType": "Humanoid" },
    "ZNetView": { "m_persistent": true }
  }
}
```

What was added to Forge (Asset Forge repo; versions unchanged, listed under *Unreleased* in the Runtime changelog):
- `Format`: `RecipeKind.Creature` and `ItemRecipe.ReplaceComponents`, read and written as `components.replace`. Validation
  catches a component that is both replaced and removed, and a creature with a craft recipe. 2 new Format tests
  (41/41 pass).
- `Runtime/ComponentChanges`: `Replace()` swaps a component for a subclass of a shared game base class, copies the
  shared fields and re-points references in the prefab. Fix: a mod's own component types are now found wherever its
  assembly loads (before, a type found in one assembly was overwritten by the `null` of assemblies scanned after it).
- `Runtime/ForgeRegistry`: a `creature` case. Jotunn `CreateClonedPrefab` (inactive, so no Awake) plus `AddPrefab`
  (network prefab, saved). The recipe `name` sets `Character.m_name`.
- `Runtime/FieldSetter`: prefab references by name (GameObject or a component on that prefab), arrays and lists.

What it bought:
- **the trainer has no compile reference to Forge**: it ships the pack beside its DLL and declares
  `[BepInDependency("com.drakemods.forgeruntime")]`;
- the Bjorn's numbers and gear are data, with vanilla values in the Forge map;
- profile variants (twig … veteran, biome gear) can be small recipes;
- in-game result (pass 7): O-01 and O-02 pass, 2/2.

Still open:
- the Forge app doesn't build on this Linux machine (Avalonia `InitializeComponent` errors in 5 views, unrelated to these
  changes); it was not checked whether it shows a creature recipe well;
- another session is working on Forge Runtime "no-Jotunn". The creature kind uses Jotunn's `CreateClonedPrefab` /
  `AddPrefab`, so that work needs a non-Jotunn path for it.
