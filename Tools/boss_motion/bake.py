"""Bake the selected take on the boss model without loading any animation.
Blender 5.2. Run from the repository root, see README.md.
"""

import json
import math
import sys
from math import radians as d
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

source = Path(__file__).resolve().parent
sys.path.insert(0, str(source))
sys.dont_write_bytecode = True
import support
import travel


# Re-evaluate every curve and IK chain at 60 Hz, including contact transitions.
def sample_index(f):
    return 1 + 2 * (f - 1)


clip = sys.argv[sys.argv.index("--clip") + 1] if "--clip" in sys.argv else None
if clip == "wake":
    import arrival

    spec = arrival.clips()[clip]
elif clip == "ranged":
    import ranged

    spec = ranged.clips()[clip]
elif clip in ("shoulder", "jump"):
    import act_two

    spec = act_two.clips()[clip]
elif clip in ("fall", "hurt", "break", "clash", "collapse"):
    import reactions

    spec = reactions.clips()[clip]
else:
    spec = travel.clips()[clip or "cross"]
END = sample_index(spec["poses"][-1][0])
MARKS = {sample_index(f): label for f, label in spec.get("marks", {}).items()}
for k in ("open", "recover", "wall", "clash", "snap", "drop"):
    if k in spec:
        MARKS[sample_index(spec[k])] = k
for f in spec.get("hits", []):
    MARKS[sample_index(f)] = "Contact"
POSES = [(sample_index(f), *values) for f, *values in spec["poses"]]
STEP = [(sample_index(f), *values) for f, *values in spec["step"]]
root = source.parents[1]
assets = root / "Game/Assets/_Anseong/Art/BossMecha"
work = root / "Game/Logs/BossNew01"
art = root / "SourceAssets/BossMotion/01"
if clip:
    work = root / "Game/Logs/Foundry" / clip
    art = root / "SourceAssets/BossMotion/Foundry"
art.mkdir(exist_ok=True, parents=True)
work.mkdir(exist_ok=True, parents=True)
markers = MARKS.items()
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = 60
scene.frame_start = 1
scene.frame_end = END - 1
scene.render.fps_base = 1
for f, name in markers:
    scene.timeline_markers.new(name, frame=f)
bpy.ops.import_scene.fbx(
    filepath=str(assets / "BossMecha.fbx"), use_anim=False, use_image_search=False
)
arm = next(o for o in scene.objects if o.type == "ARMATURE")
bones = arm.data.bones
pose = arm.pose.bones
assert len(bones) == 145 and arm.animation_data is None
W = arm.matrix_world.copy()
V = Vector
X = V((1, 0, 0))
Y = V((0, 1, 0))
Z = V((0, 0, 1))
F = -Y


def q(axis, ang):
    return Quaternion(axis, d(ang))


def basis(a, b):
    a = a.normalized()
    c = a.cross(b).normalized()
    b = c.cross(a)
    return Matrix((a, b, c)).transposed().to_quaternion()


def align(a, b, c, e):
    return basis(c, e) @ basis(a, b).inverted()


def name(prefix):
    return next(
        b.name
        for b in bones
        if b.name.startswith(prefix + "_") and not b.name.endswith("Compensation")
    )


P = {b.name: W @ b.head_local for b in bones}
Q = {b.name: (W @ b.matrix_local).to_quaternion() for b in bones}
hip = name("root_x")
head = name("head_x")
sp = [name("spine_0" + str(i)) for i in range(1, 6)]
neck = name("c_subneck")
sides = {}
for s, t in [(1, "l"), (-1, "r")]:
    sides[s] = [
        name(prefix + "_" + t)
        for prefix in [
            "thigh_stretch",
            "leg_stretch",
            "foot",
            "shoulder",
            "arm_stretch",
            "forearm_stretch",
            "hand",
            "middle1_base",
            "pinky1_base",
        ]
    ]


