# Retoques de las texturas normales (no shiny) que el .blend trae distintas de HOME. Después, importar:
#   python Tools/Pokemon/retouch_normal.py --species pm0008
# build_pokemon_assets.py lo ejecuta solo al terminar cada especie de SPECIES. Parte siempre de los PNG que Godot extrae del .glb
# (pmXXXX/<glb>_<textura>.png, sin tocar) y escribe en pmXXXX/textures/: repetirlo da el mismo resultado.
#   eye_mask  Máscara *_eye_lym.png (R contorno, G iris, B pupila, A brillo). La pupila pasa a ser la elipse entera, con una sombra
#             oscura solo arriba, y el iris es todo el resto del interior. R y A no se tocan. Vale para normal y shiny.
#   spots     Manchas de color propio dentro de la piel (mejillas): se guarda en la textura el color que, después del ajuste de
#             color_fit.json, queda en `fitted`. La luz lo aclara: `fitted` es más oscuro que HOME (69, 121, 192) para que en el visor
#             salga (79, 122, 189). Si se cambia ese ajuste, hay que repetir este script.
#   whiten    Zonas blancas o grises que la textura trae teñidas: `keep` es la parte del croma que se conserva y `light`, lo que se aclaran.
#             Un retoque puede llevar una lista de texturas.
#   eye_disc  Máscara del ojo dibujada de cero (R fondo, G iris, B pupila) cuando el diseño del ojo es otro que el de HOME: iris redondo sobre
#             fondo oscuro y pupila vertical. Los colores de las capas van en import_hints.json (layer_colors y layer_colors_shiny).
#   repaint   Colores lisos de la textura cambiados solo para el shiny: escribe otra textura (`out`) que la paleta usa como AlbedoOverride
#             (import_hints.json, "albedo_shiny": {"<material>": "<out>"}).
#   ring      Zona redonda de un color liso (en UV, 0-1): el borde negro del ojo de HOME, que la textura trae del gris del cuerpo.
#   eye_rim   Cerco oscuro y fino en el borde de un ojo cuyo iris llega hasta el final de la malla: pinta el canal `dark` de la máscara desde
#             `start` (1 = borde de `ellipse`, lo que la piel deja ver del ojo: centro y semiejes en UV). `value` es cuánto tapa el iris (el shader lo dobla).
#   blacken   Zona gris muy oscura que en HOME es negra: su claridad OKLab se multiplica por `light`. `dark`: claridad donde deja de actuar.
#   trim      Relleno de la máscara *_lym.png recortado: dentro de `box` (px: x0, y0, x1, y1) solo se queda lo que usan las mallas de `mesh`, con
#             1 px de margen; el resto pasa a `fill` (el color de alrededor). De lejos, los mipmaps mezclan el relleno con las islas UV vecinas y
#             salen líneas de otro color. Lee la UV del .glb.
# Necesita numpy y Pillow.
import argparse, json, os, struct, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from retouch_shiny import ROOT, to_ok, from_ok, step

if hasattr(sys.stdout, "reconfigure"): sys.stdout.reconfigure(encoding="utf-8")  # «→» no existe en cp1252

