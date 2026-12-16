"""Sample walk, ready, cross or lunge at 60 Hz. Report at 30 Hz frame numbers."""

import argparse
import json
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree


def mesh(obj):
    return obj.evaluated_get(bpy.context.evaluated_depsgraph_get())


def triangles(obj):
    data = mesh(obj).data
    data.calc_loop_triangles()
    buf = np.empty(3 * len(data.loop_triangles), dtype=np.int32)
    data.loop_triangles.foreach_get("vertices", buf)
    return buf.reshape(-1, 3)


def points(obj):
    evaluated = mesh(obj)
    vertices = evaluated.data.vertices
    buf = np.empty(3 * len(vertices), dtype=np.float32)
    vertices.foreach_get("co", buf)
    world = np.asarray(evaluated.matrix_world)
    return buf.reshape(-1, 3) @ world[:3, :3].T + world[:3, 3]


def hand_faces(gloves):
    # Mesh 13 includes two triangles from the left pinky. Split by dominant bone.
    hands = [[], []]
    offset = 0
    for obj in gloves:
        names = ["_l_" in group.name for group in obj.vertex_groups]
        owners = np.array(
            [names[max(v.groups, key=lambda g: g.weight).group] for v in obj.data.vertices]
        )
        faces = triangles(obj)
        sides = owners[faces]
        assert np.all(sides == sides[:, :1]), obj.name
        for hand, group in enumerate(hands):
            group.append(faces[sides[:, 0] == hand] + offset)
        offset += len(owners)
    return [np.concatenate(group) for group in hands]


def hull(vertices, faces):
    return BVHTree.FromPolygons(vertices, faces, all_triangles=True)


def check(clip):
    root = Path(__file__).resolve().parents[2]
    work = root / "Game/Logs/Foundry" / clip
    path = root / "SourceAssets/BossMotion/Foundry" / (clip + ".blend")
    bpy.ops.wm.open_mainfile(filepath=str(path), load_ui=False)
    scene = bpy.context.scene
    total = len(json.loads((work / "take.json").read_text())["poses"])
    assert total == scene.frame_end + 1 and scene.render.fps == 60
    gloves = [scene.objects[str(i)] for i in (12, 13, 14, 15)]
    sword = next(o for o in scene.objects if o.name.startswith("Right  |"))
    armor = next(o for o in scene.objects if o.name.startswith("Left  |"))
    hands = hand_faces(gloves)
    blade, mount = triangles(sword), triangles(armor)
    # Only the handle and pommel can intersect the armored hands. The guard
    # begins at 0.19 model units along the prop's negative local X axis.
    distance = np.array([-v.co.x * sword.scale.x for v in sword.data.vertices])
    grip = distance[blade].min(axis=1) < 0.19
    first, last = (161, 363) if clip == "cross" else (1, total)
    if clip == "lunge":
        last = 197
    assert last <= total
    contacts = []
    failures = []
    for sample in range(first, last + 1):
        scene.frame_set(sample)
        frame = 1 + (sample - 1) / 2
        vertices = np.concatenate([points(o) for o in gloves])
        right, left = [hull(vertices, faces) for faces in hands]
        prop, cannon = hull(points(sword), blade), hull(points(armor), mount)
        clashes = {
            "gloves": right.overlap(left),
            "sword_armor": prop.overlap(cannon),
            "right_armor": right.overlap(cannon),
            "left_armor": left.overlap(cannon),
        }
        errors = [name for name, pairs in clashes.items() if pairs]
        for name, hand in (("right", right), ("left", left)):
            contact = grip[[i for i, _ in prop.overlap(hand)]]
            if not contact.all():
                errors.append(name + "_guard_or_blade")
            if contact.any():
                if name == "left":
                    contacts.append(frame)
            elif (name == "right" or clip in ("walk", "ready")
                  or (clip == "cross" and 105 <= frame <= 160)
                  or (clip == "lunge" and frame <= 78)):
                errors.append(name + "_missing_grip")
        if errors:
            failures.append({"frame": frame, "errors": errors})
    report = {
        "clip": clip,
        "samples": last - first + 1,
        "support_frames": contacts,
        "failures": failures,
    }
    (work / "grip.json").write_text(json.dumps(report, indent=2))
    print(
        "GRIP", clip, report["samples"], "samples,", len(contacts), "supported,", len(failures), "failed"
    )
    if failures:
        raise RuntimeError(f"Grip regression in {clip}: {failures[:3]}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--clip", required=True, choices=("walk", "ready", "cross", "lunge"))
    check(parser.parse_args(sys.argv[sys.argv.index("--") + 1 :]).clip)
