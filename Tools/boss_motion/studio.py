"""Full-body reference view. Frame the entire moving mesh, use a single fixed camera."""

from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

root = Path(__file__).resolve().parents[2]
art = root / "SourceAssets/BossMotion/01"
work = root / "Game/Logs/BossNew01"
bpy.ops.wm.open_mainfile(filepath=str(art / "Pattern01.blend"), load_ui=False)
scene = bpy.context.scene
cam = scene.camera
out = work / "studio"
out.mkdir(exist_ok=True)
preferences = bpy.context.preferences.addons["cycles"].preferences
if "OPTIX" in {item[0] for item in preferences.get_device_types(bpy.context)}:
    preferences.compute_device_type = "OPTIX"
    preferences.get_devices()
    for device in preferences.devices:
        device.use = device.type == "OPTIX"
    if any(d.use for d in preferences.devices):
        scene.cycles.device = "GPU"
scene.cycles.samples = 8
scene.render.resolution_x = 1080
scene.render.resolution_y = 864
scene.cycles.use_adaptive_sampling = False
scene.cycles.use_animated_seed = False
scene.cycles.seed = 26
scene.render.use_persistent_data = True

meshes = [o for o in scene.objects if o.type == "MESH" and o.name != "Studio floor"]
cam.rotation_euler = (-Vector((-6.8, -6, 1.35))).to_track_quat("-Z", "Y").to_euler()
scene.frame_set(1)
view = cam.matrix_world.inverted()
limits = []
for f in range(1, scene.frame_end + 1, 3):
    scene.frame_set(f)
    graph = bpy.context.evaluated_depsgraph_get()
    for obj in meshes:
        mesh = obj.evaluated_get(graph)
        vertices = mesh.data.vertices
        buf = np.empty(len(vertices) * 3, dtype=np.float32)
        vertices.foreach_get("co", buf)
        matrix = np.asarray(view @ mesh.matrix_world)
        projected = buf.reshape(-1, 3) @ matrix[:2, :3].T + matrix[:2, 3]
        limits.extend((projected.max(0), projected.min(0)))
low, high = np.min(limits, axis=0), np.max(limits, axis=0)
center = (low + high) * 0.5
cam.location += cam.rotation_euler.to_matrix() @ Vector((*center, 0))
cam.data.ortho_scale = max((high - low) * [1, 1.25]) * 1.088
print("FRAMING", low, high, cam.location, cam.data.ortho_scale, flush=True)
scene.render.image_settings.file_format = "JPEG"
scene.render.image_settings.quality = 97
for f in range(1, scene.frame_end + 1):
    scene.frame_set(f)
    scene.render.filepath = str(out / f"body-{f:03d}.jpg")
    bpy.ops.render.render(write_still=True)
