#!/usr/bin/env python3
"""Copies the DrakeModsLibs source the Trainer uses into Libs/, renamed to DrakesCombatTrainer.Libs, without Jotunn.

The Trainer ships with no DrakeModsLibs dependency: these files are compiled into DrakesCombatTrainer.dll. They are a
plain copy, not a shared runtime (no cross-mod store), and live in their own namespace so they never clash with a
DrakeModsLibs a player has installed for other mods. Rerun after changing FILES or to pick up Libs fixes:

  python3 tools/vendor_libs.py [--libs ../DrakeModsLibs]
"""
import argparse, re, subprocess
from pathlib import Path

HERE = Path(__file__).resolve().parents[1]
FILES = [
    "UI/Toolkit/*.cs",
    "UI/DrakeJudgment.cs",
    "UI/DrakeWorldMarker.cs",
    "UI/DrakeMenuAction.cs",
    "UI/DrakeMessage.cs",
    "UI/DrakeGuiInput.cs",
    "Progression/DrakeProgression.cs",
]
NS_FROM, NS_TO = "DrakeModsLibs", "DrakesCombatTrainer.Libs"
# No Jotunn: what the copied UI took from Jotunn comes from LibsShims/JotunnFree.cs instead.
JOTUNN = [
    (r"using Jotunn\.Managers;", "using DrakesCombatTrainer.LibsShims;"),
    (r"GUIManager\.Instance != null \? GUIManager\.Instance\.AveriaSerifBold : null", "ValheimFonts.Bold"),
    (r"GUIManager\.Instance != null \? GUIManager\.Instance\.AveriaSerif : null", "ValheimFonts.Regular"),
    (r"GUIManager\.BlockInput\(", "GameInputBlock.BlockInput("),
    (r"Jotunn\.Logger\.LogWarning\(", "DrakesCombatTrainer.LibsShims.LibsLog.Warning("),
    (r"Jotunn\.Logger\.LogError\(", "DrakesCombatTrainer.LibsShims.LibsLog.Error("),
]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--libs", default=str(HERE.parent / "DrakeModsLibs"))
    a = ap.parse_args()
    libs = Path(a.libs).resolve()
    out = HERE / "Libs"
    for old in out.rglob("*.cs"):
        old.unlink()
    commit = subprocess.run(["git", "-C", str(libs), "rev-parse", "--short", "HEAD"], capture_output=True, text=True).stdout.strip()
    n = 0
    for pattern in FILES:
        for src in sorted(libs.glob(pattern)):
            text = src.read_text(encoding="utf-8-sig")
            text = re.sub(rf"\bnamespace {NS_FROM}\b", f"namespace {NS_TO}", text)
            text = re.sub(rf"\busing {NS_FROM}\b", f"using {NS_TO}", text)
            text = re.sub(rf"\bglobal::{NS_FROM}\.", f"global::{NS_TO}.", text)
            text = re.sub(rf"(?<![\w.]){NS_FROM}\.(?=[A-Z])", f"{NS_TO}.", text)   # qualified names in code
            for pat, rep in JOTUNN:
                text = re.sub(pat, rep, text)
            code = "\n".join(l for l in text.splitlines() if not l.lstrip().startswith("//"))
            if re.search(r"\bJotunn\b|\bGUIManager\.", code):
                raise SystemExit(f"{src.relative_to(libs)} still uses Jotunn: add a rule to JOTUNN or a shim")
            dest = out / src.relative_to(libs)
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_text(f"// Copied from DrakeModsLibs {src.relative_to(libs).as_posix()} @ {commit} by tools/vendor_libs.py. Edit there, then rerun.\n" + text, encoding="utf-8")
            n += 1
    (out / "README.md").write_text(f"DrakeModsLibs source compiled into the Trainer (no Libs dependency). From DrakeModsLibs @ {commit}.\n"
                                   "Regenerate with `python3 tools/vendor_libs.py`; do not edit these files here.\n", encoding="utf-8")
    print(f"copied {n} files from {libs} @ {commit}")


if __name__ == "__main__":
    main()
