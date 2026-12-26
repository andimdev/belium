# Uso: blender -b pmXXXX.blend --python Tools/Pokemon/render_blender_reference.py -- <carpeta> [prefijo de variante]
# Renders EEVEE de referencia para comparar con Godot (capture_pokemon.gd): desde arriba, 3/4, de frente a los
# ojos y un primer plano de cada material de ojo. Solo mallas visibles en render. No guarda el .blend.
import bpy, mathutils, sys

out = sys.argv[sys.argv.index('--') + 1]
prefix = sys.argv[sys.argv.index('--') + 2] if len(sys.argv) > sys.argv.index('--') + 2 else ''  # p. ej. pm0487_12_00
for o in bpy.data.objects:  # otras variantes fuera del render
    if prefix and o.type == 'MESH' and not o.name.startswith(prefix):
        o.hide_render = True
sc = bpy.context.scene
dg = bpy.context.evaluated_depsgraph_get()

points, eyes = [], {}
for o in bpy.data.objects:
    if o.type != 'MESH' or o.hide_render or o.hide_get():
        continue
    me = o.evaluated_get(dg).to_mesh()
    names = [s.material.name if s.material else '' for s in o.material_slots]
    for p in me.polygons:
        vs = [o.matrix_world @ me.vertices[v].co for v in p.vertices]
        points += vs
        mat = names[p.material_index] if p.material_index < len(names) else ''
        if 'eye' in mat.lower():
            eyes.setdefault(mat, []).extend(vs)

mn = mathutils.Vector([min(p[i] for p in points) for i in range(3)])
mx = mathutils.Vector([max(p[i] for p in points) for i in range(3)])
c = (mn + mx) / 2
size = (mx - mn).length
eye_c = {m: sum(v, mathutils.Vector()) / len(v) for m, v in eyes.items()}
print('INFO bbox', tuple(mn), tuple(mx), 'eyes', {m: tuple(round(x, 4) for x in v) for m, v in eye_c.items()})

cam = bpy.data.cameras.new('ref_cam'); co = bpy.data.objects.new('ref_cam', cam)
sc.collection.objects.link(co); sc.camera = co
li = bpy.data.lights.new('ref_sun', 'SUN'); li.energy = 3
lo = bpy.data.objects.new('ref_sun', li); sc.collection.objects.link(lo); lo.rotation_euler = (0.7, 0.3, 0.6)
sc.world = sc.world or bpy.data.worlds.new('ref_world'); sc.world.use_nodes = True
bg = sc.world.node_tree.nodes.get('Background')
bg.inputs[0].default_value = (0.3, 0.33, 0.38, 1); bg.inputs[1].default_value = 1.0
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items]
sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in engines else 'BLENDER_EEVEE_NEXT'
sc.render.resolution_x = 900; sc.render.resolution_y = 600
sc.render.image_settings.file_format = 'PNG'

def shot(name, pos, target):
    co.location = pos
    co.rotation_euler = (target - pos).to_track_quat('-Z', 'Y').to_euler()
    cam.lens = 50; cam.clip_start = size * 0.001; cam.clip_end = size * 10
    sc.render.filepath = f'{out}/blender_{name}.png'
    bpy.ops.render.render(write_still=True)

shot('top', c + mathutils.Vector((0, 0, size * 1.3)), c)
shot('three_quarter', c + mathutils.Vector((size * 0.6, -size * 0.8, size * 0.5)), c)
if eye_c:
    mid = sum(eye_c.values(), mathutils.Vector()) / len(eye_c)
    out_dir = (mid - c); out_dir.z = 0
    out_dir = out_dir.normalized() if out_dir.length > 1e-6 else mathutils.Vector((0, -1, 0))
    shot('eyes_front', mid + out_dir * size * 0.55, mid)
    for m, e in eye_c.items():
        d = (e - c).normalized()
        shot(f'eye_{m}', e + d * size * 0.25, e)
