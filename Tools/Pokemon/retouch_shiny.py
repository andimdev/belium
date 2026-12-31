# Retoque por zonas del shiny. Ejecutar después de make_shiny_textures.py y luego importar:
#   python Tools/Pokemon/retouch_shiny.py --species pm0002          (o varias: pm0001,pm0002)
# El generador empareja colores por parecido con el render de HOME y a veces confunde zonas (el bulbo de Bulbasaur le
# parecía piel; las hojas de Ivysaur salían oliva y la boca ocre). Aquí cada zona va a su propio color shiny de HOME,
# conservando el sombreado de la textura; lo que no está en ninguna zona (boca, dientes, uñas…) queda como en la normal.
# Para añadir un Pokémon: medir en HOME los pares normal → shiny, escribir una función por material y ponerla en SPECIES.
# Necesita numpy y Pillow. Lee las texturas normales y sobrescribe textures/shiny/<especie>_<material>_shiny.png; si la
# especie tiene "eyes", escribe también los colores de capa de los ojos en palettes/<especie>_shiny.tres.
import argparse
import re
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
M1 = np.array([[0.4122214708, 0.5363325363, 0.0514459929], [0.2119034982, 0.6806995451, 0.1073969566], [0.0883024619, 0.2817188376, 0.6299787005]])
M2 = np.array([[0.2104542553, 0.7936177850, -0.0040720468], [1.9779984951, -2.4285922050, 0.4505937099], [0.0259040371, 0.7827717662, -0.8086757660]])


def to_ok(c):
    c = np.asarray(c, float) / 255
    return np.cbrt(np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4) @ M1.T) @ M2.T


def from_ok(lab):
    c = np.clip(((lab @ np.linalg.inv(M2).T) ** 3) @ np.linalg.inv(M1).T, 0, 1)
    return np.clip(np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055), 0, 1) * 255


def step(x, lo, hi):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def recolor(lab, mask, pair, light=1.0, chroma_gain=1.0):
    """Lleva la zona al tono y croma del shiny de HOME; la luminosidad cambia lo mismo que en HOME.
    light y chroma_gain ajustan esos dos cambios cuando la textura es más clara o más apagada que HOME."""
    n, s = to_ok(pair[0]), to_ok(pair[1])
    med = np.median(lab[mask > 0.9], 0)
    chroma = chroma_gain * np.hypot(lab[..., 1], lab[..., 2]) / np.hypot(med[1], med[2])
    out = lab.copy()
    out[..., 0] = lab[..., 0] + light * (s[0] - n[0])
    out[..., 1] = s[1] * chroma
    out[..., 2] = s[2] * chroma
    return out


def hue(lab):
    return np.degrees(np.arctan2(lab[..., 2], lab[..., 1])) % 360, np.hypot(lab[..., 1], lab[..., 2])


def run(pid, material, texture, build, over=False):
    tex = os.path.join(ROOT, f"Resources/Pokemon/3D/{pid}/textures")
    im = Image.open(os.path.join(tex, texture)).convert("RGBA")
    px = np.asarray(im).astype(float)
    lab = to_ok(px[..., :3])
    px = px.copy()
    if over:
        shiny = Image.open(os.path.join(tex, "shiny", f"{pid}_{material}_shiny.png")).convert("RGB")
        px[..., :3] = from_ok(build(lab, to_ok(np.asarray(shiny))))
    else:
        px[..., :3] = from_ok(build(lab))
    Image.fromarray(np.round(px).astype(np.uint8), "RGBA").save(os.path.join(tex, "shiny", f"{pid}_{material}_shiny.png"))


def report(name, mask):
    print("  %s %.1f %%" % (name, 100 * (mask > 0.5).mean()))


# ---------- pm0001 Bulbasaur: colores medidos en HOME (1.png y shiny/1.png), normal → shiny ----------
P1_SKIN = ((145, 226, 213), (181, 245, 158))
P1_SPOT = ((95, 160, 137), (143, 220, 106))
P1_BULB = ((73, 157, 46), (112, 179, 128))


def pm0001_body_a(lab):
    _, chroma = hue(lab)
    # Manchas: más oscuras y con más croma que la piel.
    spot = step(chroma - (lab[..., 0] - 0.6) * 0.15, 0.064, 0.078)
    report("body_a: manchas", spot)
    w = spot[..., None]
    return recolor(lab, 1 - spot, P1_SKIN) * (1 - w) + recolor(lab, spot, P1_SPOT) * w


def pm0001_body_b(lab):
    h, chroma = hue(lab)
    bulb = step(h, 128, 138) * (1 - step(h, 195, 215)) * step(chroma, 0.02, 0.045)
    report("body_b: bulbo", bulb)
    w = bulb[..., None]
    return lab * (1 - w) + recolor(lab, bulb, P1_BULB) * w


# ---------- pm0002 Ivysaur: colores medidos en HOME (2.png y shiny/2.png), normal → shiny ----------
P2_SKIN = ((99, 197, 213), (179, 222, 155))
P2_SPOT = ((0, 126, 172), (141, 185, 92))
P2_LEAF = ((61, 140, 38), (98, 157, 86))
P2_BUD = ((249, 69, 114), (253, 208, 118))
P2_IRIS = ((225, 73, 95), (255, 191, 66))
P2_IRIS_DARK = ((180, 57, 73), (207, 153, 51))


def pm0002_body_a(lab):
    h, chroma = hue(lab)
    blue = step(h, 180, 190) * (1 - step(h, 250, 260)) * step(chroma, 0.015, 0.04)
    spot = blue * np.maximum(step(h, 221, 227), step(chroma, 0.088, 0.096))  # manchas: azul más puro que la piel
    skin = blue - spot
    report("body_a: piel", skin)
    report("body_a: manchas", spot)
    a, b = skin[..., None], spot[..., None]
    return lab * (1 - a - b) + recolor(lab, skin, P2_SKIN) * a + recolor(lab, spot, P2_SPOT) * b


def pm0002_body_b(lab):
    h, chroma = hue(lab)
    leaf = step(h, 115, 135) * (1 - step(h, 185, 200)) * step(chroma, 0.015, 0.04)  # el tallo marrón queda igual
    report("body_b: hojas", leaf)
    w = leaf[..., None]
    return lab * (1 - w) + recolor(lab, leaf, P2_LEAF, light=0.6, chroma_gain=0.75) * w


def pm0002_body_c(lab):
    return recolor(lab, np.ones(lab.shape[:2]), P2_BUD, light=0.7, chroma_gain=1.0)


# ---------- pm0003 Venusaur: colores medidos en HOME (3.png y shiny/3.png), normal → shiny; igual en macho y hembra ----------
P3_SKIN = ((0, 197, 221), (156, 195, 131))
P3_LEAF = ((80, 173, 50), (117, 207, 119))
P3_PETAL = ((251, 69, 115), (233, 210, 112))
P3_SPOT = ((248, 225, 241), (246, 242, 225))
P3_STEM = ((176, 127, 0), (184, 159, 59))
P3_CROWN = ((245, 192, 39), (231, 200, 130))
P3_EAR = ((205, 44, 52), (215, 171, 22))
P3_MOUTH = ((134, 46, 51), (155, 99, 109))
P3_TONGUE = ((252, 135, 129), (253, 175, 187))
P3_IRIS = ((186, 38, 46), (207, 195, 78))
P3_IRIS_DARK = ((127, 24, 33), (145, 140, 54))


def zones(lab, parts):
    """Suma de zonas recoloreadas: parts = [(nombre, máscara, par, light, chroma_gain)]; fuera de ellas, sin cambio."""
    rest = np.clip(1 - sum(m for _, m, *_ in parts), 0, 1)
    out = lab * rest[..., None]
    for name, mask, pair, light, gain in parts:
        report(name, mask)
        out = out + recolor(lab, mask, pair, light, gain) * mask[..., None]
    return out


def rows(lab):
    """Altura de cada píxel en la textura: 0 arriba, 1 abajo."""
    return np.repeat(np.arange(lab.shape[0])[:, None] / lab.shape[0], lab.shape[1], 1)


def pm0003_body_a(lab):
    h, chroma = hue(lab)
    red = (1 - step(h, 45, 70)) * step(chroma, 0.03, 0.045)
    low = rows(lab) > 0.55  # orejas abajo; el parche rojo de arriba es la boca
    skin = step(h, 170, 180) * (1 - step(h, 235, 250)) * step(chroma, 0.015, 0.035)  # las verrugas van con la piel
    return zones(lab, [("body_a: piel", skin, P3_SKIN, 1.0, 0.8), ("body_a: orejas", red * low, P3_EAR, 1.0, 0.8),
                       ("body_a: boca", red * ~low, P3_MOUTH, 1.0, 1.0)])


def pm0003_body_b(lab):
    h, chroma = hue(lab)
    low = rows(lab) > 0.8
    leaf = step(h, 108, 122) * (1 - step(h, 185, 200)) * step(chroma, 0.015, 0.035)
    crown = step(h, 60, 70) * (1 - step(h, 100, 110)) * step(chroma, 0.015, 0.035)
    mouth = (1 - step(h, 40, 55)) * step(chroma, 0.03, 0.05) * low
    tongue = step(h, 300, 320) * low
    return zones(lab, [("body_b: hojas y látigos", leaf, P3_LEAF, 1.3, 0.62), ("body_b: corona y pistilo", crown, P3_CROWN, 0.6, 1.0),
                       ("body_b: boca", mouth, P3_MOUTH, 1.0, 1.0), ("body_b: lengua", tongue, P3_TONGUE, 0.6, 0.8)])


def pm0003_body_c(lab):
    h, chroma = hue(lab)
    up = rows(lab) < 0.47  # arriba los pétalos, abajo el tallo
    spot = (1 - step(chroma, 0.055, 0.085)) * step(lab[..., 0], 0.66, 0.74) * up
    petal = up - spot
    return zones(lab, [("body_c: pétalos", petal, P3_PETAL, 0.85, 0.72), ("body_c: manchas", spot, P3_SPOT, 1.0, 1.0),
                       ("body_c: tallo", (~up).astype(float), P3_STEM, 1.0, 0.6)])


# ---------- pm0004 Charmander: colores medidos en HOME (4.png y shiny/4.png), normal → shiny; ojos, boca y llama no cambian ----------
P4_SKIN = ((239, 169, 79), (254, 220, 70))
P4_BELLY = ((241, 230, 161), (240, 249, 136))


def pm0004_body(lab):
    h, chroma = hue(lab)
    warm = step(h, 20, 35) * (1 - step(h, 115, 135))  # la boca es morada; dientes y uñas, grises azulados
    skin = warm * step(chroma, 0.052, 0.072)
    belly = warm * step(chroma, 0.008, 0.02) - skin  # panza y plantas de los pies
    return zones(lab, [("body: piel", skin, P4_SKIN, 0.7, 0.85), ("body: panza", belly, P4_BELLY, 0.7, 0.7)])


# ---------- pm0005 Charmeleon: colores medidos en HOME (5.png y shiny/5.png), normal → shiny; boca, uñas y llama no cambian ----------
P5_SKIN = ((236, 62, 44), (245, 203, 123))
P5_BELLY = ((249, 236, 163), (247, 249, 208))
P5_IRIS = ((64, 90, 200), (28, 84, 115))


def pm0005_body(lab):
    h, chroma = hue(lab)
    dark = 1 - step(lab[..., 0], 0.40, 0.45)  # el interior de la boca es más oscuro que la sombra de la piel
    skin = step(h, 27, 30) * (1 - step(h, 62, 70)) * step(chroma, 0.045, 0.075) * (1 - dark)  # la lengua es más rosa
    belly = step(h, 40, 48) * (1 - step(h, 105, 125)) * step(chroma, 0.008, 0.015) * (1 - skin) * (1 - dark)
    return zones(lab, [("body: piel", skin, P5_SKIN, 0.75, 0.9), ("body: panza", belly, P5_BELLY, 0.7, 0.75)])


# ---------- pm0006 Charizard: colores medidos en HOME (6.png y shiny/6.png), normal → shiny; boca, lengua, uñas y llama no cambian ----------
P6_SKIN = ((237, 135, 0), (98, 98, 96))
P6_BELLY = ((236, 224, 119), (230, 217, 176))
P6_WING = ((0, 85, 106), (117, 21, 28))
P6_IRIS = ((0, 120, 155), (180, 35, 40))