SPECIES = {
    "pm0008": {
        # pupil: centro x, y y semiejes, medidos en la propia máscara. shade: filas (de 256) donde la sombra pasa de negra a nada.
        "eye_mask": {"texture": "pm0008_00_00_eye_lym.png", "pupil": (135.6, 122.8, 13.8, 40.4), "shade": (78, 90)},
        # centers y reach en píxeles; chroma: croma OKLab de la piel y de la mancha en la textura original.
        "spots": {"texture": "pm0008_00_00_body_a_alb.png", "centers": ((414, 422), (609, 422)), "reach": (34, 18),
                  "chroma": (0.074, 0.094), "fitted": (16, 63, 122)},
    },
    "pm0009": {
        # Esta máscara lleva la pupila en G y el iris en B. En HOME casi todo el ojo es negro y el iris solo asoma abajo.
        "eye_mask": {"texture": "pm0009_00_00_eye_lym.png", "pupil": (128.0, 121.0, 12.5, 34.0), "shade": (125, 131), "iris": 2, "dark": 1},
        # Borde del caparazón y cañones: lavanda en la textura, blancos y grises neutros en HOME.
        "whiten": {"texture": "pm0009_00_00_body_b_alb.png", "hue": (215, 330), "keep": 0.2, "light": 0.03},
    },
    "pm0445_51": {
        # Medidas en UV (0-1). El .blend trae todo el ojo amarillo, con la pupila inclinada; en HOME el iris es un disco junto al hocico.
        "eye_disc": {"texture": "pm0445_51_00_eye_lym.png", "size": 256, "iris": (0.68, 0.52, 0.285), "pupil": (0.70, 0.45, 0.024, 0.14), "tilt": 0.22},
        # Lengua y paladar del shiny (los huecos entre los dientes con la boca cerrada): en HOME son rosas; en la textura, salmón y granate.
        "repaint": {"texture": "pm0445_51_00_body_a_alb.png", "out": "pm0445_51_00_body_a_alb_shiny.png", "tones": "pm0445_51_shiny",
                    "colors": (((224, 121, 116), (205, 112, 128)), ((128, 48, 53), (104, 58, 70)))},
    },
    "pm0445_52": {
        # El .blend lo trae pegado al hocico y casi oculto bajo el párpado; en HOME está centrado en la abertura del ojo.
        "eye_disc": {"texture": "pm0445_52_00_eye_lym.png", "size": 256, "iris": (0.585, 0.575, 0.105), "pupil": (0.585, 0.59, 0.022, 0.075), "tilt": 0.0},
        # Los dientes ocupan ocho islas pequeñas en una mancha roja y blanca pegada a la isla de la cola: líneas rosas en la cadera y la cola.
        "trim": {"texture": "pm0445_52_00_body_a_lym.png", "mesh": "teeth", "material": "body_a", "box": (0, 0, 212, 197), "fill": (255, 0, 0, 0)},
    },
    "pm0491": {
        "ring": {"texture": "pm0491_00_00_body_b_alb.png", "center": (0.9184, 0.7466), "radius": (0.032, 0.036), "color": (8, 8, 9)},
        # Puntas del humo, la falda y la cola: malva en la textura; en HOME, del mismo gris que el cuerpo.
        "whiten": [{"texture": f"pm0491_00_00_body_{t}_alb.png", "hue": (265, 345), "keep": 0.0, "light": 0.0} for t in "ab"],
    },
    "pm0387": {
        "eye_rim": {"texture": "pm0387_00_00_eye_lym.png", "ellipse": (0.510, 0.472, 0.234, 0.441), "start": (0.925, 0.965), "value": 0.42, "dark": 2},
        # Marco del caparazón: gris oscuro en la textura, negro en HOME (en el shiny sí es gris: se queda el de la textura).
        "blacken": {"texture": "pm0387_00_00_body_alb.png", "light": 0.55, "dark": (0.36, 0.42)},
    },
}


def fit_color(lab, tones):
    """La misma cuenta que fit_color() de pokemon_layered.gdshader (sin el croma extra del mapa), en OKLab."""
    h, c = np.arctan2(lab[2], lab[1]), np.hypot(lab[1], lab[2])
    total = np.array([0.0, 1.3, 1.0, 1.0]) * 0.08
    for t in tones:
        away = abs((h - np.radians(t["hue"]) + np.pi) % (2 * np.pi) - np.pi) / 0.35
        total = total + np.array([np.radians(t["turn"]), t["chroma"], t["light"], 1.0]) * np.exp(-away * away)
    turn, chroma, light = total[:3] / total[3]
    k = step(c, 0.02, 0.05)
    turn, chroma, light = turn * k, 1 + (chroma - 1) * k, 1 + (light - 1) * k
    return np.array([lab[0] * light, c * chroma * np.cos(h + turn), c * chroma * np.sin(h + turn)])


def unfit_color(rgb, tones):
    """Color de textura (OKLab) que el ajuste convierte en rgb."""
    goal = to_ok(rgb)
    lab = goal.copy()
    for _ in range(200):
        lab = lab + 0.5 * (goal - fit_color(lab, tones))
    if np.abs(fit_color(lab, tones) - goal).max() > 1e-3:
        raise SystemExit(f"el ajuste de color no puede dar {rgb}")
    return lab


