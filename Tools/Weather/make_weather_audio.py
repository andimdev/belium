"""Sintetiza los sonidos del clima de Resources/Audio/Weather (sin grabaciones ajenas).

Uso: python make_weather_audio.py <carpeta de salida>. Necesita numpy y ffmpeg con libvorbis.
Los bucles se cierran mezclando su final con su principio.
"""
import subprocess
import sys
import wave
from pathlib import Path

import numpy as np

RATE = 44100
rng = np.random.default_rng(1234)


def shaped_noise(seconds, gain):
    """Ruido con el espectro que da gain(frecuencias)."""
    n = int(seconds * RATE)
    spectrum = np.fft.rfft(rng.standard_normal(n))
    f = np.fft.rfftfreq(n, 1 / RATE)
    out = np.fft.irfft(spectrum * gain(np.maximum(f, 1.0)), n)
    return out / np.std(out)


def band(low, high, slope=0.0, order=2):
    return lambda f: (f / 1000.0) ** slope / np.sqrt((1 + (low / f) ** (2 * order)) * (1 + (f / high) ** (2 * order)))


def slow_wave(n, period, depth):
    """Vaivén que se repite entero en el bucle."""
    t = np.arange(n) / n
    cycles = max(round(n / RATE / period), 1)
    return 1 + depth * (0.6 * np.sin(2 * np.pi * cycles * t) + 0.4 * np.sin(2 * np.pi * (2 * cycles + 1) * t + 1.3))


def drops(n, per_second, low, high, decay, loudness):
    """Gotas o granizos sueltos: tonos muy cortos repartidos al azar. Dan la vuelta al bucle."""
    out = np.zeros(n)
    length = int(decay * 6 * RATE)
    t = np.arange(length) / RATE
    for _ in range(int(per_second * n / RATE)):
        f = low * (high / low) ** rng.random()
        hit = np.sin(2 * np.pi * f * t * (1 + 1.5 * t)) * np.exp(-t / decay) * loudness * rng.random() ** 2
        start = rng.integers(n)
        out[(start + np.arange(length)) % n] += hit
    return out


def stereo_loop(make, seconds, fade=1.5):
    n, k = int(seconds * RATE), int(fade * RATE)
    channels = []
    for _ in range(2):
        x = make(seconds + fade)
        ramp = np.sin(np.linspace(0, np.pi / 2, k))
        head = x[:n].copy()
        head[:k] = x[:k] * ramp + x[n:n + k] * ramp[::-1]
        channels.append(head)
    return np.stack(channels, 1)


def save(folder, name, sound, peak):
    sound = sound / np.max(np.abs(sound)) * peak
    tmp = folder / (name + ".wav")
    with wave.open(str(tmp), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes((sound * 32767).astype("<i2").tobytes())
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(tmp), "-c:a", "libvorbis", "-q:a", "4", str(folder / (name + ".ogg"))], check=True)
    tmp.unlink()


def thunder(seconds, crack):
    n = int(seconds * RATE)
    t = np.arange(n) / RATE
    left = np.zeros((n, 2))
    for c in range(2):
        rumble = shaped_noise(seconds, band(28, 150, -0.6))
        envelope = np.zeros(n)
        for at, size, fall in [(0.05, 1.0, 0.9)] + [(0.4 + rng.random() * seconds * 0.45, 0.3 + 0.5 * rng.random(), 0.5 + rng.random()) for _ in range(6)]:
            envelope += size * np.clip((t - at) / 0.12, 0, 1) * np.exp(-np.clip(t - at, 0, None) / fall)
        snap = shaped_noise(seconds, band(300, 2600, -0.5)) * np.clip(t / 0.02, 0, 1) * np.exp(-t / 0.22) * crack
        left[:, c] = rumble * envelope + snap
    return left * np.clip((seconds - t) / 1.2, 0, 1)[:, None]


def main():
    folder = Path(sys.argv[1])
    folder.mkdir(parents=True, exist_ok=True)
    light = stereo_loop(lambda s: shaped_noise(s, band(900, 7000, -0.35)) * 0.5, 12)
    light += np.stack([drops(len(light), 90, 1500, 5200, 0.006, 1.6) for _ in range(2)], 1)
    save(folder, "rain_light", light * slow_wave(len(light), 5, 0.06)[:, None], 0.6)
    heavy = stereo_loop(lambda s: shaped_noise(s, band(180, 5200, -0.45)) + 0.45 * shaped_noise(s, band(60, 420)), 14)
    heavy += np.stack([drops(len(heavy), 160, 900, 3800, 0.008, 1.8) for _ in range(2)], 1)
    save(folder, "rain_heavy", heavy * slow_wave(len(heavy), 6, 0.1)[:, None], 0.75)
    gust = stereo_loop(lambda s: shaped_noise(s, band(90, 480, -0.2)), 16)
    whistle = stereo_loop(lambda s: shaped_noise(s, band(420, 760, 0, 4)), 16)
    n = len(gust)
    wind = gust * slow_wave(n, 5, 0.42)[:, None] + 0.35 * whistle * (slow_wave(n, 4, 0.6)[:, None] ** 2)
    save(folder, "wind_strong", wind, 0.7)
    hail = stereo_loop(lambda s: shaped_noise(s, band(1200, 6000, -0.3)) * 0.18, 10)
    hail += np.stack([drops(len(hail), 140, 1100, 4200, 0.012, 2.6) for _ in range(2)], 1)
    save(folder, "hail", hail, 0.7)
    for i, (seconds, crack) in enumerate([(5.5, 0.5), (6.5, 0.15), (4.8, 0.9)], 1):
        save(folder, f"thunder_{i}", thunder(seconds, crack), 0.85)


if __name__ == "__main__":
    main()
