# Compara las fotos de test_pokemon_color.gd con los PNG de HOME:  python measure_pokemon_color.py <carpeta> [--tag new] [--all]
# Zonas: los 1 a 3 tonos principales de la textura (y los blancos/grises aparte). Por zona: tono (grados OKLab), saturación HSV y
# claridad OKLab, antes (old), ahora (new) y HOME. Contraste: pasos de luz (log2) entre el 10 % más oscuro y el más claro. Sale con 1 si algo queda fuera de las metas. --all lista también lo que cumple.
import glob, os, sys
import numpy as np
from PIL import Image

PROJ = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
HOME = os.path.join(PROJ, "Tools", "Pokemon", "_reference", "home")
HUE_MAX, SAT_MIN, NEUTRAL_SHIFT, CONTRAST_MIN = 10.0, 0.80, 0.035, 0.60
M1 = np.array([[.4122214708, .5363325363, .0514459929], [.2119034982, .6806995451, .1073969566], [.0883024619, .2817188376, .6299787005]])
M2 = np.array([[.2104542553, .7936177850, -.0040720468], [1.9779984951, -2.4285922050, .4505937099], [.0259040371, .7827717662, -.8086757660]])

def oklab(rgb):
    lin = np.where(rgb <= .04045, rgb / 12.92, ((rgb + .055) / 1.055) ** 2.4)
    return np.cbrt(np.maximum(lin @ M1.T, 0)) @ M2.T

def sat(rgb):
    top = rgb.max(-1); return (top - rgb.min(-1)) / np.maximum(top, 1e-6)

def lum(rgb):
    return np.where(rgb <= .04045, rgb / 12.92, ((rgb + .055) / 1.055) ** 2.4) @ [.2126, .7152, .0722]

def load(path):
    return np.asarray(Image.open(path).convert("RGB"), float) / 255

def erode(m, n):
    for _ in range(n):
        m = m & np.roll(m, 1, 0) & np.roll(m, -1, 0) & np.roll(m, 1, 1) & np.roll(m, -1, 1)
    return m

def gap(a, b):
    return abs((a - b + 180) % 360 - 180)

