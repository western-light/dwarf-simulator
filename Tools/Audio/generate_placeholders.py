"""Deterministic, original temporary SFX; no external libraries or recordings.

Run from the repository root with python3 Tools/Audio/generate_placeholders.py.
The Unity AudioLibrary can replace any generated clip with a recorded sound.
"""
from array import array
from math import exp, pi, sin, tanh
from pathlib import Path
import random
import struct
import wave

RATE = 32000
ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / "Assets/Audio/SFX/Generated"


def render(name, duration, voice, seed=1, loop=False):
    rng = random.Random(seed)
    samples = []
    low = 0.0
    for i in range(round(RATE * duration)):
        t = i / RATE
        noise = rng.uniform(-1, 1)
        low += (noise - low) * 0.12
        value = voice(t, noise, low)
        if not loop:
            value *= min(1, t * 900) * min(1, (duration - t) * 70)
        samples.append(value)
    if loop:
        # Overlap the last 80ms with the beginning for a continuous loop boundary.
        overlap = min(round(0.08 * RATE), len(samples) // 4)
        for i in range(overlap):
            blend = i / overlap
            samples[-overlap + i] = samples[-overlap + i] * (1 - blend) + samples[i] * blend
        samples = samples[overlap:]
    peak = max(abs(x) for x in samples) or 1
    pcm = array("h", [round(max(-1, min(1, x / peak * 0.85)) * 32767) for x in samples])
    if struct.pack("=h", 1) != struct.pack("<h", 1):
        pcm.byteswap()
    with wave.open(str(DEST / (name + ".wav")), "wb") as output:
        output.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        output.writeframes(pcm.tobytes())


def step(surface, variant):
    pitch = 1 + variant * 0.07
    def voice(t, noise, low):
        sole = sin(2 * pi * (95 * pitch * t - 85 * t * t)) * exp(-t * 28)
        crunch = noise * exp(-t * 35) + low * exp(-t * 12) * 0.5
        if surface == "dirt":
            return sole * 0.6 + crunch * 0.35
        if surface == "stone":
            return sole * 0.9 + noise * exp(-t * 65) * 0.35 + sin(2 * pi * 1100 * pitch * t) * exp(-t * 90) * 0.08
        if surface == "wood":
            return sole * 0.4 + sin(2 * pi * 225 * pitch * t) * exp(-t * 23) * 0.5 + sin(2 * pi * 470 * pitch * t) * exp(-t * 40) * 0.18 + crunch * 0.12
        if surface == "metal":
            return sole * 0.45 + sum(sin(2 * pi * f * pitch * t) * exp(-t * d) * a for f, d, a in ((580, 20, 0.3), (1247, 30, 0.15), (2180, 45, 0.08))) + noise * exp(-t * 65) * 0.12
        return sole * 0.35 + noise * exp(-t * 17) * (0.3 + 0.2 * sin(2 * pi * 42 * t)) + sin(2 * pi * (300 * t - 180 * t * t)) * exp(-t * 15) * 0.12
    render(f"step_{surface}_{variant + 1}", 0.32, voice, 10 + variant)


def main():
    DEST.mkdir(parents=True, exist_ok=True)
    for surface in ("dirt", "stone", "wood", "metal", "water"):
        for variant in range(3):
            step(surface, variant)
    render("jump", 0.24, lambda t, n, l: l * sin(pi * t / 0.24) * 0.7 + sin(2 * pi * 110 * t) * exp(-t * 30) * 0.15)
    render("land", 0.38, lambda t, n, l: sin(2 * pi * (85 * t - 65 * t * t)) * exp(-t * 17) + l * exp(-t * 12) * 0.7 + n * exp(-t * 45) * 0.2)
    render("body_impact", 0.4, lambda t, n, l: sin(2 * pi * (115 * t - 95 * t * t)) * exp(-t * 20) + l * exp(-t * 10) * 0.8)
    render("loot_drop", 0.33, lambda t, n, l: sin(2 * pi * 155 * t) * exp(-t * 25) * 0.7 + n * exp(-t * 25) * 0.3 + sin(2 * pi * 780 * t) * exp(-t * 40) * 0.1)
    render("upgrade_install", 0.48, lambda t, n, l: (n * 0.3 + sin(2 * pi * 1200 * t) * 0.12) * (exp(-t * 90) + exp(-abs(t - 0.11) * 100)) + sin(2 * pi * 620 * t) * exp(-abs(t - 0.25) * 30) * 0.2)
    render("upgrade_remove", 0.4, lambda t, n, l: n * exp(-t * 75) * 0.4 + sin(2 * pi * (800 * t - 500 * t * t)) * exp(-t * 14) * 0.2 + l * exp(-t * 20))
    render("seat_move", 0.32, lambda t, n, l: l * exp(-t * 13) * 0.7 + sin(2 * pi * (320 * t - 100 * t * t)) * exp(-t * 25) * 0.15 + n * exp(-abs(t - 0.07) * 70) * 0.12)
    render("car_impact", 0.65, lambda t, n, l: sin(2 * pi * 62 * t) * exp(-t * 10) + l * exp(-t * 9) + sin(2 * pi * 430 * t) * exp(-t * 18) * 0.15 + n * exp(-t * 35) * 0.4)
    render("engine_start", 0.75, lambda t, n, l: tanh(sin(2 * pi * (24 * t + 18 * t * t)) * 3) * (1 - t / 0.75) * 0.4 + l * 0.15)
    render("engine_loop", 2.08, lambda t, n, l: (sin(2 * pi * 55 * t) + sin(2 * pi * 110 * t) * 0.5 + sin(2 * pi * 165 * t) * 0.2) * (0.75 + 0.2 * sin(2 * pi * 27.5 * t)) + l * 0.2, loop=True)
    render("rolling_loop", 3.08, lambda t, n, l: l * (0.65 + 0.2 * sin(2 * pi * 8 * t)) + n * 0.04, loop=True)
    render("skid_loop", 2.08, lambda t, n, l: n * 0.12 + sin(2 * pi * 730 * t + 1.5 * sin(2 * pi * 13 * t)) * 0.23 + l * 0.15, loop=True)
    render("wind_loop", 8.08, lambda t, n, l: l * (0.6 + 0.25 * sin(2 * pi * t / 8) + 0.1 * sin(2 * pi * t / 2)) + n * 0.015, seed=729, loop=True)
    print(f"Generated {len(list(DEST.glob('*.wav')))} mono SFX in {DEST.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
