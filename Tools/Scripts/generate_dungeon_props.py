"""The props of the Bone City: chests (body and lid apart), gate, barrels, street furniture, pitched roofs, and the two
tileable pixel textures of the streets and walls.

    python Tools/Scripts/generate_dungeon_props.py <out folder for .omodel>
    cd Engine/bin/Debug/net10.0-windows; ./Engine.exe --model <out folder>/*.omodel --preview sheet.png [--import]

Base pivot unless said otherwise, front towards -Y. Pixel style, no metal, roughness 0.93. The textures are written to
Engine/Content/Materials/City (the .mat files and Content.mgcb entries are hand kept).
"""
import json
import math
import os
import random
import sys

from PIL import Image

CONTENT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Engine", "Content"))
STONE = ["#0B0D18", "#161B2E", "#232A45", "#3D4668", "#5A6690", "#7E8BB5"]
WOOD = ["#1B120C", "#3B2415", "#5C3A20", "#7E5230", "#A06C3E", "#C08A52"]


class Prop:
    def __init__(self, key, colours, density=32, pivot="base", edge="#1B120C", edge_width=0.03125):
        """colours: name -> hex. Every material gets a dark outline of one pixel."""
        self.key, self.density, self.pivot, self.parts = key, density, pivot, []
        palette = list(dict.fromkeys(list(colours.values()) + [edge]))
        self.palette = palette
        self.materials = {
            name: {"color": colour, "roughness": 0.93,
                   "paint": [{"id": "edge", "kind": "edges", "color": edge, "width": edge_width}]}
            for name, colour in colours.items()}

    def add(self, part):
        part["name"] = f"{part.get('name', part['shape'])}{len(self.parts)}"
        self.parts.append(part)
        return self

    def box(self, mat, at, size, rot=None, bevel=0.02, **extra):
        part = {"shape": "box", "size": list(size), "position": list(at), "material": mat,
                "bevel": round(min(bevel, min(size) * 0.4), 4), **extra}
        if rot:
            part["rotation"] = list(rot)
        return self.add(part)

    def cyl(self, mat, at, radius, height, segments=12, rot=None, top=None, **extra):
        part = {"shape": "cylinder", "height": height, "position": list(at), "material": mat, "segments": segments, **extra}
        if top is None:
            part["radius"] = radius
        else:
            part["radiusBottom"], part["radiusTop"] = radius, top
        if rot:
            part["rotation"] = list(rot)
        return self.add(part)

    def spec(self):
        return {"version": 1, "name": self.key, "key": self.key, "pivot": self.pivot, "smoothAngle": 40,
                "texture": {"style": "pixel", "density": self.density, "palette": self.palette},
                "materials": self.materials, "parts": self.parts}


# ---------------------------------------------------------------------------------------------------------------------
#  Chests: the body stands on the floor; the lid's origin is its hinge (top back edge of the body).

CHEST_W, CHEST_D, CHEST_H = 1.15, 0.72, 0.55
CHESTS = {
    "wood": ({"main": "#7E5230", "main2": "#5C3A20", "band": "#4A5270", "lock": "#C99B35"}, False),
    "iron": ({"main": "#5A6690", "main2": "#3D4668", "band": "#8C94AE", "lock": "#D9D2C5"}, False),
    "gold": ({"main": "#C99B35", "main2": "#8E6A22", "band": "#F2D27A", "lock": "#C24A36"}, True),
}


def chest(tier, colours, gem):
    body = Prop(f"dg_chest_{tier}", colours)
    body.box("main", (0, 0, CHEST_H / 2), (CHEST_W, CHEST_D, CHEST_H), bevel=0.04)
    body.box("main2", (0, 0, 0.06), (CHEST_W + 0.02, CHEST_D + 0.02, 0.12))
    for x in (-0.38, 0.38):
        body.box("band", (x, 0, CHEST_H / 2), (0.09, CHEST_D + 0.05, CHEST_H + 0.02))
    body.box("lock", (0, -CHEST_D / 2 - 0.025, CHEST_H - 0.12), (0.18, 0.06, 0.2))
    if gem:
        body.box("lock", (0, -CHEST_D / 2 - 0.06, CHEST_H - 0.12), (0.07, 0.03, 0.07), rot=(0, 45, 0))

    lid = Prop(f"dg_chest_{tier}_lid", colours, pivot="origin")
    y = -CHEST_D / 2
    lid.box("main", (0, y, 0.085), (CHEST_W + 0.04, CHEST_D + 0.04, 0.17), bevel=0.05)
    lid.box("main2", (0, y, 0.21), (CHEST_W - 0.02, CHEST_D - 0.20, 0.09), bevel=0.04)
    for x in (-0.38, 0.38):
        lid.box("band", (x, y, 0.13), (0.1, CHEST_D + 0.07, 0.23), bevel=0.03)
    lid.box("lock", (0, -CHEST_D - 0.035, 0.03), (0.2, 0.05, 0.1))
    return [body, lid]


