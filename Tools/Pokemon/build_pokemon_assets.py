# Uso: python build_pokemon_assets.py <carpeta_extract>   (procesa cada pmXXXX extraído que tenga su .glb importado)
# Una mega se extrae con su id completo (pm0003_51) y va dentro de su especie: 3D/pm0003/pm0003_51/.
# Genera materiales, escenas, data.json y paletas shiny de plantilla para los Pokémon importados.
import json, os, shutil, struct, re, sys
import retouch_normal

PROJ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
EXTRACT = sys.argv[1] if len(sys.argv) > 1 else "extract"  # carpeta con pmXXXX/blender_materials.json y textures/
ROOT = "Resources/Pokemon/3D"
SHADER = "res://Shaders/Pokemon/pokemon_layered.gdshader"
FIRE_SHADER = "res://Shaders/Pokemon/pokemon_fire.gdshader"  # llamas (material `fire`)

GROUPS = ("ScVi", "PokemonShaderby")  # grupos de Escarlata/Púrpura y Leyendas Arceus, y de Leyendas Z-A

def folder(pid):
    # Carpeta dentro de ROOT: pm0003 → pm0003; pm0003_51 (mega) → pm0003/pm0003_51.
    return f"{pid.split('_')[0]}/{pid}" if "_" in pid else pid

def find_glbs():
    # Cada carpeta de EXTRACT con blender_materials.json cuyo Pokémon tenga un .glb en Resources/Pokemon/3D/<carpeta>/.
    found = {}
    for pid in sorted(os.listdir(EXTRACT)):
        if not os.path.exists(os.path.join(EXTRACT, pid, "blender_materials.json")): continue
        pdir = os.path.join(PROJ, ROOT, folder(pid))
        glbs = sorted(f for f in os.listdir(pdir) if f.endswith(".glb")) if os.path.isdir(pdir) else []
        if not glbs:
            print(f"AVISO {pid}: no hay .glb en {ROOT}/{folder(pid)}/", file=sys.stderr); continue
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

COLOR_PARAMS = ("color_saturation", "neutral_chroma", "ambient_limit", "light_limit", "light_tint", "ambient_tint",
                "specular_tint", "sky_reflection")

FIRE_PARAMS = ("exposure", "core_color", "grow", "sway", "lick", "turbulence", "crackle_strength", "smoke_amount")

def kept_params(path, names=COLOR_PARAMS):
    # Ajustes puestos a mano en el .tres (Docs/pokemon_3d.md, «Color fiel al PNG» y «Fuego»): se conservan al regenerarlo.
    if not os.path.exists(path): return []
    return [l for l in open(path, encoding="utf-8").read().splitlines() if l.startswith(tuple(f"shader_parameter/{p} " for p in names))]

def read_hints(pid):
    path = os.path.join(PROJ, ROOT, folder(pid), "import_hints.json")
    return json.load(open(path, encoding="utf-8")) if os.path.exists(path) else {}

def layer_colors(pid, mat_name, key="layer_colors"):
    # Colores de capa corregidos a mano (sRGB 0-1) cuando color_fit.json no puede separar dos zonas o la zona es gris:
    # import_hints.json, "layer_colors": {"body_a": {"1": [r, g, b]}}. Solo el color normal; el shiny va en su paleta y, en las
    # megas (se escribe siempre desde los materiales _rare), en "layer_colors_shiny".
    return read_hints(pid).get(key, {}).get(mat_name, {})

def fixed_color(pid, mat_name, n, key):
    value = layer_colors(pid, mat_name, key).get(str(n))
    return "Color(%.6f, %.6f, %.6f, 1)" % tuple(value) if value else None

