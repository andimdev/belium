# Uso: python build_pokemon_assets.py <carpeta_extract>   (procesa cada pmXXXX extraído que tenga su .glb importado)
# Genera materiales, escenas, data.json y paletas shiny de plantilla para los Pokémon importados.
import json, os, shutil, struct, re, sys

PROJ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
EXTRACT = sys.argv[1] if len(sys.argv) > 1 else "extract"  # carpeta con pmXXXX/blender_materials.json y textures/
ROOT = "Resources/Pokemon/3D"
SHADER = "res://Shaders/Pokemon/pokemon_layered.gdshader"

def find_glbs():
    # Cada carpeta de EXTRACT con blender_materials.json cuyo Pokémon tenga un .glb en Resources/Pokemon/3D/<id>/.
    found = {}
    for pid in sorted(os.listdir(EXTRACT)):
        if not os.path.exists(os.path.join(EXTRACT, pid, "blender_materials.json")): continue
        pdir = os.path.join(PROJ, ROOT, pid)
        glbs = sorted(f for f in os.listdir(pdir) if f.endswith(".glb")) if os.path.isdir(pdir) else []
        if not glbs:
            print(f"AVISO {pid}: no hay .glb en {ROOT}/{pid}/", file=sys.stderr); continue
        if not os.path.exists(os.path.join(pdir, glbs[0] + ".import")):
            print(f"AVISO {pid}: {glbs[0]} sin .import; abre Godot (o --headless --import) y repite", file=sys.stderr); continue
        found[pid] = glbs[0]
    return found

def srgb(c):
    c = max(0.0, min(1.0, c))
    return 12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055

def color(v):
    return "Color(%.6f, %.6f, %.6f, 1)" % tuple(srgb(x) for x in v[:3])

def glb_json(path):
    b = open(path, "rb").read(); n = struct.unpack("<I", b[12:16])[0]
    return json.loads(b[20:20 + n])

def safe(name):
    return re.sub(r"[^A-Za-z0-9_]", "_", name)

def img(ins, key):
    v = ins.get(key)
    return v.get("image") if isinstance(v, dict) and v.get("image") and not v["image"].startswith("MISSING") else None

def mirrored_color(info):
    # Albedo o lym leídos con la salida «Tex Vector» del grupo mirrorTexture: u = pingpong(2u), v igual.
    return any(isinstance(i, dict) and i.get("vector") == "mirrorTexture:Tex Vector" and
               any(t in ("Group:Albedo", "Group:Lym_color") for t in i.get("to", []))
               for i in (info or {}).get("images", {}).values())

def write_material(pid, mat_name, group, path, mirrored=False):
    ins = group["inputs"]; eye = group["tree"].startswith("ScViEye")
    tex = {}  # uniform -> png
    for uni, key in (("albedo_texture", "Albedo"), ("layer_mask", "Lym_color"), ("normal_texture", "NormalMap"),
                     ("roughness_texture", "Roughness"), ("metallic_texture", "Metallic"), ("highlight_mask", "Mask")):
        p = img(ins, key)
        if p: tex[uni] = p
    ext = [f'[ext_resource type="Shader" path="{SHADER}" id="1_shader"]']
    params = []
    for i, (uni, png) in enumerate(tex.items()):
        rid = f"{i + 2}_{uni}"
        ext.append(f'[ext_resource type="Texture2D" path="res://{ROOT}/{pid}/textures/{png}" id="{rid}"]')
        params.append(f'shader_parameter/{uni} = ExtResource("{rid}")')
    if mirrored:  # solo albedo, capas y brillo usan la UV reflejada; normal/rgn/mtl leen la UV directa
        params += ["shader_parameter/uv_scale = Vector2(2, 1)", "shader_parameter/uv_pingpong_u = true",
                   "shader_parameter/uv_remap_surface_maps = false"]
    params.append(f"shader_parameter/multiply_layers = {'false' if eye else 'true'}")
    if "layer_mask" in tex:
        for n in range(1, 5):
            params.append(f"shader_parameter/layer{n}_color = {color(ins['BaseColorLayer%d' % n])}")
    if isinstance(ins.get("BaseColor"), list):
        params.append(f"shader_parameter/base_tint = {color(ins['BaseColor'])}")
    # Mask_color puede venir enlazado a una textura (p. ej. l_eye.001 de pm0315): entonces se queda en blanco.
    mask_color = ins.get("Mask_color")
    params.append(f"shader_parameter/mask_color = {color(mask_color) if isinstance(mask_color, list) else 'Color(1, 1, 1, 1)'}")
    rough = ins.get("Roughness"); metal = ins.get("Metallic")
    params.append(f"shader_parameter/roughness = {1.0 if isinstance(rough, dict) else float(rough):.4f}")
    params.append(f"shader_parameter/metallic = {1.0 if isinstance(metal, dict) else float(metal):.4f}")
    body = (f'[gd_resource type="ShaderMaterial" load_steps={len(ext) + 1} format=3]\n\n' + "\n".join(ext) +
            f'\n\n[resource]\nresource_name = "{mat_name}"\nrender_priority = 0\nshader = ExtResource("1_shader")\n' +
            "\n".join(params) + "\n")
    open(path, "w", encoding="utf-8", newline="\n").write(body)
    return "layer_mask" in tex, ins