# ---------------------------------------------------------------------------------------------------------------------
#  Street furniture

def gate():
    p = Prop("dg_gate", {"bar": "#2B3042", "tip": "#8C94AE", "frame": "#3D4668"})
    width, height = 8.0, 3.0
    for i in range(15):
        x = -width / 2 + 0.25 + i * (width - 0.5) / 14
        p.box("bar", (x, 0, height / 2), (0.13, 0.13, height), bevel=0.03)
        p.box("tip", (x, 0, height + 0.08), (0.11, 0.11, 0.16), rot=(0, 45, 0), bevel=0.02)
    for z in (0.35, 1.5, 2.65):
        p.box("frame", (0, 0, z), (width, 0.17, 0.16), bevel=0.03)
    return p


def barrel():
    p = Prop("dg_barrel", {"red": "#C24A36", "dark": "#8C2F24", "band": "#2B3042", "warn": "#F2D27A"})
    p.add({"shape": "lathe", "profile": [[0, 0], [0.33, 0], [0.4, 0.3], [0.42, 0.55], [0.4, 0.8], [0.33, 1.1], [0, 1.1]],
           "segments": 14, "material": "red", "hardPoints": [1, 5]})
    p.cyl("band", (0, 0, 0.2), 0.41, 0.09, 14)
    p.cyl("band", (0, 0, 0.9), 0.41, 0.09, 14)
    p.box("warn", (0, -0.425, 0.55), (0.24, 0.03, 0.24), rot=(0, 45, 0))
    p.cyl("dark", (0, 0, 1.13), 0.24, 0.05, 14)
    return p


def crate():
    p = Prop("dg_crate", {"wood": "#A06C3E", "edge": "#5C3A20"})
    p.box("wood", (0, 0, 0.35), (0.7, 0.7, 0.7), bevel=0.02)
    for x in (-0.33, 0.33):
        for y in (-0.33, 0.33):
            p.box("edge", (x, y, 0.35), (0.09, 0.09, 0.74))
    for z in (0.04, 0.66):
        for y in (-0.33, 0.33):
            p.box("edge", (0, y, z), (0.7, 0.1, 0.09))
    return p


def brazier():
    p = Prop("dg_brazier", {"iron": "#2B3042", "bowl": "#4A5270", "coal": "#C24A36"}, edge="#14161F")
    for a in range(3):
        x, y = math.cos(a * 2.0944) * 0.24, math.sin(a * 2.0944) * 0.24
        p.box("iron", (x, y, 0.45), (0.07, 0.07, 0.95))
    p.cyl("bowl", (0, 0, 1.0), 0.24, 0.22, 10, top=0.42)
    p.cyl("coal", (0, 0, 1.12), 0.36, 0.06, 10)
    return p


def skullpile():
    p = Prop("dg_skullpile", {"bone": "#D9D2C5", "dark": "#14161F", "old": "#8C94AE"})
    spots = [(-0.32, 0.0, 0.17), (0.3, 0.1, 0.17), (0.02, -0.28, 0.17), (0.0, 0.24, 0.17), (-0.1, 0.0, 0.45), (0.17, -0.03, 0.42)]
    rng = random.Random(3)
    for i, (x, y, z) in enumerate(spots):
        mat = "bone" if i % 2 == 0 else "old"
        turn = rng.uniform(-30, 30)
        p.box(mat, (x, y, z), (0.3, 0.3, 0.28), rot=(0, 0, turn), bevel=0.09)
        a = math.radians(turn)
        for side in (-0.06, 0.06):
            ex = x + side * math.cos(a) + 0.152 * math.sin(a)
            ey = y + side * math.sin(a) - 0.152 * math.cos(a)
            p.box("dark", (ex, ey, z + 0.02), (0.07, 0.03, 0.08), rot=(0, 0, turn), bevel=0.0)
    return p


def streetlamp():
    p = Prop("dg_streetlamp", {"post": "#2B3042", "cap": "#14161F", "glass": "#F2D27A"}, edge="#14161F")
    p.box("cap", (0, 0, 0.12), (0.34, 0.34, 0.24))
    p.box("post", (0, 0, 1.55), (0.13, 0.13, 2.65))
    p.box("glass", (0, 0, 3.08), (0.3, 0.3, 0.38))
    for x in (-0.16, 0.16):
        for y in (-0.16, 0.16):
            p.box("cap", (x, y, 3.08), (0.05, 0.05, 0.44))
    p.box("cap", (0, 0, 3.34), (0.46, 0.46, 0.12))
    p.box("cap", (0, 0, 2.86), (0.4, 0.4, 0.07))
    return p


