# Genera los shiny de los Pokémon 3D a partir de los renders de Pokémon HOME (normal y shiny en la misma pose,
# repositorio público github.com/PokeAPI/sprites, carpeta sprites/pokemon/other/home). Ver Docs/pokemon_3d.md §Shiny.
# Usa el Python de Blender (bpy + numpy) pero no necesita ningún .blend:
#
#   MODO PROYECTO (el normal): lee los materiales ya importados en Resources/Pokemon/3D/pmXXXX/materials/*.tres
#   blender -b --factory-startup -P Tools/Pokemon/make_shiny_textures.py -- --project "C:/.../belium" [--species pm0445,pm0487]
#     → pmXXXX/textures/shiny/<material>_shiny.png (+ .import) y pmXXXX/palettes/pmXXXX_shiny.tres
#
#   MODO BLEND (pruebas): con un .blend abierto, genera en --out y con --preview añade un interruptor «shiny».
#   blender -b "pm0445.blend" -P make_shiny_textures.py -- --blend --out "C:/.../exported/shiny/pm0445" [--preview]
#
# Qué hace:
#   1. Por cada variante del modelo (armature pmXXXX_VV_FF) elige su render de HOME: _00_ → normal, _01_ → hembra
#      (female/) si existe; otras formas se indican en VARIANT_HOME (p. ej. Giratina Origen = 10007).
#   2. Descarga (una vez, en caché) home/<id>.png y home/shiny/<id>.png de github.com/PokeAPI/sprites.
#   3. Agrupa los colores del render normal (k-means en OKLab) y mide cómo cambia cada grupo en el shiny
#      (luminosidad, croma y giro de tono, por mediana de los pares de píxeles).
#   4. Recolorea cada textura de albedo de esa variante conservando el sombreado y guarda <nombre>_shiny.png.
#   5. Con --preview añade a cada material un nodo con la textura shiny y un interruptor «shiny» en la escena
#      (Propiedades de escena → Propiedades personalizadas) para verlo en Blender. No toca nada más.
#
# Solo usa bpy + numpy (vienen con Blender).
import bpy, os, sys, re, json, urllib.request
import numpy as np

HOME_URL = "https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/other/home/"
HERE = os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals() else os.getcwd()

# Ajustes del recoloreo (probados con Garchomp).
CLUSTERS = 24          # grupos de color del render normal
WEIGHT_L = 0.10        # peso de la luminosidad al comparar colores (bajo: la sombra del render no cuenta)
SIGMA = 0.05           # suavidad de la mezcla entre grupos (OKLab)
COUNT_POWER = 1.0      # los grupos grandes ganan a los pequeños con color parecido (boca, sombras)
MIN_SHARE = 0.002      # grupos con menos del 0,2 % de los píxeles se ignoran
GRAY_CHROMA = 0.03     # por debajo, el color no tiene tono fiable

# Formas que no son 00 (normal) ni 01 (hembra): variante → id de HOME. Se puede ampliar o pasar con --map.
VARIANT_HOME = {
    "pm0487_11_00": "487",     # Giratina Modificada
    "pm0487_12_00": "10007",   # Giratina Origen
}

# ---------- color ----------
_M1 = np.array([[0.4122214708, 0.5363325363, 0.0514459929], [0.2119034982, 0.6806995451, 0.1073969566],
                [0.0883024619, 0.2817188376, 0.6299787005]], np.float32)
_M2 = np.array([[0.2104542553, 0.7936177850, -0.0040720468], [1.9779984951, -2.4285922050, 0.4505937099],
                [0.0259040371, 0.7827717662, -0.8086757660]], np.float32)
_iM1, _iM2 = np.linalg.inv(_M1).astype(np.float32), np.linalg.inv(_M2).astype(np.float32)

def to_ok(srgb):
    lin = np.where(srgb <= 0.04045, srgb / 12.92, ((srgb + 0.055) / 1.055) ** 2.4)
    return np.cbrt(lin @ _M1.T) @ _M2.T

