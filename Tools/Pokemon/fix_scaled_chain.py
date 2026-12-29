# Corrige en un glb las cadenas de huesos con «Inherit Scale: None» que se encogen o estiran (látigos de Venusaur).
# glTF no guarda ese ajuste: cada hueso hereda la escala del anterior y, al doblarse la cadena, el látigo sale más largo
# y deformado. Aquí los huesos pasan a colgar directamente del hueso base (mismos nombres) con la pose exacta de Blender.
#   blender -b pm0003.blend --python Tools/Pokemon/fix_scaled_chain.py -- <entrada.glb> <salida.glb> <texto en el hueso> <hueso base>
#   p. ej. … -- exported/pm0003.glb Resources/Pokemon/3D/pm0003/pm0003.glb feeler_d spine_02
#   «*» en vez del texto: todos los huesos que cuelgan del base (Spiritomb: … -- <entrada> <salida> "*" waist).
#   --rest-unkeyed al final: además, un hueso sin curvas en la acción se queda en reposo en ese clip. Al exportar dos esqueletos con pistas NLA
#   temporales, el reposo de la hembra de pm0396 salió con el parpadeo de otra acción.
# No guarda el .blend. Repetir si se vuelve a exportar el glb; después, importar en Godot.
import bpy, json, struct, sys
import numpy as np
from mathutils import Matrix

src, dst, key, base = sys.argv[sys.argv.index("--") + 1:][:4]
raw = open(src, "rb").read()
n = struct.unpack("<I", raw[12:16])[0]
g = json.loads(raw[20:20 + n]); blob = bytearray(raw[28 + n:28 + n + g["buffers"][0]["byteLength"]])
nodes = g["nodes"]
parent = {c: i for i, x in enumerate(nodes) for c in x.get("children", [])}
fps = bpy.context.scene.render.fps / bpy.context.scene.render.fps_base


def add(array, kind):
    while len(blob) % 4: blob.append(0)
    data = np.asarray(array, np.float32)
    g["bufferViews"].append({"buffer": 0, "byteOffset": len(blob), "byteLength": data.nbytes})
    acc = {"bufferView": len(g["bufferViews"]) - 1, "componentType": 5126, "count": len(data), "type": kind}
    if kind == "SCALAR": acc["min"], acc["max"] = [float(data.min())], [float(data.max())]
    blob.extend(data.tobytes()); g["accessors"].append(acc)
    return len(g["accessors"]) - 1


def trs(m):
    t, q, s = m.decompose()
    return list(t), [q.x, q.y, q.z, q.w], list(s)


def rest_unkeyed(anim, act, arm):
    """Huesos que el glb mueve y la acción de Blender no: su pose de reposo respecto a su padre."""
    keyed = " ".join(fc.data_path for l in act.layers for st in l.strips for cb in st.channelbags for fc in cb.fcurves)
    data = arm.data.bones
    for c in anim["channels"]:
        name = nodes[c["target"]["node"]].get("name", "")
        up = nodes[parent[c["target"]["node"]]].get("name", "") if c["target"]["node"] in parent else ""
        if name not in data or up not in data or f'"{name}"' in keyed: continue
        s = anim["samplers"][c["sampler"]]
        a = g["accessors"][s["output"]]; view = g["bufferViews"][a["bufferView"]]
        now = np.frombuffer(bytes(blob[view.get("byteOffset", 0) + a.get("byteOffset", 0):][:a["count"] * 4 * int(a["type"][-1])]), np.float32)
        now = now.reshape(a["count"], -1)
        i = ("translation", "rotation", "scale").index(c["target"]["path"])
        rest = np.array(trs(data[up].matrix_local.inverted() @ data[name].matrix_local)[i], np.float32)
        if i == 1 and now[0] @ rest < 0: rest = -rest
        if np.abs(now - rest).max() < 1e-4: continue
        s = dict(s); s["output"] = add(np.repeat(rest[None], a["count"], 0), a["type"])
        anim["samplers"].append(s); c["sampler"] = len(anim["samplers"]) - 1
        print("  sin curvas en Blender:", anim["name"], name, c["target"]["path"])


def ancestor(i):
    while nodes[i].get("name") != base: i = parent[i]
    return i


