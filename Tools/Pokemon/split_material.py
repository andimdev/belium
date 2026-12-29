# Da a una malla del glb su propio material, copia del que comparte con otra, para que cada sexo pueda tener su textura (pm0396: el .blend
# trae la misma cara para los dos). Después de fix_scaled_chain.py y antes de importar:
#   python Tools/Pokemon/split_material.py Resources/Pokemon/3D/pm0396/pm0396.glb pm0396_01_00 body_a_00 body_a_01
#   <glb del proyecto> <texto en el nombre de la malla> <material compartido> <material nuevo>
# La textura del material nuevo se indica en import_hints.json ("material_copies"). Repetirlo no cambia nada.
import json, struct, sys

path, mesh, old, new = sys.argv[1:5]
raw = open(path, "rb").read()
n = struct.unpack("<I", raw[12:16])[0]
g, rest = json.loads(raw[20:20 + n]), raw[20 + n:]
names = [m["name"] for m in g["materials"]]
if new not in names:
    g["materials"].append({**g["materials"][names.index(old)], "name": new}); names.append(new)
done = 0
for m in g["meshes"]:
    for p in m["primitives"]:
        if mesh in m["name"] and p.get("material") == names.index(old):
            p["material"] = names.index(new); done += 1
js = json.dumps(g, separators=(",", ":"), ensure_ascii=False).encode()
js += b" " * (-len(js) % 4)
with open(path, "wb") as f:
    f.write(struct.pack("<III", 0x46546C67, 2, 20 + len(js) + len(rest)) + struct.pack("<II", len(js), 0x4E4F534A) + js + rest)
print("MATERIAL", new, "en", done, "superficies")
