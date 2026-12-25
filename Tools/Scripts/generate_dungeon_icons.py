"""Pixel-art icons of the Bone City's weapons and attachments, drawn from their own .omodel files as seen from the
side (front to the right), so an icon always matches the model in the hand.

    python Tools/Scripts/generate_dungeon_icons.py [contact sheet.png]

Writes Engine/Content/UI/Icons/<key>.png at its native pixel size; the HUD scales it up with point sampling.
"""
import json
import math
import os
import sys

from PIL import Image, ImageDraw

CONTENT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Engine", "Content"))
OUT = os.path.join(CONTENT, "UI", "Icons")

GUNS = "pistol revolver smg rifle burst shotgun autoshotgun sniper lmg minigun grenadelauncher rocketlauncher".split()
MELEE = "knife sword axe spear hammer scythe".split()
ATTACHMENTS = ("compensator choke longbarrel reddot scope skullsight extended quickmag drum foregrip bayonet grenadetube "
               "lightstock heavystock springstock").split()
OUTLINE = (8, 10, 14, 255)


def turn(v, rotation):
    x, y, z = v
    for axis, degrees in zip("xyz", rotation or (0, 0, 0)):
        c, s = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
        if axis == "x":
            y, z = y * c - z * s, y * s + z * c
        elif axis == "y":
            x, z = x * c + z * s, -x * s + z * c
        else:
            x, y = x * c - y * s, x * s + y * c
    return x, y, z


def vertices(part):
    """The part's corner points in model space. A cylinder, like the engine's, stands along Z before it is turned."""
    shape = part["shape"]
    if shape == "box":
        sx, sy, sz = part["size"]
        local = [(i * sx / 2, j * sy / 2, k * sz / 2) for i in (-1, 1) for j in (-1, 1) for k in (-1, 1)]
    elif shape in ("cylinder", "capsule"):
        half = part["height"] / 2
        ends = (part.get("radiusBottom", part.get("radius")), part.get("radiusTop", part.get("radius")))
        local = [(r * math.cos(a * math.pi / 8), r * math.sin(a * math.pi / 8), z)
                 for r, z in zip(ends, (-half, half)) for a in range(16)]
    else:
        raise ValueError(shape)
    px, py, pz = part.get("position", (0, 0, 0))
    out = []
    for v in local:
        x, y, z = turn(v, part.get("rotation"))
        out.append((x + px, y + py, z + pz))
    return out


def hull(points):
    points = sorted(set(points))
    if len(points) < 3:
        return points

    def half(seq):
        result = []
        for p in seq:
            while len(result) > 1 and ((result[-1][0] - result[-2][0]) * (p[1] - result[-2][1]) -
                                       (result[-1][1] - result[-2][1]) * (p[0] - result[-2][0])) <= 0:
                result.pop()
            result.append(p)
        return result[:-1]

    return half(points) + half(points[::-1])


def rgb(colour, factor=1.0):
    return tuple(min(255, int(int(colour[i:i + 2], 16) * factor)) for i in (1, 3, 5)) + (255,)


def icon(key, width, height):
    with open(os.path.join(CONTENT, "GameObjects", "Models", "dg_" + key, f"dg_{key}.omodel")) as file:
        model = json.load(file)
    parts = []
    for part in model["parts"]:
        points = vertices(part)
        material = model["materials"][part["material"]]
        # Nearest last: the viewer stands at +X.
        parts.append((max(p[0] for p in points), [(p[1], p[2]) for p in points], material["color"]))
    parts.sort(key=lambda p: p[0])
    ys = [p[0] for _, pts, _ in parts for p in pts]
    zs = [p[1] for _, pts, _ in parts for p in pts]
    scale = min((width - 2) / (max(ys) - min(ys)), (height - 2) / (max(zs) - min(zs)))
    w, h = math.ceil((max(ys) - min(ys)) * scale) + 2, math.ceil((max(zs) - min(zs)) * scale) + 2
    image = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    for _, pts, colour in parts:
        polygon = hull([(round(1 + (y - min(ys)) * scale), round(h - 2 - (z - min(zs)) * scale)) for y, z in pts])
        # A darker rim keeps parts apart; a lighter top row reads as light from above.
        light = rgb(colour, 1.25)
        draw.polygon(polygon, fill=rgb(colour, 1.1), outline=rgb(colour, 0.6))
        top = min(p[1] for p in polygon)
        row = [p[0] for p in polygon if p[1] == top]
        if len(row) > 1:
            draw.line([(min(row) + 1, top + 1), (max(row) - 1, top + 1)], fill=light)
    return outlined(image)


def outlined(image):
    w, h = image.size
    framed = Image.new("RGBA", (w + 2, h + 2), (0, 0, 0, 0))
    framed.paste(image, (1, 1))
    alpha = framed.split()[3].load()
    pixels = framed.load()
    for y in range(h + 2):
        for x in range(w + 2):
            if not alpha[x, y] and any(0 <= x + i < w + 2 and 0 <= y + j < h + 2 and alpha[x + i, y + j]
                                       for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                pixels[x, y] = OUTLINE
    return framed


FIST = """
....oooooo....
...oSSoSSoo...
..oSSoSSoSSo..
..oSSoSSoSSoo.
.oooooooooSoSo
.oSSSSSSSoSoSo
.oSooooooSoSSo
.oSSSSSSSSSSSo
..oSSSSSSSSSo.
...oSSSSSSSo..
...obbbbbbbo..
...obbbbbbbo..
...ooooooooo..
"""


def fist():
    colours = {"o": OUTLINE, "S": (217, 178, 140, 255), "b": (110, 74, 52, 255)}
    rows = FIST.split()
    image = Image.new("RGBA", (len(rows[0]), len(rows)), (0, 0, 0, 0))
    for y, row in enumerate(rows):
        for x, c in enumerate(row):
            if c in colours:
                image.putpixel((x, y), colours[c])
    return image


def main():
    os.makedirs(OUT, exist_ok=True)
    icons = {key: icon(key, 44, 22) for key in GUNS}
    icons.update({key: icon(key, 44, 16) for key in MELEE})
    icons.update({key: icon(key, 20, 16) for key in ATTACHMENTS})
    icons["fists"] = fist()
    for key, image in icons.items():
        image.save(os.path.join(OUT, key + ".png"))
    print(len(icons), "icons in", OUT)
    if len(sys.argv) > 1:
        sheet = Image.new("RGBA", (6 * 400, (len(icons) + 5) // 6 * 220), (24, 26, 34, 255))
        for i, image in enumerate(icons.values()):
            big = image.resize((image.width * 8, image.height * 8), Image.NEAREST)
            sheet.alpha_composite(big, ((i % 6) * 400 + 10, (i // 6) * 220 + 10))
        sheet.save(sys.argv[1])


if __name__ == "__main__":
    main()