def split(lab):
    # Zonas de color (picos de tono) y zona neutra de un conjunto de píxeles.
    chroma = np.hypot(lab[:, 1], lab[:, 2]); hue = np.degrees(np.arctan2(lab[:, 2], lab[:, 1])) % 360
    vivid = chroma > .045; zones = []; left = vivid.copy()
    for _ in range(3):
        hist = np.bincount((hue[left] // 10).astype(int), minlength=36).astype(float)
        smooth = hist + np.roll(hist, 1) + np.roll(hist, -1)
        if smooth.max() < .06 * len(lab): break
        zone = left & (gap(hue, smooth.argmax() * 10 + 5) <= 20)
        zones.append((np.median(hue[zone]), zone)); left &= gap(hue, smooth.argmax() * 10 + 5) > 30
    return zones, chroma < .025

def look(rgb, lab):
    m = np.median(lab, 0); lo, hi = np.percentile(np.maximum(lum(rgb), .002), [10, 90])
    return dict(hue=np.degrees(np.arctan2(m[2], m[1])) % 360, chroma=np.hypot(m[1], m[2]), light=m[0], contrast=np.log2(hi / lo),
                ab=m[1:], sat=np.median(sat(rgb)), rgb=(np.median(rgb, 0) * 255).astype(int))

def home_path(name):
    pid = name.replace("_shiny", ""); num = int(pid[2:6])
    n = {"pm0003_51": 10033, "pm0445_51": 10058, "pm0445_52": 10309, "pm0398_51": 10308, "pm0491_51": 10312, "pm0006_51": 10034, "pm0006_52": 10035, "pm0009_51": 10036, "pm0487_1": 10007}.get(pid, num)
    return os.path.join(HOME, ("shiny_" if "_shiny" in name else "") + f"{n}.png")

def main():
    folder = sys.argv[1]; tag = sys.argv[sys.argv.index("--tag") + 1] if "--tag" in sys.argv else "new"
    bad = total = 0; by_light = {}
    for path in sorted(glob.glob(os.path.join(folder, "*_msk.png"))):
        base = path[:-8]; light, name = os.path.basename(base).split("__")
        msk = load(path); m = erode((msk[..., 0] > .85) & (msk[..., 1] < .2) & (msk[..., 2] > .85), 2)
        if m.sum() < 1500 or not os.path.exists(home_path(name)):
            print(f"{light:9}{name:16} sin medir ({m.sum()} px)"); continue
        im = {t: load(f"{base}_{t}.png")[m] for t in ("alb", "old", tag)}
        labs = {t: oklab(v) for t, v in im.items()}
        h = np.asarray(Image.open(home_path(name)).convert("RGBA"), float) / 255
        h = h[erode(h[..., 3] > .98, 2)][:, :3]; hl = oklab(h); hz, _ = split(hl)
        zones, neutral = split(labs["alb"])
        for hue, z in zones:
            if not hz: continue
            ref_hue, ref = min(hz, key=lambda q: gap(q[0], hue))
            if gap(ref_hue, hue) > 35: continue	# esa zona no se ve en el PNG
            r, a, b = look(h[ref], hl[ref]), look(im["old"][z], labs["old"][z]), look(im[tag][z], labs[tag][z])
            total += 1; why = []
            if gap(b["hue"], r["hue"]) > HUE_MAX: why.append("tono")
            if b["sat"] < SAT_MIN * r["sat"]: why.append("saturación")
            if b["chroma"] > 1.25 * r["chroma"]: why.append("neón")
            if b["contrast"] < CONTRAST_MIN * a["contrast"]: why.append("contraste")
            bad += bool(why)
            by_light.setdefault(light, []).append((gap(a["hue"], r["hue"]), gap(b["hue"], r["hue"]), a["sat"] / max(r["sat"], .01), b["sat"] / max(r["sat"], .01), b["contrast"] / max(a["contrast"], .01), b["light"] - r["light"]))
            if why or "--all" in sys.argv:
                print(f"{light:9}{name:16}{z.mean():4.0%} tono {a['hue']:4.0f}>{b['hue']:4.0f} |{r['hue']:4.0f}  sat {a['sat']:.2f}>{b['sat']:.2f} |{r['sat']:.2f}  claro {a['light']:.2f}>{b['light']:.2f} |{r['light']:.2f}  contraste {a['contrast']:.2f}>{b['contrast']:.2f}  {b['rgb']} |{r['rgb']}  {' '.join(why)}")
        if neutral.mean() > .06:
            t, a, b = (look(im[q][neutral], labs[q][neutral]) for q in ("alb", "old", tag))
            total += 1; shift = np.hypot(*(b["ab"] - t["ab"])); tinted = shift > NEUTRAL_SHIFT; bad += bool(tinted)
            by_light.setdefault(light + " gris", []).append((np.hypot(*(a["ab"] - t["ab"])), shift))
            if tinted or "--all" in sys.argv:
                print(f"{light:9}{name:16}{neutral.mean():4.0%} neutro: tinte {np.hypot(*(a['ab'] - t['ab'])):.3f}>{shift:.3f}  {a['rgb']} > {b['rgb']} | textura {t['rgb']}  {'teñido' if tinted else ''}")
    print("\nmedianas por luz")
    for k, v in by_light.items():
        q = np.median(np.array(v), 0)
        print(f"  {k:14} tinte {q[0]:.3f}>{q[1]:.3f}" if "gris" in k else f"  {k:14} error de tono {q[0]:.0f}>{q[1]:.0f}  sat/HOME {q[2]:.2f}>{q[3]:.2f}  contraste {q[4]:.2f}  claridad-HOME {q[5]:+.2f}  ({len(v)} zonas)")
    print(f"{total - bad} de {total} zonas cumplen")
    sys.exit(bad > 0)

if __name__ == "__main__":
    main()