def write_material(pid, mat_name, group, path, mirrored=False):
    ins = group["inputs"]; eye = group["tree"].startswith("ScViEye")
    tex = {}  # uniform -> png
    for uni, key in (("albedo_texture", "Albedo"), ("layer_mask", "Lym_color"), ("normal_texture", "NormalMap"),
                     ("roughness_texture", "Roughness"), ("metallic_texture", "Metallic"), ("highlight_mask", "Mask"),
                     ("ao_texture", "AO"), ("occlusion_texture", "OcclusionMap"),
                     ("specular_texture", "SpecularMaskMap")):
        p = img(ins, key)
        if p: tex[uni] = p
    if "albedo_texture" not in tex and img(ins, "BaseColor"):  # la textura enchufada en BaseColor y Albedo en blanco (hembra de pm0403)
        tex = {"albedo_texture": img(ins, "BaseColor"), **tex}
    ext = [f'[ext_resource type="Shader" path="{SHADER}" id="1_shader"]']
    params = []
    for i, (uni, png) in enumerate(tex.items()):
        rid = f"{i + 2}_{uni}"
        ext.append(f'[ext_resource type="Texture2D" path="res://{ROOT}/{folder(pid)}/textures/{png}" id="{rid}"]')
        params.append(f'shader_parameter/{uni} = ExtResource("{rid}")')
    if mirrored:  # solo albedo, capas y brillo usan la UV reflejada; normal/rgn/mtl leen la UV directa
        params += ["shader_parameter/uv_scale = Vector2(2, 1)", "shader_parameter/uv_pingpong_u = true",
                   "shader_parameter/uv_remap_surface_maps = false"]
    params.append(f"shader_parameter/multiply_layers = {'false' if eye else 'true'}")
    if "layer_mask" in tex:
        fixed = layer_colors(pid, mat_name)
        for n in range(1, 5):
            value = "Color(%.6f, %.6f, %.6f, 1)" % tuple(fixed[str(n)]) if str(n) in fixed else color(ins['BaseColorLayer%d' % n])
            params.append(f"shader_parameter/layer{n}_color = {value}")
    if isinstance(ins.get("BaseColor"), list):
        params.append(f"shader_parameter/base_tint = {color(ins['BaseColor'])}")
    # Mask_color puede venir enlazado a una textura (p. ej. l_eye.001 de pm0315): entonces se queda en blanco.
    mask_color = ins.get("Mask_color")
    params.append(f"shader_parameter/mask_color = {color(mask_color) if isinstance(mask_color, list) else 'Color(1, 1, 1, 1)'}")
    # import_hints.json, "roughness": {"l_eye": 1.0}: ojo mate, si el reflejo de la luz deja gris una pupila negra (pm0009).
    rough = read_hints(pid).get("roughness", {}).get(mat_name, ins.get("Roughness"))
    # "metallic": {"body_b": 0.4}: multiplica el mapa *_mtl.png, si unas placas metálicas salen oscuras y en HOME son satinadas (pm0392).
    metal = read_hints(pid).get("metallic", {}).get(mat_name, ins.get("Metallic"))
    params.append(f"shader_parameter/roughness = {1.0 if isinstance(rough, dict) else float(rough):.4f}")
    params.append(f"shader_parameter/metallic = {1.0 if isinstance(metal, dict) else float(metal):.4f}")
    if "specular_texture" in tex: params.append(f"shader_parameter/specular = {float(read_hints(pid).get('specular', {}).get(mat_name, 1.0))}")  # la máscara es el valor entero; "specular" de import_hints.json lo baja
    if mat_name in read_hints(pid).get("uv_inside", []):  # la textura no se repite en su borde (pm0148)
        params.append("shader_parameter/uv_inside = true")
    rim = read_hints(pid).get("rim_color", {}).get(mat_name)  # [r, g, b, cuánto]: vira a ese color por abajo y en el borde (pm0149_51)
    if rim: params.append("shader_parameter/rim_color = Color(%.4f, %.4f, %.4f, %.4f)" % tuple(rim))
    params += kept_params(path)
    body = (f'[gd_resource type="ShaderMaterial" load_steps={len(ext) + 1} format=3]\n\n' + "\n".join(ext) +
            f'\n\n[resource]\nresource_name = "{mat_name}"\nrender_priority = 0\nshader = ExtResource("1_shader")\n' +
            "\n".join(params) + "\n")
    open(path, "w", encoding="utf-8", newline="\n").write(body)
    return "layer_mask" in tex, ins