def pm0006_body(lab):
    h, chroma = hue(lab)
    mouth = np.maximum(1 - step(h, 40, 46), 1 - step(lab[..., 0], 0.30, 0.36))  # granate, más rojo u oscuro que la piel
    warm = step(chroma, 0.02, 0.04) * (1 - step(h, 120, 135)) * (1 - mouth)
    belly = warm * step(h, 73, 77)
    wing = step(h, 175, 190) * (1 - step(h, 235, 250)) * step(chroma, 0.03, 0.05)
    parts = [("piel", warm - belly, P6_SKIN, 1.15, 1.0), ("panza y cola", belly, P6_BELLY, 0.7, 0.9), ("alas", wing, P6_WING, 2.6, 0.9)]
    return zones(lab, [(f"body: {name}", mask, *rest) for name, mask, *rest in parts if (mask > 0.9).any()])


# ---------- pm0007 Squirtle: colores medidos en HOME (7.png y shiny/7.png), normal → shiny; boca, lengua y huecos negros no cambian ----------
P7_SKIN = ((106, 196, 233), (176, 221, 234))
P7_SHELL = ((176, 95, 13), (106, 156, 109))
P7_BELLY = ((221, 208, 167), (226, 221, 168))
P7_RIM = ((223, 224, 221), (233, 235, 239))
P7_IRIS = ((198, 42, 50), (213, 126, 173))


def pm0007_body(lab):
    h, chroma = hue(lab)
    blue = step(h, 170, 190) * (1 - step(h, 255, 270)) * step(chroma, 0.02, 0.035)
    warm = step(chroma, 0.018, 0.03) * step(lab[..., 0], 0.34, 0.40) * (1 - step(h, 125, 140)) * (1 - blue)
    shell = warm * step(h, 35, 38) * (1 - step(h, 62, 72))  # la lengua es más rosa y la boca, más oscura
    belly = warm * step(h, 62, 72)
    rim = step(lab[..., 0], 0.60, 0.68) * (1 - step(chroma, 0.02, 0.035)) * (1 - blue) * (1 - warm)
    parts = [("piel", blue, P7_SKIN, 1.0, 1.0), ("caparazón", shell, P7_SHELL, 1.0, 1.0), ("barriga", belly, P7_BELLY, 1.0, 1.0),
             ("borde del caparazón", rim, P7_RIM, 1.0, 1.0)]
    return zones(lab, [("body: " + n, m, *r) for n, m, *r in parts if (m > 0.9).mean() > 0.002])


# ---------- pm0008 Wartortle: colores medidos en HOME (8.png y shiny/8.png), normal → shiny; boca, garras y huecos negros no cambian ----------
P8_SKIN = ((176, 194, 253), (212, 202, 254))
P8_CHEEK = ((72, 123, 193), (159, 138, 225))
P8_FUR = ((185, 215, 236), (207, 236, 224))
P8_SHELL = ((134, 85, 38), (118, 143, 91))
P8_BELLY = ((241, 233, 197), (238, 178, 119))
P8_IRIS = ((151, 107, 54), (97, 67, 57))  # HOME: (181, 95, 35) → (135, 90, 80); compensa el tono del caparazón de color_fit.json


# Lee la textura original del .glb, no la de textures/: retouch_normal.py cambia ahí el color de las mejillas.
def pm0008_body_a(lab):
    h, chroma = hue(lab)
    blue = step(h, 220, 240) * (1 - step(h, 285, 300)) * step(chroma, 0.022, 0.04)
    cheek = step(chroma, 0.076, 0.09)
    return zones(lab, [("body_a: piel", blue * (1 - cheek), P8_SKIN, 1.0, 1.0), ("body_a: mejillas", blue * cheek, P8_CHEEK, 0.3, 1.0)])


def pm0008_body_b(lab):
    h, chroma = hue(lab)
    fur = step(h, 200, 220) * (1 - step(h, 262, 275)) * step(chroma, 0.02, 0.03)  # orejas y cola; el borde del caparazón es gris
    warm = step(chroma, 0.012, 0.025) * (1 - step(h, 125, 140)) * (1 - fur)
    belly = warm * (cols(lab) > 0.255)  # el caparazón está en los lados; por tono, las líneas de la barriga salían verdes
    return zones(lab, [("body_b: orejas y cola", fur, P8_FUR, 1.0, 1.0), ("body_b: caparazón", warm - belly, P8_SHELL, 1.0, 1.0),
                       ("body_b: barriga", belly, P8_BELLY, 1.0, 1.0)])


# ---------- Especies corregidas el 2026-12-26 (colores medidos en HOME, normal → shiny) ----------
def cols(lab):
    """Distancia al borde lateral más cercano: 0 en los lados, 0.5 en el centro (texturas simétricas)."""
    x = (np.arange(lab.shape[1]) + 0.5) / lab.shape[1]
    return np.repeat(np.minimum(x, 1 - x)[None], lab.shape[0], 0)


def paint(lab, mask, rgb, contrast=1.0, tint=0.35):
    """Pone la zona en un color fijo (la mediana cae en él) y conserva el sombreado. Para blancos, grises y negros, que no tienen
    tono propio que girar, o cuando la textura es mucho más oscura que HOME. tint = cuánto baja el croma en la sombra."""
    s = to_ok(rgb)
    d = contrast * (lab[..., 0] - np.median(lab[mask > 0.9][..., 0]))
    chroma = np.clip(1 + tint * d / s[0], 0.3, 1.3)
    return np.stack([np.clip(s[0] + d, 0, 1), s[1] * chroma, s[2] * chroma], -1)


def painted(lab, parts):
    """Como zones(), con colores fijos: parts = [(nombre, máscara, rgb, contraste)]."""
    out = lab * np.clip(1 - sum(m for _, m, *_ in parts), 0, 1)[..., None]
    for name, mask, rgb, contrast in parts:
        report(name, mask)
        out = out + paint(lab, mask, rgb, contrast) * mask[..., None]
    return out


def masks(lab):
    """Tono, croma, claridad y máscara de azules (piel de Lucario, Gible, Metagross, cola de Milotic)."""
    h, chroma = hue(lab)
    return h, chroma, lab[..., 0], step(h, 185, 200) * (1 - step(h, 265, 280)) * step(chroma, 0.03, 0.05)


# pm0448 Lucario: azul → amarillo, negro → azul pizarra, crema → celeste; boca, almohadillas y pinchos no cambian
def pm0448_body(lab):
    h, chroma, light, blue = masks(lab)
    cream = step(h, 75, 88) * (1 - step(h, 115, 125)) * step(chroma, 0.025, 0.04) * step(light, 0.42, 0.5)
    metal = step(chroma, 0.010, 0.018) * (1 - step(chroma, 0.03, 0.05)) * step(h, 215, 230) * (1 - step(h, 260, 270)) * step(light, 0.38, 0.44)
    black = (1 - step(chroma, 0.03, 0.05)) * (1 - step(light, 0.55, 0.62)) * (1 - metal)
    parts = [("pelaje", blue, (232, 240, 122), 0.62), ("crema", cream, (152, 206, 222), 0.8), ("negro", black, (58, 84, 98), 1.0),
             ("placas de los hombros", metal, (88, 124, 142), 0.8)]
    return painted(lab, [("body: " + n, m, *r) for n, m, *r in parts if (m > 0.9).any()])


# pm0443 Gible (macho y hembra): panza roja → amarilla; piel, franjas y boca con su par de HOME
def pm0443_body(lab):
    h, chroma, light, blue = masks(lab)
    belly = step(h, 24, 32) * (1 - step(h, 60, 70)) * step(chroma, 0.085, 0.105) * (1 - step(light, 0.60, 0.64))
    stripe = blue * (1 - step(h, 212, 222)) * step(chroma, 0.05, 0.06)
    return zones(lab, [("body: piel", blue - stripe, ((120, 188, 213), (71, 163, 228)), 1.0, 0.85),
                       ("body: franjas", stripe, ((117, 213, 252), (127, 209, 227)), 1.0, 1.0),
                       ("body: panza", belly, ((216, 72, 53), (214, 206, 56)), 1.0, 0.8)])


# pm0350 Milotic (macho y hembra): el rosa es de tres piezas distintas y se separa por su sitio en la textura
def pm0350_body(lab):
    h, chroma, light, _ = masks(lab)
    m, y = cols(lab), rows(lab)
    blue = step(h, 175, 195) * (1 - step(h, 265, 280)) * step(chroma, 0.03, 0.05)
    pink = np.maximum(1 - step(h, 32, 45), step(h, 330, 345)) * step(chroma, 0.07, 0.10) * step(light, 0.42, 0.50) * (m < 0.45)  # la lengua, en el centro, no cambia
    coral = pink * (((m < 0.0725) & (y < 0.66)) | (y < 0.142) | ((m > 0.255) & (m < 0.34) & (y < 0.345)) | ((m > 0.2) & (y > 0.83) & (y < 0.915)))
    dark = (1 - step(light, 0.36, 0.44)) * (1 - step(chroma, 0.035, 0.05))
    cream = (1 - blue) * (1 - pink) * (1 - dark) * step(light, 0.55, 0.65)
    return zones(lab, [("body: escamas de la cola", blue, ((0, 175, 241), (254, 218, 105)), 1.15, 0.75),
                       ("body: antenas y manchas de la cola", coral, ((239, 69, 101), (246, 134, 118)), 1.0, 1.0),
                       ("body: cejas y pelo", pink - coral, ((255, 73, 108), (178, 199, 255)), 1.0, 1.0),
                       ("body: líneas", dark, ((13, 13, 13), (92, 90, 89)), 0.7, 1.0),
                       ("body: crema", cream, ((250, 239, 186), (249, 234, 194)), 1.0, 1.0)])


# pm0349 Feebas: solo los labios (el generador los hacía azules)
def pm0349_body(lab, shiny):
    h, chroma, light, _ = masks(lab)
    lips = np.maximum(1 - step(h, 32, 42), step(h, 330, 345)) * step(chroma, 0.03, 0.05) * (1 - step(chroma, 0.095, 0.107)) * step(light, 0.36, 0.44)  # boca y lengua, más rojas, no
    report("body: labios", lips)
    return shiny * (1 - lips[..., None]) + recolor(lab, lips, ((255, 129, 168), (240, 138, 112)), 1.0, 0.72) * lips[..., None]


# pm0376 Metagross: azul → plata, aspa y garras blancas → dorado, interior negro se queda oscuro
def pm0376_body(lab):
    h, chroma, light, blue = masks(lab)
    blue = np.maximum(blue, step(chroma, 0.018, 0.026) * step(light, 0.40, 0.48))
    white = (1 - blue) * step(light, 0.55, 0.65)
    return painted(lab, [("body: acero", blue, (188, 192, 204), 0.9), ("body: aspa y garras", white, (244, 184, 48), 0.9)])


# pm0176 Togetic: marcas rojas ↔ azules
def pm0176_body(lab):
    h, chroma, _, _ = masks(lab)
    red = np.maximum(1 - step(h, 45, 60), step(h, 330, 345)) * step(chroma, 0.025, 0.06)
    blue = step(h, 200, 215) * (1 - step(h, 265, 280)) * step(chroma, 0.02, 0.05)
    white = np.clip(1 - red - blue, 0, 1)
    return zones(lab, [("body: triángulos rojos", red, ((241, 64, 48), (68, 110, 197)), 0.8, 1.0),
                       ("body: triángulos azules", blue, ((71, 151, 206), (180, 60, 58)), 0.8, 1.0),
                       ("body: blanco", white, ((253, 251, 247), (247, 240, 228)), 1.0, 1.0)])


# pm0442 Spiritomb: niebla rosa → turquesa, puntos y cara verdes → magenta, centros amarillos → rosa; piedra algo más cálida
P442_MIST, P442_DOT = ((219, 151, 187), (142, 218, 219)), ((96, 167, 13), (200, 80, 202))


def pm0442_body_a(lab):
    h, chroma, light, _ = masks(lab)
    green = step(h, 115, 128) * (1 - step(h, 150, 165)) * step(chroma, 0.05, 0.08)
    mist = np.maximum(step(h, 305, 318), 1 - step(h, 5, 12)) * step(chroma, 0.03, 0.05)
    stone = np.clip(1 - green - mist, 0, 1) * step(light, 0.35, 0.45)
    return zones(lab, [("body_a: cara", green, ((120, 207, 13), (233, 96, 234)), 1.3, 0.72), ("body_a: grietas", mist, P442_MIST, 1.0, 1.0),
                       ("body_a: piedra", stone, ((183, 172, 158), (198, 180, 154)), 1.0, 1.0)])


