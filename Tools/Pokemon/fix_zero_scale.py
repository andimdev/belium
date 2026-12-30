# Huesos que un clip del .blend trae con escala 0 de principio a fin (el .gfbanm no guardaba su escala y el importador puso 0): la malla que mueven
# desaparece. En pm0399 eran la nariz y las mandíbulas: 24 clips sin hocico. Pone 1 en memoria, sin guardar el .blend, y ejecuta fix_scaled_chain.py,
# que vuelve a hornear esos huesos en el .glb:
#   blender -b pmXXXX.blend --python Tools/Pokemon/fix_zero_scale.py -- <in.glb> <out.glb> <texto hueso> <hueso base> [--rest-unkeyed]
# Solo corrige huesos cuyas tres escalas son 0 en todas sus claves; los que las animan (parpadeo, partes que se esconden y vuelven) no cambian.
import bpy, os

fixed = {}
for act in bpy.data.actions:
    if not act.layers: continue
    for bag in act.layers[0].strips[0].channelbags:
        curves = {}
        for f in bag.fcurves:
            if f.data_path.endswith(".scale"): curves.setdefault(f.data_path.split('"')[1], []).append(f)
        for bone, fs in curves.items():
            if "_mesh" in bone or "lod" in bone or "var_vis" in bone: continue  # huesos de visibilidad: su 0 es a propósito
            if len(fs) == 3 and all(abs(k.co[1]) < 1e-6 for f in fs for k in f.keyframe_points):
                for f in fs:
                    for k in f.keyframe_points: k.co[1] = k.handle_left[1] = k.handle_right[1] = 1.0
                    f.update()
                fixed.setdefault(act.name, []).append(bone)
for name, bones in sorted(fixed.items()): print("ESCALA 0→1", name, bones if len(bones) < 8 else f"{len(bones)} huesos")
path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "fix_scaled_chain.py")
exec(compile(open(path, encoding="utf-8").read(), path, "exec"))