def from_ok(lab):
    lin = ((lab @ _iM2.T) ** 3) @ _iM1.T
    lin = np.clip(lin, 0, None)
    return np.clip(np.where(lin <= 0.0031308, lin * 12.92, 1.055 * lin ** (1 / 2.4) - 0.055), 0, 1)

def lch(lab):
    return lab[..., 0], np.hypot(lab[..., 1], lab[..., 2]), np.arctan2(lab[..., 2], lab[..., 1])

# ---------- imágenes ----------
def load_rgba(path):
    im = bpy.data.images.load(path, check_existing=False)
    w, h = im.size
    px = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    return px.reshape(h, w, 4)

def image_rgba(img):
    w, h = img.size
    px = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(px)
    return px.reshape(h, w, 4)

def fetch(rel, cache):
    dst = os.path.join(cache, rel.replace("/", "_"))
    if not os.path.exists(dst):
        os.makedirs(cache, exist_ok=True)
        try:
            urllib.request.urlretrieve(HOME_URL + rel, dst)
        except Exception as e:
            if os.path.exists(dst): os.remove(dst)
            return None
    return dst

def home_pair(home_id, cache):
    n = fetch(home_id + ".png", cache); s = fetch("shiny/" + home_id + ".png", cache)
    return (n, s) if n and s else None

# ---------- mapa de color ----------
def build_map(normal_png, shiny_png):
    A = load_rgba(normal_png); B = load_rgba(shiny_png)
    if A.shape != B.shape:
        raise RuntimeError("los renders normal y shiny no tienen el mismo tamaño")
    m = (A[..., 3] > 0.98) & (B[..., 3] > 0.98)
    NA = to_ok(A[m][:, :3]); NB = to_ok(B[m][:, :3])
    W = np.array([WEIGHT_L, 1, 1], np.float32)
    X = NA * W
    rng = np.random.default_rng(0)
    C = X[rng.choice(len(X), CLUSTERS, replace=False)]
    for _ in range(30):
        lab = ((X[:, None, :] - C[None]) ** 2).sum(-1).argmin(1)
        for k in range(CLUSTERS):
            s = lab == k
            if s.any(): C[k] = X[s].mean(0)
    cnt = np.bincount(lab, minlength=CLUSTERS)
    Ln, Cn, hn = lch(NA); Ls, Cs, hs = lch(NB)
    groups = []
    for k in range(CLUSTERS):
        s = lab == k
        if cnt[k] < len(X) * MIN_SHARE: continue
        na = np.median(NA[s], 0); sa = np.median(NB[s], 0)
        chroma = float(np.median(Cn[s]))
        ok = (Cn[s] > GRAY_CHROMA) & (Cs[s] > GRAY_CHROMA)
        gray = chroma < GRAY_CHROMA or ok.sum() < 10
        rot = 0.0 if gray else float(np.angle(np.mean(np.exp(1j * (hs[s][ok] - hn[s][ok])))))
        ratio = 1.0 if gray else float(min(np.median(Cs[s][ok] / Cn[s][ok]), 3.0))
        groups.append(dict(normal=na.tolist(), shiny=sa.tolist(), dL=float(np.median(Ls[s] - Ln[s])),
                           ratio=ratio, rot=rot, gray=bool(gray), count=int(cnt[k])))
    return groups