def controller(n, fields, keytable):
    o = bpy.data.objects.new(n, None)
    scene.collection.objects.link(o)
    o.hide_render = True
    o.hide_set(True)
    for frame, *values in keytable:
        for field, v in zip(fields, values):
            o[field] = float(v)
            o.keyframe_insert(data_path='["' + field + '"]', frame=frame, group=n)
    a = o.animation_data.action
    for fc in a.layers[0].strips[0].channelbag(o.animation_data.action_slot).fcurves:
        fc.auto_smoothing = "CONT_ACCEL"
        for k in fc.keyframe_points:
            k.handle_left_type = k.handle_right_type = "AUTO_CLAMPED"
        fc.update()
    return lambda: [o[field] for field in fields]


def ik(a, b, c, A, C, pole):
    x = (a - b).length
    y = (b - c).length
    n = (C - A).normalized()
    dist = (C - A).length
    l = max(0.001, min(dist, x + y - 0.00015))
    h = (l * l + x * x - y * y) / (2 * l)
    r = max(0, x * x - h * h) ** 0.5
    B = A + n * h + (pole - n * pole.dot(n)).normalized() * r
    C2 = A + n * l
    rc = (b - a).cross(c - b).normalized()
    tc = (B - A).cross(C2 - B).normalized()
    return align(b - a, rc, B - A, tc), align(c - b, rc, C2 - B, tc), dist - x - y, C2


prev = {}
angles = []
traj = []


def key(n, delta, parent=None):
    rot = (
        Q[n].inverted() @ (parent.inverted() if parent else Quaternion()) @ delta @ Q[n]
    )
    if n in prev:
        rot.make_compatible(prev[n])
        angles.append((math.degrees(prev[n].rotation_difference(rot).angle), frame, n))
    prev[n] = rot.copy()
    b = pose[n]
    b.rotation_mode = "QUATERNION"
    b.rotation_quaternion = rot
    b.keyframe_insert(data_path="rotation_quaternion", frame=frame, group=n)


def tup(v):
    return [round(x, 6) for x in v]


def to_q(q):
    return [round(t, 8) for t in [q.x, q.y, q.z, q.w]]


def dot_hand(u, b):
    return (b - u * b.dot(u)).normalized()


def vpos(b):
    return W @ pose[b].head


def fromvec(p):
    return V((p[0], -p[1], p[2]))


channels = [
    "pelvisX",
    "pelvisF",
    "height",
    "yaw",
    "twist",
    "lean",
    "bank",
    "gaze",
    "tilt",
    "R_x",
    "R_f",
    "R_z",
    "propX",
    "propF",
    "propZ",
    "rollX",
    "rollF",
    "rollZ",
    "L_x",
    "L_f",
    "L_z",
    "Rshoulder",
    "Rlift",
    "Relbow",
    "Lshoulder",
    "Llift",
]
assert all(len(r) == len(channels) + 1 for r in POSES)
keys = controller("01 | Torso and arms", channels, POSES)
foot = controller("02 | Lead foot", ["width", "advance", "lift"], STEP)


def ramp(f, a, b):
    u = max(0.0, min(1.0, (f - a) / (b - a)))
    return u * u * (3 - 2 * u)


# Both wrists follow a single keyed grip during the second beat. The support
# hand closes on the recovery from the sweep and comes off with the rebound.
if clip == "cross":
    raise_grip = controller(
        "03 | Shared grip",
        ["side", "reach", "height", "pitch", "angle", "collar"],
        [(sample_index(i), *k) for i, *k in [
            (81,-.29,.78,1.56, -7,  .57,  0),
            (91,-.18,.72,1.51,  5,  .31, -3),
            (99,-.09,.71,1.63, 26,  .08, -2),
            (109,-.04,.74,1.85,55, -.16,  3),
            (118, .00,.63,2.15,86, -.23, 12),
            (130,-.02,.46,2.46,117,-.19, 20),
            (135,-.03,.44,2.49,121,-.15, 22),
            (140,-.03,.49,2.43,110,-.11, 21),
            (144,-.04,.61,2.31, 87,-.08, 18),
            (148,-.06,.79,2.01, 44,-.06, 12),
            (151,-.08,.91,1.76,  6,-.04,  6),
            (154,-.08,.91,1.69,  0,-.03,  4),
            (157,-.09,.89,1.78, 11,-.11,  6),
            (162,-.13,.79,2.04, 47,-.24, 13),
            (168,-.24,.63,2.09, 58,-.44, 11),
            (182,-.36,.42,1.71, 21,-.80,  6),
        ]],
    )

