# Esconde las alas cerradas de un glb mientras se ven las abiertas (Starly, Staravia, Staraptor).
# El modelo trae los dos juegos de alas a la vez. El juego original ocultaba las cerradas con una pista de visibilidad de la malla
# que el .blend no trae; las abiertas sí se esconden solas, encogiendo sus huesos. Aquí cada clip lleva una pista de escala en los huesos
# de las cerradas: 0,001 mientras las abiertas de ese lado se ven y su valor de siempre cuando no, en el mismo fotograma.
#   python Tools/Pokemon/hide_folded_wings.py <entrada.glb> <salida.glb> <regex huesos abiertas> <regex huesos cerradas>
#   pm0396: "(left|right)_wing_0\d"    "(left|right)_feeler_01"      (feeler_02 cuelga de feeler_01)
#   pm0397: "(left|right)_wing_0\d"    "(left|right)_feeler_0[123]"  (cuelgan las tres de spine)
#   pm0398: "(left|right)_wing_a_0\d"  "(left|right)_wing_b_01"      (las demás cuelgan de wing_b_01)
#   pm0398_51: "(left|right)_(?:arm_0\d|hand|horn_\w+|claw_\w)"  "(left|right)_wing_01"
# Va después de fix_scaled_chain.py (y de split_material.py en pm0396). La entrada y la salida pueden ser el mismo archivo.
# El .glb.import necesita animation/remove_immutable_tracks=false: si no, Godot quita las pistas que valen lo mismo que el reposo y las
# alas se quedan como las dejó el clip anterior. No cambia nada más del glb. Prueba: test_wing_swap.gd.
import json, re, struct, sys
import numpy as np

HIDDEN = 0.001  # 0 exacto daría matrices sin inversa
VISIBLE = 0.5   # las abiertas se ven si su hueso más grande pasa de esta escala

src, dst, open_re, folded_re = sys.argv[1:5]
raw = open(src, "rb").read()
n = struct.unpack("<I", raw[12:16])[0]
g = json.loads(raw[20:20 + n]); blob = bytearray(raw[28 + n:28 + n + g["buffers"][0]["byteLength"]])
nodes = g["nodes"]
parent = {c: i for i, x in enumerate(nodes) for c in x.get("children", [])}


def read(i):
    a = g["accessors"][i]; v = g["bufferViews"][a["bufferView"]]
    assert a["componentType"] == 5126 and "sparse" not in a and "byteStride" not in v
    return np.frombuffer(bytes(blob[v.get("byteOffset", 0) + a.get("byteOffset", 0):][:a["count"] * 4 * {"SCALAR": 1, "VEC3": 3}[a["type"]]]),
                         np.float32).reshape(a["count"], -1).astype(float)


def add(array, kind):
    while len(blob) % 4: blob.append(0)
    data = np.asarray(array, np.float32)
    g["bufferViews"].append({"buffer": 0, "byteOffset": len(blob), "byteLength": data.nbytes})
    acc = {"bufferView": len(g["bufferViews"]) - 1, "componentType": 5126, "count": len(data), "type": kind}
    if kind == "SCALAR": acc["min"], acc["max"] = [float(data.min())], [float(data.max())]
    blob.extend(data.tobytes()); g["accessors"].append(acc)
    return len(g["accessors"]) - 1


def match(regex):
    return {i: m.group(1) for i, x in enumerate(nodes) if "mesh" not in x and (m := re.fullmatch(regex, x.get("name", "")))}


opened, folded = match(open_re), match(folded_re)
if not opened or not folded: raise SystemExit("ningún hueso coincide")
changes = 0
for anim in g["animations"]:
    scale = {c["target"]["node"]: c for c in anim["channels"] if c["target"]["path"] == "scale"}
    here = {c["target"]["node"] for c in anim["channels"]}  # cada sexo tiene su esqueleto y sus clips
    end = max(g["accessors"][s["input"]]["max"][0] for s in anim["samplers"])
    grid = np.arange(int(round(end * 60)) + 1) / 60.0

    def curve(node):
        if node not in scale: return np.repeat([nodes[node].get("scale", [1, 1, 1])], len(grid), 0)
        s = anim["samplers"][scale[node]["sampler"]]
        t, v = read(s["input"])[:, 0], read(s["output"])
        return np.stack([np.interp(grid, t, v[:, k]) for k in range(3)], 1)

    def size(node):
        """Escala con la de los huesos de ala de los que cuelga."""
        own = curve(node).max(1)
        return own * size(parent[node]) if parent.get(node) in opened else own

    for side in ("left", "right"):
        wings = [i for i in opened if opened[i] == side and i in here]
        if not wings: raise SystemExit(f"{anim['name']}: no mueve las alas abiertas")
        shown = np.max([size(i) for i in wings], 0) > VISIBLE
        for node in [i for i in folded if folded[i] == side and i in here]:
            value = np.where(shown[:, None], HIDDEN, curve(node))
            still = np.ptp(value, 0).max() < 1e-6
            anim["samplers"].append({"input": add(grid[[0, -1]] if still else grid, "SCALAR"), "interpolation": "LINEAR",
                                     "output": add(value[[0, -1]] if still else value, "VEC3")})
            if node not in scale:
                scale[node] = {"target": {"node": node, "path": "scale"}}; anim["channels"].append(scale[node])
            scale[node]["sampler"] = len(anim["samplers"]) - 1
        if shown.any() and not shown.all():
            changes += 1
            print("  ", anim["name"], side, "cambia en", [int(f) for f in np.flatnonzero(np.diff(shown.astype(int))) + 1], "de", len(grid) - 1)

while len(blob) % 4: blob.append(0)
g["buffers"][0]["byteLength"] = len(blob)
js = json.dumps(g, separators=(",", ":"), ensure_ascii=False).encode(); js += b" " * (-len(js) % 4)
with open(dst, "wb") as f:
    f.write(struct.pack("<III", 0x46546C67, 2, 28 + len(js) + len(blob)))
    f.write(struct.pack("<II", len(js), 0x4E4F534A) + js + struct.pack("<II", len(blob), 0x004E4942) + blob)
print("ALAS", dst, "clips", len(g["animations"]), "huesos", sorted({nodes[i]["name"] for i in folded}))