def pm0442_body_b(lab):
    h, chroma, _, _ = masks(lab)
    green = step(h, 115, 125) * (1 - step(h, 150, 165)) * step(chroma, 0.05, 0.08)
    yellow = step(h, 65, 80) * (1 - step(h, 115, 125)) * step(chroma, 0.05, 0.08)
    mist = np.clip(1 - green - yellow, 0, 1)
    parts = [("puntos", green, P442_DOT, 1.0, 1.0), ("centros", yellow, ((253, 216, 85), (247, 157, 188)), 1.0, 1.0)]
    out = zones(lab, [("body_b: " + n, m, *r) for n, m, *r in parts if (m > 0.9).any()])
    # La niebla va más clara que en HOME porque el material la oscurece con su base_tint.
    fog = paint(lab, mist, (158, 236, 236), 1.2)
    return out * (1 - mist[..., None]) + fog * mist[..., None]


# Pokémon con capas lym y albedo blanco: cada capa es una zona exacta. capa → par de HOME; las demás capas no cambian
P406_GREEN, P407_PURPLE = ((164, 217, 98), (149, 195, 81)), ((253, 75, 95), (216, 112, 238))
P407_IRIS = ((229, 61, 79), (205, 90, 205))
L406 = {"body_a": {1: P406_GREEN, 2: ((255, 252, 99), (251, 251, 108)), 3: ((75, 150, 42), (170, 109, 213))},
        "body_b": {1: P406_GREEN, 2: ((220, 245, 149), (240, 247, 111))}}
L407 = {"body_a_00": {1: ((59, 182, 45), (134, 194, 109)), 2: ((172, 223, 151), (199, 228, 183)), 3: ((238, 215, 78), (210, 225, 117))},
        "body_a_01": {1: P407_PURPLE, 2: ((0, 147, 214), (131, 132, 136))}, "body_b": {1: ((251, 253, 254), (242, 250, 252))}}
L468 = {"body": {1: ((209, 225, 226), (224, 227, 211)), 2: ((223, 77, 60), (62, 131, 199)), 3: ((93, 174, 225), (190, 76, 60))}}


def srgb_lin(c, inverse=False):
    c = np.clip(np.asarray(c, float), 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055) if inverse else np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def bake(pid, material, pairs):
    """Albedo con las capas lym pintadas, como lo hace el shader. pairs cambia el color de esas capas a su shiny. Sin base_tint:
    el material lo vuelve a aplicar (en Spiritomb se aplicaba dos veces y salía casi negro)."""
    base = os.path.join(ROOT, f"Resources/Pokemon/3D/{pid}")
    src = open(os.path.join(base, f"materials/{material}.tres"), encoding="utf-8").read()
    names = re.findall(r'textures/([^"/]+)"', src)
    alb = Image.open(os.path.join(base, "textures", next(n for n in names if "_alb" in n))).convert("RGBA")
    px = np.asarray(alb).astype(float)
    lym = [n for n in names if "_lym" in n]
    if lym:
        chans = Image.open(os.path.join(base, "textures", lym[0])).convert("RGBA").split()  # por canal: con alfa 0, resize borra el RGB
        mask = np.clip(np.stack([np.asarray(c.resize(alb.size, Image.BILINEAR)) for c in chans], -1) / 255 * 2, 0, 1)
        flat = srgb_lin(px[..., :3] / 255)
        col = flat.copy()
        for n in range(1, 5):
            rgb = np.array([float(x) for x in re.search(rf"layer{n}_color = Color\(([^)]+)\)", src).group(1).split(",")[:3]])
            if n in pairs:
                lab = to_ok(rgb * 255)[None, None]
                s = to_ok(pairs[n][1])[0]
                gain = np.clip((lab[0, 0, 0] + s - to_ok(pairs[n][0])[0]) / s, 0, 1)  # capa más oscura que HOME: menos croma, mismo aspecto
                rgb = from_ok(recolor(lab, np.ones((1, 1)), pairs[n], 1.0, gain))[0, 0] / 255
            col += (flat * srgb_lin(rgb) - col) * mask[..., n - 1:n]
        px = np.concatenate([srgb_lin(col, True) * 255, px[..., 3:]], -1)
    return px


def run_baked(pid, material, build):
    """build = {capa: par} (solo cambia capas) o una función como las de "textures" sobre el albedo ya con capas."""
    px = bake(pid, material, build if isinstance(build, dict) else {})
    if callable(build):
        px[..., :3] = from_ok(build(to_ok(px[..., :3])))
    out = os.path.join(ROOT, f"Resources/Pokemon/3D/{pid}/textures/shiny/{pid}_{material}_shiny.png")
    Image.fromarray(np.round(px).astype(np.uint8), "RGBA").save(out)
    print("  capas", material)


# ---------- pm0009 Blastoise: colores medidos en HOME (9.png y shiny/9.png), normal → shiny; boca, lengua, garras, borde y cañones no cambian ----------
P9_SKIN = ((145, 214, 253), (204, 194, 245))
P9_BELLY = ((221, 209, 169), (231, 220, 196))
P9_SHELL = ((140, 92, 44), (108, 149, 104))
P9_EDGE = ((137, 91, 42), (187, 158, 125))
P9_IRIS = ((211, 191, 167), (106, 147, 106))


def pm0009_body_a(lab):
    h, chroma = hue(lab)
    blue = step(h, 200, 220) * (1 - step(h, 280, 300)) * step(chroma, 0.025, 0.045)
    belly = step(h, 50, 62) * (1 - step(h, 115, 130)) * step(chroma, 0.012, 0.022) * step(lab[..., 0], 0.30, 0.36)
    return zones(lab, [("body_a: piel", blue, P9_SKIN, 1.0, 1.0), ("body_a: barriga", belly, P9_BELLY, 1.0, 1.0)])


def pm0009_body_b(lab):
    h, chroma = hue(lab)
    brown = step(h, 25, 40) * (1 - step(h, 95, 115)) * step(chroma, 0.012, 0.022)
    edge = brown * (cols(lab) < 0.029)  # canto de las compuertas de los cañones: en HOME sigue pardo, más claro
    return zones(lab, [("body_b: caparazón", brown - edge, P9_SHELL, 1.0, 1.0), ("body_b: canto de las compuertas", edge, P9_EDGE, 0.75, 1.0)])


# ---------- pm0491 Darkrai: colores medidos en HOME (491.png y shiny/491.png); cuerpo gris → morado, cuello rojo → rosa, pelo blanco frío → cálido ----------
P491_BODY, P491_COLLAR, P491_HAIR = (42, 28, 66), (190, 68, 138), (176, 175, 171)  # HOME: (54, 35, 88), (225, 81, 164) y (225, 224, 221); la luz los aclara
P491_IRIS, P491_SLIT = ((40, 96, 123), (71, 140, 81)), ((22, 59, 78), (37, 75, 41))  # capas de import_hints.json → verde; oscuros por la luz
P491_RIM = (38, 38, 34)  # borde del ojo: gris oscuro en el shiny, negro en el normal (retouch_normal.py, "ring")


def pm0491_body(lab, hair_rows=0.0):
    h, chroma, light, _ = masks(lab)
    collar = step(chroma, 0.04, 0.07) * (1 - step(h, 50, 65))
    hair = step(light, 0.44, 0.50) * (1 - collar) * (rows(lab) < hair_rows)  # más abajo, las puntas claras de la cola son cuerpo
    rim = np.zeros_like(light)
    if hair_rows:  # solo body_b tiene pelo y borde del ojo
        y, x = (np.mgrid[:lab.shape[0], :lab.shape[1]] + 0.5) / lab.shape[0]
        rim = 1 - step(np.hypot(x - 0.9184, y - 0.7466), 0.032, 0.036)
        collar, hair = collar * (1 - rim), hair * (1 - rim)
    parts = [("cuerpo", 1 - collar - hair - rim, P491_BODY, 0.8), ("borde del ojo", rim, P491_RIM, 0.0), ("cuello", collar, P491_COLLAR, 1.0), ("pelo", hair, P491_HAIR, 0.8)]
    return painted(lab, [("body: " + n, m, *r) for n, m, *r in parts if (m > 0.9).any()])


# "textures": material → (textura normal, función). "eyes": material → {capa lym: par normal → shiny}.
# "baked": material con capas lym → {capa: par} o función. "over": como "textures", pero parte del shiny del generador.
# ---------- pm0387 Turtwig: colores medidos en HOME (387.png y shiny/387.png), normal → shiny ----------
P387_SKIN = ((183, 205, 148), (121, 197, 170))
P387_LEAF = ((0, 170, 75), (105, 163, 73))
P387_JAW = ((214, 189, 52), (185, 192, 28))
P387_EARTH = ((180, 128, 76), (151, 120, 52))  # HOME: (162, 136, 59); más oscuro y cálido porque el tono de la mandíbula de color_fit.json lo aclara y lo gira
P387_IRIS = ((255, 236, 60), (247, 247, 40))


def pm0387_body(lab):
    """Piel, hojas, mandíbula y uñas, y tierra (caparazón, gorro y tallo) por tono. La boca y el marco del caparazón quedan como en la textura."""
    h, chroma = hue(lab)
    vivid = step(chroma, 0.018, 0.034)
    earth = step(h, 42, 52) * (1 - step(h, 80, 87)) * vivid
    jaw = step(h, 80, 87) * (1 - step(h, 105, 112)) * vivid
    skin = step(h, 105, 112) * (1 - step(h, 131, 137)) * vivid
    leaf = step(h, 131, 137) * (1 - step(h, 200, 220)) * vivid
    out = lab * (1 - earth - jaw - skin - leaf)[..., None]
    for name, mask, pair, gain in (("tierra", earth, P387_EARTH, 0.55), ("amarillo", jaw, P387_JAW, 1.0), ("piel", skin, P387_SKIN, 1.0), ("hojas", leaf, P387_LEAF, 1.0)):
        report("body: " + name, mask)
        out = out + recolor(lab, mask, pair, 1.0, gain) * mask[..., None]  # tierra más apagada: el tono de la mandíbula de color_fit.json la aviva
    return out


# ---------- pm0388 Grotle: colores finales de la textura por zona. HOME (388.png y shiny/388.png): amarillo (242, 199, 0) → (137, 202, 172), ----------
# tierra (206, 147, 87) → (75, 168, 137), piel (145, 166, 128) → (199, 205, 53) y arbustos (1, 149, 63) → (115, 155, 93). Aquí van corregidos por la luz:
# son los que dejan la foto de test_pokemon_color.gd en esos valores. El normal lo pinta retouch_normal.py («zones») con la misma función.
P388_NORMAL = {"caparazón": (217, 157, 6), "amarillo": (217, 157, 6), "tierra": (160, 101, 63), "piel": (100, 118, 87), "hojas": (0, 100, 38), "uñas": (232, 232, 230), "lengua": (196, 104, 102)}
P388_SHINY = {"caparazón": (100, 164, 132), "amarillo": (100, 164, 132), "tierra": (53, 130, 99), "piel": (156, 163, 47), "hojas": (75, 107, 60), "uñas": (230, 227, 219), "lengua": (188, 122, 132)}


def blur(a, sigma, axis):
    r = int(3 * sigma) + 1
    k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2)
    pad = [(r, r) if i == axis else (0, 0) for i in range(2)]
    return np.apply_along_axis(np.convolve, axis, np.pad(a.astype(float), pad, mode="edge"), k / k.sum(), "valid")


