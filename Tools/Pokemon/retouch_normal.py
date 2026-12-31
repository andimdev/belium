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
#   outline   Contorno oscuro y fino del ojo, por dentro de `polygon` (lo que la piel deja ver del ojo, en UV): pinta el canal `dark` de la máscara
#             hasta `width` (en UV) del borde y todo lo de fuera, que queda bajo la piel. `cover`: tapa también el borde del iris.
#   smooth    Máscara del ojo pequeña (128 px) con el borde del iris dentado: la amplía `scale` veces y redondea los bordes. Va antes de `outline`.
#   blacken   Zona gris muy oscura que en HOME es negra: su claridad OKLab se multiplica por `light`. `dark`: claridad donde deja de actuar.
#   trim      Relleno de la máscara *_lym.png recortado: dentro de `box` (px: x0, y0, x1, y1) solo se queda lo que usan las mallas de `mesh`, con
#             1 px de margen; el resto pasa a `fill` (el color de alrededor). De lejos, los mipmaps mezclan el relleno con las islas UV vecinas y
#             salen líneas de otro color. Lee la UV del .glb.
#   mirror    Rugosidad: quita las manchas brillantes que solo están en un lado de una textura simétrica, copiando el otro.
#   zones     Cada zona de color de la textura pintada con su color de HOME ya corregido por la luz, con la misma función que el shiny
#             (`paint` y `colors`, en retouch_shiny.py). Para texturas con más zonas que los 3 tonos de color_fit.json.
#             `source`: parte de otro PNG del .glb cuando el .blend no trae esa textura (la cara de la hembra de pm0396).
#   pad       Normal del .glb: rellena hacia fuera el margen de las islas UV de un material con lo de dentro. Si el margen trae un bisel de otra
#             cara, se filtra por el borde y un metal pulido lo convierte en una línea de puntos blancos.
#   roughen   Rugosidad mínima de un material donde su mapa de metal (`metal`) es blanco: sin filos quemados. Lo no metálico no cambia.
#   bleed     Máscara *_lym.png: lo que no tiene capa (salvo el interior de lo que la malla usa así, como los dientes) toma el color más cercano. Si queda en negro (sin capa) y el albedo es
#             blanco, los mipmaps y la compresión dejan motas y líneas blancas en las juntas. Lee la UV del .glb.
#   eye_shade Ojo de un solo color con la mitad de abajo más clara, como en HOME: canal `iris` de la máscara de 0 a 1 entre las filas `rows` (0-1).
#   tint      Pinta el albedo de `color` donde la máscara lleva la capa `layer`, solo entre las filas `rows` (0-1). Para albedos blancos: multiplica la capa.
# Necesita numpy y Pillow.
import argparse, json, os, struct, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from retouch_shiny import ROOT, to_ok, from_ok, step, pm0388_paint, P388_NORMAL, pm0389_paint, P389_NORMAL, pm0390_paint, P390_NORMAL, pm0391_paint, P391_NORMAL, pm0392_paint, P392_NORMAL, pm0393_paint, P393_NORMAL, pm0394_paint, P394_NORMAL, pm0395_paint, P395_NORMAL, pm0396_paint, P396_NORMAL, pm0397_paint, P397_NORMAL, pm0398_paint, P398_NORMAL, pm0401_paint, P401_NORMAL, pm0402_paint, P402_NORMAL, pm0403_paint, P403_NORMAL, pm0404_paint, P404_NORMAL, pm0405_paint, P405_NORMAL, pm0147_paint, P147_NORMAL, pm0148_paint, P148_NORMAL, pm0149_paint, P149_NORMAL, pm0150_paint, P150_NORMAL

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
    "pm0388": {
        "zones": [{"texture": f"pm0388_00_00_body_{m}_alb.png", "paint": pm0388_paint, "colors": P388_NORMAL} for m in "ab"],
    },
    "pm0389": {
        "zones": [{"texture": f"pm0389_00_00_body_{m}_alb.png", "paint": pm0389_paint, "colors": P389_NORMAL} for m in "ab"],
    },
    "pm0390": {
        "zones": [{"texture": f"pm0390_00_00_body_{m}_alb.png", "paint": pm0390_paint, "colors": P390_NORMAL} for m in "ab"],
        # En HOME el blanco del ojo lleva un contorno negro que el .blend no trae. Polígono medido en el modelo con los ojos abiertos.
        "outline": {"texture": "pm0390_00_00_eye_lym.png", "dark": 2, "width": 0.018, "polygon": (
            (0.761, 0.502), (0.766, 0.555), (0.762, 0.612), (0.754, 0.675), (0.742, 0.754), (0.722, 0.84), (0.705, 0.888), (0.557, 0.894), (0.475, 0.894),
            (0.367, 0.888), (0.329, 0.825), (0.299, 0.743), (0.286, 0.669), (0.274, 0.61), (0.27, 0.502), (0.271, 0.45), (0.274, 0.394), (0.279, 0.33),
            (0.302, 0.265), (0.337, 0.193), (0.396, 0.135), (0.474, 0.109), (0.556, 0.122), (0.625, 0.166), (0.675, 0.226), (0.712, 0.284), (0.733, 0.344),
            (0.75, 0.398), (0.759, 0.45))},
    },
    "pm0391": {
        "zones": {"texture": "pm0391_00_00_body_a_alb.png", "paint": pm0391_paint, "colors": P391_NORMAL},
        # Contorno del ojo, como en pm0390. Es recto por arriba: lo tapa el párpado caído.
        "outline": {"texture": "pm0391_00_00_eye_lym.png", "dark": 2, "width": 0.022, "polygon": (
            (0.855, 0.488), (0.876, 0.53), (0.873, 0.567), (0.854, 0.645), (0.821, 0.72), (0.778, 0.795), (0.711, 0.85), (0.634, 0.894), (0.546, 0.906),
            (0.459, 0.894), (0.378, 0.869), (0.306, 0.827), (0.248, 0.77), (0.203, 0.705), (0.171, 0.636), (0.147, 0.564), (0.137, 0.488), (0.124, 0.408),
            (0.137, 0.326), (0.153, 0.234), (0.184, 0.135), (0.215, 0.07), (0.26, 0.069), (0.387, 0.133), (0.47, 0.183), (0.529, 0.228), (0.576, 0.259),
            (0.616, 0.291), (0.653, 0.32), (0.694, 0.349), (0.736, 0.384), (0.787, 0.428))},
    },
    "pm0392": {
        "zones": [{"texture": f"pm0392_00_00_body_{m}_alb.png", "paint": pm0392_paint, "colors": P392_NORMAL} for m in "ab"],
        # Contorno oscuro y fino del ojo, como en HOME.
        "outline": {"texture": "pm0392_00_00_eye_lym.png", "dark": 2, "width": 0.014, "polygon": (
            (0.13, 0.345), (0.2, 0.34), (0.31, 0.341), (0.41, 0.35), (0.51, 0.37), (0.58, 0.382), (0.63, 0.396), (0.694, 0.419), (0.76, 0.447),
            (0.82, 0.472), (0.872, 0.496), (0.86, 0.533), (0.798, 0.582), (0.752, 0.613), (0.717, 0.638), (0.646, 0.66), (0.59, 0.67), (0.51, 0.666),
            (0.4, 0.658), (0.31, 0.648), (0.236, 0.612), (0.19, 0.5), (0.16, 0.42))},
    },
    "pm0393": {
        "zones": [{"texture": f"pm0393_00_00_body_{m}_alb.png", "paint": pm0393_paint, "colors": P393_NORMAL} for m in "ab"],
    },
    "pm0394": {
        "zones": {"texture": "pm0394_00_00_body_alb.png", "paint": pm0394_paint, "colors": P394_NORMAL},
        "smooth": {"texture": "pm0394_00_00_eye_lym.png", "scale": 4},
        # Contorno oscuro del ojo, como en HOME: fino alrededor y más grueso arriba (el polígono baja 0,04 en el borde del párpado).
        "outline": {"texture": "pm0394_00_00_eye_lym.png", "dark": 2, "width": 0.012, "cover": True, "polygon": (
            (0.103, 0.431), (0.102, 0.388), (0.106, 0.263), (0.110, 0.216), (0.169, 0.230), (0.329, 0.302), (0.515, 0.390), (0.702, 0.477), (0.765, 0.504),
            (0.863, 0.548), (0.855, 0.612), (0.839, 0.667), (0.824, 0.706), (0.78, 0.765), (0.753, 0.792), (0.725, 0.812), (0.671, 0.839), (0.557, 0.867),
            (0.51, 0.867), (0.424, 0.859), (0.333, 0.831), (0.298, 0.816), (0.192, 0.745), (0.176, 0.718), (0.141, 0.655), (0.125, 0.62), (0.106, 0.514))},
    },
    "pm0395": {
        "zones": {"texture": "pm0395_00_00_body_alb.png", "paint": pm0395_paint, "colors": P395_NORMAL},
        # Metal (body_01): sin puntos blancos en los bordes ni filos quemados.
        "pad": {"texture": "pm0395_00_00_body_nrm.png", "mesh": "body", "material": "body_01", "other": "body_00", "edge": 2, "steps": 26},
        "roughen": {"texture": "pm0395_00_00_body_rgn.png", "mesh": "body", "material": "body_01", "other": "body_00",
                    "metal": "pm0395_00_00_body_mtl.png", "floor": 0.6, "steps": 8},
        "smooth": {"texture": "pm0395_00_00_eye_lym.png", "scale": 4},
        # Contorno oscuro del ojo, como en HOME: fino alrededor y más grueso arriba.
        "outline": {"texture": "pm0395_00_00_eye_lym.png", "dark": 0, "width": 0.014, "cover": True, "polygon": (
            (0.068, 0.26), (0.2, 0.327), (0.33, 0.391), (0.46, 0.455), (0.6, 0.524), (0.74, 0.593), (0.9, 0.67), (0.87, 0.71), (0.8, 0.738),
            (0.7, 0.755), (0.617, 0.765), (0.54, 0.75), (0.42, 0.705), (0.36, 0.66), (0.26, 0.565), (0.18, 0.46), (0.12, 0.375), (0.07, 0.275))},
    },
    "pm0396": {
        # `source`: parte de otra textura del .glb (la hembra no trae la suya; ver pm0396_female).
        "zones": [{"texture": f"pm0396_{v}_00_body_{m}_alb.png", "source": f"pm0396_pm0396_00_00_body_{m}_alb.png",
                   "paint": (lambda lab, colors, f=v == "01": pm0396_paint(lab, colors, f)), "colors": P396_NORMAL} for v, m in (("00", "a"), ("01", "a"), ("00", "b"))],
    },
    "pm0397": {
        "zones": [{"texture": f"pm0397_{t}_alb.png", "paint": pm0397_paint, "colors": P397_NORMAL} for t in ("00_00_body_a", "01_00_body_a", "00_00_body_b")],
    },
    "pm0401": {
        "zones": [{"texture": f"pm0401_00_00_body_{t}_alb.png", "source": f"pm0401_pm0401_00_00_body_{t}_alb.png",
                   "paint": (lambda lab, colors, head=t == "a": pm0401_paint(lab, colors, head)), "colors": P401_NORMAL} for t in "ab"],
    },
    "pm0402": {
        "zones": [{"texture": f"pm0402_00_00_body_{t}_alb.png", "source": f"pm0402_pm0402_00_00_body_{t}_alb.png",
                   "paint": (lambda lab, colors, body=t == "a": pm0402_paint(lab, colors, body)), "colors": P402_NORMAL} for t in "ab"],
    },
    "pm0403": {
        "zones": [{"texture": f"pm0403_{t}_alb.png", "paint": (lambda lab, colors, head=t[-1] == "a": pm0403_paint(lab, colors, head)), "colors": P403_NORMAL}
                  for t in ("00_00_body_a", "01_00_body_a", "00_00_body_b", "01_00_body_b")],
        "smooth": {"texture": "pm0403_00_00_eye_lym.png", "scale": 2},
    },
    "pm0150": {
        "zones": [{"texture": f"pm0150_00_00_body_{t}_alb.png", "paint": pm0150_paint, "colors": P150_NORMAL} for t in "ab"],
    },
    "pm0149": {
        "zones": [{"texture": f"pm0149_00_00_body_{t}_alb.png", "paint": (lambda lab, colors, head=t == "b": pm0149_paint(lab, colors, head)), "colors": P149_NORMAL}
                  for t in "ab"],
    },
    "pm0148": {
        "zones": [{"texture": "pm0148_00_00_body_a_alb.png", "paint": pm0148_paint, "colors": P148_NORMAL},
                  {"texture": "pm0148_00_00_body_b_alb.png", "paint": lambda lab, colors: pm0148_paint(lab, colors, True), "colors": P148_NORMAL}],
    },
    "pm0147": {
        "zones": [{"texture": "pm0147_00_00_body_alb.png", "paint": pm0147_paint, "colors": P147_NORMAL}],
    },
    "pm0405": {
        "zones": [{"texture": f"pm0405_00_00_body_{t}_alb.png", "paint": (lambda lab, colors, head=t == "b": pm0405_paint(lab, colors, head)), "colors": P405_NORMAL}
                  for t in "ab"],
        "smooth": {"texture": "pm0405_00_00_eye_lym.png", "scale": 2},
        # Dos manchas brillantes en un solo lado: en el menú, un mechón de la muñeca se veía casi blanco.
        "mirror": {"texture": "pm0405_00_00_body_a_rgn.png", "source": "textures/pm0405_00_00_body_a_rgn.png", "dark": 130, "light": 160},
    },
    "pm0404": {
        "zones": [{"texture": f"pm0404_{t}_alb.png", "paint": (lambda lab, colors, head=t[-1] == "b": pm0404_paint(lab, colors, head)), "colors": P404_NORMAL}
                  for t in ("00_00_body_a", "01_00_body_a", "00_00_body_b", "01_00_body_b")],
        "smooth": {"texture": "pm0404_00_00_eye_lym.png", "scale": 2},
    },
    "pm0400": {
        "bleed": [{"texture": f"pm0400_00_00_body_{m}_lym.png", "mesh": "mesh", "material": f"body_{m}"} for m in "ab"],
    },
    "pm0399": {
        "bleed": [{"texture": f"pm0399_00_00_body_{m}_lym.png", "mesh": "mesh", "material": f"body_{m}"} for m in "ab"],
        "eye_shade": {"texture": "pm0399_00_00_eye_lym.png", "rows": (0.5, 0.72)},
        # Vientre: usa la capa crema de la cara, pero en HOME es más apagado. El albedo multiplica la capa.
        "tint": {"texture": "pm0399_00_00_body_a_alb.png", "source": "textures/pm0399_00_00_body_a_alb.png", "mask": "pm0399_00_00_body_a_lym.png", "layer": 1, "rows": (0.0, 0.62), "color": (0.80, 0.745, 0.91)},
    },
    "pm0398": {
        "zones": [{"texture": f"pm0398_{t}_alb.png", "paint": (lambda lab, colors, wing=t[-1] == "b": pm0398_paint(lab, colors, wing)), "colors": P398_NORMAL}
                  for t in ("00_00_body_a", "01_00_body_a", "00_00_body_b")],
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


def outline(px, polygon, width, dark, cover=False):
    y, x = (np.mgrid[:px.shape[0], :px.shape[1]] + 0.5) / px.shape[0]
    p = np.array(polygon)
    away, inside = np.full(x.shape, 9.0), np.zeros(x.shape, bool)
    for (ax, ay), (bx, by) in zip(p, np.roll(p, -1, 0)):
        t = np.clip(((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
        away = np.minimum(away, np.hypot(x - ax - t * (bx - ax), y - ay - t * (by - ay)))
        inside ^= ((ay > y) != (by > y)) & (x < (bx - ax) * (y - ay) / (by - ay if by != ay else 1) + ax)
    line = np.where(inside, np.clip((width - away) * px.shape[0] + 0.5, 0, 1), 1.0)
    out = px.copy()
    # El shader dobla la máscara y la recorta: la mitad en la transición, para que el borde salga suave y en su sitio.
    out[..., dark] = np.maximum(px[..., dark], np.round(255 * np.where(line >= 1, 1.0, line * 0.5)))
    if cover:  # las capas de encima (el borde del iris) no asoman sobre el contorno
        out[..., dark + 1:] = np.round(px[..., dark + 1:] * (1 - line)[..., None])
    return out


def smooth(px, scale):
    big = Image.fromarray(px, "RGBA").split()
    size = (px.shape[1] * scale, px.shape[0] * scale)
    out = []
    for band in big:
        v = np.asarray(band.resize(size, Image.BICUBIC).filter(ImageFilter.GaussianBlur(scale * 0.7))).astype(float)
        v = v / max(v.max(), 1.0)
        out.append(np.round(255 * np.clip((v - 0.5) * 3 + 0.5, 0, 1)))
    return np.stack(out, -1).astype(np.uint8)


def blacken(px, light, dark):
    out = px.copy()
    lab = to_ok(px[..., :3])
    w = (1 - step(np.hypot(lab[..., 1], lab[..., 2]), 0.012, 0.024)) * (1 - step(lab[..., 0], *dark))
    lab[..., 0] *= 1 - (1 - light) * w
    out[..., :3] = np.where(w[..., None] > 0, np.round(from_ok(lab)), px[..., :3])
    print("  negro: %.1f %%" % (100 * (w > 0.5).mean()))
    return out


def mirror(px, dark, light):
    """Rugosidad de una textura simétrica: una mancha brillante (menos de `dark`) que no está al otro lado (más de `light`) toma el valor de allí."""
    other = px[:, ::-1]
    bad = (px[..., 0] < dark) & (other[..., 0] > light)
    for step in ((0, 1), (0, -1), (1, 1), (1, -1)):  # y su borde
        bad = bad | np.roll(bad, step[1], step[0])
    print(f"  {bad.sum()} píxeles copiados del otro lado")
    return np.where(bad[..., None], other, px)


def zones(px, paint, colors):
    out = px.copy()
    out[..., :3] = np.round(from_ok(paint(to_ok(px[..., :3]), colors)))
    return out


def uv_triangles(glb, mesh, material, folded=True):
    """Triángulos (n, 3, 2) en UV de la textura; `folded`: con el pliegue de los modelos de Z-A (media textura reflejada)."""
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
    if not folded:
        return uv - np.floor(uv.min(1, keepdims=True))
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


def covered(triangles, size):
    """Píxeles que usan los triángulos."""
    h, w = size
    mask = Image.new("L", (w, h))
    draw = ImageDraw.Draw(mask)
    for t in triangles * (w, h):
        draw.polygon([tuple(p) for p in t], fill=255)
    return np.asarray(mask) > 0


def around(a):
    return [np.roll(a, s, (0, 1)) for s in ((0, 1), (0, -1), (1, 0), (-1, 0))]


def grow(mask, steps):
    for _ in range(steps):
        mask = mask | np.any(around(mask), 0)
    return mask


def pad(px, used, others, edge, steps):
    """`edge`: píxeles del borde de la isla que ya vienen mezclados con el margen y también se rehacen."""
    value, good = px.astype(float), ~grow(~used, edge)
    for _ in range(steps):
        near = np.sum(around(good), 0)
        new = (near > 0) & ~good
        value[new] = np.sum(around(value * good[..., None]), 0)[new] / near[new][:, None]
        good = good | new
    out, free = px.copy(), good & ~others
    out[free] = np.round(value[free])
    return out


def bleed(px, used):
    total = px.astype(int).sum(-1)
    blank = used & (total == 0)  # dientes: malla sin capa a propósito; el borde de 1 px puede ser solo la junta de otra isla
    inner = blank & np.logical_and.reduce([np.roll(blank, s, (0, 1)) for s in ((0, 1), (0, -1), (1, 0), (-1, 0))])
    out, good = px.copy(), (total >= 250) | inner
    while not good.all():
        old = good.copy()
        for axis, step_ in ((1, 1), (1, -1), (0, 1), (0, -1)):
            edge = [slice(None)] * 2
            edge[axis] = 0 if step_ == 1 else -1  # sin dar la vuelta por el otro lado de la textura
            source = np.roll(old, step_, axis)
            source[tuple(edge)] = False
            new = source & ~good
            out[new] = np.roll(out, step_, axis)[new]
            good |= new
    print("  relleno: %d px" % (out != px).any(-1).sum())
    # Restos muy débiles de otra capa, sueltos y lejos de su zona: el shader dobla la máscara y se ven como manchas (los dos puntos de la frente de pm0399).
    for c in range(4):
        near = np.asarray(Image.fromarray(out[..., c]).filter(ImageFilter.MaxFilter(3)))
        stray = (out[..., c] > 0) & (near <= 25)
        main = np.argmax(out, -1)
        rows, cols = np.nonzero(stray)
        out[rows, cols, main[rows, cols]] = 255
        out[rows, cols, c] = 0
        if len(rows):
            print("  motas, capa %d: %s" % (c + 1, sorted(zip(cols.tolist(), rows.tolist()))[:12]), len(rows))
    return out


def eye_shade(px, rows, iris=1):
    y = (np.arange(px.shape[0]) + 0.5)[:, None] / px.shape[0]
    out = px.copy()
    out[..., iris] = np.round(127 * step(y, *rows))  # el shader dobla la máscara
    return out


def tint(px, mask, layer, rows, color):
    h, w = px.shape[:2]
    weight = np.asarray(Image.fromarray(mask[..., layer]).resize((w, h), Image.BILINEAR)) / 127.5
    weight = np.minimum(weight, 1)  # el shader dobla la máscara
    y = (np.arange(h) + 0.5)[:, None] / h
    inside = np.broadcast_to((y >= rows[0]) & (y < rows[1]), weight.shape)[..., None]  # todo el tramo, para poder repetirlo
    weight = weight[..., None]
    out = px.copy()
    out[..., :3] = np.round(np.where(inside, 255 * (1 - weight + weight * np.array(color)), px[..., :3]))
    return out


def roughen(px, used, others, metal, floor, steps):
    shiny = np.asarray(Image.fromarray(metal).resize(px.shape[1::-1], Image.NEAREST)) > 127
    area = grow(used & shiny, steps) & ~others & ~(used & ~shiny)
    value = px[..., 1]  # el .glb la guarda en el canal verde; el shader lee el rojo
    out = px.copy()
    out[..., :3] = np.where(area, np.maximum(value, round(floor * 255)), value)[..., None]
    return out


def run(pid):
    base = os.path.join(ROOT, "Resources/Pokemon/3D", *([pid.split("_")[0]] if "_" in pid else []), pid)  # las megas, dentro de su especie
    print(pid)
    done = {}  # textura ya retocada en esta pasada: otro retoque de la misma sigue desde ahí
    for kind, conf in ((k, c) for k, v in SPECIES[pid].items() for c in (v if isinstance(v, list) else [v])):
        conf = dict(conf)
        name = conf.pop("texture")
        out = conf.pop("out", name)
        source = conf.pop("source", f"{pid}_{name}" if out == name else f"textures/{name}")
        px = None if kind == "eye_disc" else done[out] if out in done else np.asarray(Image.open(os.path.join(base, source)).convert("RGBA"))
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
        elif kind == "outline":
            px = outline(px, **conf)
        elif kind == "smooth":
            px = smooth(px, **conf)
        elif kind == "blacken":
            px = blacken(px, **conf)
        elif kind == "mirror":
            px = mirror(px, **conf)
        elif kind == "zones":
            px = zones(px, **conf)
        elif kind == "trim":
            px = trim(px, uv_triangles(os.path.join(base, pid + ".glb"), conf.pop("mesh"), conf.pop("material")), **conf)
        elif kind == "tint":
            px = tint(px, np.asarray(Image.open(os.path.join(base, "textures", conf.pop("mask"))).convert("RGBA")), **conf)
        elif kind == "bleed":
            px = bleed(px, covered(uv_triangles(os.path.join(base, pid + ".glb"), conf.pop("mesh"), conf.pop("material"), False), px.shape[:2]))
        elif kind == "eye_shade":
            px = eye_shade(px, **conf)
        elif kind in ("pad", "roughen"):
            glb, mesh = os.path.join(base, pid + ".glb"), conf.pop("mesh")
            used, others = [covered(uv_triangles(glb, mesh, conf.pop(k), False), px.shape[:2]) for k in ("material", "other")]
            if kind == "roughen":
                conf["metal"] = np.asarray(Image.open(os.path.join(base, "textures", conf["metal"])).convert("L"))
            px = globals()[kind](px, used, others, **conf)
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