SDR_DEPTH = 3.0  # y su saturación: elevados al cubo, el azul celeste de Z-A no se va a cian ni a blanco al brillar
WARM_SDR_DEPTH = 1.3  # una llama roja y amarilla (pm0006_52) ya viene saturada: más, y queda un rojo plano
SDR_FIRE = {"outer": 1.6, "inner": 1.5}  # brillo de una llama con colores sin brillo: más alto, se lava a blanco

def write_fire_material(pid, mat_name, group, path):
    # Llama que brilla sola: los colores de Blender pasan de 1, así que se guardan como color (máx. 1) y energía.
    ins = group["inputs"]
    kept = kept_params(path, FIRE_PARAMS)
    ext = [f'[ext_resource type="Shader" path="{FIRE_SHADER}" id="1_shader"]']; params = []
    for uni, key in (("albedo_texture", "Albedo"), ("layer_mask", "Lym_color")):
        if img(ins, key):
            rid = f"{len(ext) + 1}_{uni}"
            ext.append(f'[ext_resource type="Texture2D" path="res://{ROOT}/{folder(pid)}/textures/{img(ins, key)}" id="{rid}"]')
            params.append(f'shader_parameter/{uni} = ExtResource("{rid}")')
    # Las megas de Z-A guardan los colores sin brillo (máx. 1); los demás .blend, ya multiplicados (4 o 5).
    hdr = max(ins["Outer"][:3] + ins["Inner"][:3]) > 1.01  # margen: pm0006_52 trae 1,000024
    depth = SDR_DEPTH if ins["Outer"][2] > ins["Outer"][0] else WARM_SDR_DEPTH
    for name, key in (("outer", "Outer"), ("inner", "Inner")):
        top = max(ins[key][:3]) or 1.0
        rgb = [(c / top) ** (1.0 if hdr else depth) for c in ins[key][:3]]
        gain = 1.0 if hdr else SDR_FIRE[name]
        params += [f"shader_parameter/{name}_color = {color(rgb)}",
                   f"shader_parameter/{name}_energy = {top * gain:.4f}"]
    if ins["Outer"][2] > ins["Outer"][0] and not any("/core_color " in l for l in kept):
        # Llama azul, verde o morada: el núcleo es su propio color aclarado, no el amarillo por defecto.
        kept.append(f"shader_parameter/core_color = {color([(c + 1.0) / 2 for c in ins['Inner'][:3]])}")
    params += [f"shader_parameter/energy = {ins['Strength']:.4f}", f"shader_parameter/noise_scale = {ins['NoiseScale']:.4f}",
               f"shader_parameter/rise_speed = {ins['RiseSpeed']:.4f}", f"shader_parameter/morph_speed = {ins['MorphSpeed']:.4f}"]
    params += kept
    body = (f'[gd_resource type="ShaderMaterial" load_steps={len(ext) + 1} format=3]\n\n' + "\n".join(ext) +
            f'\n\n[resource]\nresource_name = "{mat_name}"\nrender_priority = 0\nshader = ExtResource("1_shader")\n' +
            "\n".join(params) + "\n")
    open(path, "w", encoding="utf-8", newline="\n").write(body)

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
             f'[ext_resource type="Texture2D" path="res://{ROOT}/{folder(pid)}/textures/{tex["file"]}" id="2_albedo_texture"]', '',
             '[resource]', f'resource_name = "{mat_name}"', 'render_priority = 0', 'shader = ExtResource("1_shader")',
             'shader_parameter/albedo_texture = ExtResource("2_albedo_texture")',
             'shader_parameter/uv_scale = Vector2(2, 1)', 'shader_parameter/uv_pingpong_u = true',
             f'shader_parameter/uv_offset = Vector2({adj[0]:.6g}, {adj[1]:.6g})',
             f'shader_parameter/uv_mirror_wrap = {"true" if tex["extension"] == "MIRROR" else "false"}',
             f'shader_parameter/roughness = {float(rough):.4f}', f'shader_parameter/metallic = {float(metal):.4f}', *kept_params(path), '']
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
    # Regla de Andi: todas las animaciones a 60 fps (Godot importa a 30 si no se le dice).
    txt2, n = re.subn(r"^animation/fps=.*$", "animation/fps=60", txt2, flags=re.M)
    assert n == 1, path
    open(path, "w", encoding="utf-8", newline="\n").write(txt2)

