# The Trainer's model

Built by script in Blender; the result is `Assets/trainer.bin`, embedded in the mod and loaded by `Npc/TrainerModel.cs`.

- `parts.py`: every part (shape, triangle budget, which patch of which Valheim texture it is wrapped onto).
- `lib.py`: his proportions (`LEG, TORSO, ARM, HEAD`), sculpting helpers, the texture patches (`MATS`, `PATCH`).
- `weights.py`: bone weights. `export.py`: writes `trainer.bin` and a preview scene. `preview.py`: pictures of it.
- `face_uv.npz`: where each corner of his face sits on the player's skin texture. Delete it only if you can remake it:
  set `DCT_PLAYER` to a json dump of the player mesh (after changing the head in `parts.py`, this is required).

Rebuild: `./blend.sh -P export.py -- <out dir> <dir with the game's textures> <preview.blend>`, then copy
`<out dir>/trainer.bin` to `Assets/`. Run one Blender at a time (`blend.sh` caps its memory).

The game's textures are only read for the preview. Never commit or ship them, or the player mesh dump. In the game the
colours come from `TrainerModel.Sources`; the tints in `lib.py` are for the preview.
