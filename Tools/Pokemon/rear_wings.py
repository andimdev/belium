# Alas traseras de Kricketune: planas, claras y plegadas bajo las tapas oscuras. Dos arreglos en el glb del proyecto:
# 1) Dos caras: con el shader de los Pokémon solo se veían por un lado y al aletear aparecían y desaparecían. Añade a cada malla sus mismos
#    vértices con la normal al revés y los triángulos en orden inverso.
# 2) Escondidas mientras están plegadas: si no, de frente taparían el reverso oscuro de las tapas, que es lo que se ve en los PNG de Andi. Cada clip
#    lleva una pista de escala en sus huesos: 0,001 plegadas, 1 abiertas. En los clips de vuelo (20xxx) se ven siempre.
#   python Tools/Pokemon/rear_wings.py <entrada.glb> <salida.glb> <regex materiales> <regex huesos> <clip con las alas plegadas>
#   pm0402: "body_b_01"  "(left|right)_wing_[ab]"  00000_defaultwait01_loop
# Se aplica una sola vez, al glb recién exportado. El .glb.import necesita animation/remove_immutable_tracks=false (como hide_folded_wings.py).
import json, re, struct, sys
import numpy as np

OPEN = 2.0  # grados que se aparta un ala de su sitio plegada para contar como abierta
HIDDEN = 0.001  # 0 exacto daría matrices sin inversa

src, dst, pattern, bones, folded_clip = sys.argv[1:6]
raw = open(src, "rb").read()
n = struct.unpack("<I", raw[12:16])[0]
g = json.loads(raw[20:20 + n]); blob = bytearray(raw[28 + n:28 + n + g["buffers"][0]["byteLength"]])
TYPES = {5126: np.float32, 5123: np.uint16, 5125: np.uint32, 5121: np.uint8}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def read(i):
    a = g["accessors"][i]; v = g["bufferViews"][a["bufferView"]]
    assert "sparse" not in a and "byteStride" not in v
    k = WIDTH[a["type"]]
    return np.frombuffer(bytes(blob), TYPES[a["componentType"]], a["count"] * k, v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(-1, k)


def add(i, data):
    """Copia el accessor `i` con otros datos."""
    old = g["accessors"][i]
    while len(blob) % 4: blob.append(0)
    view = {"buffer": 0, "byteOffset": len(blob), "byteLength": data.nbytes}
    if "target" in g["bufferViews"][old["bufferView"]]: view["target"] = g["bufferViews"][old["bufferView"]]["target"]
    g["bufferViews"].append(view)
    g["accessors"].append({**old, "bufferView": len(g["bufferViews"]) - 1, "byteOffset": 0, "count": len(data)})
    blob.extend(data.tobytes())
    return len(g["accessors"]) - 1


done = 0
for mesh in g["meshes"]:
    for p in mesh["primitives"]:
        if not re.search(pattern, g["materials"][p["material"]]["name"]): continue
        assert "targets" not in p and p.get("mode", 4) == 4
        count = g["accessors"][p["attributes"]["POSITION"]]["count"]
        faces = read(p["indices"]).reshape(-1, 3)
        have = {tuple(sorted(f)) for f in faces.tolist()}
        assert len(have) == len(faces) and faces.max() < count, "ya tiene dos caras"
        assert len(np.unique(read(p["attributes"]["POSITION"]), axis=0)) * 1.9 > count, "ya tiene dos caras"
        for name, i in list(p["attributes"].items()):
            data = read(i)
            back = -data if name == "NORMAL" else data
            p["attributes"][name] = add(i, np.concatenate([data, back]))
        both = np.concatenate([faces, faces[:, ::-1] + count]).astype(faces.dtype)
        p["indices"] = add(p["indices"], both.reshape(-1, 1)); done += 1

nodes = g["nodes"]
wings = {i: m.group(1) for i, x in enumerate(nodes) if "mesh" not in x and (m := re.fullmatch(bones, x.get("name", "")))}


def turns(anim):
    """hueso de ala → sus giros, fotograma a fotograma."""
    out = {}
    for c in anim["channels"]:
        if c["target"]["node"] in wings and c["target"]["path"] == "rotation":
            out[c["target"]["node"]] = read(anim["samplers"][c["sampler"]]["output"]).astype(float)
    return out


def append(data, kind):
    while len(blob) % 4: blob.append(0)
    data = np.asarray(data, np.float32)
    g["bufferViews"].append({"buffer": 0, "byteOffset": len(blob), "byteLength": data.nbytes})
    acc = {"bufferView": len(g["bufferViews"]) - 1, "componentType": 5126, "count": len(data), "type": kind}
    if kind == "SCALAR": acc["min"], acc["max"] = [float(data.min())], [float(data.max())]
    blob.extend(data.tobytes()); g["accessors"].append(acc)
    return len(g["accessors"]) - 1


rest = {}  # giro de cada hueso con las alas plegadas; cada sexo tiene su esqueleto
for anim in g["animations"]:
    if folded_clip in anim["name"]: rest.update({i: q[0] for i, q in turns(anim).items()})
assert rest.keys() == wings.keys(), "falta el clip con las alas plegadas"
for anim in g["animations"]:
    if "_eye01" in anim["name"]: continue  # el pestañeo se mezcla con otros clips
    here = turns(anim)
    if not here: raise SystemExit(f"{anim['name']}: no mueve las alas traseras")
    assert not any(c["target"]["node"] in wings and c["target"]["path"] == "scale" and np.ptp(read(anim["samplers"][c["sampler"]]["output"])) > 1e-4 for c in anim["channels"])
    end = max(g["accessors"][s["input"]]["max"][0] for s in anim["samplers"])
    grid = np.arange(int(round(end * 60)) + 1) / 60.0
    flying = re.search(r"_20\d\d\d_", anim["name"])
    for side in ("left", "right"):
        away = np.zeros(len(grid))
        for i, q in here.items():
            if wings[i] == side:
                angle = np.degrees(2 * np.arccos(np.clip(np.abs(q @ rest[i]), 0, 1)))
                away = np.maximum(away, angle if len(angle) == len(grid) else np.interp(grid, np.linspace(0, end, len(angle)), angle))
        shown = np.full(len(grid), True) if flying else away > OPEN
        still = shown.all() or not shown.any()
        times = append(grid[[0, -1]] if still else grid, "SCALAR")
        value = np.repeat(np.where(shown, 1.0, HIDDEN)[:, None], 3, 1)
        values = append(value[[0, -1]] if still else value, "VEC3")
        for i in [i for i in here if wings[i] == side]:
            anim["samplers"].append({"input": times, "interpolation": "LINEAR", "output": values})
            old = [c for c in anim["channels"] if c["target"]["node"] == i and c["target"]["path"] == "scale"]
            if old: old[0]["sampler"] = len(anim["samplers"]) - 1
            else: anim["channels"].append({"target": {"node": i, "path": "scale"}, "sampler": len(anim["samplers"]) - 1})
        if not still: print("  ", anim["name"], side, "cambia en", [int(f) for f in np.flatnonzero(np.diff(shown.astype(int))) + 1], "de", len(grid) - 1)

while len(blob) % 4: blob.append(0)
g["buffers"][0]["byteLength"] = len(blob)
text = json.dumps(g, separators=(",", ":"), ensure_ascii=False).encode()
text += b" " * (-len(text) % 4); blob += b"\0" * (-len(blob) % 4)
with open(dst, "wb") as f:
    f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(blob)))
    f.write(struct.pack("<I4s", len(text), b"JSON") + text + struct.pack("<I4s", len(blob), b"BIN\0") + blob)
print(f"{done} mallas con dos caras")