def apply_map(rgba, groups, chunk=1 << 18):
    h, w = rgba.shape[:2]
    flat = rgba.reshape(-1, 4); out = flat.copy()
    W = np.array([WEIGHT_L, 1, 1], np.float32)
    Nc = np.array([g["normal"] for g in groups], np.float32)
    dL = np.array([g["dL"] for g in groups], np.float32)
    ratio = np.array([g["ratio"] for g in groups], np.float32)
    rot = np.exp(1j * np.array([g["rot"] for g in groups]))
    abd = np.array([(np.array(g["shiny"][1:]) - np.array(g["normal"][1:])) if g["gray"] else (0, 0)
                    for g in groups], np.float32)
    prior = np.array([g["count"] for g in groups], np.float32) ** COUNT_POWER
    for i in range(0, len(flat), chunk):
        P = to_ok(flat[i:i + chunk, :3])
        d = (((P[:, None, :] - Nc[None]) * W) ** 2).sum(-1)
        wt = np.exp(-(d - d.min(1, keepdims=True)) / SIGMA ** 2) * prior[None]
        wt /= wt.sum(1, keepdims=True)
        L, Cc, hh = lch(P)
        C2 = Cc * (wt @ ratio); h2 = hh + np.angle(wt @ rot); ab = wt @ abd
        R = np.stack([L + wt @ dL, C2 * np.cos(h2) + ab[:, 0], C2 * np.sin(h2) + ab[:, 1]], -1)
        out[i:i + chunk, :3] = from_ok(R.astype(np.float32))
    return out.reshape(h, w, 4)

# ---------- modelo ----------
def albedo_node(mat):
    # Albedo del cuerpo. Los ojos (grupo ScViEye*) se saltan: su color va en las capas lym, no en la textura.
    if not mat or not mat.use_nodes: return None
    for link in mat.node_tree.links:
        if link.to_node.bl_idname == "ShaderNodeGroup" and link.to_socket.name in ("Albedo", "BaseColor") \
                and not (link.to_node.node_tree and link.to_node.node_tree.name.startswith("ScViEye")) \
                and link.from_node.bl_idname == "ShaderNodeTexImage" and link.from_node.image:
            return link
    return None

def variant_home(armature_name, species_num, cache, extra):
    key = re.match(r"(pm\d{4}_\d{2}_\d{2})", armature_name)
    key = key.group(1) if key else armature_name
    if key in extra: return extra[key]
    if key in VARIANT_HOME: return VARIANT_HOME[key]
    vv = key.split("_")[1] if "_" in key else "00"
    if vv == "01" and fetch(f"female/{species_num}.png", cache) and fetch(f"shiny/female/{species_num}.png", cache):
        return f"female/{species_num}"
    return str(species_num)