def write_palette_template(pid, entries, path):
    # Plantilla shiny: arranca con los colores normales; se editan en el inspector.
    ext = ['[ext_resource type="Script" path="res://Source/Pokemon/Appearance/PokemonPalette.cs" id="1_palette"]',
           '[ext_resource type="Script" path="res://Source/Pokemon/Appearance/PokemonMaterialColors.cs" id="2_colors"]']
    albedo = read_hints(pid).get("albedo_shiny", {})  # textura propia del shiny por material (retouch_normal.py, "repaint")
    ext += [f'[ext_resource type="Texture2D" path="res://{ROOT}/{folder(pid)}/textures/{png}" id="albedo_{safe(mat)}"]' for mat, png in albedo.items()]
    subs = []; ids = []
    for i, (mat, ins) in enumerate(entries):
        sid = f"colors_{i}"; ids.append(f'SubResource("{sid}")')
        subs.append(f'[sub_resource type="Resource" id="{sid}"]\nscript = ExtResource("2_colors")\nMaterialName = "{mat}"\n' +
                    "\n".join(f"Layer{n} = {fixed_color(pid, mat, n, 'layer_colors_shiny') or color(ins['BaseColorLayer%d' % n])}" for n in range(1, 5)) + "\n" +
                    (f'AlbedoOverride = ExtResource("albedo_{safe(mat)}")\n' if mat in albedo else ""))
    body = (f'[gd_resource type="Resource" script_class="PokemonPalette" load_steps={len(ext) + len(subs) + 1} format=3]\n\n' +
            "\n".join(ext) + "\n\n" + "\n".join(subs) +
            f'\n[resource]\nscript = ExtResource("1_palette")\nPaletteName = "shiny"\n'
            f'Materials = Array[Resource]([{", ".join(ids)}])\n')
    open(path, "w", encoding="utf-8", newline="\n").write(body)

def write_scene(pid, glb, palette, path):
    ext = ['[ext_resource type="Script" path="res://Source/Pokemon/Pokemon3D.cs" id="1_pokemon"]',
           f'[ext_resource type="PackedScene" path="res://{ROOT}/{folder(pid)}/{glb}" id="2_model"]']
    if palette:
        ext.append(f'[ext_resource type="Resource" path="res://{ROOT}/{folder(pid)}/palettes/{pid}_shiny.tres" id="3_shiny"]')
    props = [f'SpeciesId = "{pid}"', f'DataPath = "res://{ROOT}/{folder(pid)}/data.json"']
    if palette: props.append('ShinyPalette = ExtResource("3_shiny")')
    body = (f'[gd_scene load_steps={len(ext) + 1} format=3]\n\n' + "\n".join(ext) +
            f'\n\n[node name="{pid}" type="Node3D"]\nscript = ExtResource("1_pokemon")\n' + "\n".join(props) +
            '\n\n[node name="Model" parent="." instance=ExtResource("2_model")]\n')
    open(path, "w", encoding="utf-8", newline="\n").write(body)

def material_copy(pid, name, materials):
    # import_hints.json, "material_copies": {"body_a_01": {"from": "body_a_00", "textures": {"Albedo": "pm0396_01_00_body_a_alb.png"}}}: material que
    # no está en el .blend (lo añade split_material.py al glb) para que un sexo tenga su propia textura (pm0396).
    conf = read_hints(pid).get("material_copies", {}).get(name)
    if not conf: return materials.get(name)
    info = json.loads(json.dumps(materials[conf["from"]]))
    for g in info["groups"]:
        for key, png in conf["textures"].items():
            if isinstance(g["inputs"].get(key), dict): g["inputs"][key]["image"] = png
    return info

