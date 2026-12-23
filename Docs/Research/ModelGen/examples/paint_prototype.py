"""Runs the paint layers of an .omodel (boxes only) and draws the textures and a picture of the model.

A throwaway prototype for PLAN.md Part C: it proves the layer format and shows the look to aim for. It is not used by
the engine, and its random numbers and light are not the engine's.

    python paint_prototype.py            # both chests, writes *_texture.png, *_iso.png and comparison.png
"""
import json, math, re, zlib
from pathlib import Path
import numpy as np
from PIL import Image

HERE = Path(__file__).parent
# face: (axis, sign, u axis, u sign, v axis). u runs right and v runs up when looking at the face from outside.
FACES = {"front": (1, -1, 0, 1, 2), "back": (1, 1, 0, -1, 2), "left": (0, -1, 1, -1, 2), "right": (0, 1, 1, 1, 2),
         "top": (2, 1, 0, 1, 1), "bottom": (2, -1, 0, -1, 1)}


def load(path):
    text = path.read_text(encoding="utf-8")
    return json.loads(re.sub(r"^\s*//.*$", "", text, flags=re.M))


def colour(text):
    v = [int(text[i:i + 2], 16) / 255 for i in range(1, len(text), 2)]
    return np.array(v[:3]), (v[3] if len(v) > 3 else 1.0)


def smooth_noise(x, y, seed):
    def lattice(i, j):
        h = (i.astype(np.int64) * 374761393 + j.astype(np.int64) * 668265263 + seed * 1442695041) & 0xFFFFFFFF
        h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535
    i, j = np.floor(x), np.floor(y)
    a, b = x - i, y - j
    a, b = a * a * (3 - 2 * a), b * b * (3 - 2 * b)
    return ((lattice(i, j) * (1 - a) + lattice(i + 1, j) * a) * (1 - b) +
            (lattice(i, j + 1) * (1 - a) + lattice(i + 1, j + 1) * a) * b)


def fractal(x, y, seed, octaves):
    total = sum(smooth_noise(x * 2 ** o, y * 2 ** o, seed + o) / 2 ** o for o in range(octaves))
    return total / sum(1 / 2 ** o for o in range(octaves))