def pm0388_paint(lab, colors):
    """Cada zona pasa a su color y conserva su sombreado. El fondo de la boca y las narices quedan como en la textura."""
    h, chroma = hue(lab)
    if np.median(h) > 140:  # body_b: solo hojas
        masks_ = {"hojas": np.ones(h.shape)}
        source = masks_
    else:
        y, x = (np.mgrid[:lab.shape[0], :lab.shape[1]] + 0.5) / lab.shape[0]
        vivid = step(chroma, 0.022, 0.036) * (h > 52)
        earth, skin = h < 84, (h > 110) & (h < 200)
        # El corte entre piel y amarillo de las patas es dentado en la textura y recto en HOME: se alisa a lo largo de la tira.
        legs = (y > 0.675) & (abs(x - 0.5) < 0.29)
        smooth = np.where(legs, blur(blur((skin & (vivid > 0.5)).astype(float), 26 * lab.shape[1] / 1024, 1), 1.5, 0) > 0.5, skin)
        shell = (y < 0.64) & (abs(x - 0.5) > 0.175)

        def split_(s):
            return {"tierra": earth & ~s, "caparazón": ~earth & ~s & shell, "amarillo": ~earth & ~s & ~shell, "piel": s}
        source = {n: m * (vivid > 0.9) for n, m in split_(skin).items()}
        masks_ = {n: blur(blur(m.astype(float), 0.7, 0), 0.7, 1) * vivid for n, m in split_(smooth).items()}
        claws = (1 - step(chroma, 0.012, 0.022)) * step(lab[..., 0], 0.62, 0.68)
        tongue = (h < 52) * step(chroma, 0.02, 0.03) * step(lab[..., 0], 0.36, 0.52)
        source |= {"uñas": claws, "lengua": tongue}
        masks_ |= {"uñas": claws, "lengua": tongue}
    base = np.zeros(h.shape)  # sombreado: lo que cada píxel se aparta de la claridad de su zona de origen
    tone = np.ones(h.shape)
    for m in source.values():
        l0, c0 = np.median(lab[..., 0][m > 0.5]), np.median(chroma[m > 0.5])
        base = np.where(m > 0.5, lab[..., 0] - l0, base)
        tone = np.where(m > 0.5, np.clip(chroma / c0, 0.35, 1.15), tone)
    base = np.where(base < -0.06, 1.7 * base + 0.042, base) if len(source) > 1 else base  # juntas del caparazón: más marcadas, como en HOME
    out = lab * np.clip(1 - sum(masks_.values()), 0, 1)[..., None]
    for name, mask in masks_.items():
        report(name, mask)
        goal = to_ok(colors[name])
        out = out + np.stack([goal[0] + 0.8 * base, goal[1] * tone, goal[2] * tone], -1) * mask[..., None]
    return out


# ---------- pm0389 Torterra: como pm0388, colores finales de la textura por zona. HOME (389.png y shiny/389.png): verde (0, 155, 68) → (121, 162, 99), ----------
# tierra (182, 129, 76) → (181, 181, 64), blanco (205, 212, 216) → (219, 218, 213) y pico (85, 91, 94) → (70, 69, 67). La boca queda como en la textura.
P389_NORMAL = {"verde": (0, 95, 37), "tierra": (122, 81, 44), "blanco": (134, 142, 147), "pico": (52, 55, 57)}
P389_SHINY = {"verde": (73, 103, 58), "tierra": (122, 122, 34), "blanco": (151, 150, 144), "pico": (44, 42, 41)}


def pm0389_paint(lab, colors):
    """Cada pieza de la textura (nombre, color, máscara, contraste) pasa a su color y conserva su sombreado."""
    h, chroma = hue(lab)
    light = lab[..., 0]
    y, x = (np.mgrid[:lab.shape[0], :lab.shape[1]] + 0.5) / lab.shape[0]
    side = np.minimum(x, 1 - x)
    color = chroma > 0.03
    trunk = np.median(light[color & (h > 40) & (h < 105) & (x > 0.4) & (y < 0.45)]) < 0.45 and np.median(h[y > 0.5]) > 105  # body_b
    if trunk:
        beak = mouth = np.zeros(h.shape, bool)
    else:
        beak = ~color & (light < 0.5) & (((side < 0.26) & (y > 0.26) & (y < 0.42)) | ((side > 0.46) & (y > 0.70) & (y < 0.76)))
        mouth = color & ((h < 40) | (h > 330))
    white = ~color & (light >= 0.5)
    rest = ~(beak | mouth | white)
    green, earth = rest & (h > 105), rest & (h <= 105)
    if trunk:
        shell = (y < 0.5) & (x < np.interp(y, (0.25, 0.26, 0.304, 0.349, 0.41, 0.48), (1, 0.42, 0.418, 0.389, 0.368, 0.363)))  # borde entre las islas UV
        bark = x > np.interp(y, (0.06, 0.12, 0.2, 0.29), (0.373, 0.40, 0.40, 0.42))
        parts = [("caparazón", "verde", green & shell, 0.7), ("copa", "verde", green & ~shell, 0.8), ("tronco", "tierra", earth & bark, 0.8),
                 ("tierra", "tierra", earth & ~bark, 0.8), ("blanco", "blanco", white, 0.6)]
    else:
        parts = [("piel verde", "verde", green, 0.6), ("piel marrón", "tierra", earth, 0.8), ("blanco", "blanco", white, 0.6), ("pico", "pico", beak, 0.7)]
    out, left = np.zeros(lab.shape), np.ones(h.shape)
    for name, key, mask, contrast in parts:
        if not mask.any():
            continue
        soft = blur(blur(mask.astype(float), 0.7, 0), 0.7, 1)
        report(name, soft)
        goal, core = to_ok(colors[key]), mask & (soft > 0.9)
        shade = contrast * np.where(mask, light - np.median(light[core]), 0)
        tone = np.where(mask, np.clip(1 + 0.5 * shade / goal[0], 0.5, 1.15), 1)
        out = out + np.stack([goal[0] + shade, goal[1] * tone, goal[2] * tone], -1) * soft[..., None]
        left = left - soft
    return out + lab * np.clip(left, 0, 1)[..., None]


P389_IRIS = ((235, 0, 45), (222, 138, 48))
P389_RIM = ((190, 0, 36), (178, 100, 34))


# ---------- pm0390 Chimchar: como pm0388, colores finales de la textura por zona. HOME (390.png y shiny/390.png): pelo (227, 126, 0) → (228, 103, 124), ----------
# crema (246, 222, 139) → (237, 227, 160), cerco del ojo (225, 0, 34) → (211, 70, 65) y oreja (222, 0, 34) → (160, 56, 66). El trasero, bajo la llama, no se ve
# en HOME: lleva el rojo del cerco. La boca, la lengua y los dientes quedan como en la textura.
P390_NORMAL = {"pelo": (169, 80, 0), "crema": (215, 173, 93), "cerco": (178, 0, 11), "oreja": (167, 0, 10)}
P390_SHINY = {"pelo": (170, 61, 77), "crema": (196, 180, 110), "cerco": (160, 45, 41), "oreja": (104, 30, 38)}


def pm0390_paint(lab, colors):
    """Pelo, crema y rojos (oreja, cerco del ojo y trasero) pasan a su color y conservan su sombreado; el pelo, menos marcado: en HOME es liso."""
    h, chroma = hue(lab)
    light = lab[..., 0]
    y, x = (np.mgrid[:lab.shape[0], :lab.shape[1]] + 0.5) / lab.shape[0]
    side = np.minimum(x, 1 - x)
    warm = (h < 45) & (chroma > 0.02)
    mouth = warm & ((light < 0.4) | ((side < 0.075) & (y > 0.85)))
    teeth = (h > 200) | ((chroma < 0.02) & (y > 0.85))
    red = warm & ~mouth
    rest = ~(warm | teeth)
    fur = rest & (chroma > 0.105)
    ear = red & (y > 0.4) & (y < 0.66) & (side > 0.14) & (side < 0.36) & (y + 1.2 * side < 0.985)
    parts = [("pelo", fur, 0.5), ("crema", rest & ~fur, 0.8), ("oreja", ear, 0.5), ("cerco", red & ~ear, 0.5)]
    out, left = np.zeros(lab.shape), np.ones(h.shape)
    for name, mask, contrast in parts:
        if not mask.any():
            continue
        soft = blur(blur(mask.astype(float), 0.7, 0), 0.7, 1)
        report(name, soft)
        goal, core = to_ok(colors[name]), mask & (soft > 0.9)
        shade = contrast * np.where(mask, light - np.median(light[core]), 0)
        tone = np.where(mask, np.clip(1 + 0.5 * shade / goal[0], 0.5, 1.15), 1)
        out = out + np.stack([goal[0] + shade, goal[1] * tone, goal[2] * tone], -1) * soft[..., None]
        left = left - soft
    return out + lab * np.clip(left, 0, 1)[..., None]


P390_DARK = ((8, 6, 6), (25, 3, 0))  # iris, pupila y contorno del ojo: negro en HOME; en el shiny, negro rojizo


# ---------- pm0391 Monferno: como pm0390, colores finales de la textura por zona. HOME (391.png y shiny/391.png): pelo (243, 142, 0) → (231, 104, 127), ----------
# crema (211, 184, 167) → (224, 221, 155), antifaz azul (0, 130, 198) → (145, 106, 179), nariz roja (233, 38, 46) → (229, 80, 93), brazaletes (245, 207, 22) →
# (244, 232, 55), collar (238, 236, 231) → (237, 234, 226), lengua (247, 143, 135) → (246, 177, 186) y boca (135, 38, 46) → (151, 92, 106). Los dientes quedan
# como en la textura. El trasero, que no se ve en HOME, lleva el rojo de la nariz.
P391_NORMAL = {"pelo": (191, 92, 0), "crema": (162, 134, 119), "azul": (0, 89, 149), "rojo": (183, 11, 22), "amarillo": (196, 152, 0), "blanco": (182, 181, 179), "lengua": (198, 106, 100), "boca": (105, 27, 34)}
P391_SHINY = {"pelo": (176, 63, 82), "crema": (178, 175, 109), "azul": (100, 71, 129), "rojo": (185, 50, 55), "amarillo": (197, 183, 28), "blanco": (179, 178, 172), "lengua": (198, 138, 146), "boca": (118, 68, 80)}


def pm0391_paint(lab, colors):
    """Cada zona pasa a su color y conserva su sombreado, menos marcado que en la textura: en HOME es liso."""
    h, chroma = hue(lab)
    light = lab[..., 0]
    y, x = (np.mgrid[:lab.shape[0], :lab.shape[1]] + 0.5) / lab.shape[0]
    side = np.minimum(x, 1 - x)
    warm = (h < 48) | (h > 335)
    inside = (side > 0.26) & (side < 0.45) & (y > 0.42) & (y < 0.86)  # islas de la boca
    blue = (h > 190) & (h < 335) & (chroma > 0.04) & (y < 0.37)
    red = warm & (chroma > 0.095)
    mouth = warm & (chroma > 0.03) & ~red & inside
    tongue = mouth & (chroma > 0.06)
    teeth = (h > 240) & (h < 335) & (chroma > 0.004) & (y > 0.94) & (side > 0.37)
    band = (h > 79) & (chroma > 0.11) & (y > 0.772) & (y < 0.808)
    ruff = (y > 0.79) & (side > 0.285) & (chroma < 0.035) & ~teeth
    taken = blue | red | mouth | teeth | band | ruff
    cream = ~taken & (chroma < 0.085)
    zones_ = [("pelo", ~taken & ~cream, 0.5), ("crema", cream, 0.7), ("azul", blue, 0.6), ("rojo", red, 0.5), ("amarillo", band, 0.6), ("blanco", ruff, 0.8),
              ("lengua", tongue, 0.7), ("boca", mouth & ~tongue, 0.7), (None, teeth, 1.0)]
    # Cada píxel va a la zona que domina a su alrededor: los bordes mezclados (azul con naranja) no dejan una línea de otra zona.
    near = np.stack([blur(blur(m.astype(float), 1.5, 0), 1.5, 1) for _, m, _ in zones_], -1).argmax(-1)
    out, left = np.zeros(lab.shape), np.ones(h.shape)
    for i, (name, seed, contrast) in enumerate(zones_):
        mask = near == i
        if name is None or not mask.any():
            continue
        soft = blur(blur(mask.astype(float), 0.7, 0), 0.7, 1)
        report(name, soft)
        goal, core = to_ok(colors[name]), mask & seed & (soft > 0.9)
        diff = light - np.median(light[core])
        shade = contrast * np.where(mask & (seed | (name == "crema") & (diff < 0)), diff, 0)  # los agujeros de la nariz son más oscuros que la crema
        tone = np.where(mask, np.clip(1 + 0.5 * shade / goal[0], 0.5, 1.15), 1)
        out = out + np.stack([goal[0] + shade, goal[1] * tone, goal[2] * tone], -1) * soft[..., None]
        left = left - soft
    return out + lab * np.clip(left, 0, 1)[..., None]