report = {}
for pid, glb in find_glbs().items():
    pdir = os.path.join(PROJ, ROOT, folder(pid))
    data = json.load(open(os.path.join(EXTRACT, pid, "blender_materials.json")))
    names = [m["name"] for m in glb_json(os.path.join(pdir, glb))["materials"]]
    mapping, layered = {}, []
    for name in names:
        info = material_copy(pid, name, data["materials"])
        groups = [g for g in (info or {}).get("groups", []) if g["tree"].startswith(GROUPS)]
        os.makedirs(os.path.join(pdir, "materials"), exist_ok=True)
        res = f"res://{ROOT}/{folder(pid)}/materials/{safe(name)}.tres"
        fire = next((g for g in (info or {}).get("groups", []) if g["tree"] == "PokemonFire"), None)
        if fire is None and name.lower().startswith("fire") and groups and img(groups[0]["inputs"], "Lym_color"):
            # Mismo fuego con el grupo ScVi o PokemonShaderby (p. ej. pm0390 Chimchar, pm0006_51): capa 1 = punta, capa 2 = base.
            gi = groups[0]["inputs"]
            fire = {"inputs": {"Albedo": gi.get("Albedo"), "Lym_color": gi["Lym_color"], "Outer": gi["BaseColorLayer1"],
                               "Inner": gi["BaseColorLayer2"], "Strength": 3.0, "NoiseScale": 4.8, "RiseSpeed": 2.4, "MorphSpeed": 0.24}}
        if fire:
            write_fire_material(pid, name, fire, os.path.join(pdir, "materials", safe(name) + ".tres"))
            mapping[name] = res
            continue
        if not groups:
            if info and any(g["tree"] == "mirrorTexture" for g in info.get("groups", [])):
                if write_mirror_material(pid, name, info, os.path.join(pdir, "materials", safe(name) + ".tres")):
                    mapping[name] = res
            continue
        has_layers, ins = write_material(pid, name, groups[0], os.path.join(pdir, "materials", safe(name) + ".tres"),
                                         groups[0].get("half_mirrored") or mirrored_color(info))
        mapping[name] = res
        if has_layers: layered.append((name, ins))
    hidden = list(dict.fromkeys(data.get("hidden_meshes", []) + read_hints(pid).get("hidden_meshes", [])))  # y las ocultas a mano (látigos de pm0001, uñas de pm0403)
    hints = {**read_hints(pid), "hidden_meshes": hidden}  # conserva "layer_colors"
    with open(os.path.join(pdir, "import_hints.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(hints, f, indent=1)
    if mapping:
        tdir = os.path.join(pdir, "textures"); os.makedirs(tdir, exist_ok=True)
        for f in os.listdir(os.path.join(EXTRACT, pid, "textures")):
            dst = os.path.join(tdir, f)
            if not os.path.exists(dst): shutil.copy2(os.path.join(EXTRACT, pid, "textures", f), dst)
        if pid in retouch_normal.SPECIES: retouch_normal.run(pid)  # ojos y manchas como en HOME
        patch_import(os.path.join(pdir, glb + ".import"), mapping)
    # Shiny oficial: el .blend trae un material <nombre>_rare por cada uno (Leyendas Z-A), con las mismas texturas y otros
    # colores de capa. Se escribe siempre: no hace falta make_shiny_textures.py.
    rare = []
    for name, _ in layered:
        info = data["materials"].get(name + "_rare")
        group = next((g for g in (info or {}).get("groups", []) if g["tree"].startswith(GROUPS)), None)
        if group: rare.append((name, group["inputs"]))
    if rare:
        os.makedirs(os.path.join(pdir, "palettes"), exist_ok=True)
        write_palette_template(pid, rare, os.path.join(pdir, "palettes", f"{pid}_shiny.tres"))
    elif layered and not os.path.exists(os.path.join(pdir, "palettes", f"{pid}_shiny.tres")):
        os.makedirs(os.path.join(pdir, "palettes"), exist_ok=True)
        write_palette_template(pid, layered, os.path.join(pdir, "palettes", f"{pid}_shiny.tres"))
    dj = os.path.join(pdir, "data.json")
    if not os.path.exists(dj): open(dj, "w", encoding="utf-8", newline="\n").write("{}\n")
    scene = os.path.join(pdir, f"{pid}.tscn")
    if not os.path.exists(scene): write_scene(pid, glb, bool(layered), scene)
    report[pid] = {"materials": list(mapping), "layered": [n for n, _ in layered], "shiny_from_rare": [n for n, _ in rare], "hidden": hidden}
print(json.dumps(report, indent=1))