if clip == "lunge":
    # A low, two-handed draw. First the mass sinks, then the chassis surges
    # ahead of the blade. Keep the point low until the last third of travel.
    low_grip = controller(
        "03 | Low carry",
        ["side","reach","height","aimX","aimF","aimZ","edgeX","edgeF","edgeZ","twist","shrug"],
        [(sample_index(i), *k) for i, *k in [
            (1,-.033,.714,.301,-.433,.458,.776,-.259,.762,-.594,-6.68,-3),
            (12,-.070,.760,.314,-.509,.582,.635,-.125,.686,-.738,-5,-2),
            (23,-.122,.815,.255,-.623,.736,.265, .136,.433,-.881,-9,-3),
            (35,-.211,.733,.192,-.838,.528,-.129,.329,.267,-.91,-15,-6),
            (43,-.258,.620,.131,-.921,.323,-.179,.238,.362,-.91,-18,-8),
            (50,-.268,.591,.113,-.927,.313,-.182,.159,.404,-.898,-20,-9),
            (57,-.252,.657,.143,-.876,.444,-.181,.08,.501,-.877,-18,-8),
            (61,-.209,.771,.209,-.727,.676,-.105,.184,.435,-.855,-12,-4),
            (66,-.11,.829,.364,-.252,.961,.119,.52,.239,-.8,-4,1),
            (70,-.017,.836,.524,.356,.921,.204,.696,-.113,-.639,1,5),
            (73,.033,.81,.56,.539,.814,.219,.713,-.261,-.556,4,7),
            (76,.031,.79,.562,.498,.852,.149,.676,-.221,-.671,3,6),
            (82,-.12,.809,.446,-.127,.99,-.054,.481,.024,-.866,-1,2),
            (89,-.267,.71,.295,-.48,.838,-.241,.27,.116,-.947,-9,-4),
            (99,-.361,.523,.174,-.66,.69,-.30,.05,.13,-.987,-13,-7),
        ]],
    )


def carry(v, f):
    weight = float(clip in ("walk", "back", "left", "right", "boost", "ready"))
    prop = ()
    if clip == "wake":
        weight = ramp(f, 122, 162)
    elif clip == "arrival":
        weight = ramp(f, 34, 58)
    elif clip == "hurt":
        weight = ramp(f, 40, 65)
    elif clip in ("break", "clash"):
        # Regrip before the cut back to the cockpit and the forward boost.
        weight = ramp(f, 386, 463) if clip == "clash" else ramp(f, 192, 223)
    elif clip == "cross" and 81 <= f <= 182:
        weight = ramp(f, 81, 100) * (1 - ramp(f, 163, 182))
        x, y, z, pitch, angle, shrug = raise_grip()
        pitch = d(pitch)
        c, s = math.cos(pitch), math.sin(pitch)
        prop = ((v[0]+x,v[1]+y,z), (angle,c,s), (.1,s,-c))
        v = list(v)
        for i, key_value in [(4, .25*v[4]), (21, 34), (22, shrug),
                             (23,-.52), (24, 35), (25, shrug)]:
            v[i] += (key_value-v[i])*weight
    elif clip == "lunge" and f <= 99:
        x, y, z, *k = low_grip()
        prop = ((v[0]+x, v[1]+y, v[2]+z), k[:3], k[3:6])
        weight = 1 - ramp(f, 78, 99)
        v = list(v)
        for i, value in [(4,k[6]),(21,33),(22,k[7]),(23,-.644),(24,34),(25,k[7]-2)]:
            v[i] += (value - v[i])*weight
        if f < 9:
            # Meet the exact shared ready pose at the seam.
            w = ramp(f, 1, 9)
            normal = support.apply(keys(), 1)
            loaded = support.apply(v, 1, *prop)
            return (1., *([a+(b-a)*w for a,b in zip(p,q)] for p,q in zip(normal, loaded)))
    elif clip in ("cross", "lunge"):
        weight = 1 - ramp(f, 15, 40)
        weight += ramp(f, (END+1)*.5-32, (END+1)*.5)
    elif clip in ("ranged", "jump", "shoulder"):
        weight = 1 - ramp(f, 1, 21) + ramp(f, (END+1)*.5-23, (END+1)*.5)
    return (weight, *support.apply(v, weight, *prop))


