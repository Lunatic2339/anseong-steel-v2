"""Versioned, little-endian sampled transforms for the independent Unity rehearsal."""

import json
import struct
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import reactions

root = Path(__file__).resolve().parents[2]
out = root / "Game/Assets/_Anseong/Art/BossMecha/Foundry.bytes"
base = root / "Game/Logs/Foundry"
takes = [
    "arrival",
    "ready",
    "walk",
    "back",
    "left",
    "right",
    "boost",
    "cross",
    "ranged",
    "lunge",
    "shoulder",
    "jump",
    "hurt",
    "break",
    "fall",
    "wake",
    "clash",
    "collapse",
]
data = bytearray(b"AS02")


def write(fmt, *args):
    data.extend(struct.pack("<" + fmt, *args))


def string(text):
    b = text.encode()
    write("B", len(b))
    data.extend(b)


def stamp(f):
    return (f - 1) / 30.0


def quant(vec, scale):
    return [round(scale * v) for v in vec]


names = None
write("i", len(takes))
for key in takes:
    p = base / key
    # The earlier single-handed study in BossNew01 has the same timeline
    # as cross. Never silently substitute it for the two-handed performance.
    if not (p / "take.json").is_file():
        raise FileNotFoundError(f"Bake the Foundry clip '{key}' before packing. See BUILD.md.")
    timings = json.loads((p / "timing.json").read_text())
    poses = json.loads((p / "take.json").read_text())["poses"]
    duration = (len(poses) - 1) / 60
    assert abs(timings.get("duration", duration) - duration) < 1e-5, key
    if key == "ranged":
        # Check the frame convention against FoundryDuel.ShotStart / ShotEnd.
        assert timings["fire"] == 49 and timings["arrive"] == 77
    if "--verify" in sys.argv:
        report = json.loads((p / "verify.json").read_text())
        reach = json.loads((p / "reach.json").read_text())
        assert len(poses) == len(reach) == report["frames"], key
        assert max(map(max, reach)) <= 0, key
        assert not report["clashes"] and report["floor_min_mm"] > 0, key
        assert min(report["sole_min_mm"]) > 0 and max(report["sole_max_mm"]) < 5, key
        assert max(report["horizontal_drift_mm"]) < 15, key
    if key in ("fall", "collapse"):
        reactions.tip(poses, 60)
    if names is None:
        names = [x["name"] for x in poses[0]["states"]]
        write("i", len(names))
        for name in names:
            string(name)
    string(key)
    hits = timings.get("hits", [])
    if hits:
        times = [stamp(f) for f in [*hits, timings["open"], timings["recover"]]]
        assert 0 < times[0] and times == sorted(set(times)) and times[-1] < duration, key
    write("ii", len(poses), len(hits))
    for f in hits:
        write("f", stamp(f))
    for event in ("open", "recover", "wall", "clash", "snap", "drop"):
        write("f", stamp(timings.get(event, 1)))
    for item in poses:
        assert [s["name"] for s in item["states"]] == names
        row = []
        for joint in item["states"]:
            row.extend(quant(joint["p"], 9000))
            row.extend(quant(joint["q"], 32760))
        for prop in ("grip", "axis", "edge", "mount", "mountF", "mountU"):
            row.extend(quant(item[prop], 9000 if prop in ("grip", "mount") else 32760))
        assert min(row) >= -32768 and max(row) < 32768
        write(str(len(row)) + "h", *row)
    print(key, len(poses), hits)

if "--verify" in sys.argv:
    if data != out.read_bytes():
        raise ValueError("Checked takes differ from the packed Unity motion library")
elif not out.exists() or data != out.read_bytes():
    out.write_bytes(data)
print(len(data), "bytes")