def paint_face(face, width, height, material, layers, texture):
    """width/height in metres. Returns (h, w, 5): colour, roughness, metallic; the first row is the top."""
    pixel, density = texture["style"] == "pixel", texture["density"]
    w, h = max(1, round(width * density)), max(1, round(height * density))
    # Metres from the lower left corner, at pixel centres.
    x, y = np.meshgrid((np.arange(w) + 0.5) / w * width, (np.arange(h)[::-1] + 0.5) / h * height)
    out = np.empty((h, w, 5))
    out[..., :3], out[..., 3], out[..., 4] = colour(material["color"])[0], material.get("roughness", .6), material.get("metallic", 0)
    for layer in layers:
        if layer.get("face", "all") not in ("all", face): continue
        seed = zlib.crc32(f"{texture.get('seed', 0)}/{layer['id']}/{face}".encode())
        kind, alpha, paint = layer["kind"], np.ones((h, w)), None
        if "rect" in layer:
            r = layer["rect"]
            alpha = ((x >= r[0] * width) & (x <= r[2] * width) & (y >= r[1] * height) & (y <= r[3] * height)).astype(float)
        if kind == "fill": pass
        elif kind == "gradient":
            r = layer.get("rect", [0, 0, 1, 1])
            t = np.clip((y / height - r[1]) / (r[3] - r[1]), 0, 1)[..., None]
            (a, aa), (b, ba) = colour(layer["from"]), colour(layer["to"])
            paint, alpha = a * (1 - t) + b * t, alpha * (aa * (1 - t) + ba * t)[..., 0]
        elif kind == "stripes":
            across = y if layer["along"] == "x" else x
            index = np.floor(across / layer["width"]).astype(int)
            paint = np.array([colour(c)[0] for c in layer["colors"]])[index % len(layer["colors"])]
            paint = np.where((across - index * layer["width"] < layer["gap"])[..., None], colour(layer["gapColor"])[0], paint)
        elif kind == "noise":
            s, k = layer.get("stretch", [1, 1]), layer["scale"]
            n = fractal(x / (k * s[0]), y / (k * s[1]), seed, 1 if pixel else 4)
            t = layer.get("threshold", 0.5)
            alpha = alpha * ((n > t) if pixel else np.clip((n - t) / 0.12 + (0.5 if "threshold" not in layer else 0), 0, 1))
        elif kind == "edges":
            d = np.minimum(np.minimum(x, width - x), np.minimum(y, height - y))
            if pixel: alpha = alpha * (d < layer["width"])
            else:
                n = fractal(x / 0.03, y / 0.03, seed, 4)
                alpha = alpha * np.clip(1.3 - d / layer["width"] - layer.get("breakup", 0) * n * 1.6, 0, 1)
        elif kind == "stroke":
            d = np.full((h, w), 1e9)
            pts = [np.array(p) * (width, height) for p in layer["points"]]
            for a, b in zip(pts, pts[1:]):
                t = np.clip(((x - a[0]) * (b - a)[0] + (y - a[1]) * (b - a)[1]) / max((b - a) @ (b - a), 1e-9), 0, 1)
                d = np.minimum(d, np.hypot(x - a[0] - t * (b - a)[0], y - a[1] - t * (b - a)[1]))
            r = layer["size"] / 2
            alpha = alpha * ((d < r) if pixel else np.clip((r - d) / max(r * (1 - layer["hardness"]), 1 / density) + 0.5, 0, 1))
        elif kind == "pixels":
            rows = layer["rows"]
            left, top = round(layer["at"][0] * w - len(rows[0]) / 2), round((1 - layer["at"][1]) * h - len(rows) / 2)
            alpha, paint = np.zeros((h, w)), np.zeros((h, w, 3))
            for j, row in enumerate(rows):
                for i, c in enumerate(row):
                    if c in layer["colors"] and 0 <= top + j < h and 0 <= left + i < w:
                        alpha[top + j, left + i], paint[top + j, left + i] = 1, colour(layer["colors"][c])[0]
        else: raise ValueError(kind)
        if paint is None: paint = colour(layer["color"])[0]
        a = (alpha * layer.get("opacity", 1))[..., None]
        out[..., :3] = out[..., :3] * (1 - a) + paint * a
        for channel, name in ((3, "roughness"), (4, "metallic")):
            if name in layer: out[..., channel] = out[..., channel] * (1 - a[..., 0]) + layer[name] * a[..., 0]
    if pixel and "palette" in texture:
        bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16 - 0.47
        shift = np.tile(bayer, (h // 4 + 1, w // 4 + 1))[:h, :w, None] * texture.get("dither", 0) * 0.2
        palette = np.array([colour(c)[0] for c in texture["palette"]])
        out[..., :3] = palette[((out[..., None, :3] + shift[..., None] - palette) ** 2).sum(-1).argmin(-1)]
    return out


def boxes(spec):
    placed, result = {}, []
    for part in spec["parts"]:
        size, centre = np.array(part["size"], float), np.array(part.get("position", [0, 0, 0]), float)
        if "on" in part:
            target, face = part["on"].split(".")
            assert face == "top"
            tc, ts = placed[target]
            centre = centre + tc + [0, 0, ts[2] / 2 + size[2] / 2]
        placed[part["name"]] = (centre, size)
        array = part.get("array", {"count": 1, "offset": [0, 0, 0]})
        material = spec["materials"][part["material"]]
        # Copies made by "array" share one painted texture.
        maps = {f: paint_face(f, size[a[2]], size[a[4]], material, material.get("paint", []) + part.get("paint", []), spec["texture"])
                for f, a in FACES.items()}
        result += [(centre + np.array(array["offset"]) * i, size, maps) for i in range(array["count"])]
    return result


def picture(scene, resolution=640, over=3):
    n = resolution * over
    yaw, pitch = math.radians(35), math.radians(25)
    to_camera = np.array([math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), math.sin(pitch)])
    right = np.array([math.cos(yaw), math.sin(yaw), 0]); up = np.cross(to_camera, right)
    low = min(c[2] - s[2] / 2 for c, s, _ in scene)
    sx, sy = np.meshgrid((np.arange(n) + .5) / n - .5, .5 - (np.arange(n) + .5) / n)
    origin = np.array([0, 0, .1]) + sx[..., None] * 1.5 * right + sy[..., None] * 1.5 * up + to_camera * 5
    image = np.linspace(.42, .16, n)[:, None, None] * np.array([.9, .97, 1.15]) * np.ones((n, n, 3))
    best = np.full((n, n), 1e9)
    # Floor with a soft shadow under the model.
    t = (origin[..., 2] - low) / to_camera[2]
    p = origin - t[..., None] * to_camera
    d = np.hypot(np.maximum(np.abs(p[..., 0]) - .5, 0), np.maximum(np.abs(p[..., 1]) - .3, 0))
    image *= (1 - .55 * np.exp(-(d / .12) ** 2))[..., None]
    lights = [((.35, -.75, .75), .85), ((.9, .1, .35), .3)]
    for centre, size, maps in scene:
        for name, (axis, sign, ua, us, va) in FACES.items():
            if to_camera[axis] * sign <= 0: continue
            t = (origin[..., axis] - centre[axis] - sign * size[axis] / 2) / to_camera[axis]
            p = (origin - t[..., None] * to_camera - centre) / size
            u, v = p[..., ua] * us + .5, p[..., va] + .5
            hit = (u >= 0) & (u < 1) & (v >= 0) & (v < 1) & (t < best)
            best[hit] = t[hit]
            m = maps[name]
            s = m[((1 - v[hit]) * m.shape[0]).astype(int).clip(0, m.shape[0] - 1), (u[hit] * m.shape[1]).astype(int)]
            normal = np.zeros(3); normal[axis] = sign
            shade, gloss = .38, 0
            for direction, power in lights:
                l = np.array(direction) / np.linalg.norm(direction)
                half = (l + to_camera) / np.linalg.norm(l + to_camera)
                shade += power * max(0, normal @ l)
                gloss = gloss + power * (1 - s[:, 3]) * max(0, normal @ half) ** 12
            image[hit] = s[:, :3] * shade + np.reshape(gloss, (-1, 1)) * (.12 + .5 * s[:, 4:5] * s[:, :3])
    image = image.reshape(resolution, over, resolution, over, 3).mean((1, 3))
    return Image.fromarray((image.clip(0, 1) * 255).astype(np.uint8))


def sheet(scene, style):
    """Every distinct face packed in rows, as a texture artist would see it (pixel art enlarged)."""
    seen, images = set(), []
    for _, _, maps in scene:
        if id(maps) in seen: continue
        seen.add(id(maps))
        images += [m[..., :3] for m in maps.values()]
    images.sort(key=lambda m: -m.shape[0])
    limit, gap = (1100, 8) if style == "default" else (72, 1)
    x = y = row = width = 0; spots = []
    for m in images:
        if x + m.shape[1] > limit: x, y, row = 0, y + row + gap, 0
        spots.append((x, y)); x += m.shape[1] + gap; row = max(row, m.shape[0]); width = max(width, x)
    page = np.full((y + row, width, 3), .12)
    for m, (px, py) in zip(images, spots): page[py:py + m.shape[0], px:px + m.shape[1]] = m
    result = Image.fromarray((page.clip(0, 1) * 255).astype(np.uint8))
    return result if style == "default" else result.resize((result.width * 12, result.height * 12), Image.NEAREST)


if __name__ == "__main__":
    pictures = []
    for name in ("chest_default", "chest_pixel"):
        spec = load(HERE / f"{name}.omodel")
        scene = boxes(spec)
        sheet(scene, spec["texture"]["style"]).save(HERE / f"{name}_texture.png", optimize=True)
        pictures.append(picture(scene)); pictures[-1].save(HERE / f"{name}_iso.png", optimize=True)
    both = Image.new("RGB", (1280, 640))
    both.paste(pictures[0], (0, 0)); both.paste(pictures[1], (640, 0)); both.save(HERE / "comparison.png", optimize=True)