poses = []
reach = []
offsets = [[0, 0, 0, 0, 0, 0]] * END
if "plant" in sys.argv:
    offsets = json.loads((work / "sole-offsets.json").read_text())
for frame in range(1, END + 1):
    scene.frame_set(frame)
    v = keys()
    f = (frame + 1) * 0.5
    weight, v, support_axis, support_edge = carry(v, f)
    side, adv, height, yaw, twist, lean, bank, look, dip = v[:9]
    col, fore, lift = foot()
    back = (0.565, -0.242, 0.0)
    if "direction" in spec:
        (col, fore, lift), back = travel.gait((frame + 1) * 0.5, *spec["direction"])
    elif clip == "boost":
        (col, fore, lift), back = travel.boost_feet((frame + 1) * 0.5)
    hp = V((side, -adv, height))
    turn = q(Z, twist)
    base = q(Z, yaw) @ q(X, lean * 0.24) @ q(Y, bank * 0.42)
    key(hip, base)
    b = pose[hip]
    b.location = (Q[hip].inverted() @ (hp - P[hip])) / W.to_scale().x
    b.keyframe_insert(data_path="location", frame=frame, group=hip)
    A = hp.copy()
    R = base
    last = hip
    for n, m in zip(sp, [0.17, 0.40, 0.66, 0.86, 1.0]):
        A += R @ (P[n] - P[last])
        rot = (
            q(Z, yaw + (twist - yaw) * m)
            @ q(X, lean * (0.24 + 0.76 * m))
            @ q(Y, bank * (0.42 + 0.58 * m))
        )
        key(n, rot, R)
        last = n
        R = rot
    chest = q(Z, look) @ q(X, dip) @ q(Y, bank * 0.32)
    midNeck = R.slerp(chest, 0.6)
    key(neck, midNeck, R)
    key(head, chest, midNeck)

    errors = []
    for sign, bs in sides.items():
        th, sh, ft, cl, upper, lower, hand, middle, pinky = bs
        hipPos = hp + base @ (P[th] - P[hip])
        if sign > 0:
            ftPos = V((col, -fore, 0.173451 + lift - offsets[frame - 1][0]))
            footRot = q(Z, 3.3)
            collar, shrug, xyz, pole = v[24], v[25], v[18:21], (0.78, -0.43, -0.44)
        else:
            ftPos = V((-back[0], -back[1], 0.176575 + back[2] - offsets[frame - 1][1]))
            footRot = q(Z, -11.3)
            collar, shrug, xyz, pole = v[21], v[22], v[9:12], (-0.89, -0.47, v[23])
        # Keep the knees tracking over the toes during travel. The wider
        # asymmetric braced stance belongs to the attack and recovery takes.
        knee_out = 0.38
        if "direction" in spec:
            knee_out = 0.19 if spec["direction"][0] else 0.095
            footRot = q(Z, sign * 2.0)
        # In stance, compensate for the residual skin weights on the rigid boots.
        k = 2 if sign > 0 else 4
        ftPos.x -= offsets[frame - 1][k]
        ftPos.y -= offsets[frame - 1][k + 1]
        leg1, leg2, err, actual = ik(
            P[th], P[sh], P[ft], hipPos, ftPos, F + X * (sign * knee_out)
        )
        key(th, leg1, base)
        key(sh, leg2, leg1)
        key(ft, footRot, leg2)
        errors.append(err)
        collar0 = A + R @ (P[cl] - P[last])
        cr = turn @ q(Z, -sign * collar) @ q(Y, -sign * shrug) @ q(X, lean * 0.4)
        shoulder = collar0 + cr @ (P[upper] - P[cl])
        key(cl, cr, R)
        wrist = fromvec(xyz)
        ar1, ar2, err, actual = ik(
            P[upper], P[lower], P[hand], shoulder, wrist, fromvec(pole)
        )
        a = (P[middle] - P[pinky]).normalized()
        b = (P[middle] - P[hand]).normalized()
        axis = (ar2 @ (P[hand] - P[lower])).normalized()
        if sign < 0:
            u = fromvec(v[12:15]).normalized()
            edge = dot_hand(u, fromvec(v[15:18]))
            wr = align(a, b, u, edge)
            g = actual + edge * 0.16 + u.cross(edge) * 0.073
            traj.append([frame] + tup(g) + tup(u) + tup(edge))
        else:
            localz = (P[hand] - P[lower]).normalized()
            down = dot_hand(axis, turn @ V((1, 0.08, -0.47)))
            ar2 = align(localz, dot_hand(localz, -Z), axis, down)
            padding = .006 + .054 * weight if clip else 0.0
            cannon = actual - axis * (1.5 / 13.8) + down * (2.1 / 13.8 + padding)
            if clip == "cross":
                # Tuck the forearm plate clear of the right glove as both wrists roll.
                cannon -= axis * (.045 * ramp(f, 138, 148) * (1 - ramp(f, 161, 171)))
            cannonF = axis.copy()
            cannonU = -down
            if clip == "lunge":
                # Rotate the housing around its mount as the two wrists cross.
                mount_roll = 45 * ramp(f, 58, 66) * (1 - ramp(f, 76, 85))
                outer = q(axis, mount_roll) @ down
                cannon += (outer - down) * (2.1 / 13.8 + padding)
                cannonU = -outer
            # Keep roll tied to the forearm when it passes through vertical.
            tangent = axis.cross(down).normalized()
            if frame == 1:
                home = dot_hand(axis, Z + X * 0.08)
                roll = math.atan2(axis.dot(tangent.cross(home)), tangent.dot(home))
            angle = roll
            # The initial forearm of every attack defines the same palm roll.
            # Use that reference at the open-pose seam, then let the glove
            # turn back to the local reaction track as the elbow swings out.
            if clip in ("hurt", "break", "clash", "fall", "collapse"):
                angle = d(36.945) + (roll - d(36.945)) * ramp(f, 3, 24)
            blade = Quaternion(axis, angle) @ tangent
            wr = align(a, b, blade, axis)
            if weight > 0.0:
                hold = align(a, b, fromvec(support_axis), fromvec(support_edge))
                wr = wr.slerp(hold, weight)
        errors.append(err)
        key(upper, ar1, cr)
        key(lower, ar2, ar1)
        key(hand, wr, ar2)
        if frame in [1, END]:
            for joint in ["pinky", "middle", "ring", "index", "thumb"]:
                for j in range(1, 4):
                    bn = next(
                        (
                            k
                            for k in pose
                            if k.name.startswith(
                                joint + str(j) + "_" + ("l" if sign > 0 else "r") + "_"
                            )
                        ),
                        None,
                    )
                    if not bn:
                        continue
                    bend = (
                        [56, 59, 47][j - 1] if joint != "thumb" else [20, 20, 22][j - 1]
                    )
                    bn.rotation_mode = "QUATERNION"
                    bn.rotation_quaternion = (
                        Q[bn.name].inverted() @ q(a, bend * (-sign)) @ Q[bn.name]
                    )
                    bn.keyframe_insert(
                        data_path="rotation_quaternion", frame=frame, group="Fingers"
                    )
    bpy.context.view_layer.update()
    states = []
    for b in bones:
        n = b.name
        if n.endswith("Compensation"):
            continue
        delta = (W @ pose[n].matrix).to_quaternion() @ Q[n].inverted()
        states.append({"name": n, "p": tup(vpos(n)), "q": to_q(delta)})
    poses.append(
        {
            "lift": lift,
            "lead": [col, -fore],
            "back": [-back[0], -back[1], back[2]],
            "states": states,
            "grip": tup(g),
            "axis": tup(u),
            "edge": tup(edge),
            "mount": tup(cannon),
            "mountF": tup(cannonF),
            "mountU": tup(cannonU),
        }
    )
    reach.append(errors)