def eye_mask(px, pupil, shade, iris=1, dark=2):
    """iris y dark: canales de la máscara con el iris y la pupila (G y B en pm0008)."""
    out = px.copy()
    ring = px[..., 0].astype(float) / 255
    y, x = np.mgrid[:px.shape[0], :px.shape[1]].astype(float)
    solid = ring > 0.5
    left, right = np.maximum.accumulate(solid, 1), np.maximum.accumulate(solid[:, ::-1], 1)[:, ::-1]
    up, down = np.maximum.accumulate(solid, 0), np.maximum.accumulate(solid[::-1], 0)[::-1]
    inside = (left & right & up & down) * (1 - ring)  # interior del contorno, sin restos fuera
    cx, cy, rx, ry = pupil
    away = np.hypot((x - cx) / rx, (y - cy) / ry)
    black = np.maximum(np.clip((1 - away) * rx + 0.5, 0, 1), 1 - step(y, *shade))
    # El shader dobla la máscara y la recorta: se guarda la mitad en la transición para que el borde salga suave y en su sitio.
    half = np.where(black >= 1, 1.0, black * 0.5)
    out[..., dark] = np.round(255 * inside * half)
    out[..., iris] = np.round(255 * inside * (1 - half))
    return out


def eye_disc(size, iris, pupil, tilt):
    y, x = (np.mgrid[:size, :size] + 0.5) / size
    disc = np.clip((iris[2] - np.hypot(x - iris[0], y - iris[1])) * size + 0.5, 0, 1)
    cx, cy, rx, ry = pupil
    away = np.hypot((x - cx + (y - cy) * tilt) / rx, (y - cy) / ry)
    black = np.clip((1 - away) * rx * size + 0.5, 0, 1)
    out = np.stack([(1 - disc) * (1 - black), disc * (1 - black), black, np.zeros_like(x)], -1)
    return np.round(out * 255).astype(np.uint8)


def spots(px, tones, centers, reach, chroma, fitted):
    out = px.copy()
    lab = to_ok(px[..., :3])
    y, x = np.mgrid[:px.shape[0], :px.shape[1]].astype(float)
    near = np.min([np.hypot((x - cx) / reach[0], (y - cy) / reach[1]) for cx, cy in centers], 0) < 1
    mask = step(np.hypot(lab[..., 1], lab[..., 2]), *chroma) * near
    shift = unfit_color(fitted, tones) - np.median(lab[mask > 0.9], 0)
    new = np.round(from_ok(lab + shift * mask[..., None])).astype(np.uint8)
    out[..., :3] = np.where(mask[..., None] > 0, new, px[..., :3])
    print("  manchas: %d px, textura %s" % ((mask > 0.5).sum(), np.median(out[mask > 0.9][:, :3], 0)))
    return out


def whiten(px, hue, keep, light):
    out = px.copy()
    lab = to_ok(px[..., :3])
    h, c = np.degrees(np.arctan2(lab[..., 2], lab[..., 1])) % 360, np.hypot(lab[..., 1], lab[..., 2])
    w = step(h, hue[0] - 15, hue[0]) * (1 - step(h, hue[1], hue[1] + 15)) * (1 - step(c, 0.05, 0.07))
    lab[..., 1:] *= (1 - (1 - keep) * w)[..., None]
    lab[..., 0] = np.minimum(1, lab[..., 0] + light * w * step(lab[..., 0], 0.5, 0.7))
    out[..., :3] = np.where(w[..., None] > 0, np.round(from_ok(lab)), px[..., :3])
    return out


def repaint(px, tones, colors):
    """colors: (color liso de la textura, color que debe quedar después del ajuste de color_fit.json)."""
    out = px.copy()
    for old, fitted in colors:
        mask = np.abs(px[..., :3].astype(int) - old).max(-1) < 14
        new = np.round(np.clip(from_ok(unfit_color(fitted, tones)[None]), 0, 255))[0]
        out[mask, :3] = new
        print("  repintado: %d px, textura %s" % (mask.sum(), new))
    return out


def ring(px, center, radius, color):
    """radius: dónde empieza y dónde acaba el paso del color liso a la textura."""
    y, x = (np.mgrid[:px.shape[0], :px.shape[1]] + 0.5) / px.shape[0]
    w = (1 - step(np.hypot(x - center[0], y - center[1]), *radius))[..., None]
    out = px.copy()
    out[..., :3] = np.round(px[..., :3] * (1 - w) + np.array(color) * w)
    return out


def eye_rim(px, ellipse, start, value, dark):
    y, x = (np.mgrid[:px.shape[0], :px.shape[1]] + 0.5) / px.shape[0]
    w = step(np.hypot((x - ellipse[0]) / ellipse[2], (y - ellipse[1]) / ellipse[3]), *start)
    out = px.copy()
    out[..., dark] = np.maximum(px[..., dark], np.round(255 * value * w))
    return out


