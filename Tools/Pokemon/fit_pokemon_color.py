# Calcula Resources/Pokemon/3D/color_fit.json: cuánto hay que mover los tonos de cada textura para que el modelo se vea como su
# PNG de HOME.  python fit_pokemon_color.py <carpeta de test_pokemon_color.gd --mode neutral> [pm0006,pm0004_shiny]
# Parte del ajuste actual y lo corrige con lo que falta: foto → este script → foto, 3 veces. Las entradas con "manual": true
# en algún tono no se tocan. Sin PNG de HOME no hay entrada (vale el realce general del shader).
import glob, json, os, sys
import numpy as np
from measure_pokemon_color import HOME, PROJ, erode, gap, home_path, load, oklab, split, look
from PIL import Image

OUT = os.path.join(PROJ, "Resources", "Pokemon", "3D", "color_fit.json")
only = sys.argv[2].split(",") if len(sys.argv) > 2 else None
fits = json.load(open(OUT, encoding="utf-8")) if os.path.exists(OUT) else {}
for path in sorted(glob.glob(os.path.join(sys.argv[1], "neutral__*_msk.png"))):
    base = path[:-8]; name = os.path.basename(base).split("__")[1]
    if only and name not in only or not os.path.exists(home_path(name)): continue
    if any(t.get("manual") for t in fits.get(name, [])): continue
    msk = load(path); m = erode((msk[..., 0] > .85) & (msk[..., 1] < .2) & (msk[..., 2] > .85), 2)
    alb, new = oklab(load(base + "_alb.png")[m]), oklab(load(base + "_new.png")[m])
    h = np.asarray(Image.open(home_path(name)).convert("RGBA"), float) / 255
    h = h[erode(h[..., 3] > .98, 2)][:, :3]; hl = oklab(h); hz, _ = split(hl)
    old = fits.get(name, []); tones = []
    for hue, zone in split(alb)[0]:
        near = [q for q in hz if gap(q[0], hue) <= 30]
        if not near: continue
        ref = look(h[min(near, key=lambda q: gap(q[0], hue))[1]], hl[min(near, key=lambda q: gap(q[0], hue))[1]])
        now = look(np.clip(new[zone], 0, 1), new[zone])
        was = next((t for t in old if gap(t["hue"], hue) < 6), dict(turn=0.0, chroma=1.3, light=1.0))
        miss = (ref["hue"] - now["hue"] + 180) % 360 - 180
        tones.append(dict(hue=round(float(hue), 1),
                          turn=round(float(np.clip(was["turn"] + miss, -28, 28)), 1),
                          chroma=round(float(np.clip(was["chroma"] * ref["chroma"] * 1.05 / now["chroma"], .9, 2.6)), 2),
                          light=round(float(np.clip(was["light"] * (ref["light"] / now["light"]) ** .7, .85, 1.25)), 2)))
    if tones: fits[name] = tones
with open(OUT, "w", encoding="utf-8", newline="\n") as f:
    f.write("{\n" + ",\n".join(f' "{k}": [\n' + ",\n".join("  " + json.dumps(t) for t in fits[k]) + "\n ]" for k in sorted(fits)) + "\n}\n")
print(len(fits), "variantes en", OUT)
