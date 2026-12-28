# Compara dos carpetas de test_color_lines.gd (modo neutral), antes y después:  python Tools/Pokemon/measure_color_lines.py <antes> <después>
# Cada foto _1x se mide contra su _ref (4 veces más resolución, reducida), en niveles de 0 a 255 y solo sobre el Pokémon:
#   croma    media del error de color, sin contar el brillo
#   manchas  píxeles por foto con un color que no está a 1 px en la referencia (líneas y puntos de otro color)
#   parpadeo cuánto cambia el error de un fotograma al siguiente, caminando y corriendo
# Necesita numpy y Pillow.
import os, re, sys
from collections import defaultdict
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image

if hasattr(sys.stdout, "reconfigure"): sys.stdout.reconfigure(encoding="utf-8")


def load(path):
    return np.asarray(Image.open(path).convert("RGB")).astype(np.float32)


def chroma(rgb):
    return rgb - rgb.mean(-1, keepdims=True)


def measure(job):
    """Error de una serie de fotogramas seguidos: (especie, fotos, croma, manchas, parpadeo)."""
    folder, series = job
    err, spots, flicker, before = [], [], [], None
    for name in series:
        shot, ref = load(f"{folder}/{name}_1x.png"), load(f"{folder}/{name}_ref.png")
        body = np.abs(ref - ref[0, 0]).max(-1) > 6
        diff = shot - ref
        err.append(np.abs(chroma(diff)).max(-1)[body].mean())
        c, r = chroma(shot), chroma(ref)
        near = np.min([np.abs(c - np.roll(r, (dy, dx), (0, 1))).max(-1) for dy in (-1, 0, 1) for dx in (-1, 0, 1)], 0)
        spots.append(((near > 14) & body).sum())
        both = body if before is None else body & before[1]
        if before is not None and both.any():
            flicker.append(np.abs(diff - before[0]).max(-1)[both].mean())
        before = (diff, body)
    return series[0].split("__")[1], len(series), np.sum(err), np.sum(spots), np.sum(flicker), len(flicker)


def table(folder):
    series = defaultdict(list)
    for f in os.listdir(folder):
        if f.endswith("_1x.png"):
            name = f[:-7]
            series[re.sub(r"_\d+$", "", name)].append(name)
    jobs = [(folder, sorted(v, key=lambda n: int(n.rsplit("_", 1)[1]))) for v in series.values()]
    total = defaultdict(lambda: np.zeros(5))
    with ProcessPoolExecutor(6) as pool:
        for pid, *rest in pool.map(measure, jobs):
            total[pid] += rest
    return {p: (t[1] / t[0], t[2] / t[0], t[3] / max(t[4], 1)) for p, t in total.items()}


if __name__ == "__main__":
    a, b = table(sys.argv[1]), table(sys.argv[2])
    print("%-18s %15s %17s %17s" % ("antes > después", "croma", "manchas (px)", "parpadeo"))
    for p in sorted(a):
        if p in b:
            print("%-18s  %5.2f > %5.2f   %6.1f > %6.1f   %6.2f > %6.2f" % (p, *(x for pair in zip(a[p], b[p]) for x in pair)))