def write_mirror_material(pid, mat_name, info, path):
    # Modelos antiguos (grupo "mirrorTexture"): Principled con una textura de color y UV reflejada.
    group = next(g for g in info["groups"] if g["tree"] == "mirrorTexture")
    tex = next((i for i in info["images"].values() if isinstance(i, dict) and i.get("vector")), None)
    if tex is None: return False
    eye = tex["vector"].endswith("Eye Vector")
    adj = group["inputs"].get("Eye Adjust", [0, 0, 0]) if eye else [0, 0, 0]
    pr = info.get("principled", {})
    rough = pr.get("Roughness", 0.5); metal = pr.get("Metallic", 0.0)
    lines = ['[gd_resource type="ShaderMaterial" load_steps=3 format=3]', '',
             f'[ext_resource type="Shader" path="{SHADER}" id="1_shader"]',
             f'[ext_resource type="Texture2D" path="res://{ROOT}/{pid}/textures/{tex["file"]}" id="2_albedo_texture"]', '',
             '[resource]', f'resource_name = "{mat_name}"', 'render_priority = 0', 'shader = ExtResource("1_shader")',
             'shader_parameter/albedo_texture = ExtResource("2_albedo_texture")',
             'shader_parameter/uv_scale = Vector2(2, 1)', 'shader_parameter/uv_pingpong_u = true',
             f'shader_parameter/uv_offset = Vector2({adj[0]:.6g}, {adj[1]:.6g})',
             f'shader_parameter/uv_mirror_wrap = {"true" if tex["extension"] == "MIRROR" else "false"}',
             f'shader_parameter/roughness = {float(rough):.4f}', f'shader_parameter/metallic = {float(metal):.4f}', '']
    open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines))
    return True

def patch_import(path, mapping):
    txt = open(path, encoding="utf-8").read()
    if not os.path.exists(path + ".before_pokemon_shader.bak"):
        shutil.copy2(path, path + ".before_pokemon_shader.bak")
    mats = {name: {"use_external/enabled": True, "use_external/fallback_path": res, "use_external/path": res}
            for name, res in mapping.items()}
    block = "_subresources=" + json.dumps({"materials": mats}, indent=0, ensure_ascii=False).replace("\n\n", "\n")
    txt2, n = re.subn(r"^_subresources=\{.*?\n(?=gltf/)", lambda m: block + "\n", txt, flags=re.S | re.M)
    assert n == 1, path
    # Post-importación: oculta las mallas listadas en import_hints.json (ocultas en el .blend).
    txt2, n = re.subn(r'^import_script/path=".*"$', 'import_script/path="res://Tools/Pokemon/pokemon_post_import.gd"',
                      txt2, flags=re.M)
    assert n == 1, path
    open(path, "w", encoding="utf-8", newline="\n").write(txt2)