arm.animation_data.action.name = clip or "01 | Pressure and release"
scene.frame_set(1)
print(
    "MAX extension (left leg, left arm, right leg, right arm)",
    [(round(max(e), 4), 1 + int(np.argmax(e))) for e in zip(*reach)],
)
print("ROTATION", sorted(angles, reverse=True)[:9])
print(
    "WORST for each joint family",
    [
        (b, max([round(angle, 2) for angle, _, n in angles if b in n], default=0))
        for b in [
            "hand_r",
            "arm_stretch_r",
            "forearm_stretch_r",
            "hand_l",
            "forearm_stretch_l",
            "leg_stretch",
        ]
    ],
)
(work / "reach.json").write_text(json.dumps(reach, default=float))
(work / "take.json").write_text(
    json.dumps({"poses": poses}, default=float), encoding="utf8"
)
if clip:
    meta = {k: v for k, v in spec.items() if k not in ("poses", "step", "marks")}
    meta["duration"] = (END - 1) / 60
    (work / "timing.json").write_text(json.dumps(meta))
for a, b in (
    zip(poses[0]["states"], poses[-1]["states"])
    if not clip
    or clip not in ("arrival", "fall", "break", "hurt", "wake", "clash", "collapse")
    else []
):
    assert np.allclose(a["p"], b["p"], atol=1e-5)
    assert abs(Quaternion(a["q"]).dot(Quaternion(b["q"]))) > 0.99999