def run(out_dir, cache, preview=False, extra=None):
    extra = extra or {}
    os.makedirs(out_dir, exist_ok=True)
    report = {"variants": {}, "textures": []}
    done = {}
    for arm in sorted((o for o in bpy.data.objects if o.type == "ARMATURE"), key=lambda o: o.name):
        m = re.match(r"pm(\d{4})", arm.name)
        if not m: continue
        num = str(int(m.group(1)))
        hid = variant_home(arm.name, num, cache, extra)
        pair = home_pair(hid, cache)
        if not pair:
            print(f"[shiny] {arm.name}: no hay render HOME '{hid}', se omite"); continue
        groups = build_map(*pair)
        report["variants"][arm.name] = {"home": hid, "groups": groups}
        for ob in (c for c in bpy.data.objects if c.type == "MESH" and c.parent == arm):
            for slot in ob.material_slots:
                link = albedo_node(slot.material)
                if not link: continue
                img = link.from_node.image
                key = (bpy.path.basename(img.filepath) or img.name, hid)  # copias .001 de la misma textura
                if key in done:
                    if preview: add_preview(slot.material, link, done[key])
                    continue
                base = re.sub(r"\.png(\.\d+)?$", "", img.name)
                path = os.path.join(out_dir, base + "_shiny.png")
                if any(path == t["file"] for t in report["textures"]):  # misma textura en otra variante (body_b de la hembra)
                    path = os.path.join(out_dir, f"{base}_{arm.name.split('_')[1]}_shiny.png")
                px = apply_map(image_rgba(img), groups)
                h, w = px.shape[:2]
                new = bpy.data.images.new(os.path.basename(path)[:-4], w, h, alpha=True)
                new.pixels.foreach_set(px.ravel())
                new.filepath_raw = path; new.file_format = "PNG"; new.save()
                done[key] = new
                report["textures"].append({"material": slot.material.name, "source": img.name,
                                           "variant": arm.name, "home": hid, "file": path})
                print(f"[shiny] {slot.material.name}: {img.name} → {path}")
                if preview: add_preview(slot.material, link, new)
    with open(os.path.join(out_dir, "shiny_report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    if preview: add_switch()
    return report

def add_preview(mat, link, shiny_img):
    nt = mat.node_tree
    if "Shiny Albedo" in nt.nodes: return
    src = link.from_node; dst_socket = link.to_socket
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.name = tex.label = "Shiny Albedo"; tex.image = shiny_img
    tex.location = (src.location.x, src.location.y + 300)
    mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"; mix.name = mix.label = "Shiny Switch"
    mix.location = (src.location.x + 300, src.location.y + 150)
    nt.links.new(src.outputs["Color"], mix.inputs[6]); nt.links.new(tex.outputs["Color"], mix.inputs[7])
    nt.links.new(mix.outputs[2], dst_socket)
    fc = mix.inputs[0].driver_add("default_value"); drv = fc.driver; drv.type = "AVERAGE"
    v = drv.variables.new(); v.name = "shiny"; v.targets[0].id_type = "SCENE"
    v.targets[0].id = bpy.context.scene; v.targets[0].data_path = '["shiny"]'

def add_switch():
    sc = bpy.context.scene
    if "shiny" not in sc: sc["shiny"] = 0
    sc.id_properties_ui("shiny").update(min=0, max=1, description="0 = normal, 1 = shiny")


# ---------- modo proyecto ----------
RE_EXT = re.compile(r'\[ext_resource [^\]]*path="([^"]+)"[^\]]*id="([^"]+)"\]')
RE_PARAM = re.compile(r'^shader_parameter/(\w+) = (.+)$', re.M)
RE_COLOR = re.compile(r'Color\(([^)]+)\)')

def parse_material(path):
    txt = open(path, encoding="utf-8").read()
    ext = {i: p for p, i in RE_EXT.findall(txt)}
    params = {}
    for k, v in RE_PARAM.findall(txt):
        m = re.match(r'ExtResource\("([^"]+)"\)', v)
        if m: params[k] = ext.get(m.group(1), "")
        elif v.startswith("Color("): params[k] = [float(x) for x in RE_COLOR.match(v).group(1).split(",")]
        elif v in ("true", "false"): params[k] = v == "true"
        else:
            try: params[k] = float(v)
            except ValueError: params[k] = v
    name = re.search(r'resource_name = "([^"]*)"', txt)
    return (name.group(1) if name else os.path.basename(path)[:-5]), params

def res_to_abs(root, res):
    return os.path.join(root, res.replace("res://", "").replace("/", os.sep))

def srgb_to_lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def lin_to_srgb(c):
    c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)

def resize_to(img, h, w):
    if img.shape[:2] == (h, w): return img
    ys = (np.arange(h) + 0.5) * img.shape[0] / h - 0.5; xs = (np.arange(w) + 0.5) * img.shape[1] / w - 0.5
    y0 = np.clip(np.floor(ys).astype(int), 0, img.shape[0] - 1); x0 = np.clip(np.floor(xs).astype(int), 0, img.shape[1] - 1)
    y1 = np.clip(y0 + 1, 0, img.shape[0] - 1); x1 = np.clip(x0 + 1, 0, img.shape[1] - 1)
    fy = np.clip(ys - y0, 0, 1)[:, None, None]; fx = np.clip(xs - x0, 0, 1)[None, :, None]
    a = img[y0][:, x0]; b = img[y0][:, x1]; c = img[y1][:, x0]; d = img[y1][:, x1]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

def composite(root, params):
    """Color final del material como lo pinta pokemon_layered.gdshader (albedo × tinte + capas lym), en sRGB."""
    alb = params.get("albedo_texture"); lym = params.get("layer_mask")
    A = load_rgba(res_to_abs(root, alb)) if alb else None
    M = load_rgba(res_to_abs(root, lym)) if lym else None
    if A is None and M is None: return None, False
    if A is None: A = np.ones(M.shape[:2] + (4,), np.float32)
    h, w = A.shape[:2]
    if M is None:
        return A, False
    M = resize_to(M, h, w)
    tint = np.array(params.get("base_tint", [1, 1, 1, 1])[:3], np.float32)
    base = srgb_to_lin(A[..., :3]) * srgb_to_lin(tint)
    gain = float(params.get("layer_mask_gain", 2.0))
    lay = np.clip(M * gain, 0, 1)
    col = base.copy()
    mult = params.get("multiply_layers", True)
    for i in range(4):
        c = srgb_to_lin(np.array(params.get(f"layer{i+1}_color", [1, 1, 1, 1])[:3], np.float32))
        t = base * c if mult else np.broadcast_to(c, base.shape)
        col = col + (t - col) * lay[..., i:i+1]
    out = A.copy(); out[..., :3] = lin_to_srgb(col)
    return out, True

def skip_material(name, params):
    if "outer_energy" in params: return True  # llama (pokemon_fire.gdshader): en el shiny queda igual
    n = name.lower()
    return (not params.get("multiply_layers", True)) or "eye" in n

def variant_of(params):
    for key in ("albedo_texture", "layer_mask"):
        p = params.get(key)
        if p:
            m = re.search(r"(pm\d{4})_(\d{2})(?:_(\d{2}))?_", os.path.basename(p))
            if m: return f"{m.group(1)}_{m.group(2)}_{m.group(3) or '00'}"
    return None

def write_png(px, path):
    h, w = px.shape[:2]
    os.makedirs(os.path.dirname(path), exist_ok=True)
    im = bpy.data.images.new("shiny_tmp", w, h, alpha=True)
    im.pixels.foreach_set(px.astype(np.float32).ravel())
    im.filepath_raw = path; im.file_format = "PNG"; im.save()
    bpy.data.images.remove(im)

def write_import(src_png_abs, dst_png_abs, dst_res):
    # Mismos parámetros que la textura original (VRAM, mipmaps…); Godot completa uid y destino al importar.
    params = ""
    src_imp = src_png_abs + ".import"
    if os.path.exists(src_imp):
        txt = open(src_imp, encoding="utf-8").read()
        if "[params]" in txt: params = txt[txt.index("[params]"):]
    if not params:
        params = "[params]\n\ncompress/mode=2\nmipmaps/generate=true\nprocess/fix_alpha_border=true\n"
    with open(dst_png_abs + ".import", "w", encoding="utf-8", newline="\n") as f:
        f.write('[remap]\n\nimporter="texture"\ntype="CompressedTexture2D"\n\n'
                f'[deps]\n\nsource_file="{dst_res}"\n\n' + params)

def fmt_color(c): return "Color(%.6f, %.6f, %.6f, 1)" % tuple(c[:3])

def write_palette(path, pid, entries):
    ext = ['[ext_resource type="Script" path="res://Source/Pokemon/Appearance/PokemonPalette.cs" id="1_palette"]',
           '[ext_resource type="Script" path="res://Source/Pokemon/Appearance/PokemonMaterialColors.cs" id="2_colors"]']
    subs = []
    for i, e in enumerate(entries):
        lines = [f'[sub_resource type="Resource" id="colors_{i}"]', 'script = ExtResource("2_colors")',
                 f'MaterialName = "{e["material"]}"']
        for k in range(4): lines.append(f'Layer{k+1} = {fmt_color(e["layers"][k])}')
        if e.get("albedo"):
            rid = f"{i + 3}_tex"
            ext.append(f'[ext_resource type="Texture2D" path="{e["albedo"]}" id="{rid}"]')
            lines.append(f'AlbedoOverride = ExtResource("{rid}")')
        subs.append("\n".join(lines))
    refs = ", ".join(f'SubResource("colors_{i}")' for i in range(len(entries)))
    txt = (f'[gd_resource type="Resource" script_class="PokemonPalette" load_steps={len(ext) + len(entries) + 1} format=3]\n\n'
           + "\n".join(ext) + "\n\n" + "\n\n".join(subs) + "\n\n[resource]\nscript = ExtResource(\"1_palette\")\n"
           f'PaletteName = "shiny"\nMaterials = Array[Resource]([{refs}])\n')
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f: f.write(txt)

def run_project(root, species=None, cache=None, extra=None):
    extra = extra or {}
    base_dir = os.path.join(root, "Resources", "Pokemon", "3D")
    cache = cache or os.path.join(root, "Tools", "Pokemon", "_reference", "home")
    pids = species or sorted(d for d in os.listdir(base_dir) if re.match(r"pm\d{4}$", d))
    summary = {}
    for pid in pids:
        mdir = os.path.join(base_dir, pid, "materials")
        if not os.path.isdir(mdir): continue
        num = str(int(pid[2:]))
        maps, done, entries, info = {}, {}, [], []
        for fn in sorted(os.listdir(mdir)):
            if not fn.endswith(".tres"): continue
            name, params = parse_material(os.path.join(mdir, fn))
            if skip_material(name, params): continue
            variant = variant_of(params) or f"{pid}_00_00"
            hid = variant_home(variant, num, cache, extra)
            if hid not in maps:
                pair = home_pair(hid, cache)
                maps[hid] = build_map(*pair) if pair else None
            if maps[hid] is None:
                info.append(f"{name}: sin render HOME {hid}"); continue
            key = (params.get("albedo_texture"), params.get("layer_mask"),
                   tuple(tuple(params.get(f"layer{i}_color", [1, 1, 1, 1])) for i in range(1, 5)), hid)
            if key not in done:
                px, baked_layers = composite(root, params)
                if px is None: continue
                shiny = apply_map(px, maps[hid])
                safe = re.sub(r"[^A-Za-z0-9_]", "_", name)
                rel = f"Resources/Pokemon/3D/{pid}/textures/shiny/{pid}_{safe}_shiny.png"
                dst = os.path.join(root, rel.replace("/", os.sep))
                write_png(shiny, dst)
                src = params.get("albedo_texture") or params.get("layer_mask")
                write_import(res_to_abs(root, src), dst, "res://" + rel)
                done[key] = ("res://" + rel, baked_layers)
                info.append(f"{name}: {hid} → {os.path.basename(dst)}" + (" (capas lym horneadas)" if baked_layers else ""))
            tex, baked = done[key]
            layers = [[1, 1, 1]] * 4 if baked else [params.get(f"layer{i}_color", [1, 1, 1, 1]) for i in range(1, 5)]
            entries.append({"material": name, "albedo": tex, "layers": layers})
        if entries:
            write_palette(os.path.join(base_dir, pid, "palettes", f"{pid}_shiny.tres"), pid, entries)
        summary[pid] = info
        print(f"[shiny] {pid}: " + "; ".join(info))
    with open(os.path.join(cache, "..", "shiny_last_run.json"), "w", encoding="utf-8") as f:
        json.dump(summary, f, indent=1, ensure_ascii=False)
    return summary

if __name__ == "__main__" or "SHINY_ARGS" in globals():
    argv = globals().get("SHINY_ARGS") or (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    def arg(name, default=None):
        return argv[argv.index(name) + 1] if name in argv else default
    extra = json.loads(arg("--map", "{}"))
    if "--blend" not in argv:
        root = arg("--project", os.path.abspath(os.path.join(HERE, "..", "..")))
        sp = arg("--species"); sp = sp.split(",") if sp else None
        run_project(root, sp, arg("--cache"), extra)
    else:
        blend = bpy.data.filepath
        pid = next((re.match(r"(pm\d{4})", o.name).group(1) for o in bpy.data.objects
                    if o.type == "ARMATURE" and re.match(r"pm\d{4}", o.name)), "pm0000")
        out = arg("--out", os.path.join(os.path.dirname(blend), "shiny", pid))
        cache = arg("--cache", os.path.join(HERE, "_reference", "home"))
        run(out, cache, preview="--preview" in argv, extra=extra)
