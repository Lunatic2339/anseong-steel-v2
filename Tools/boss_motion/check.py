"""Check all evaluated meshes at 60 fps. -- probe computes ground offsets."""

import json
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

root = Path(__file__).resolve().parents[2]
work = root / "Game/Logs/BossNew01"
art = root / "SourceAssets/BossMotion/01"
probe = "probe" in sys.argv
clip = sys.argv[sys.argv.index("--clip") + 1] if "--clip" in sys.argv else None
if clip:
    work = root / "Game/Logs/Foundry" / clip
    art = root / "SourceAssets/BossMotion/Foundry"
bpy.ops.wm.open_mainfile(
    filepath=str(
        art / (clip + ".blend")
        if clip
        else work / "draft.blend"
        if probe
        else art / "Pattern01.blend"
    ),
    load_ui=False,
)
scene = bpy.context.scene
poses = json.loads((work / "take.json").read_text())["poses"]
assert len(poses) == scene.frame_end + 1
assert all(im.packed_file for im in bpy.data.images if im.source == "FILE" and im.users)
parts = [o for o in scene.objects if o.type == "MESH" and o.name != "Studio floor"]
right = next(o for o in parts if o.name.startswith("Right  |"))
left = next(o for o in parts if o.name.startswith("Left  |"))
body = [o for o in parts if o not in (left, right)]
faces = {}


def measure(obj):
    mesh = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    vertices = mesh.data.vertices
    buf = np.empty(len(vertices) * 3, dtype=np.float32)
    vertices.foreach_get("co", buf)
    if obj not in faces:
        geo = mesh.data
        geo.calc_loop_triangles()
        tri = np.empty(3 * len(geo.loop_triangles), dtype=np.int32)
        geo.loop_triangles.foreach_get("vertices", tri)
        tri = tri.reshape(-1, 3)
        if obj == right:
            # The hand is supposed to meet the grip. Check the exposed blade.
            tri = tri[np.all(-buf[::3][tri] * obj.scale.x > 0.32, axis=1)]
        faces[obj] = tri
    t = np.asarray(mesh.matrix_world)
    return buf.reshape(-1, 3) @ t[:3, :3].T + t[:3, 3]


def hull(obj):
    return BVHTree.FromPolygons(points[obj], faces[obj], all_triangles=True)


gaps = []
hits = []
bounds = []
foot_tracks = []
for f, pose in enumerate(poses, 1):
    scene.frame_set(f)
    points = {o: measure(o) for o in parts}
    skin = np.concatenate([points[o] for o in body])
    full = np.vstack([skin, points[right], points[left]])
    bounds.append([full.min(axis=0), full.max(axis=0)])
    # Calibrate on the underside of each boot. In the air preserve the authored height.
    if f == 1:
        start = full
        soles = [(skin[:, 0] * sign > 0) & (skin[:, 2] < -0.012) for sign in [1, -1]]
        assert all(np.any(ids) for ids in soles)
    gaps.append(
        [
            skin[ids, 2].min() + 0.024 - lift
            for ids, lift in zip(soles, [pose["lift"], pose.get("back", [0, 0, 0])[2]])
        ]
    )
    foot_tracks.append([skin[ids, :2].mean(axis=0) for ids in soles])
    if probe and "quick" in sys.argv:
        continue
    sword = hull(right)
    lo = points[right].min(axis=0)
    hi = points[right].max(axis=0)
    for o in body + [left]:
        if (points[o].max(axis=0) < lo).any() or (points[o].min(axis=0) > hi).any():
            continue
        pairs = sword.overlap(hull(o))
        if pairs:
            hits.append((f, o.name, len(pairs)))

scale = 35000 / 2.537
gaps = np.array(gaps)
tracks = np.array(foot_tracks)
for k, key in enumerate(["lead", "back"]):
    if key in poses[0]:
        nominal = np.array([p[key][:2] for p in poses])
        tracks[:, k] -= nominal - nominal[0]
if probe:
    shifts = tracks - tracks[0]
    offsets = np.column_stack((gaps - 0.00013, shifts.reshape(-1, 4)))
    (work / "sole-offsets.json").write_text(json.dumps(offsets.tolist()))
drift = []
for k, i, j in [(0, 1, len(poses)), (1, 1, len(poses))]:
    first = 2 * (i - 1)
    delta = tracks[first : 2 * j - 1, k] - tracks[first, k]
    drift.append(round(float(np.linalg.norm(delta, axis=1).max() * scale), 3))
summary = {
    "frames": len(poses),
    "seam_mm": float(np.linalg.norm(start - full, axis=1).max() * scale),
    "sole_min_mm": (gaps.min(axis=0) * scale).tolist(),
    "sole_max_mm": (gaps.max(axis=0) * scale).tolist(),
    "floor_min_mm": float((np.min(np.array(bounds)[:, 0, 2]) + 0.024) * scale),
    "horizontal_drift_mm": drift,
    "clashes": hits,
}
print("RESULT", str(summary)[:760])
print("COUNT", len(hits))
(work / ("probe.json" if probe else "verify.json")).write_text(
    json.dumps(summary, indent=2)
)
if not probe:
    assert max(drift) < 15 and (
        clip in ("hurt", "break", "arrival", "fall", "wake", "clash", "collapse")
        or summary["seam_mm"] < 1
    )
    assert (
        gaps.min() > 0
        and gaps.max() * scale < 5
        and summary["floor_min_mm"] > 0
        and not hits
    )
