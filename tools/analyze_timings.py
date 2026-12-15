#!/usr/bin/env python3
"""Combat Trainer spike: turns the timing probe's JSONL (config/DrakesCombatTrainer/spike/timings-*.jsonl) into a
per-attack table and the numbers the coach rules use.

  analyze_timings.py <timings.jsonl> [--md out.md]
"""
import argparse
import json
import statistics as st
from collections import defaultdict


def load(path):
    out = []
    with open(path, encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if line:
                out.append(json.loads(line))
    return out


def outcome(a):
    if a["hitAfter"] < 0:
        if a["dodgeAfterStart"] >= 0:
            return "rolled clear"
        return "no hit (out of reach)"
    if a["dodgeInvuln"]:
        return "rolled through"
    if a["parry"]:
        return "PARRY"
    if a["blocked"]:
        return "blocked" + (" GUARD BROKEN" if a["guardBroken"] else "")
    return "hit" + (" STAGGERED" if a["staggered"] else "")


def fmt(v, unit="s"):
    return "-" if v is None or v < 0 else f"{v:.2f}{unit}"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("file")
    ap.add_argument("--md", default="")
    a = ap.parse_args()
    recs = load(a.file)
    attacks = [r for r in recs if r["kind"] == "attack"]
    staggers = [r for r in recs if r["kind"] == "foeStagger"]
    lines = []
    p = lines.append

    # fights = foe instances, in order of first appearance
    order = []
    for r in attacks:
        if r["foeId"] not in order:
            order.append(r["foeId"])
    p("## Per-attack timings\n")
    p("Times in seconds. *hit after* = swing start to hit; *guard up* = `m_blockTimer` at the hit (parry < 0.25); "
      "*roll* = roll start before the hit (or after the swing start when nothing hit).\n")
    for n, fid in enumerate(order, 1):
        rs = [r for r in attacks if r["foeId"] == fid]
        p(f"### Fight {n}: {rs[0]['foe']} ({len(rs)} attacks)\n")
        p("| t | attack | dist | hit after | guard up | roll | stamina | dmg | outcome |")
        p("|---|---|---|---|---|---|---|---|---|")
        t0 = rs[0]["t"]
        for r in rs:
            roll = r["dodgeBeforeHit"] if r["hitAfter"] >= 0 else r["dodgeAfterStart"]
            stam = f"{r['stamina']:.0f}/{r['staminaMax']:.0f}" if r["blocked"] and r["stamina"] >= 0 else "-"
            p(f"| {r['t'] - t0:.1f} | {r['anim']} | {r['dist']:.1f} | {fmt(r['hitAfter'])} | {fmt(r['blockTimer'])} | "
              f"{fmt(roll)} | {stam} | {r['damage']:.0f} | {outcome(r)} |")
        ss = [s for s in staggers if s["foeId"] == fid]
        if ss:
            p("")
            p("Foe staggers: " + "; ".join(
                f"{s['cause']} window {s['window']:.2f}s, {s['hits']} hits ({s['damage']:.0f} dmg), first hit after {fmt(s['firstHitAfter'])}"
                for s in ss))
        p("")

    p("## Per attack type\n")
    p("| foe / attack | n | hit | hit after (median, min-max) | blocked | parried | guard up when blocked (median) | early blocks (>=0.25 s) | guard broken | rolled through | dmg taken |")
    p("|---|---|---|---|---|---|---|---|---|---|---|")
    by = defaultdict(list)
    for r in attacks:
        by[(r["foe"], r["anim"])].append(r)
    for (foe, anim), rs in sorted(by.items()):
        hits = [r for r in rs if r["hitAfter"] >= 0]
        ha = [r["hitAfter"] for r in hits]
        bl = [r for r in hits if r["blocked"]]
        bt = [r["blockTimer"] for r in bl if r["blockTimer"] >= 0]
        p(f"| {foe} / {anim} | {len(rs)} | {len(hits)} | "
          f"{(f'{st.median(ha):.2f} ({min(ha):.2f}-{max(ha):.2f})' if ha else '-')} | {len(bl)} | {sum(r['parry'] for r in bl)} | "
          f"{(f'{st.median(bt):.2f}' if bt else '-')} | {sum(1 for r in bl if not r['parry'] and r['blockTimer'] >= 0.25)} | "
          f"{sum(r['guardBroken'] for r in rs)} | {sum(r['dodgeInvuln'] for r in rs)} | {sum(r['damage'] for r in rs):.0f} |")
    p("")
    if staggers:
        p("## Foe staggers (punish windows)\n")
        w = [s["window"] for s in staggers]
        fh = [s["firstHitAfter"] for s in staggers if s["firstHitAfter"] >= 0]
        p(f"{len(staggers)} staggers ({sum(s['cause'] == 'parry' for s in staggers)} from parries); window median {st.median(w):.2f}s; "
          f"{sum(1 for s in staggers if s['hits'] == 0)} with no hit inside; hits per window {st.mean([s['hits'] for s in staggers]):.1f}; "
          f"first hit after median {(f'{st.median(fh):.2f}s' if fh else '-')}")
    text = "\n".join(lines)
    print(text)
    if a.md:
        with open(a.md, "w", encoding="utf-8") as f:
            f.write(text + "\n")


if __name__ == "__main__":
    main()