# ---------- pm0392 Infernape: como pm0391, colores finales de la textura por zona. HOME (392.png y shiny/392.png, mediana de cada zona): pelo ----------
# (210, 95, 13) → (223, 100, 125), blanco (223, 220, 216) → (217, 218, 226), placas y puntas (233, 196, 73) → (208, 197, 121), azul (0, 81, 138) →
# (134, 101, 156) y ceja (220, 34, 42) → (227, 85, 73). La boca, la lengua y los dientes quedan como en la textura.
P392_NORMAL = {"pelo": (165, 68, 0), "blanco": (180, 176, 171), "oro": (214, 170, 64), "azul": (0, 52, 92), "rojo": (175, 25, 29)}
P392_SHINY = {"pelo": (179, 70, 89), "blanco": (172, 174, 184), "oro": (182, 170, 100), "azul": (89, 67, 108), "rojo": (188, 61, 52)}
P392_IRIS = ((0, 60, 108), (74, 44, 96))
P392_IRIS_RIM = ((0, 30, 48), (38, 22, 50))
P392_SCLERA = ((228, 180, 48), (196, 182, 92))


def pm0392_paint(lab, colors):
    """Cada zona pasa a su color y conserva su sombreado. En las placas, las líneas del dibujo quedan más marcadas que en la textura, como en HOME."""
    h, chroma = hue(lab)
    light = lab[..., 0]
    y, x = (np.mgrid[:lab.shape[0], :lab.shape[1]] + 0.5) / lab.shape[0]
    side = np.minimum(x, 1 - x)
    if (np.sum((h > 190) & (h < 300) & (chroma > 0.045)) > 0.05 * h.size):  # body_a: cabeza, manos, pies y pelaje blanco
        mouth = (h < 42) & (chroma > 0.03) & (((side > 0.43) & (y > 0.31) & (y < 0.52)) | ((side > 0.2) & (side < 0.34) & (y > 0.64) & (y < 0.78)))
        blue = (h > 190) & (h < 300) & (chroma > 0.045)
        fur = ~mouth & (h > 20) & (h < 66) & (chroma > 0.07)
        gold = (h >= 66) & (h < 125) & (chroma > 0.06)
        white = ~(mouth | blue | fur | gold)
        zones_ = [("pelo", fur, 0.6), ("blanco", white, 0.7), ("oro", gold, 0.6), ("azul", blue, 0.6), (None, mouth, 1.0)]
    else:  # body_b: placas, cola, muslos y ceja
        red = (h < 40) & (y < 0.2) & (side > 0.27)
        white = chroma < 0.03
        gold = ~red & ~white & (h > 62)
        zones_ = [("pelo", ~(red | white | gold), 0.6), ("blanco", white, 0.7), ("oro", gold, 0.45), ("rojo", red, 0.6)]
    near = np.stack([blur(blur(m.astype(float), 1.5, 0), 1.5, 1) for _, m, _ in zones_], -1).argmax(-1)  # sin líneas de otra zona en los bordes
    out, left = np.zeros(lab.shape), np.ones(h.shape)
    for i, (name, seed, contrast) in enumerate(zones_):
        mask = near == i
        if name is None or not mask.any():
            continue
        soft = blur(blur(mask.astype(float), 0.7, 0), 0.7, 1)
        report(name, soft)
        goal, core = to_ok(colors[name]), mask & seed & (soft > 0.9)
        shade = contrast * np.where(mask & seed, light - np.median(light[core]), 0)
        if name == "oro":  # líneas finas del dibujo: lo que es más oscuro que su alrededor
            line = np.minimum(light - blur(blur(light, 7, 0), 7, 1) + 0.02, 0) * mask
            shade = np.maximum(shade + 2.2 * line, -0.4)
        tone = np.where(mask, np.clip(1 + 0.5 * shade / goal[0], 0.5, 1.15), 1)
        out = out + np.stack([goal[0] + shade, goal[1] * tone, goal[2] * tone], -1) * soft[..., None]
        left = left - soft
    return out + lab * np.clip(left, 0, 1)[..., None]


# ---------- pm0393 Piplup: colores finales de la textura por zona, como pm0390. HOME (393.png y shiny/393.png): azul (93, 149, 232) → (72, 176, 193), ----------
# celeste (143, 209, 231) → (163, 207, 199), blanco (231, 232, 230) → (221, 224, 226) y amarillo (250, 217, 122) → (237, 225, 89). La boca queda igual.
P393_NORMAL = {"azul": (60, 100, 184), "celeste": (103, 165, 192), "blanco": (199, 199, 196), "amarillo": (213, 168, 84)}
P393_SHINY = {"azul": (43, 121, 137), "celeste": (119, 162, 153), "blanco": (187, 191, 193), "amarillo": (194, 178, 61)}


def pm0393_paint(lab, colors, blue_from=0.08, pale_to=0.065):
    """Azul, celeste, blanco y amarillo pasan a su color y conservan su sombreado. La mezcla de los bordes (entre blanco y azul sale celeste; entre
    amarillo y azul, gris) no es una zona: cada píxel de borde toma la de al lado. `blue_from` y `pale_to`: croma donde empieza el azul y acaba el celeste."""
    h, chroma = hue(lab)
    light = lab[..., 0]

    def solid(mask, size=7):  # sin tiras más finas que size px
        im = Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(size)).filter(ImageFilter.MaxFilter(size + 4))
        return mask & (np.asarray(im) > 0)

    blue = (h > 195) & (h < 280)
    mouth = ((h < 60) | (h > 330)) & (chroma > 0.03)
    parts = {"azul": (blue & (chroma > blue_from), 0.5), "celeste": (solid(blue & (chroma > 0.02) & (chroma < pale_to)), 0.7),
             "blanco": (solid((chroma < 0.02) & (light > 0.55)), 0.7), "amarillo": ((h > 70) & (h < 115) & (chroma > 0.05), 0.6), "boca": (solid(mouth, 3), 0)}
    return fill_zones(lab, parts, colors)


def fill_zones(lab, parts, colors):
    """`parts`: zona → (máscara, contraste[, luminosidad de referencia, si no es la mediana de la zona]). Cada píxel sin zona toma la de al lado; «boca» queda como en la textura."""
    h, light = hue(lab)[0], lab[..., 0]
    zone, shade = np.full(h.shape, -1), np.zeros(h.shape)
    for i, (mask, contrast, *base) in enumerate(parts.values()):
        if mask.any():
            zone[mask] = i
            shade = np.where(mask, contrast * (light - (base[0] if base else np.median(light[mask]))), shade)
    for _ in range(16):
        for axis, way in ((0, 1), (0, -1), (1, 1), (1, -1)):
            near, near_shade = np.roll(zone, way, axis), np.roll(shade, way, axis)
            take = (zone < 0) & (near >= 0)
            zone, shade = np.where(take, near, zone), np.where(take, near_shade, shade)
    out, left = np.zeros(lab.shape), np.ones(h.shape)
    for i, name in enumerate(parts):
        mask = zone == i
        if name == "boca" or not mask.any():
            continue
        soft = blur(blur(mask.astype(float), 0.7, 0), 0.7, 1)
        report(name, soft)
        goal = to_ok(colors[name])
        own = np.where(mask, shade, 0)
        tone = np.clip(1 + 0.5 * own / goal[0], 0.5, 1.15)
        out = out + np.stack([goal[0] + own, goal[1] * tone, goal[2] * tone], -1) * soft[..., None]
        left = left - soft
    return out + lab * np.clip(left, 0, 1)[..., None]


P393_IRIS = ((38, 55, 102), (22, 47, 82))
P393_PUPIL = ((20, 21, 23), (1, 1, 1))


# ---------- pm0394 Prinplup: como Piplup, con sus colores. ----------
P394_NORMAL = {"azul": (20, 49, 79), "celeste": (107, 144, 151), "blanco": (202, 208, 209), "amarillo": (183, 133, 18)}
P394_SHINY = {"azul": (0, 61, 75), "celeste": (99, 157, 149), "blanco": (207, 218, 213), "amarillo": (144, 136, 69)}


def pm0394_paint(lab, colors):
    return pm0393_paint(lab, colors, 0.06, 0.05)


P394_IRIS = ((42, 74, 108), (36, 84, 96))
P394_RIM = ((36, 64, 94), (30, 72, 83))
P394_PUPIL = ((10, 8, 10), (1, 1, 1))


# ---------- pm0395 Empoleon: como Prinplup, con cinco zonas. HOME (395.png y shiny/395.png, mediana de cada zona): negro (52, 59, 60) → (17, 88, 108), ----------
# azul de las piezas de metal (107, 147, 194) → (164, 213, 218), azul de la cara (130, 177, 230) → (190, 248, 250), blanco y oro (239, 190, 97) → (215, 204, 79).
P395_NORMAL = {"negro": (27, 32, 33), "azul": (96, 131, 183), "cara": (90, 128, 196), "blanco": (220, 219, 219), "oro": (194, 134, 62)}
P395_SHINY = {"negro": (0, 58, 72), "azul": (150, 210, 216), "cara": (141, 216, 220), "blanco": (213, 220, 221), "oro": (161, 148, 50)}


def pm0395_paint(lab, colors):
    h, chroma = hue(lab)
    light = lab[..., 0]
    y = (np.mgrid[:lab.shape[0], :lab.shape[1]][0] + 0.5) / lab.shape[0]
    blue = (h > 225) & (h < 290) & (chroma > 0.05) & (light > 0.48)
    face = y < 0.508  # la cara no es de metal; el cuello empieza justo debajo
    parts = {"negro": ((light < 0.4) & (chroma < 0.035), 0.5), "azul": (blue & ~face, 0.45), "cara": (blue & face, 0.35),
             "blanco": ((light > 0.72) & (chroma < 0.03), 0.6), "oro": ((h > 70) & (h < 110) & (chroma > 0.07) & (light > 0.4), 0.55),
             "boca": ((h < 45) & (chroma > 0.07), 0)}
    return fill_zones(lab, parts, colors)


# ---------- pm0396 Starly: como Empoleon, con sus zonas. Colores finales de la textura; los del PNG están en Docs/pokemon_3d.md. ----------
P396_NORMAL = {"oscuro": (52, 45, 40), "cuerpo": (105, 93, 90), "blanco": (203, 201, 192), "pecho": (169, 166, 159), "naranja": (171, 82, 34)}
P396_SHINY = {"oscuro": (78, 53, 36), "cuerpo": (118, 90, 74), "blanco": (216, 191, 163), "pecho": (185, 161, 141), "naranja": (147, 102, 10)}
P396_EYE = ((22, 22, 22), (36, 22, 8))  # anillo del ojo: negro; en el shiny, marrón muy oscuro
# Borde de la mancha de la frente de la hembra (UV, mitad derecha; la izquierda es su reflejo), medido en su PNG. El .blend trae la del macho en los dos.
P396_FEMALE = ((0.768, 0.70), (0.768, 0.745), (0.7645, 0.757), (0.7575, 0.767), (0.748, 0.7745), (0.738, 0.779), (0.727, 0.781), (0.717, 0.781), (0.709, 0.7785),
               (0.7025, 0.775))