# Supplied prop, animated separately. No change to the model or its skeleton.
bpy.ops.import_scene.fbx(
    filepath=str(assets / "Sword/BossSword.fbx"), use_anim=False, use_image_search=False
)
scene.render.fps = 60
scene.render.fps_base = 1
prop = next(o for o in bpy.context.selected_objects if o.type == "MESH")
prop.data.transform(prop.matrix_world)
prop.parent = None
prop.matrix_world = Matrix.Identity(4)
prop.data.transform(Matrix.Translation(V((-0.704, 0, -0.006))))
prop.scale = (1.151,) * 3
prop.name = "Prop 쨌 preview only"


def mat(tex, title):
    m = bpy.data.materials.new(title)
    m.use_nodes = True
    t = m.node_tree.nodes.new(type="ShaderNodeTexImage")
    t.image = bpy.data.images.load(str(tex), check_existing=True)
    m.node_tree.links.new(
        t.outputs["Color"],
        m.node_tree.nodes.get("Principled BSDF").inputs["Base Color"],
    )
    m.node_tree.nodes.active = t
    return m


prop.data.materials.clear()
prop.data.materials.append(mat(assets / "Sword/BossSword_base_color.png", "Boss prop"))
prop.rotation_mode = "QUATERNION"
prior = None
for k in traj:
    f = k[0]
    prop.location = k[1:4]
    r = align(-X, -Z, V(k[4:7]), V(k[7:10]))
    if prior:
        r.make_compatible(prior)
    prop.rotation_quaternion = r
    prior = r.copy()
    for path in ["location", "rotation_quaternion"]:
        prop.keyframe_insert(data_path=path, frame=f)
for o in scene.objects:
    if o.type != "MESH" or o == prop:
        continue
    for slot in o.material_slots:
        m = slot.material
        if m and m.node_tree:
            nodes = m.node_tree.nodes
            imgs = [t for t in nodes if t.type == "TEX_IMAGE" and t.image]
            if imgs:
                t = imgs[0]
                m.node_tree.nodes.active = t
                for node in list(nodes):
                    if (
                        node.type != "BSDF_PRINCIPLED"
                        and node.type != "OUTPUT_MATERIAL"
                        and node != t
                    ):
                        nodes.remove(node)
                for other in list(nodes):
                    if other != t:
                        nodes.remove(other)
                bs = nodes.new("ShaderNodeBsdfPrincipled")
                out = nodes.new("ShaderNodeOutputMaterial")
                m.node_tree.links.new(bs.outputs[0], out.inputs[0])
                m.node_tree.links.new(t.outputs["Color"], bs.inputs["Base Color"])
                t.location = (-500, 240)
                out.location = (320, 0)
                bs.inputs["Metallic"].default_value = 0.22
                bs.inputs["Roughness"].default_value = 0.49
                bs.inputs["Alpha"].default_value = 1
