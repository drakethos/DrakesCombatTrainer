# The Trainer's model

Built by script in Blender; the result is `Assets/trainer.bin`, embedded in the mod and loaded by `Npc/TrainerModel.cs`.

- `parts.py`: every part (shape, triangle budget, which patch of which Valheim texture it is wrapped onto).
- `lib.py`: his proportions (`AUTHOR`, `FIT`, `GIRTH`), sculpting helpers, the texture patches (`MATS`, `PATCH`).
- `weights.py`: bone weights. `export.py`: writes `trainer.bin` and a preview scene. `preview.py`: pictures of it.
- `dump.sh <dir>`: reads your installed game and writes the player mesh and textures the build looks at.

His head and face are not in here: `TrainerModel.cs` draws the game's own player head. The build only measures it, so the
hair, beard and eyepatch fit. Parts are sculpted on the `AUTHOR` skeleton in `lib.py` and refitted to `FIT`, his real size:
change `FIT` and `GIRTH` to resize him (and the scales in `TrainerModel.cs`).

Rebuild (one Blender at a time; `blend.sh` caps its memory):

    ./dump.sh /tmp/ref
    DCT_PLAYER=/tmp/ref/Player.json ./blend.sh -P export.py -- <out dir> /tmp/ref/tex <preview.blend>

then copy `<out dir>/trainer.bin` to `Assets/`.

The game's textures are only read for the preview. Never commit or ship them, or the player mesh dump. In the game the
colours come from `TrainerModel.Sources`; the tints in `lib.py` are for the preview.