def stall():
    p = Prop("dg_stall", {"wood": "#7E5230", "dark": "#5C3A20", "red": "#C24A36", "cream": "#D9D2C5", "fruit": "#E0C25A"})
    p.box("wood", (0, -0.35, 0.5), (2.4, 0.5, 1.0))
    p.box("dark", (0, -0.35, 1.04), (2.55, 0.65, 0.09))
    for x in (-1.15, 1.15):
        for y in (-0.55, 0.55):
            p.box("dark", (x, y, 1.15), (0.11, 0.11, 2.3))
    for i in range(6):
        mat = "red" if i % 2 == 0 else "cream"
        p.box(mat, (-1.04 + i * 0.416, 0.0, 2.38), (0.416, 1.5, 0.09), rot=(10, 0, 0), bevel=0.01)
    for i, x in enumerate((-0.75, -0.3, 0.25, 0.7)):
        p.box("fruit" if i % 2 else "red", (x, -0.36, 1.18), (0.24, 0.24, 0.2), bevel=0.07)
    return p


def fountain():
    p = Prop("dg_fountain", {"stone": "#5A6690", "light": "#7E8BB5", "water": "#232A45"}, edge="#161B2E")
    for i in range(8):
        a = i * math.pi / 4
        p.box("stone", (math.cos(a) * 1.55, math.sin(a) * 1.55, 0.33), (0.35, 1.32, 0.66),
              rot=(0, 0, i * 45), bevel=0.05)
    p.cyl("water", (0, 0, 0.25), 1.5, 0.5, 8, rot=(0, 0, 22.5))
    p.cyl("stone", (0, 0, 0.9), 0.3, 1.3, 8)
    p.cyl("light", (0, 0, 1.62), 0.4, 0.22, 8, top=0.75)
    p.cyl("light", (0, 0, 1.95), 0.14, 0.5, 8)
    p.box("light", (0, 0, 2.3), (0.28, 0.28, 0.28), rot=(0, 45, 45), bevel=0.06)
    return p


def cart():
    p = Prop("dg_cart", {"wood": "#7E5230", "dark": "#3B2415", "hay": "#C99B35"})
    p.box("wood", (0, 0, 0.72), (2.0, 1.15, 0.14))
    for y in (-0.57, 0.57):
        p.box("wood", (0, y, 0.98), (2.0, 0.1, 0.42))
    p.box("wood", (1.0, 0, 0.98), (0.1, 1.2, 0.42))
    for x in (-0.05,):
        for y in (-0.7, 0.7):
            p.cyl("dark", (x, y, 0.55), 0.55, 0.12, 12, rot=(90, 0, 0))
            p.cyl("wood", (x, y * 1.06, 0.55), 0.14, 0.12, 8, rot=(90, 0, 0))
    for y in (-0.38, 0.38):
        p.box("dark", (-1.55, y, 0.5), (1.3, 0.09, 0.09), rot=(0, -18, 0))
    p.box("hay", (0.15, 0, 1.0), (1.45, 0.9, 0.4), bevel=0.14)
    return p


def signpost():
    p = Prop("dg_signpost", {"post": "#5C3A20", "board": "#A06C3E", "mark": "#3B2415"})
    p.box("post", (0, 0, 1.1), (0.14, 0.14, 2.2))
    p.box("board", (0.42, 0, 1.95), (0.95, 0.09, 0.3), bevel=0.02)
    p.box("board", (-0.34, 0, 1.55), (0.8, 0.09, 0.28), bevel=0.02)
    p.box("mark", (0.42, -0.05, 1.95), (0.55, 0.02, 0.06))
    p.box("mark", (-0.34, -0.05, 1.55), (0.45, 0.02, 0.06))
    return p


def rubble():
    p = Prop("dg_rubble", {"a": "#3D4668", "b": "#5A6690", "c": "#232A45"}, edge="#161B2E")
    rng = random.Random(11)
    for i in range(16):
        x, y = rng.uniform(-1.3, 1.3), rng.uniform(-0.55, 0.55)
        s = rng.uniform(0.25, 0.75) * (1.0 - abs(x) / 2.6)
        p.box("abc"[i % 3], (x, y, s * 0.42 + (0.35 if i % 5 == 0 else 0.0)), (s, s * 0.85, s * 0.8),
              rot=(rng.uniform(-22, 22), rng.uniform(-22, 22), rng.uniform(0, 90)), bevel=0.05)
    return p