bpy.ops.import_scene.fbx(
    filepath=str(assets / "Cannon/BossCannon.fbx"),
    use_anim=False,
    use_image_search=False,
)
aux = next(o for o in bpy.context.selected_objects if o.type == "MESH")
aux.data.transform(aux.matrix_world)
aux.parent = None
aux.matrix_world = Matrix.Identity(4)
aux.data.transform(Matrix.Translation(V((0.000697, -0.000422, 0.000647))))
aux.scale = (11 / (13.8 * 1.902087),) * 3
aux.name = "Left  |  BossCannon"
prop.name = "Right  |  BossSword"
aux.data.materials.clear()
aux.data.materials.append(mat(assets / "Cannon/BossCannon_base_color.png", "Arm armor"))
aux.rotation_mode = "QUATERNION"
lastrot = None
for frame, p in enumerate(poses, 1):
    aux.location = p["mount"]
    rot = align(X, Z, V(p["mountF"]), V(p["mountU"]))
    if lastrot:
        rot.make_compatible(lastrot)
    lastrot = rot.copy()
    aux.rotation_quaternion = rot
    for path in ["location", "rotation_quaternion"]:
        aux.keyframe_insert(data_path=path, frame=frame)
for o in [arm, prop, aux]:
    for fc in (
        o.animation_data.action.layers[0]
        .strips[0]
        .channelbag(o.animation_data.action_slot)
        .fcurves
    ):
        for point in fc.keyframe_points:
            point.interpolation = "LINEAR"
for material in list(bpy.data.materials):
    if not material.users:
        bpy.data.materials.remove(material)
for im in list(bpy.data.images):
    if not im.users:
        bpy.data.images.remove(im)
scene.world = bpy.data.worlds.new("Studio")
scene.world.color = (0.34, 0.38, 0.43)
bpy.ops.mesh.primitive_plane_add(size=150, location=(0, 0, -0.024))
ground = bpy.context.object
ground.name = "Studio floor"
m = bpy.data.materials.new("Graphite")
m.diffuse_color = (0.3, 0.345, 0.395, 1)
ground.data.materials.append(m)
bpy.ops.object.camera_add(location=(-9, -8, 4))
cam = bpy.context.object
scene.camera = cam
cam.data.type = "ORTHO"
cam.data.ortho_scale = 6
cam.rotation_euler = (
    (V((0, -0.48, 1.94)) - cam.location).to_track_quat("-Z", "Y").to_euler()
)
for p, energy, size, color in [
    ((-3, -4, 6), 560, 5, (1, 0.92, 0.84)),
    ((4, -2, 4), 280, 3, (0.69, 0.86, 1)),
    ((2, 3, 5), 740, 3, (0.78, 0.94, 1)),
]:
    bpy.ops.object.light_add(type="AREA", location=p)
    o = bpy.context.object
    o.data.energy = energy
    o.data.shape = "DISK"
    o.data.size = size
    o.data.color = color
    o.rotation_euler = (V((0, 0, 1.4)) - o.location).to_track_quat("-Z", "Y").to_euler()
scene.frame_set(1)
bpy.ops.file.pack_all()
bpy.ops.object.select_all(action="DESELECT")
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
arm.show_in_front = False
arm.hide_render = False
arm.data.display_type = "STICK"
for area in bpy.context.screen.areas:
    if area.type == "VIEW_3D":
        v = area.spaces.active
        v.shading.color_type = "TEXTURE"
        v.overlay.show_overlays = False
        v.region_3d.view_rotation = cam.rotation_euler.to_quaternion()
        v.region_3d.view_location = V((0, -0.35, 1.65))
        v.region_3d.view_distance = 5
scene.render.resolution_x = 1600
scene.render.resolution_y = 1000
bpy.context.preferences.filepaths.save_version = 0

