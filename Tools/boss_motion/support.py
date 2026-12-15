"""Two-handed walking guard. Uses the same palm and prop coordinates as bake.py."""

from math import radians

from mathutils import Quaternion, Vector


def _xyz(v):
    return Vector((v[0], -v[1], v[2]))


def _edge(u, v):
    return (v - u * v.dot(u)).normalized()


def apply(v, weight, grip=None, axis=None, roll=None):
    """Return controls and off-hand axes for the Blender IK pass.

    For an authored action supply the prop origin, blade direction and edge
    reference (x, advance, z). That mode retains the keyed torso and shoulders.
    """
    if weight <= 0.0:
        return v, None, None
    pose = list(v)
    if grip is None:
        side, adv, height, _, twist, lean = v[:6]
        swing = twist + 12.0
        turn = swing * 0.004
        # A guard carried high enough for the body to be visible under the blade.
        u = Vector((-0.421 + turn, -0.463, 0.784)).normalized()
        edge = _edge(u, Vector((0.283, -0.894, -0.364)))
        edge = Quaternion(u, radians(-35)) @ edge
        grip = Vector((side - 0.017 + turn, -adv - 0.704 - 0.002 * lean, height + 0.309 + turn * 0.5))
        pose[4] = -4 + swing * 0.67
        pose[21:26] = (33, -3, -0.644, 34, -5)
    else:
        grip = _xyz(grip)
        u = _xyz(axis).normalized()
        edge = _edge(u, _xyz(roll))
    brace = Quaternion(u, radians(-72)) @ edge
    main = grip - 0.16 * edge - 0.073 * u.cross(edge)
    # The supporting palm cups the pommel. The local hand axes mirror at the wrist.
    off = grip - 0.231 * u - 0.16 * brace + 0.073 * u.cross(brace)
    pose[9:21] = (*_xyz(main), *_xyz(u), *_xyz(edge), *_xyz(off))
    return [x + (y - x) * weight for x, y in zip(v, pose)], _xyz(u), _xyz(brace)
