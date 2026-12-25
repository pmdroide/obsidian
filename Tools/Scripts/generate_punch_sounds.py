"""Generates the PunchTest scene's sounds into Engine/Content/Audio/Punch (numpy only, deterministic).

    python Tools/Scripts/generate_punch_sounds.py

whoosh1/2.wav   short band-passed noise sweep: a fist through the air
thud1/2.wav     low body thump: a punch landing on a torso or a prop
pop1/2/3.wav    wet pop: a limb bursting (noise burst plus a falling squelch tone)
burst.wav       big burst: a whole body bursting after a fall
grunt.wav       a short voiced grunt (enemy wind-up)
portal.wav      a rising swirl: the intro's portal opening
pistol.wav      a sharp crack; shotgun.wav a heavier blast (PunchDemolition's guns)

Also writes the destruction sounds into Engine/Content/Audio/Destruction:
crumble1-3.wav, wood_crack1-2.wav, creak1-2.wav, collapse_rumble.wav, rubble_thud1-3.wav
"""
import os
import wave

import numpy as np

RATE = 44100
OUT = os.path.join(os.path.dirname(__file__), "..", "..", "Engine", "Content", "Audio", "Punch")
rng = np.random.default_rng(11)


def write(name, data, out=None):
    out = out or OUT
    data = np.clip(data, -1, 1)
    pcm = (data * 32767).astype("<i2")
    os.makedirs(out, exist_ok=True)
    with wave.open(os.path.join(out, name), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(pcm.tobytes())
    print("wrote", os.path.normpath(os.path.join(out, name)), f"{len(data) / RATE:.2f} s")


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


def portal(length):
    x = t(length)
    n = len(x)
    r = np.random.default_rng(7)
    f = 70 + 260 * (x / length) ** 2 + 14 * np.sin(2 * np.pi * 7 * x)
    phase = 2 * np.pi * np.cumsum(f) / RATE
    hum = np.sin(phase) + 0.5 * np.sin(phase * 2.01) + 0.25 * np.sin(phase * 3.02)
    noise = r.normal(0, 1, n)
    air = (lowpass(noise, 2500) - lowpass(noise, 500)) * (0.5 + 0.5 * np.sin(2 * np.pi * (3 + 4 * x / length) * x))
    env = np.clip(x / 0.25, 0, 1) * np.clip((length - x) / 0.6, 0, 1)
    return (hum * 0.3 + air * 0.9) * env * 0.8


def gunshot(seed, length, boom, decay):
    r = np.random.default_rng(seed)
    x = t(length)
    crack = lowpass(r.normal(0, 1, len(x)), 6000) * np.exp(-x * 80)
    body = np.sin(2 * np.pi * (boom * (1 + 2 * np.exp(-x * 50))) * x) * np.exp(-x * decay)
    tail = lowpass(r.normal(0, 1, len(x)), 1500) * np.exp(-x * decay * 0.8) * 0.6
    return (crack * 1.4 + body * 0.8 + tail) * 0.9


write("whoosh1.wav", whoosh(1, 0.22))
write("whoosh2.wav", whoosh(2, 0.28))
write("thud1.wav", thud(70, 0.28))
write("thud2.wav", thud(85, 0.24))
write("pop1.wav", pop(260, 0.35))
write("pop2.wav", pop(210, 0.4))
write("pop3.wav", pop(310, 0.33))
write("burst.wav", big_burst(0.9))
write("grunt.wav", grunt(0.4))
write("portal.wav", portal(2.2))
write("pistol.wav", gunshot(61, 0.3, 110, 22))
write("shotgun.wav", gunshot(62, 0.7, 60, 8))


# ---- destruction ----
DEST = os.path.join(os.path.dirname(__file__), "..", "..", "Engine", "Content", "Audio", "Destruction")


def crumble(seed, length):
    r = np.random.default_rng(seed)
    x = t(length)
    n = len(x)
    out = np.zeros(n)
    # many small stone clicks that thin out, over a low grinding body
    for _ in range(int(60 + length * 120)):
        at = int(abs(r.normal(0, 0.3)) * n * 0.9)
        if at >= n - 400:
            continue
        click = lowpass(r.normal(0, 1, 400), r.uniform(1500, 5000)) * np.exp(-np.arange(400) / r.uniform(25, 90))
        out[at:at + 400] += click * r.uniform(0.2, 1.0)
    body = lowpass(r.normal(0, 1, n), 400) * np.exp(-x * 4) * 0.8
    return (out * 0.6 + body) * 0.9


def wood_crack(seed, length):
    r = np.random.default_rng(seed)
    x = t(length)
    snap = lowpass(r.normal(0, 1, len(x)), 4000) * np.exp(-x * 160)
    knock = np.sin(2 * np.pi * (240 * np.exp(-x * 14)) * x) * np.exp(-x * 30) * 0.8
    splinter = lowpass(r.normal(0, 1, len(x)), 2500) * np.exp(-x * 20) * (0.5 + 0.5 * np.sin(x * 160)) * 0.4
    return (snap + knock + splinter) * 0.9


def creak(seed, length):
    r = np.random.default_rng(seed)
    x = t(length)
    n = len(x)
    f = 90 + 40 * np.sin(2 * np.pi * 1.7 * x) + 60 * x / length + r.normal(0, 3, n).cumsum() * 0.02
    phase = 2 * np.pi * np.cumsum(f) / RATE
    saw = sum(np.sin(phase * k) / k for k in range(1, 9)) * (0.6 + 0.4 * np.sin(2 * np.pi * 11 * x))
    grind = lowpass(r.normal(0, 1, n), 700) * 0.5
    env = np.sin(np.pi * np.clip(x / length, 0, 1)) ** 0.7
    return lowpass(saw + grind, 1400) * env * 0.8


def collapse_rumble(length):
    r = np.random.default_rng(99)
    x = t(length)
    n = len(x)
    low = lowpass(r.normal(0, 1, n), 120) * 6
    mid = lowpass(r.normal(0, 1, n), 700) * (0.5 + 0.5 * np.sin(2 * np.pi * 3.1 * x)) * 1.5
    sub = np.sin(2 * np.pi * (38 + 6 * np.sin(x * 2)) * x) * 0.7
    env = np.clip(x / 0.4, 0, 1) * np.exp(-np.maximum(x - 1.2, 0) * 0.9)
    crashes = np.zeros(n)
    for at in r.uniform(0.2, length * 0.7, 14):
        i = int(at * RATE)
        m = min(n - i, 6000)
        crashes[i:i + m] += lowpass(r.normal(0, 1, m), r.uniform(800, 3000)) * np.exp(-np.arange(m) / r.uniform(500, 2000)) * r.uniform(0.3, 0.9)
    return (low + mid + sub * 0.8 + crashes * 0.8) * env * 0.55


def rubble_thud(freq, length, seed):
    r = np.random.default_rng(seed)
    x = t(length)
    boom = np.sin(2 * np.pi * (freq * np.exp(-x * 5)) * x) * np.exp(-x * 7)
    grit = lowpass(r.normal(0, 1, len(x)), 1800) * np.exp(-x * 25) * 0.6
    tail = lowpass(r.normal(0, 1, len(x)), 300) * np.exp(-x * 6) * 0.5
    return (boom + grit + tail) * 0.9


write("crumble1.wav", crumble(21, 0.7), DEST)
write("crumble2.wav", crumble(22, 0.9), DEST)
write("crumble3.wav", crumble(23, 0.6), DEST)
write("wood_crack1.wav", wood_crack(31, 0.3), DEST)
write("wood_crack2.wav", wood_crack(32, 0.35), DEST)
write("creak1.wav", creak(41, 1.4), DEST)
write("creak2.wav", creak(42, 1.1), DEST)
write("collapse_rumble.wav", collapse_rumble(4.5), DEST)
write("rubble_thud1.wav", rubble_thud(55, 0.9, 51), DEST)
write("rubble_thud2.wav", rubble_thud(65, 0.8, 52), DEST)
write("rubble_thud3.wav", rubble_thud(48, 1.0, 53), DEST)


# The Bone City's sounds (PunchDungeon).
DUNGEON = os.path.join(os.path.dirname(__file__), "..", "..", "Engine", "Content", "Audio", "Dungeon")


def tone(freq, length, decay, harmonics=(1.0,)):
    x = t(length)
    y = sum(a * np.sin(2 * np.pi * freq * (i + 1) * x) for i, a in enumerate(harmonics))
    return y * np.exp(-x * decay) * np.minimum(1.0, x * 400)


def clicks(times, length, seed):
    r = np.random.default_rng(seed)
    out = np.zeros(len(t(length)))
    for at, level in times:
        i = int(at * RATE)
        n = min(len(out) - i, int(0.03 * RATE))
        out[i:i + n] += r.normal(0, 1, n) * np.exp(-np.arange(n) / (0.004 * RATE)) * level
    return lowpass(out, 5000)


for name, seed, length, boom, decay in (("sidearm", 71, 0.28, 130, 24), ("revolver", 72, 0.45, 80, 14),
                                         ("smg", 73, 0.14, 170, 40), ("rifle", 74, 0.22, 120, 28),
                                         ("shotgun", 75, 0.7, 58, 8), ("sniper", 76, 0.9, 70, 6),
                                         ("lmg", 77, 0.25, 90, 24), ("launcher", 78, 0.5, 45, 10)):
    write(name + ".wav", gunshot(seed, length, boom, decay), DUNGEON)
write("reload.wav", clicks(((0.02, 0.5), (0.22, 0.35), (0.34, 0.6)), 0.42, 81), DUNGEON)
write("empty.wav", clicks(((0.0, 0.5),), 0.08, 82), DUNGEON)
write("pickup.wav", np.concatenate([tone(660, 0.07, 30), tone(990, 0.12, 25)]) * 0.5, DUNGEON)
write("chest.wav", thud(60, 0.5) * 0.7 + clicks(((0.0, 0.6), (0.12, 0.4), (0.25, 0.3)), 0.5, 83), DUNGEON)
# One chime per rarity: higher and longer the rarer.
for rarity in range(5):
    notes = [523, 659, 784, 1047, 1319, 1568][:2 + rarity]
    parts = [tone(f * (1 + rarity * 0.06), 0.09 if i < len(notes) - 1 else 0.35 + rarity * 0.15, 8, (1, 0.4, 0.2))
             for i, f in enumerate(notes)]
    write(f"chime{rarity}.wav", np.concatenate(parts) * 0.35, DUNGEON)
write("potion.wav", np.concatenate([tone(300 + i * 90, 0.07, 20) for i in range(5)]) * 0.5, DUNGEON)
write("clank.wav", tone(410, 0.25, 22, (1, 0.2, 0.8, 0.1, 0.5)) * 0.5, DUNGEON)
write("explosion.wav", big_burst(1.1) * 0.6 + gunshot(84, 1.1, 40, 4) * 0.7, DUNGEON)