def bench():
    p = Prop("dg_bench", {"seat": "#A06C3E", "leg": "#3B2415"})
    p.box("seat", (0, 0, 0.5), (1.7, 0.48, 0.1))
    p.box("seat", (0, 0.24, 0.92), (1.7, 0.08, 0.34), rot=(-10, 0, 0))
    for x in (-0.72, 0.72):
        p.box("leg", (x, 0, 0.23), (0.12, 0.42, 0.46))
        p.box("leg", (x, 0.24, 0.75), (0.1, 0.09, 0.6))
    return p


# ---------------------------------------------------------------------------------------------------------------------
#  Pitched roofs: the Map Editor only makes flat ones. The base of the triangle is at Z = 0, centred on the origin.

def roof(key, width, length, rise, along_x):
    p = Prop(key, {"tile": "#3B2A55", "tile2": "#2A2140", "ridge": "#4A3D6B"}, density=16, edge="#161B2E", edge_width=0.0625)
    p.materials["tile"]["paint"].insert(0, {"id": "rows", "kind": "stripes", "width": 0.5, "along": "y",
                                            "colors": ["#3B2A55", "#2A2140"]})
    half = width / 2 + 0.25
    outline = [[-half, 0], [half, 0], [0, rise]]
    depth = length + 0.4
    if along_x:
        p.add({"shape": "extrude", "outline": outline, "depth": depth, "material": "tile", "rotation": [90, 0, 90],
               "position": [-depth / 2, 0, 0]})
        p.box("ridge", (0, 0, rise), (depth + 0.1, 0.3, 0.2))
    else:
        p.add({"shape": "extrude", "outline": outline, "depth": depth, "material": "tile", "rotation": [90, 0, 0],
               "position": [0, depth / 2, 0]})
        p.box("ridge", (0, 0, rise), (0.3, depth + 0.1, 0.2))
    return p


def props():
    out = []
    for tier, (colours, gem) in CHESTS.items():
        out += chest(tier, colours, gem)
    out += [gate(), barrel(), crate(), brazier(), skullpile(), streetlamp(), stall(), fountain(), cart(), signpost(), rubble(),
            bench(), roof("dg_roof_10x10", 10, 10, 2.4, False), roof("dg_roof_24x8", 8, 24, 2.0, True)]
    return out


# ---------------------------------------------------------------------------------------------------------------------
#  Tileable textures: 32 x 32 pixels, each 16 x 16 so filtering keeps them sharp.

def tile(path, pixels):
    image = Image.new("RGB", (32, 32))
    image.putdata([tuple(int(c[i:i + 2], 16) for i in (1, 3, 5)) for row in pixels for c in row])
    image.resize((512, 512), Image.NEAREST).save(path)


def cobbles():
    rng = random.Random(5)
    stones = []                                   # cell centres on a jittered grid, wrapped so the picture tiles
    for gy in range(5):
        for gx in range(5):
            stones.append(((gx + 0.5 * (gy % 2)) * 6.4 + rng.uniform(-1.2, 1.2), gy * 6.4 + rng.uniform(-1.2, 1.2),
                           rng.choice(["#161B2E", "#161B2E", "#1B2136", "#232A45"])))
    rows = []
    for y in range(32):
        row = []
        for x in range(32):
            distances = sorted((min(abs(x - sx), 32 - abs(x - sx)) ** 2 + min(abs(y - sy), 32 - abs(y - sy)) ** 2, i)
                               for i, (sx, sy, _) in enumerate(stones))
            (d0, i0), (d1, _) = distances[0], distances[1]
            colour = stones[i0][2]
            if math.sqrt(d1) - math.sqrt(d0) < 1.1:
                colour = "#0B0D18"
            elif rng.random() < 0.06:
                colour = "#232A45"
            row.append(colour)
        rows.append(row)
    return rows


def plaster():
    rng = random.Random(9)
    rows = [[rng.choices(["#3D4668", "#37405F", "#465072"], [70, 18, 12])[0] for _ in range(32)] for _ in range(32)]
    for _ in range(5):                            # a few cracks
        x, y = rng.randrange(32), rng.randrange(32)
        for _ in range(rng.randrange(4, 9)):
            rows[y % 32][x % 32] = "#2D355A"
            x += rng.choice((-1, 0, 1))
            y += 1
    return rows


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    models = props()
    for model in models:
        with open(os.path.join(out, model.key + ".omodel"), "w", encoding="utf-8", newline="\n") as f:
            json.dump(model.spec(), f, indent=1)
    textures = os.path.join(CONTENT, "Materials", "City")
    os.makedirs(textures, exist_ok=True)
    tile(os.path.join(textures, "CityStreet.png"), cobbles())
    tile(os.path.join(textures, "CityWall.png"), plaster())
    print("wrote", len(models), "models to", os.path.abspath(out), "and 2 textures to", textures)


if __name__ == "__main__":
    main()