def write_palette_template(pid, entries, path):
    # Plantilla shiny: arranca con los colores normales; se editan en el inspector.
    ext = ['[ext_resource type="Script" path="res://Source/Pokemon/Appearance/PokemonPalette.cs" id="1_palette"]',
           '[ext_resource type="Script" path="res://Source/Pokemon/Appearance/PokemonMaterialColors.cs" id="2_colors"]']
    subs = []; ids = []
    for i, (mat, ins) in enumerate(entries):
        sid = f"colors_{i}"; ids.append(f'SubResource("{sid}")')
        subs.append(f'[sub_resource type="Resource" id="{sid}"]\nscript = ExtResource("2_colors")\nMaterialName = "{mat}"\n' +
                    "\n".join(f"Layer{n} = {color(ins['BaseColorLayer%d' % n])}" for n in range(1, 5)) + "\n")
    body = (f'[gd_resource type="Resource" script_class="PokemonPalette" load_steps={len(ext) + len(subs) + 1} format=3]\n\n' +
            "\n".join(ext) + "\n\n" + "\n".join(subs) +
            f'\n[resource]\nscript = ExtResource("1_palette")\nPaletteName = "shiny"\n'
            f'Materials = Array[Resource]([{", ".join(ids)}])\n')
    open(path, "w", encoding="utf-8", newline="\n").write(body)

def write_scene(pid, glb, palette, path):
    ext = ['[ext_resource type="Script" path="res://Source/Pokemon/Pokemon3D.cs" id="1_pokemon"]',
           f'[ext_resource type="PackedScene" path="res://{ROOT}/{pid}/{glb}" id="2_model"]']
    if palette:
        ext.append(f'[ext_resource type="Resource" path="res://{ROOT}/{pid}/palettes/{pid}_shiny.tres" id="3_shiny"]')
    props = [f'SpeciesId = "{pid}"', f'DataPath = "res://{ROOT}/{pid}/data.json"']
    if palette: props.append('ShinyPalette = ExtResource("3_shiny")')
    body = (f'[gd_scene load_steps={len(ext) + 1} format=3]\n\n' + "\n".join(ext) +
            f'\n\n[node name="{pid}" type="Node3D"]\nscript = ExtResource("1_pokemon")\n' + "\n".join(props) +
            '\n\n[node name="Model" parent="." instance=ExtResource("2_model")]\n')
    open(path, "w", encoding="utf-8", newline="\n").write(body)

report = {}
for pid, glb in find_glbs().items():
    pdir = os.path.join(PROJ, ROOT, pid)
    data = json.load(open(os.path.join(EXTRACT, pid, "blender_materials.json")))
    names = [m["name"] for m in glb_json(os.path.join(pdir, glb))["materials"]]
    mapping, layered = {}, []
    for name in names:
        info = data["materials"].get(name)
        groups = [g for g in (info or {}).get("groups", []) if g["tree"].startswith("ScVi")]
        os.makedirs(os.path.join(pdir, "materials"), exist_ok=True)
        res = f"res://{ROOT}/{pid}/materials/{safe(name)}.tres"
        if not groups:
            if info and any(g["tree"] == "mirrorTexture" for g in info.get("groups", [])):
                if write_mirror_material(pid, name, info, os.path.join(pdir, "materials", safe(name) + ".tres")):
                    mapping[name] = res
            continue
        has_layers, ins = write_material(pid, name, groups[0], os.path.join(pdir, "materials", safe(name) + ".tres"),
                                         mirrored_color(info))
        mapping[name] = res
        if has_layers: layered.append((name, ins))
    hidden = data.get("hidden_meshes", [])
    with open(os.path.join(pdir, "import_hints.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"hidden_meshes": hidden}, f, indent=1)
    if mapping:
        tdir = os.path.join(pdir, "textures"); os.makedirs(tdir, exist_ok=True)
        for f in os.listdir(os.path.join(EXTRACT, pid, "textures")):
            dst = os.path.join(tdir, f)
            if not os.path.exists(dst): shutil.copy2(os.path.join(EXTRACT, pid, "textures", f), dst)
        patch_import(os.path.join(pdir, glb + ".import"), mapping)
    if layered and not os.path.exists(os.path.join(pdir, "palettes", f"{pid}_shiny.tres")):
        os.makedirs(os.path.join(pdir, "palettes"), exist_ok=True)
        write_palette_template(pid, layered, os.path.join(pdir, "palettes", f"{pid}_shiny.tres"))
    dj = os.path.join(pdir, "data.json")
    if not os.path.exists(dj): open(dj, "w", encoding="utf-8", newline="\n").write("{}\n")
    scene = os.path.join(pdir, f"{pid}.tscn")
    if not os.path.exists(scene): write_scene(pid, glb, bool(layered), scene)
    report[pid] = {"materials": list(mapping), "layered": [n for n, _ in layered], "hidden": hidden}
print(json.dumps(report, indent=1))
