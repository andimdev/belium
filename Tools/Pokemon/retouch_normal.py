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
# Necesita numpy y Pillow.
import argparse, json, os
import numpy as np
from PIL import Image
from retouch_shiny import ROOT, to_ok, from_ok, step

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


def run(pid):
    base = os.path.join(ROOT, "Resources/Pokemon/3D", pid)
    print(pid)
    for kind, conf in SPECIES[pid].items():
        conf = dict(conf)
        name = conf.pop("texture")
        px = np.asarray(Image.open(os.path.join(base, f"{pid}_{name}")).convert("RGBA"))
        if kind == "spots":
            tones = json.load(open(os.path.join(ROOT, "Resources/Pokemon/3D/color_fit.json"), encoding="utf-8")).get(pid, [])
            px = spots(px, tones, **conf)
        elif kind == "whiten":
            px = whiten(px, **conf)
        else:
            px = eye_mask(px, **conf)
        Image.fromarray(px, "RGBA").save(os.path.join(base, "textures", name))
        print(" ", kind, "→", name)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--species", required=True, help="una o varias, separadas por comas: " + ", ".join(SPECIES))
    for pid in ap.parse_args().species.split(","):
        if pid not in SPECIES:
            raise SystemExit(f"{pid}: sin retoque definido en SPECIES")
        run(pid)