def blacken(px, light, dark):
    out = px.copy()
    lab = to_ok(px[..., :3])
    w = (1 - step(np.hypot(lab[..., 1], lab[..., 2]), 0.012, 0.024)) * (1 - step(lab[..., 0], *dark))
    lab[..., 0] *= 1 - (1 - light) * w
    out[..., :3] = np.where(w[..., None] > 0, np.round(from_ok(lab)), px[..., :3])
    print("  negro: %.1f %%" % (100 * (w > 0.5).mean()))
    return out


def uv_triangles(glb, mesh, material):
    """Triángulos (n, 3, 2) en UV de la textura, con el pliegue de los modelos de Z-A (media textura reflejada)."""
    raw = open(glb, "rb").read()
    size = struct.unpack("<I", raw[12:16])[0]
    doc, data = json.loads(raw[20:20 + size]), raw[28 + size:]

    def read(index):
        a = doc["accessors"][index]
        v = doc["bufferViews"][a["bufferView"]]
        width, kind = {"SCALAR": 1, "VEC2": 2}[a["type"]], {5126: "<f4", 5123: "<u2", 5125: "<u4"}[a["componentType"]]
        return np.frombuffer(data, kind, a["count"] * width, v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(-1, width)

    found = [read(p["attributes"]["TEXCOORD_0"]).astype(float)[read(p["indices"]).reshape(-1, 3)] for m in doc["meshes"] if mesh in m["name"]
             for p in m["primitives"] if doc["materials"][p["material"]]["name"].startswith(material)]
    if not found:
        raise SystemExit(f"{glb}: sin malla «{mesh}» con el material «{material}»")
    uv = np.concatenate(found)
    fold = (uv[..., 0] * 2 - 1) * 0.5
    return np.stack([np.abs((fold - np.floor(fold)) * 2 - 1), uv[..., 1] % 1.0], -1)


def trim(px, triangles, box, fill):
    h, w = px.shape[:2]
    big = Image.new("L", (w * 4, h * 4))
    draw = ImageDraw.Draw(big)
    for t in triangles * (w * 4, h * 4):
        draw.polygon([tuple(p) for p in t], fill=255)
    used = np.asarray(big).reshape(h, 4, w, 4).max((1, 3))
    keep = np.asarray(Image.fromarray(used).filter(ImageFilter.MaxFilter(3))) > 0
    x0, y0, x1, y1 = box
    out = px.copy()
    out[y0:y1, x0:x1][~keep[y0:y1, x0:x1]] = fill
    print("  recortado: %d px" % (out != px).any(-1).sum())
    return out


def run(pid):
    base = os.path.join(ROOT, "Resources/Pokemon/3D", *([pid.split("_")[0]] if "_" in pid else []), pid)  # las megas, dentro de su especie
    print(pid)
    done = {}  # textura ya retocada en esta pasada: otro retoque de la misma sigue desde ahí
    for kind, conf in ((k, c) for k, v in SPECIES[pid].items() for c in (v if isinstance(v, list) else [v])):
        conf = dict(conf)
        name = conf.pop("texture")
        out = conf.pop("out", name)
        px = None if kind == "eye_disc" else done[out] if out in done else np.asarray(Image.open(os.path.join(base, f"{pid}_{name}" if out == name else f"textures/{name}")).convert("RGBA"))
        if kind == "eye_disc":
            px = eye_disc(**conf)
        elif kind == "spots":
            tones = json.load(open(os.path.join(ROOT, "Resources/Pokemon/3D/color_fit.json"), encoding="utf-8")).get(pid, [])
            px = spots(px, tones, **conf)
        elif kind == "repaint":
            tones = json.load(open(os.path.join(ROOT, "Resources/Pokemon/3D/color_fit.json"), encoding="utf-8"))[conf.pop("tones")]
            px = repaint(px, tones, **conf)
        elif kind == "ring":
            px = ring(px, **conf)
        elif kind == "whiten":
            px = whiten(px, **conf)
        elif kind == "eye_rim":
            px = eye_rim(px, **conf)
        elif kind == "blacken":
            px = blacken(px, **conf)
        elif kind == "trim":
            px = trim(px, uv_triangles(os.path.join(base, pid + ".glb"), conf.pop("mesh"), conf.pop("material")), **conf)
        else:
            px = eye_mask(px, **conf)
        done[out] = px
        Image.fromarray(px, "RGBA").save(os.path.join(base, "textures", out))
        print(" ", kind, "→", out)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--species", required=True, help="una o varias, separadas por comas: " + ", ".join(SPECIES))
    for pid in ap.parse_args().species.split(","):
        if pid not in SPECIES:
            raise SystemExit(f"{pid}: sin retoque definido en SPECIES")
        run(pid)