def chosen(i):
    name = nodes[i].get("name", "")
    if "_mesh" in name: return False  # huesos con nombre de malla (pm0398_51: left_foot_mesh y sus LOD), que no cuelgan del cuerpo
    if key != "*": return key in name
    # Todos los que cuelgan del hueso base, salvo los ojos: el parpadeo los mueve respecto a la cabeza.
    if "eye" in name: return False
    while i in parent:
        i = parent[i]
        if nodes[i].get("name") == base: return True
    return False


arms = {o.name[:12]: o for o in bpy.data.objects if o.type == "ARMATURE"}  # pmXXXX_VV_FF
worst = 0.0; done = {}
for anim in g["animations"]:
    arm = arms[anim["name"][:12]]
    act = bpy.data.actions.get(anim["name"]) or bpy.data.actions.get(anim["name"].rsplit(".", 1)[0])
    if act is None: raise SystemExit("sin acción en Blender: " + anim["name"])
    bones = {nodes[c["target"]["node"]]["name"]: c["target"]["node"] for c in anim["channels"]
             if chosen(c["target"]["node"])}
    done.setdefault(arm.name, bones)
    ad = arm.animation_data
    for t in ad.nla_tracks: t.mute = True
    for pb in arm.pose.bones: pb.matrix_basis = Matrix()  # nada del clip anterior
    ad.action = act; ad.action_slot = act.slots[0]
    if "--rest-unkeyed" in sys.argv: rest_unkeyed(anim, act, arm)
    f0, f1 = (int(round(x)) for x in act.frame_range)
    end = max(g["accessors"][s["input"]]["max"][0] for s in anim["samplers"])
    if abs((f1 - f0) / fps - end) > 0.02: raise SystemExit(f"{anim['name']}: dura {end} en el glb y {(f1 - f0) / fps} en Blender")
    keys = {b: [] for b in bones}
    for f in range(f0, f1 + 1):
        bpy.context.scene.frame_set(f)
        inv = arm.pose.bones[base].matrix.inverted()
        for b in bones:
            m = inv @ arm.pose.bones[b].matrix
            v = trs(m); keys[b].append(v)
            back = Matrix.LocRotScale(m.to_translation(), m.to_quaternion(), m.to_scale())
            worst = max(worst, max(abs(back[r][c] - m[r][c]) for r in range(3) for c in range(4)))
    anim["channels"] = [c for c in anim["channels"] if c["target"]["node"] not in bones.values()]
    times = [i / fps for i in range(f1 - f0 + 1)]
    t_all = add(times, "SCALAR"); t_two = add([times[0], times[-1]], "SCALAR") if len(times) > 1 else t_all
    for b, node in bones.items():
        for i, (path, kind) in enumerate((("translation", "VEC3"), ("rotation", "VEC4"), ("scale", "VEC3"))):
            v = np.array([k[i] for k in keys[b]], np.float32)
            if i == 1:
                for r in range(1, len(v)):  # sin saltos de signo entre claves
                    if v[r] @ v[r - 1] < 0: v[r] *= -1
            still = len(v) > 1 and np.ptp(v, 0).max() < 1e-5
            anim["samplers"].append({"input": t_two if still else t_all, "interpolation": "LINEAR",
                                     "output": add(v[[0, -1]] if still else v, kind)})
            anim["channels"].append({"sampler": len(anim["samplers"]) - 1, "target": {"node": node, "path": path}})

for arm_name, bones in done.items():
    data = bpy.data.objects[arm_name].data.bones
    for b, node in bones.items():
        root = ancestor(node)
        nodes[parent[node]]["children"].remove(node)
        if not nodes[parent[node]]["children"]: del nodes[parent[node]]["children"]
        nodes[root].setdefault("children", []).append(node); parent[node] = root
        t, q, s = trs(data[base].matrix_local.inverted() @ data[b].matrix_local)
        nodes[node].pop("matrix", None); nodes[node].update(translation=t, rotation=q, scale=s)

while len(blob) % 4: blob.append(0)
g["buffers"][0]["byteLength"] = len(blob)
js = json.dumps(g, separators=(",", ":"), ensure_ascii=False).encode(); js += b" " * (-len(js) % 4)
with open(dst, "wb") as f:
    f.write(struct.pack("<III", 0x46546C67, 2, 28 + len(js) + len(blob)))
    f.write(struct.pack("<II", len(js), 0x4E4F534A) + js + struct.pack("<II", len(blob), 0x004E4942) + blob)
print("CADENA", {a: len(b) for a, b in done.items()}, "clips", len(g["animations"]), "error máx. de la pose %.5f" % worst)
