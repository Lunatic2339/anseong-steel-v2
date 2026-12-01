# Makes one simplified copy of one generated model, for models the batch script (SourceAssets/ShowcaseLod/decimate.py) can not
# bring down far enough: heaps of loose pieces (wreckage) stop at tens of thousands of triangles because a simplifier can not
# remove a whole loose piece. This one first throws away the smallest loose pieces, then simplifies.
#
#   blender -b --python Tools/showcase-decimate-one.py -- <mesh.obj> <colour.png> <Level> <target triangles> <texture size> [keep fraction] [skin divisions]
#
# Writes <mesh>_<Level>.obj and <mesh>_<Level>.png next to the input, in the same form as decimate.py, so
# ShowcaseLod (Unity) reads them the same way. "keep fraction" is the share of the surface area that must survive
# when loose pieces are dropped (default 0.9). "skin divisions" above 0 wraps the model in one closed skin with cells of
# (largest dimension / divisions) before simplifying; needed for heaps of intersecting pieces.
import bpy, bmesh, math, os, sys

argv = sys.argv[sys.argv.index('--') + 1:]
path, src_tex, level, target, size = argv[0], argv[1], argv[2], int(argv[3]), int(argv[4])
keep_fraction = float(argv[5]) if len(argv) > 5 else 0.9
voxel_div = float(argv[6]) if len(argv) > 6 else 0
name = os.path.splitext(os.path.basename(path))[0]
here = os.path.dirname(os.path.abspath(path))
AXES = dict(forward_axis='NEGATIVE_Z', up_axis='Y')


def image_material(label, image):
    mat = bpy.data.materials.new(label); mat.use_nodes = True
    nodes = mat.node_tree.nodes; tex = nodes.new('ShaderNodeTexImage'); tex.image = image
    bsdf = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    mat.node_tree.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    nodes.active = tex
    return mat


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.obj_import(filepath=path, **AXES)
high = bpy.context.selected_objects[0]
high.data.materials.clear(); high.data.materials.append(image_material('high', bpy.data.images.load(src_tex)))
tris = len(high.data.polygons)

bpy.ops.object.select_all(action='DESELECT')
high.select_set(True); bpy.context.view_layer.objects.active = high
bpy.ops.object.duplicate()
low = bpy.context.selected_objects[0]; bpy.context.view_layer.objects.active = low

bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.remove_doubles(threshold=max(high.dimensions) * 2e-5)
bpy.ops.object.mode_set(mode='OBJECT')

# loose pieces, largest surface first; keep them until the wanted share of the area is covered
bm = bmesh.new(); bm.from_mesh(low.data); bm.faces.ensure_lookup_table()
seen = set(); islands = []
for f in bm.faces:
    if f.index in seen:
        continue
    stack = [f]; seen.add(f.index); faces = []
    while stack:
        g = stack.pop(); faces.append(g)
        for e in g.edges:
            for h in e.link_faces:
                if h.index not in seen:
                    seen.add(h.index); stack.append(h)
    islands.append((sum(x.calc_area() for x in faces), faces))
islands.sort(key=lambda t: -t[0])
total = sum(a for a, _ in islands); run = 0.0; drop = []
for i, (a, faces) in enumerate(islands):
    if run >= total * keep_fraction:
        drop.extend(faces)
    run += a
bmesh.ops.delete(bm, geom=drop, context='FACES')
bm.to_mesh(low.data); bm.free()
after_drop = len(low.data.polygons)

# a heap of pieces that poke through each other can not be simplified edge by edge (it stops far above the target).
# Wrapping it in one closed skin first ("voxel remesh") gives the simplifier a clean surface; fine for a copy only seen from far away.
if voxel_div > 0:
    rm = low.modifiers.new('skin', 'REMESH'); rm.mode = 'VOXEL'; rm.voxel_size = max(high.dimensions) / voxel_div
    bpy.ops.object.modifier_apply(modifier=rm.name)

flat = low.modifiers.new('planar', 'DECIMATE'); flat.decimate_type = 'DISSOLVE'; flat.angle_limit = math.radians(8.0)
bpy.ops.object.modifier_apply(modifier=flat.name)
tri = low.modifiers.new('tri', 'TRIANGULATE'); bpy.ops.object.modifier_apply(modifier=tri.name)
after_flat = len(low.data.polygons)
if after_flat > target:
    mod = low.modifiers.new('decimate', 'DECIMATE'); mod.ratio = target / after_flat; mod.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=mod.name)

bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.lightmap_pack(PREF_CONTEXT='ALL_FACES', PREF_PACK_IN_ONE=True, PREF_NEW_UVLAYER=False, PREF_BOX_DIV=12, PREF_MARGIN_DIV=0.15)
bpy.ops.object.mode_set(mode='OBJECT')
for p in low.data.polygons:
    p.use_smooth = False

target_img = bpy.data.images.new(name + '_' + level, size, size, alpha=False)
low.data.materials.clear(); low.data.materials.append(image_material('low', target_img))
scene = bpy.context.scene; scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = 1
bake = scene.render.bake; bake.use_selected_to_active = True; bake.use_pass_direct = False; bake.use_pass_indirect = False; bake.use_pass_color = True
extent = max(high.dimensions); bake.cage_extrusion = extent * 0.01; bake.max_ray_distance = extent * 0.03; bake.margin = 2
bpy.ops.object.select_all(action='DESELECT'); high.select_set(True); low.select_set(True); bpy.context.view_layer.objects.active = low
bpy.ops.object.bake(type='DIFFUSE')
target_img.filepath_raw = os.path.join(here, name + '_' + level + '.png'); target_img.file_format = 'PNG'; target_img.save()

bpy.ops.object.select_all(action='DESELECT'); low.select_set(True); bpy.context.view_layer.objects.active = low
bpy.ops.wm.obj_export(filepath=os.path.join(here, name + '_' + level + '.obj'), export_selected_objects=True, export_materials=False,
                      export_triangulated_mesh=True, export_normals=True, export_uv=True, **AXES)
print('LOD-ONE', name, level, 'triangles', tris, 'loose pieces', len(islands), '-> after dropping small pieces', after_drop, '-> planar', after_flat, '->', len(low.data.polygons), 'texture', size)
