"""Generates the PunchTest scene's sounds into Engine/Content/Audio/Punch (numpy only, deterministic).

    python Tools/Scripts/generate_punch_sounds.py

whoosh1/2.wav   short band-passed noise sweep: a fist through the air
thud1/2.wav     low body thump: a punch landing on a torso or a prop
pop1/2/3.wav    wet pop: a limb bursting (noise burst plus a falling squelch tone)
burst.wav       big burst: a whole body bursting after a fall
grunt.wav       a short voiced grunt (enemy wind-up)
"""
import os
import wave

import numpy as np

RATE = 44100
OUT = os.path.join(os.path.dirname(__file__), "..", "..", "Engine", "Content", "Audio", "Punch")
rng = np.random.default_rng(11)


def write(name, data):
    data = np.clip(data, -1, 1)
    pcm = (data * 32767).astype("<i2")
    os.makedirs(OUT, exist_ok=True)
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(pcm.tobytes())
    print("wrote", os.path.normpath(os.path.join(OUT, name)), f"{len(data) / RATE:.2f} s")


def t(seconds):
    return np.arange(int(seconds * RATE)) / RATE


def lowpass(x, cutoff):
    a = np.exp(-2 * np.pi * cutoff / RATE)
    y = np.zeros_like(x)
    acc = 0.0
    for i, v in enumerate(x):
        acc = a * acc + (1 - a) * v
        y[i] = acc
    return y


def whoosh(seed, length):
    r = np.random.default_rng(seed)
    n = len(t(length))
    noise = r.normal(0, 1, n)
    sweep = lowpass(noise, 1800) - lowpass(noise, 300)
    env = np.sin(np.pi * np.linspace(0, 1, n)) ** 2
    return sweep * env * 2.2


def thud(freq, length):
    x = t(length)
    tone = np.sin(2 * np.pi * (freq * (1 + 1.4 * np.exp(-x * 40))) * x) * np.exp(-x * 18)
    click = lowpass(rng.normal(0, 1, len(x)), 1200) * np.exp(-x * 90) * 0.7
    return (tone + click) * 0.9


def pop(freq, length):
    x = t(length)
    burst = lowpass(rng.normal(0, 1, len(x)), 3500) * np.exp(-x * 50)
    squelch = np.sin(2 * np.pi * (freq * np.exp(-x * 9)) * x) * np.exp(-x * 14) * 0.7
    wet = lowpass(rng.normal(0, 1, len(x)), 600) * np.exp(-x * 9) * 0.5
    return (burst * 0.8 + squelch + wet) * 0.9


def big_burst(length):
    x = t(length)
    boom = np.sin(2 * np.pi * (60 * np.exp(-x * 3)) * x) * np.exp(-x * 4)
    noise = lowpass(rng.normal(0, 1, len(x)), 2500) * np.exp(-x * 6)
    wet = lowpass(rng.normal(0, 1, len(x)), 500) * np.exp(-x * 3) * 0.6
    return (boom * 0.8 + noise * 0.7 + wet) * 0.9


def grunt(length):
    x = t(length)
    f0 = 110 - 25 * x / length
    phase = 2 * np.pi * np.cumsum(f0) / RATE
    voice = sum(np.sin(phase * k) / k for k in range(1, 8))
    formant = lowpass(voice, 900)
    env = np.sin(np.pi * np.clip(x / length, 0, 1)) ** 0.6
    return formant * env * 0.8


write("whoosh1.wav", whoosh(1, 0.22))
write("whoosh2.wav", whoosh(2, 0.28))
write("thud1.wav", thud(70, 0.28))
write("thud2.wav", thud(85, 0.24))
write("pop1.wav", pop(260, 0.35))
write("pop2.wav", pop(210, 0.4))
write("pop3.wav", pop(310, 0.33))
write("burst.wav", big_burst(0.9))
write("grunt.wav", grunt(0.4))