scene.render.fps = 60
scene.render.fps_base = 1
scene.frame_start = 1
scene.frame_end = END - 1
s = bpy.context.scene
s.render.engine = "CYCLES"
s.cycles.use_denoising = True
s.cycles.denoiser = "OPENIMAGEDENOISE"
s.cycles.denoising_use_gpu = True
s.cycles.samples = 12
s.cycles.max_bounces = 3
s.cycles.diffuse_bounces = 1
s.cycles.glossy_bounces = 2
s.render.use_persistent_data = True
s.render.image_settings.file_format = "PNG"
s.render.image_settings.color_mode = "RGB"
s.render.image_settings.compression = 30
s.view_settings.view_transform = "AgX"
s.view_settings.look = "AgX - Medium High Contrast"
s.view_settings.exposure = 0.59
s.world.color = (0.46, 0.54, 0.67)
for ob in s.objects:
    if ob.type == "LIGHT":
        ob.data.energy *= 1.08
        if ob.location.y > 0:
            ob.data.energy *= 1.4
    if ob.type == "MESH" and ob.name != "Studio floor":
        for mat in ob.data.materials:
            bs = mat.node_tree.nodes.get("Principled BSDF")
            if bs:
                bs.inputs["Metallic"].default_value = 0.38
                bs.inputs["Roughness"].default_value = 0.395
ground = bpy.data.objects["Studio floor"]
mat = ground.data.materials[0]
mat.use_nodes = True
t = mat.node_tree
nodes = t.nodes
links = t.links
bs = nodes.get("Principled BSDF")
bs.inputs["Roughness"].default_value = 0.71


def node(kind):
    return nodes.new("ShaderNode" + kind)


def mathop(kind, a, b=0):
    n = node("Math")
    n.operation = kind
    for idx, k in enumerate([a, b]):
        if isinstance(k, (float, int)):
            n.inputs[idx].default_value = k
        else:
            links.new(k, n.inputs[idx])
    return n.outputs[0]


co = node("TexCoord").outputs["Object"]
xyz = node("SeparateXYZ")
links.new(co, xyz.inputs[0])
x, y = xyz.outputs[0:2]
r = mathop("SQRT", mathop("ADD", mathop("MULTIPLY", x, x), mathop("MULTIPLY", y, y)))


def stripe(a, f, w):
    return mathop("LESS_THAN", mathop("ABSOLUTE", mathop("SUBTRACT", a, f)), w)


ring = mathop("ADD", stripe(r, 1.43, 0.013), stripe(r, 1.49, 0.003))
grid = mathop(
    "MAXIMUM",
    *[stripe(mathop("FRACT", mathop("MULTIPLY", c, 1.0)), 0.5, 0.0018) for c in (x, y)],
)
tone = mathop(
    "ADD",
    0.221,
    mathop("ADD", mathop("MULTIPLY", ring, 0.116), mathop("MULTIPLY", grid, -0.067)),
)
color = node("MixRGB")
links.new(tone, color.inputs[0])
color.inputs[1].default_value = (0.014, 0.022, 0.029, 1)
color.inputs[2].default_value = (0.35, 0.485, 0.60, 1)
links.new(color.outputs[0], bs.inputs["Base Color"])
cam = s.camera

center = V((-0.28, -0.18, 1.91))
cam.location = center + V((-7, -6, 1.59)).normalized() * 13
cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
cam.data.ortho_scale = 5.75
s.render.resolution_x = 1200
s.render.resolution_y = 960
s.render.filepath = "//shot-"
for area in bpy.context.screen.areas:
    if area.type == "VIEW_3D":
        view = area.spaces.active.region_3d
        view.view_rotation = cam.rotation_euler.to_quaternion()
        view.view_distance = 4.4
        view.view_location = V((0, -0.2, 1.15))
if clip:
    path = art / (clip + ".blend")
elif "plant" in sys.argv:
    assert np.max(reach) < 0
    path = art / "Pattern01.blend"
else:
    path = work / "draft.blend"
bpy.ops.wm.save_as_mainfile(filepath=str(path), relative_remap=True)