def pm0396_female(lab):
    """Frente de la hembra: lo blanco que queda fuera de su borde pasa a plumaje oscuro, copiado de al lado."""
    size = lab.shape[0]
    big = Image.new("L", (size * 4, size * 4))
    ring = P396_FEMALE + ((0.712, 0.7825), (0.722, 0.7875), (0.735, 0.796), (0.83, 0.796), (0.83, 0.70))  # sin tocar la mancha del ojo
    ImageDraw.Draw(big).polygon([(u * size * 4, v * size * 4) for u, v in ring], fill=255)
    out = np.asarray(big.resize((size, size), Image.BOX)) / 255.0
    white = (lab[..., 0] > 0.42).astype(float) * (np.hypot(lab[..., 1], lab[..., 2]) < 0.02)  # con su borde
    white = np.asarray(Image.fromarray((white * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(7))) / 255.0
    x = np.arange(size)
    from_x = np.clip(np.round(2 * 0.822 * size - x).astype(int), 0, size - 1)  # plumaje al otro lado del borde
    new = lab + (lab[:, from_x] - lab) * (out * white)[..., None]
    changed = out * white > 0
    return np.where((changed | changed[:, ::-1])[..., None], np.where(changed[..., None], new, new[:, ::-1]), lab)


def pm0396_paint(lab, colors, female=False):
    if female:
        lab = pm0396_female(lab)
    h, chroma = hue(lab)
    light = lab[..., 0]
    y = (np.mgrid[:lab.shape[0], :lab.shape[1]][0] + 0.5) / lab.shape[0]
    warm = chroma > 0.06
    white = (light > 0.68) & (chroma < 0.008)
    # Rayas oscuras y finas de los dedos: no se ven en el PNG. No son una zona, así que toman el naranja de al lado.
    shut = Image.fromarray((np.clip(light, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(11)).filter(ImageFilter.MinFilter(11))
    line = np.asarray(Image.fromarray(((np.asarray(shut) / 255.0 - light > 0.035) * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(3))) > 0
    dark = (light < 0.385) & (chroma < 0.03)
    if white.any():  # body_a: arriba solo hay cuerpo, con sombra
        dark &= y > 0.5
    parts = {"oscuro": (dark, 0.45), "cuerpo": ((light > 0.41) & (light < 0.6) & (chroma > 0.012) & (chroma < 0.035), 0.5),
             "blanco": (white & (y > 0.1), 0.6), "pecho": (white & (y < 0.1), 0.6),
             "naranja": (warm & (h >= 40) & (light > 0.5) & ~line, 0.55), "boca": (warm & (h < 36), 0)}
    return fill_zones(lab, parts, colors)


# ---------- pm0397 Staravia: como Starly, con sus zonas. La hembra trae su textura en el .blend (mancha de la frente más pequeña). ----------
P397_NORMAL = {"oscuro": (61, 58, 55), "claro": (94, 84, 81), "blanco": (198, 215, 226), "naranja": (182, 101, 40), "punta": (64, 60, 58)}
P397_SHINY = {"oscuro": (82, 60, 49), "claro": (126, 95, 82), "blanco": (237, 208, 177), "naranja": (170, 129, 71), "punta": (88, 69, 56)}
P397_EYE = ((22, 22, 22), (22, 22, 22))  # el aro del ojo es negro también en el shiny


def pm0397_paint(lab, colors):
    h, chroma = hue(lab)
    light = lab[..., 0]
    warm = chroma > 0.06
    grey = (light > 0.42) & (chroma < 0.004)
    # El gris oscuro y el claro solo se distinguen por poco tono: se mira la textura suavizada, para que las plumas no dejen motas.
    soft = np.stack([blur(blur(lab[..., i], 2.5, 0), 2.5, 1) for i in range(3)], -1)
    tone, tint = hue(soft)
    plumage = (chroma > 0.007) & (chroma < 0.03) & (h < 80) & (tint < 0.03)
    pale = ((tone < 40.5) & (soft[..., 0] > 0.4)) | (soft[..., 0] > 0.43)
    parts = {"oscuro": (plumage & ~pale & (light < 0.45), 0.5), "claro": (plumage & pale, 0.5), "blanco": (grey, 0.45),
             "naranja": (warm & (h >= 40) & (light > 0.5), 0.55), "punta": ((light > 0.3) & (light < 0.55) & (chroma > 0.002) & (chroma < 0.012) & (h > 110) & (h < 200), 0.5),
             "boca": (warm & (h < 38), 0)}
    return fill_zones(lab, parts, colors)


# ---------- pm0398 Staraptor: como Staravia. En los PNG el brazo del ala es claro y las plumas de debajo oscuras; la textura del ala es casi lisa, así que
# esas dos zonas se marcan por su sitio en la UV de body_b. ----------
P398_NORMAL = {"oscuro": (67, 64, 61), "pardo": (82, 74, 71), "claro": (104, 94, 88), "blanco": (192, 213, 220), "naranja": (196, 128, 63), "cresta": (228, 83, 51), "garra": (65, 62, 59), "pluma": (64, 61, 59)}
P398_SHINY = {"oscuro": (98, 74, 60), "pardo": (107, 80, 70), "claro": (140, 104, 87), "blanco": (230, 202, 172), "naranja": (203, 146, 65), "cresta": (122, 127, 178), "garra": (97, 74, 60), "pluma": (95, 73, 62)}
P398_IRIS = ((234, 105, 85), (84, 106, 180))
P398_RING = ((170, 76, 61), (48, 64, 122))
# Media textura de body_b, en 1200 px: borde de delante y de detrás del brazo (y, x), e islas de las plumas por debajo.
P398_ARM = ((0, 487, 600), (200, 484, 600), (290, 498, 565), (340, 498, 545), (420, 462, 512), (560, 406, 446), (700, 340, 362))
P398_UNDER = ((0, 640, 205), (705, 1200, 140))


def pm0398_paint(lab, colors, wing=False):
    h, chroma = hue(lab)
    light = lab[..., 0]
    warm = chroma > 0.05
    soft = np.stack([blur(blur(lab[..., i], 2.5, 0), 2.5, 1) for i in range(3)], -1)
    tone, tint = hue(soft)
    plumage = (tint < 0.035) & (chroma < 0.035) & ~((light > 0.5) & (chroma < 0.004))
    parts = {}
    claw = plumage & (tone > 118) & (tone < 260) & (light < 0.45) & (chroma < 0.012)
    dark = plumage & ~claw & (tone > 44) & (soft[..., 0] < 0.4)
    n = lab.shape[0]
    y, x = np.mgrid[0:n, 0:n] * 1200.0 / n
    x = np.minimum(x, 1199 - x)
    face = ((x > 485) & (y > 640) & (y < 855)) | ((x > 315) & (x < 470) & (y > 790) & (y < 965))  # ceja y mejillas
    pale = plumage & ~claw & ~dark & face
    if wing:
        rows, front, back = zip(*P398_ARM)
        arm = (x > np.interp(y, rows, front)) & (x < np.interp(y, rows, back)) & (y < 700)
        under = np.zeros(arm.shape, bool)
        for top, bottom, width in P398_UNDER:
            under |= (y >= top) & (y < bottom) & (x < width)
        dark &= (y > 860) & (x > 440)
        claw[:] = False
        pale = plumage & arm
        parts["pluma"] = (plumage & under, 0.5)
        plumage = plumage & ~under
    parts.update({"oscuro": (dark, 0.5), "pardo": (plumage & ~claw & ~dark & ~pale & (chroma > 0.006), 0.5), "claro": (pale, 0.5),
                  "blanco": ((light > 0.42) & (chroma < 0.004), 0.45), "naranja": (warm & (h >= 56), 0.55), "cresta": (warm & wing & (h < 56), 0.55),
                  "garra": (claw, 0.5), "boca": (warm & ~np.bool_(wing) & (h < 56), 0)})
    return fill_zones(lab, parts, colors)


# ---------- pm0401 Kricketot: macho y hembra comparten textura (ella solo tiene el collar más grande). ----------
P401_NORMAL = {"cuello": (230, 224, 140), "crema": (200, 167, 116), "cara": (195, 75, 49), "cuerpo": (134, 57, 36), "nariz": (95, 41, 16), "faja": (123, 59, 33), "negro": (73, 72, 69)}
P401_SHINY = {"cuello": (231, 225, 132), "crema": (199, 171, 107), "cara": (212, 133, 50), "cuerpo": (142, 98, 38), "nariz": (103, 41, 0), "faja": (129, 62, 5), "negro": (84, 70, 47)}


def pm0401_paint(lab, colors, head=True):
    """`head`: body_a (collar, cara, nariz, gorro y vientre). La nariz y el gorro tienen casi el tono de la piel: se separan por su sitio en la textura.
    0.603 es la luminosidad del cuerpo en body_a: la espalda (body_b) usa la misma y no se nota la costura del costado."""
    h, chroma = hue(lab)
    red = (h < 60) & (chroma > 0.03)
    if not head:
        return fill_zones(lab, {"cuerpo": (red & (h < 42), 0.6, 0.603), "faja": (red & (h > 45), 0.5), "negro": (chroma < 0.02, 0.5)}, colors)
    row = np.arange(lab.shape[0])[:, None] / lab.shape[0]
    side = np.abs((np.arange(lab.shape[1])[None, :] + 0.5) / lab.shape[1] - 0.5)  # la textura es simétrica
    edge = np.interp(side, (0.02, 0.05, 0.094, 0.14, 0.188, 0.211, 0.26, 0.305, 0.328, 0.352, 0.375, 0.445, 0.5),
                     (0.700, 0.698, 0.682, 0.688, 0.674, 0.662, 0.660, 0.674, 0.653, 0.634, 0.607, 0.580, 0.560))
    yellow = (h > 68) & (chroma > 0.03)
    return fill_zones(lab, {"cuello": (yellow & (row < 0.6), 0.5), "crema": (yellow & (row > 0.65), 0.7), "cara": (red & (row > edge) & (side > 0.285), 0.5),
                            "cuerpo": (red & (row > edge) & (side < 0.285), 0.6), "nariz": (red & (row < edge), 0.6)}, colors)


# ---------- pm0402 Kricketune: macho y hembra comparten textura (a él le crece más el bigote). ----------
P402_NORMAL = {"cuerpo": (183, 75, 49), "nariz": (85, 36, 8), "faja": (115, 58, 32), "raya": (228, 200, 120), "crema": (170, 154, 111), "manchas": (69, 69, 67), "bigote": (67, 67, 65), "alas": (76, 75, 73), "tapas": (67, 67, 65)}
P402_SHINY = {"cuerpo": (199, 130, 50), "nariz": (97, 38, 0), "faja": (121, 57, 2), "raya": (231, 199, 118), "crema": (172, 155, 111), "manchas": (81, 68, 45), "bigote": (81, 67, 44), "alas": (88, 75, 52), "tapas": (81, 67, 44)}


def pm0402_paint(lab, colors, body=True):
    """`body`: body_a. En body_b, el bigote va en el centro de la textura y las alas en los lados; lo claro de en medio son las alas traseras, que
    quedan como en la textura (no se ven en los PNG de Andi). `alas` es la cara de dentro de las tapas, la que enseñan los PNG; `tapas`, la de fuera."""
    h, chroma = hue(lab)
    row = np.arange(lab.shape[0])[:, None] / lab.shape[0]
    side = np.abs((np.arange(lab.shape[1])[None, :] + 0.5) / lab.shape[1] - 0.5)  # la textura es simétrica
    if not body:
        every = np.ones(h.shape, bool)
        return fill_zones(lab, {"alas": (every & (side > 0.33) & (row < 0.5), 0.5), "tapas": (every & (side > 0.33) & (row >= 0.5), 0.5), "bigote": (every & (side < 0.142), 0.6), "boca": (every & (side > 0.155) & (side < 0.325), 0)}, colors)
    yellow = (h > 75) & (h < 125) & (chroma > 0.035)
    grey = (chroma < 0.03) & (row > 0.57) & (row < 0.73) & (side < 0.14)
    # la nariz y la faja tienen casi el tono de la piel: sus contornos, medidos en la textura
    nose = side < np.interp(row, (0.2188, 0.2197, 0.2256, 0.2461, 0.2588, 0.2783, 0.3086, 0.3271, 0.3389, 0.3467, 0.3506, 0.3510), (0, 0.004, 0.0303, 0.038, 0.046, 0.0615, 0.0806, 0.0625, 0.047, 0.0273, 0.004, 0))
    nose = nose | ((side > 0.325) & (side < 0.415) & (row < 0.13) & (h < 70) & (lab[..., 0] < 0.51))
    band = (row > 0.6924) & (side < np.interp(row, (0.6924, 0.713), (0.0308, 0.041))) & (row < 0.7285 - 0.0156 * (side / 0.041) ** 2)
    yellow = (yellow | ((side < 0.004) & (row > 0.352) & (row < 0.61))) & ~nose & ~band  # con la raya fina del pecho
    red = (h < 60) & (chroma > 0.04)
    return fill_zones(lab, {"raya": (yellow & (side < 0.05) & (row < 0.64), 0.5), "crema": (yellow & ~((side < 0.05) & (row < 0.64)), 0.6), "manchas": (grey, 0.5),
                            "nariz": (nose, 0.6), "faja": (band, 0.5), "cuerpo": (red & ~nose & ~band & ~yellow, 0.6)}, colors)


# ---------- pm0403 Shinx: como Starly, con sus zonas (la hembra trae sus dos texturas en el .blend). ----------
P403_NORMAL = {"cuerpo": (103, 161, 186), "amarillo": (210, 148, 27), "negro": (38, 38, 38), "nariz": (131, 44, 39)}
P403_SHINY = {"cuerpo": (206, 150, 46), "amarillo": (218, 106, 46), "negro": (39, 38, 37), "nariz": (137, 43, 34)}


def pm0403_paint(lab, colors, head=True):
    """`head`: body_a, donde lo rojo es la nariz; en body_b es la boca, que no se toca, como los dientes y las uñas (gris claro)."""
    h, chroma = hue(lab)
    light = lab[..., 0]
    red = ((h < 45) | (h > 340)) & (chroma > 0.05)
    parts = {"cuerpo": ((h > 195) & (h < 280) & (chroma > 0.05), 0.5), "amarillo": ((h > 60) & (h < 115) & (chroma > 0.11), 0.5)}
    if head:
        parts["nariz"] = (red, 0.6)
    else:
        parts["negro"] = ((chroma < 0.012) & (light < 0.42), 0.4)
        parts["boca"] = (red | ((chroma < 0.02) & (light > 0.47)), 0)
    return fill_zones(lab, parts, colors)


# ---------- pm0404 Luxio: como Shinx, pero la nariz está en body_b, junto a la boca. ----------
P404_NORMAL = {"cuerpo": (100, 153, 177), "amarillo": (192, 140, 22), "negro": (47, 46, 46), "nariz": (167, 61, 55)}
P404_SHINY = {"cuerpo": (190, 142, 46), "amarillo": (216, 106, 45), "negro": (48, 47, 46), "nariz": (182, 62, 51)}


def pm0404_paint(lab, colors, head=False):
    """`head`: body_b, la cabeza. Lo rojo a esa altura de la textura es la nariz; el resto es la boca, que no se toca."""
    h, chroma = hue(lab)
    light = lab[..., 0]
    red = ((h < 45) | (h > 340)) & (chroma > 0.05)
    row = np.arange(lab.shape[0])[:, None] / lab.shape[0]
    grey = (chroma < 0.02).astype(float)
    black = (grey > 0) & (blur(blur(grey, 2.5, 0), 2.5, 1) > 0.6)  # sin las rayas finas: el paso del azul al amarillo en las franjas también es gris
    parts = {"cuerpo": ((h > 195) & (h < 280) & (chroma > 0.035), 0.5), "amarillo": ((h > 60) & (h < 115) & (chroma > 0.11), 0.5), "negro": (black, 0.4)}
    if not head:
        column = np.abs(np.arange(lab.shape[1])[None, :] / lab.shape[1] - 0.5)  # los colmillos, uno a cada lado, quedan como en la textura
        fang = (row > 0.09) & (row < 0.21) & (column > 0.27) & (column < 0.38) & (light > 0.42) & (chroma < 0.05) & ~parts["cuerpo"][0]
        parts["negro"] = (black & ~fang, 0.4)
        parts["boca"] = (fang, 0)
    if head:
        nose = (row > 0.345) & (row < 0.42)
        parts["nariz"] = (red & nose, 0.6)
        parts["boca"] = (red & ~nose, 0)
    return fill_zones(lab, parts, colors)


# ---------- pm0405 Luxray: como Luxio; macho y hembra comparten textura y la nariz está en body_a. ----------
P405_NORMAL = {"cuerpo": (75, 107, 119), "oreja": (93, 140, 158), "pata": (66, 101, 117), "amarillo": (193, 138, 0), "oreja_dentro": (181, 132, 0), "negro": (37, 37, 37), "nariz": (91, 32, 31)}
P405_SHINY = {"cuerpo": (135, 109, 35), "oreja": (177, 135, 43), "pata": (133, 104, 28), "amarillo": (199, 95, 36), "oreja_dentro": (188, 92, 32), "negro": (38, 38, 37), "nariz": (98, 33, 27)}


def pm0405_paint(lab, colors, head=False):
    """`head`: body_b, donde lo rojo es la boca y lo gris claro, los colmillos: quedan como en la textura. Las orejas y las patas de atrás tienen
    su propio tono: en HOME la luz les da de frente y, con uno solo por color, las orejas salían oscuras y las patas claras."""
    h, chroma = hue(lab)
    light = lab[..., 0]
    red = ((h < 45) | (h > 340)) & (chroma > 0.05)
    grey = ((chroma < 0.02) & (light < 0.5)).astype(float)
    black = (grey > 0) & (blur(blur(grey, 2.5, 0), 2.5, 1) > 0.6)
    blue, yellow = (h > 195) & (h < 280) & (chroma > 0.035), (h > 60) & (h < 125) & (chroma > 0.08)
    if not head:
        return fill_zones(lab, {"cuerpo": (blue, 0.5), "negro": (black, 0.3), "nariz": (red, 0.6)}, colors)
    row = np.arange(lab.shape[0])[:, None] / lab.shape[0]
    side = np.abs((np.arange(lab.shape[1])[None, :] + 0.5) / lab.shape[1] - 0.5)  # la textura es simétrica
    ear = blue & (row > 0.585) & (row < 0.75) & (side > 0.2)
    leg = blue & ((row < 0.58) & (side > 0.2) | (row > 0.76) & (side < 0.345) & (side > np.where(row < 0.9, 0.2, 0.145)))
    inner = yellow & (row > 0.115) & (row < 0.225) & (side > 0.095)
    return fill_zones(lab, {"cuerpo": (blue & ~ear & ~leg, 0.5), "oreja": (ear, 0.5), "pata": (leg, 0.5), "amarillo": (yellow & ~inner, 0.5),
                            "oreja_dentro": (inner, 0.5), "negro": (black, 0.3), "boca": (red | (chroma < 0.02) & (light > 0.5) & (row < 0.8), 0)}, colors)  # más abajo, lo gris es el paso de una franja a otra


P147_NORMAL = {"cuerpo": (95, 119, 168), "vientre": (193, 203, 212), "hocico": (177, 184, 192), "aleta": (143, 148, 175), "bola": (155, 164, 186)}
P147_SHINY = {"cuerpo": (177, 104, 168), "vientre": (207, 205, 213), "hocico": (195, 192, 202), "aleta": (150, 150, 174), "bola": (174, 174, 190)}


def pm0147_paint(lab, colors):
    """El vientre, el hocico, las aletas y la bola comparten blanco en la textura, pero en HOME no: se separan por su sitio en ella."""
    h, chroma = hue(lab)
    row = np.arange(lab.shape[0])[:, None] / lab.shape[0]
    side = np.abs((np.arange(lab.shape[1])[None, :] + 0.5) / lab.shape[1] - 0.5)  # la textura es simétrica
    red = ((h < 45) | (h > 340)) & (chroma > 0.05)
    blue = (h > 230) & (h < 300) & (chroma > 0.034)
    white = ~red & ~blue & (chroma < 0.03)
    snout, ball, fin = (row < 0.145) & (side < 0.13), (row > 0.15) & (row < 0.225) & (side < 0.036), (row > 0.64) & (side > 0.235)
    return fill_zones(lab, {"cuerpo": (blue & ~fin & ~snout, 0.5), "hocico": (white & snout, 0.5), "bola": (white & ball, 0.5), "aleta": (white & fin, 0.5),
                            "vientre": (white & ~snout & ~ball & ~fin & (row > 0.17) & (side > 0.12), 0.5), "boca": (red, 0)}, colors)


# ---------- pm0148 Dragonair: cuerpo, vientre, alas de la cabeza y cuerno en body_a; body_b son solo las tres esferas. ----------
P148_NORMAL = {"cuerpo": (89, 127, 180), "vientre": (213, 216, 216), "ala": (151, 157, 166), "cuerno": (201, 210, 217), "esfera": (52, 78, 127)}
P148_SHINY = {"cuerpo": (173, 94, 139), "vientre": (217, 225, 222), "ala": (151, 158, 168), "cuerno": (202, 205, 217), "esfera": (176, 87, 58)}


def pm0148_paint(lab, colors, ball=False):
    """`ball`: la textura de las esferas, que en la original trae media esfera más clara que la otra."""
    if ball:
        return fill_zones(lab, {"esfera": (np.ones(lab.shape[:2], bool), 0)}, colors)
    h, chroma = hue(lab)
    row = np.arange(lab.shape[0])[:, None] / lab.shape[0]
    side = np.abs((np.arange(lab.shape[1])[None, :] + 0.5) / lab.shape[1] - 0.5)  # la textura es simétrica
    red = ((h < 45) | (h > 340)) & (chroma > 0.05)
    wing, horn = (row > 0.345) & (row < 0.785) & (side < np.where(row < 0.378, 0.06, 0.12)), (row >= 0.785) & (row < 0.87) & (side < 0.105)
    blue = (h > 230) & (h < 300) & (chroma > 0.045) & ~wing & ~horn
    white = ~red & ~blue & (chroma < 0.035)
    return fill_zones(lab, {"cuerpo": (blue, 0.5), "ala": (wing & ~red, 0.5), "cuerno": (horn & ~red, 0.5),
                            "vientre": (white & ~wing & ~horn & (side > 0.105), 0.5), "boca": (red, 0)}, colors)


# ---------- pm0149 Dragonite: cuerpo, vientre, garras y antenas en body_a; cuerpo, membrana de las alas y boca en body_b. ----------
P149_NORMAL = {"cuerpo": (182, 118, 52), "vientre": (167, 148, 104), "ala": (0, 61, 55), "garra": (218, 213, 193), "antena": (214, 197, 146)}
P149_SHINY = {"cuerpo": (79, 119, 81), "vientre": (170, 152, 105), "ala": (50, 0, 43), "garra": (207, 214, 192), "antena": (222, 208, 154)}


def pm0149_paint(lab, colors, head=False):
    """`head`: la textura con la cabeza y las alas; las otras zonas van en la del tronco."""
    h, chroma = hue(lab)
    warm = (h > 45) & (h < 112)
    red = ((h <= 40) | (h > 340)) & (chroma > 0.05)
    if head:
        return fill_zones(lab, {"cuerpo": (warm, 0.5), "ala": ((h > 140) & (h < 210) & (chroma > 0.03), 0.6), "boca": (red, 0)}, colors)
    row, col = np.arange(lab.shape[0])[:, None] / lab.shape[0], np.arange(lab.shape[1])[None, :] / lab.shape[1]
    cream = warm & (chroma > 0.035) & (chroma < 0.09)
    feeler = cream & (row > 0.44) & (row < 0.74) & ((col < 0.075) | (col > 0.925))
    return fill_zones(lab, {"cuerpo": (warm & (chroma >= 0.095), 0.5), "vientre": (cream & ~feeler, 0.8),
                            "antena": (feeler, 0.5), "garra": (chroma < 0.03, 0.5)}, colors)


# ---------- pm0150 Mewtwo: blanco y boca en body_a; vientre, cola y blanco en body_b. ----------
P150_NORMAL = {"cuerpo": (222, 214, 230), "vientre": (129, 88, 108)}
P150_SHINY = {"cuerpo": (227, 225, 227), "vientre": (87, 147, 84)}


def pm0150_paint(lab, colors):
    h, chroma = hue(lab)
    red = ((h <= 45) | (h > 345)) & (chroma > 0.06)
    belly = (h > 290) & (h < 345) & (chroma > 0.04)
    return fill_zones(lab, {"cuerpo": (chroma < 0.022, 0.5), "vientre": (belly, 0.5), "boca": (red, 0)}, colors)


SPECIES = {
    "pm0001": {"textures": {"body_a": ("pm0001_00_00_body_a_alb.png", pm0001_body_a),
                            "body_b": ("pm0001_00_00_body_b_alb.png", pm0001_body_b)}},
    "pm0002": {"textures": {"body_a_00": ("pm0002_00_00_body_a_alb.png", pm0002_body_a),
                            "body_b": ("pm0002_00_00_body_b_alb.png", pm0002_body_b),
                            "body_c": ("pm0002_00_00_body_c_alb.png", pm0002_body_c)},
               "eyes": {"l_eye": {2: P2_IRIS, 4: P2_IRIS_DARK}, "r_eye": {2: P2_IRIS, 4: P2_IRIS_DARK}}},
    "pm0003": {"textures": {f"body_{m}": (f"pm0003_00_00_body_{m}_alb.png", f)
                            for m, f in (("a", pm0003_body_a), ("b", pm0003_body_b), ("c", pm0003_body_c))},
               "eyes": {m: {1: P3_IRIS, 2: P3_IRIS, 3: P3_IRIS_DARK, 4: P3_IRIS}
                        for m in ("l_eye", "r_eye", "l_eye.001", "r_eye.001")}},
    "pm0004": {"textures": {"body": ("pm0004_00_00_body_alb.png", pm0004_body)}},
    "pm0005": {"textures": {"body": ("pm0005_00_00_body_a_alb.png", pm0005_body)},
               "eyes": {"l_eye": {2: P5_IRIS}, "r_eye": {2: P5_IRIS}}},
    "pm0006": {"textures": {f"body_{m}": (f"pm0006_00_00_body_{m}_alb.png", pm0006_body) for m in "ab"},
               "eyes": {"l_eye": {2: P6_IRIS}, "r_eye": {2: P6_IRIS}}},
    "pm0007": {"textures": {"body_a": ("pm0007_00_00_body_a_alb.png", pm0007_body), "body_b_00": ("pm0007_00_00_body_b_alb.png", pm0007_body)},
               "eyes": {"l_eye": {2: P7_IRIS}, "r_eye": {2: P7_IRIS}}},
    "pm0008": {"textures": {"body_a": ("../pm0008_pm0008_00_00_body_a_alb.png", pm0008_body_a), "body_b_00": ("pm0008_00_00_body_b_alb.png", pm0008_body_b)},
               "eyes": {"l_eye": {2: P8_IRIS}, "r_eye": {2: P8_IRIS}}},
    "pm0009": {"textures": {"body_a": ("pm0009_00_00_body_a_alb.png", pm0009_body_a), "body_b": ("pm0009_00_00_body_b_alb.png", pm0009_body_b)},
               "eyes": {"l_eye": {3: P9_IRIS}, "r_eye": {3: P9_IRIS}}},
    "pm0147": {"textures": {"body": ("../pm0147_pm0147_00_00_body_alb.png", lambda lab: pm0147_paint(lab, P147_SHINY))}},
    "pm0148": {"textures": {f"body_{m}": (f"pm0148_00_00_body_{m}_alb.png", lambda lab, ball=m == "b": pm0148_paint(lab, P148_SHINY, ball)) for m in "ab"}},
    "pm0149": {"textures": {f"body_{m}": (f"pm0149_00_00_body_{m}_alb.png", lambda lab, head=m == "b": pm0149_paint(lab, P149_SHINY, head)) for m in "ab"}},
    "pm0150": {"textures": {f"body_{m}": (f"../pm0150_pm0150_00_00_body_{m}_alb.png", lambda lab: pm0150_paint(lab, P150_SHINY)) for m in "ab"}},
    "pm0176": {"textures": {"BodyVco00": ("pm0176_00_Body_col.png", pm0176_body)}},
    "pm0349": {"over": {"body_00": ("pm0349_00_00_body_alb.png", pm0349_body)}},
    "pm0350": {"textures": {"body_00": ("pm0350_00_00_body_alb.png", pm0350_body)},
               "eyes": {m: {1: ((169, 0, 48), (87, 105, 170))} for m in ("l_eye", "r_eye", "l_eye.001", "r_eye.001")}},
    "pm0376": {"textures": {f"body_{m}": (f"pm0376_00_00_body_{m}_alb.png", pm0376_body) for m in "ab"}},
    "pm0406": {"baked": L406},
    "pm0407": {"baked": L407, "eyes": {m: {2: P407_IRIS, 4: P407_IRIS} for m in ("l_eye", "r_eye")}},
    "pm0442": {"baked": {"body_a_00": pm0442_body_a, "body_a_01": pm0442_body_a, "body_b_00": pm0442_body_b, "body_b_01": pm0442_body_b}},
    "pm0443": {"textures": {f"body_{v}": (f"pm0443_{v}_00_body_alb.png", pm0443_body) for v in ("00", "01")}},
    "pm0448": {"textures": {"body_a": ("pm0448_00_00_body_a_alb.png", pm0448_body), "body_b_01": ("pm0448_00_00_body_b_alb.png", pm0448_body)}},
    "pm0468": {"baked": L468},
    "pm0491": {"textures": {"body_a": ("pm0491_00_00_body_a_alb.png", pm0491_body),
                            "body_b": ("pm0491_00_00_body_b_alb.png", lambda lab: pm0491_body(lab, 0.46))},
               "eyes": {"l_eye": {1: P491_IRIS, 3: P491_SLIT}}},
    # La textura del .glb, no la de textures/: retouch_normal.py oscurece en ella el marco del caparazón, que en el shiny es gris.
    "pm0387": {"textures": {"body_00": ("../pm0387_pm0387_00_00_body_alb.png", pm0387_body)},
               "eyes": {"l_eye": {1: P387_IRIS}, "r_eye": {1: P387_IRIS}}},
    "pm0388": {"textures": {f"body_{m}": (f"../pm0388_pm0388_00_00_body_{m}_alb.png", lambda lab: pm0388_paint(lab, P388_SHINY)) for m in "ab"}},
    "pm0389": {"textures": {f"body_{m}": (f"../pm0389_pm0389_00_00_body_{n}_alb.png", lambda lab: pm0389_paint(lab, P389_SHINY)) for m, n in (("a_00", "a"), ("b", "b"))},
               "eyes": {m: {2: P389_IRIS, 3: P389_RIM} for m in ("l_eye", "r_eye")}},
    "pm0390": {"textures": {f"body_{m}": (f"../pm0390_pm0390_00_00_body_{m}_alb.png", lambda lab: pm0390_paint(lab, P390_SHINY)) for m in "ab"},
               "eyes": {m: {1: P390_DARK, 2: P390_DARK, 3: P390_DARK} for m in ("l_eye", "r_eye")}},
    "pm0391": {"textures": {"body_00": ("../pm0391_pm0391_00_00_body_a_alb.png", lambda lab: pm0391_paint(lab, P391_SHINY))}},
    "pm0392": {"textures": {f"body_{m}": (f"../pm0392_pm0392_00_00_body_{t}_alb.png", lambda lab: pm0392_paint(lab, P392_SHINY)) for m, t in (("a", "a"), ("b", "b"), ("b_01", "b"))},
               "eyes": {m: {1: P392_SCLERA, 2: P392_IRIS, 4: P392_IRIS_RIM} for m in ("l_eye", "r_eye")}},
    "pm0393": {"textures": {f"body_{m}": (f"../pm0393_pm0393_00_00_body_{m}_alb.png", lambda lab: pm0393_paint(lab, P393_SHINY)) for m in "ab"},
               "eyes": {m: {1: P393_IRIS, 2: P393_PUPIL} for m in ("l_eye", "r_eye")}},
    "pm0394": {"textures": {"body": ("../pm0394_pm0394_00_00_body_alb.png", lambda lab: pm0394_paint(lab, P394_SHINY))},
               "eyes": {m: {2: P394_IRIS, 3: P394_PUPIL, 4: P394_RIM} for m in ("l_eye", "r_eye")}},
    "pm0396": {"textures": {"body_a_00": ("../pm0396_pm0396_00_00_body_a_alb.png", lambda lab: pm0396_paint(lab, P396_SHINY)),
                            "body_a_01": ("../pm0396_pm0396_00_00_body_a_alb.png", lambda lab: pm0396_paint(lab, P396_SHINY, True)),
                            "body_b": ("../pm0396_pm0396_00_00_body_b_alb.png", lambda lab: pm0396_paint(lab, P396_SHINY))},
               "eyes": {m: {1: P396_EYE} for m in ("l_eye", "r_eye")}},
    "pm0397": {"textures": {m: (f"../pm0397_pm0397_{t}_alb.png", lambda lab: pm0397_paint(lab, P397_SHINY))
                            for m, t in (("body_a_00", "00_00_body_a"), ("body_a_00_002", "01_00_body_a"), ("body_b_00", "00_00_body_b"))},
               "eyes": {m: {1: P397_EYE} for m in ("l_eye", "r_eye", "l_eye.001", "r_eye.001")}},
    "pm0398": {"textures": {m: (f"../pm0398_pm0398_{t}_alb.png", lambda lab, wing=m == "body_b": pm0398_paint(lab, P398_SHINY, wing))
                            for m, t in (("body_a_00", "00_00_body_a"), ("body_a_00_002", "01_00_body_a"), ("body_b", "00_00_body_b"))},
               "eyes": {m: {2: P398_IRIS, 3: P398_RING} for m in ("l_eye", "r_eye", "l_eye.001", "r_eye.001")}},
    "pm0401": {"textures": {m: (f"../pm0401_pm0401_00_00_{m[:6]}_alb.png", lambda lab, head=m[5] == "a": pm0401_paint(lab, P401_SHINY, head))
                            for m in ("body_a", "body_b")}},  # la hembra usa las mismas
    "pm0402": {"textures": {m: (f"../pm0402_pm0402_00_00_{m}_alb.png", lambda lab, body=m[5] == "a": pm0402_paint(lab, P402_SHINY, body))
                            for m in ("body_a", "body_b")}},  # la hembra usa las mismas
    "pm0403": {"textures": {m: (f"../pm0403_pm0403_{t}_alb.png", lambda lab, head=m[5] == "a": pm0403_paint(lab, P403_SHINY, head))
                            for m, t in (("body_a_00", "00_00_body_a"), ("body_a_01", "01_00_body_a"), ("body_b_00", "00_00_body_b"), ("body_b_01", "01_00_body_b"))}},
    "pm0404": {"textures": {m: (f"../pm0404_pm0404_{t}_alb.png", lambda lab, head=m[5] == "b": pm0404_paint(lab, P404_SHINY, head))
                            for m, t in (("body_a_00", "00_00_body_a"), ("body_a_01", "01_00_body_a"), ("body_b_00", "00_00_body_b"), ("body_b_01", "01_00_body_b"))}},
    "pm0405": {"textures": {m: (f"../pm0405_pm0405_00_00_{m[:6]}_alb.png", lambda lab, head=m[5] == "b": pm0405_paint(lab, P405_SHINY, head))
                            for m in ("body_a", "body_b")}},  # la hembra usa las mismas
    "pm0395": {"textures": {f"body_{m}": ("../pm0395_pm0395_00_00_body_alb.png", lambda lab: pm0395_paint(lab, P395_SHINY)) for m in ("00", "01")}},
}


def write_eyes(pid, eyes):
    """Añade (o renueva) en la paleta shiny una entrada por ojo: las 4 capas del material con las cambiadas a su shiny."""
    base = os.path.join(ROOT, f"Resources/Pokemon/3D/{pid}")
    path = os.path.join(base, f"palettes/{pid}_shiny.tres")
    txt = open(path, encoding="utf-8").read()
    for mat, changes in eyes.items():
        sid = re.sub(r"[^A-Za-z0-9_]", "_", mat)  # "l_eye.001" → materials/l_eye_001.tres
        src = open(os.path.join(base, f"materials/{sid}.tres"), encoding="utf-8").read()
        lines = [f'[sub_resource type="Resource" id="colors_{sid}"]', 'script = ExtResource("2_colors")', f'MaterialName = "{mat}"']
        for n in range(1, 5):
            rgb = [float(x) for x in re.search(rf"layer{n}_color = Color\(([^)]+)\)", src).group(1).split(",")[:3]]
            if n in changes:
                lab = to_ok(np.array(rgb) * 255)[None, None]
                rgb = (from_ok(recolor(lab, np.ones((1, 1)), changes[n]))[0, 0] / 255).tolist()
            lines.append("Layer%d = Color(%.6f, %.6f, %.6f, 1)" % (n, *rgb))
        txt = re.sub(rf'\[sub_resource type="Resource" id="colors_{sid}"\]\n.*?\n\n', "", txt, flags=re.S)
        txt = txt.replace("[resource]\n", "\n".join(lines) + "\n\n[resource]\n", 1)
        if f'SubResource("colors_{sid}")' not in txt:
            txt = txt.replace("])\n", f', SubResource("colors_{sid}")])\n', 1)
        print("  ojo", mat)
    steps = txt.count("[ext_resource ") + txt.count("[sub_resource ") + 1
    txt = re.sub(r"load_steps=\d+", f"load_steps={steps}", txt, count=1)
    open(path, "w", encoding="utf-8", newline="\n").write(txt)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--species", required=True, help="una o varias, separadas por comas: " + ", ".join(SPECIES))
    for pid in ap.parse_args().species.split(","):
        if pid not in SPECIES:
            raise SystemExit(f"{pid}: sin retoque definido en SPECIES")
        print(pid)
        for material, (texture, build) in SPECIES[pid].get("textures", {}).items():
            run(pid, material, texture, build)
        for material, (texture, build) in SPECIES[pid].get("over", {}).items():
            run(pid, material, texture, build, True)
        for material, build in SPECIES[pid].get("baked", {}).items():
            run_baked(pid, material, build)
        if "eyes" in SPECIES[pid]:
            write_eyes(pid, SPECIES[pid]["eyes"])
