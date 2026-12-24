"""Sculpts characters and other organic models for the Model Editor: smooth shapes in, one .omodel out.

Guide: Docs/Agent/Character_From_Reference.md. A whole model made with it: generate_skeleton_model.py.

A shape is a function that takes points (n, 3) and gives their distance to its surface, negative inside, built from
box, ellipsoid, cone and polygon with smin (melt together) and smax (cut away). Each Part becomes a "mesh" part with
pixel-art paint, bound to its bones. Metres, Z up, the front faces -Y, the character's left is +X. Needs numpy only.
"""
import json
import os
from dataclasses import dataclass
from typing import Callable, Optional

import numpy as np

CONTENT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Engine", "Content"))

# ---------------------------------------------------------------------------------------------------------------------
#  Shapes


def V(*v):
    return np.array(v, float)


def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def smax(a, b, k):
    return -smin(-a, -b, k)


def turn(p, center, axis, degrees):
    """Points in the frame of a shape turned about its centre."""
    a = np.radians(-degrees)
    c, s = np.cos(a), np.sin(a)
    q = p - center
    i, j = [(1, 2), (2, 0), (0, 1)][axis]
    out = q.copy()
    out[:, i] = q[:, i] * c - q[:, j] * s
    out[:, j] = q[:, i] * s + q[:, j] * c
    return out


def box(q, half, r):
    d = np.abs(q) - (np.asarray(half) - r)
    return np.linalg.norm(np.maximum(d, 0), axis=1) + np.minimum(d.max(axis=1), 0) - r


def ellipsoid(q, r):
    r = np.asarray(r)
    k0 = np.linalg.norm(q / r, axis=1)
    k1 = np.linalg.norm(q / (r * r), axis=1)
    return k0 * (k0 - 1) / np.maximum(k1, 1e-9)


def cone(p, a, b, ra, rb):
    """A capsule whose radius runs from ra to rb."""
    ab = b - a
    t = np.clip(((p - a) @ ab) / (ab @ ab), 0, 1)
    return np.linalg.norm(p - a - t[:, None] * ab, axis=1) - (ra + (rb - ra) * t)


def polygon(x, y, points):
    """Signed distance to a polygon in a plane."""
    pts = np.array(points, float)
    d = np.full(len(x), 1e9)
    inside = np.zeros(len(x), bool)
    for i in range(len(pts)):
        a, b = pts[i], pts[i - 1]
        e = b - a
        wx, wy = x - a[0], y - a[1]
        t = np.clip((wx * e[0] + wy * e[1]) / (e @ e), 0, 1)
        d = np.minimum(d, np.hypot(wx - e[0] * t, wy - e[1] * t))
        cross = (a[1] > y) != (b[1] > y)
        with np.errstate(divide="ignore", invalid="ignore"):
            inside ^= cross & (x < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0])
    return np.where(inside, -d, d)


# ---------------------------------------------------------------------------------------------------------------------
#  Surface nets: one vertex per cell the surface crosses, one quad per grid edge it crosses.


def mesh(field, low, high, step):
    """Points and quads of a field, watertight: a grid that happens to pinch the surface somewhere is moved a little and tried again."""
    for attempt in range(40):
        shift = V(0, step[1], step[2]) * ((attempt * V(0, 0.618, 0.414)) % 1)
        points, faces = surface(field, V(*low) - shift, high, step)
        edges = {}
        for f in faces:
            for i in range(4):
                e = (f[i], f[(i + 1) % 4])
                edges[e] = edges.get(e, 0) + 1
        if all(n == 1 and edges.get((b, a)) == 1 for (a, b), n in edges.items()) and \
                len(np.unique(np.round(points, 4), axis=0)) == len(points):
            return points, faces
    raise SystemExit("no watertight grid found")


def surface(field, low, high, step):
    low, high, step = V(*low), V(*high), V(*step)
    n = np.ceil((high - low) / step).astype(int) + 1
    axes = [low[i] + np.arange(n[i]) * step[i] for i in range(3)]
    grid = np.stack(np.meshgrid(*axes, indexing="ij"), axis=-1)
    f = field(grid.reshape(-1, 3)).reshape(n)
    f = np.where(np.abs(f) < 1e-6, 1e-6, f)
    total = np.zeros(tuple(n - 1) + (3,))
    count = np.zeros(tuple(n - 1))
    corners = [np.array(c) for c in np.ndindex(2, 2, 2)]

    def corner(c):
        return tuple(slice(c[i], n[i] - 1 + c[i]) for i in range(3))

    for a in corners:
        for axis in range(3):
            if a[axis]:
                continue
            b = a.copy()
            b[axis] = 1
            fa, fb = f[corner(a)], f[corner(b)]
            cut = (fa < 0) != (fb < 0)
            t = np.where(cut, fa / np.where(cut, fa - fb, 1), 0)[..., None]
            total += np.where(cut[..., None], a + (b - a) * t, 0)
            count += cut
    used = count > 0
    index = -np.ones(tuple(n - 1), int)
    index[used] = np.arange(used.sum())
    cells = np.argwhere(used)
    points = low + (cells + total[used] / count[used][:, None]) * step
    faces = []
    for axis in range(3):
        u, v = (axis + 1) % 3, (axis + 2) % 3
        lower = [slice(None)] * 3
        upper = [slice(None)] * 3
        lower[axis], upper[axis] = slice(0, -1), slice(1, None)
        inside = f[tuple(lower)] < 0
        crossed = np.argwhere(inside != (f[tuple(upper)] < 0))
        for e in crossed:
            if not (0 < e[u] < n[u] - 1 and 0 < e[v] < n[v] - 1):
                raise SystemExit("the shape reaches the edge of its box: widen low / high")
            quad = []
            for du, dv in ((1, 1), (0, 1), (0, 0), (1, 0)):
                c = e.copy()
                c[u] -= du
                c[v] -= dv
                quad.append(int(index[tuple(c)]))
            faces.append(quad if inside[tuple(e)] else quad[::-1])
    # Pull the vertices back onto the surface, by less than half a cell.
    move = gradient(field, points) * np.clip(field(points), -step.min() * 0.2, step.min() * 0.2)[:, None]
    return points - move, faces


def gradient(field, p, e=0.002):
    g = np.stack([field(p + d) - field(p - d) for d in np.eye(3) * e], axis=1)
    return g / np.maximum(np.linalg.norm(g, axis=1), 1e-9)[:, None]


# ---------------------------------------------------------------------------------------------------------------------
#  Pixel art. A face's picture is the part seen from that side, as PaintLayout.Basis (engine) lays it out.

BASIS = {"front": (V(1, 0, 0), V(0, 0, 1)), "back": (V(-1, 0, 0), V(0, 0, 1)), "left": (V(0, -1, 0), V(0, 0, 1)),
         "right": (V(0, 1, 0), V(0, 0, 1)), "bottom": (V(-1, 0, 0), V(0, 1, 0)), "top": (V(1, 0, 0), V(0, 1, 0))}


def label(n):
    x, y, z = np.abs(n)
    if x >= y and x >= z:
        return "right" if n[0] >= 0 else "left"
    if y >= z:
        return "back" if n[1] >= 0 else "front"
    return "top" if n[2] >= 0 else "bottom"


def shade(points, field, body):
    """0 in the grooves .. 1 in the open."""
    n = gradient(field, points)
    light = np.zeros(len(points))
    for d, weight in ((0.012, 0.4), (0.028, 0.35), (0.06, 0.25)):
        light += weight * np.clip(body(points + n * d) / d, 0, 1)
    return light


def paint(name, points, faces, light, detail, rng, density, palette, base, noise):
    """One "pixels" layer per side. base is the palette index of an open surface; darker ones come before it."""
    layers = []
    quads = points[np.array(faces)]
    normals = np.cross(quads[:, 2] - quads[:, 0], quads[:, 3] - quads[:, 1])
    labels = np.array([label(n) for n in normals])
    lights = light[np.array(faces)]
    s = (np.arange(6) + 0.5) / 6
    su, sv = [a.ravel() for a in np.meshgrid(s, s)]
    weights = np.stack([(1 - su) * (1 - sv), su * (1 - sv), su * sv, (1 - su) * sv], axis=1)
    for face, (right, up) in BASIS.items():
        mine = labels == face
        if not mine.any():
            continue
        u, v = quads[mine] @ right, quads[mine] @ up
        low, size = V(u.min(), v.min()), V(np.ptp(u), np.ptp(v))
        columns, rows = [max(1, int(round(k * density))) for k in size]
        if columns > 64 or rows > 64:
            raise SystemExit(f"{name}.{face} is {columns} x {rows} pixels, at most 64")
        px = np.clip(((u @ weights.T - low[0]) / size[0] * columns).astype(int), 0, columns - 1)
        py = np.clip(((v @ weights.T - low[1]) / size[1] * rows).astype(int), 0, rows - 1)
        total, count = np.zeros((rows, columns)), np.zeros((rows, columns))
        np.add.at(total, (py, px), lights[mine] @ weights.T)
        np.add.at(count, (py, px), 1)
        value = np.where(count > 0, total / np.maximum(count, 1), np.nan)
        picture = []
        for r in range(rows - 1, -1, -1):
            line = ""
            for c in range(columns):
                a, b = low[0] + (c + 0.5) / columns * size[0], low[1] + (r + 0.5) / rows * size[1]
                if np.isnan(value[r, c]):
                    line += str(base)
                    continue
                # Grooves go dark in steps; the open surface gets a few lighter and darker pixels.
                k = np.interp(value[r, c], [0.30, 0.55, 0.75, 0.90, 1.0], [1, base - 2.6, base - 1.1, base - 0.1, base + 0.2]) + rng.normal(0, noise)
                k += {"top": 0.6, "bottom": -0.9}.get(face, 0)
                own = detail(face, a, b, c, r) if detail else None
                line += str(int(np.clip(round(k), 1, len(palette) - 2)) if own is None else own)
            picture.append(line)
        used = sorted(set("".join(picture)))
        layers.append({"id": face, "kind": "pixels", "face": face, "at": [0.5, 0.5],
                       "colors": {c: palette[int(c)] for c in used}, "rows": picture})
    return layers


# ---------------------------------------------------------------------------------------------------------------------
#  The model


@dataclass
class Part:
    name: str
    field: Callable                    # points (n, 3) -> distances (n)
    bones: list                        # full bone names; one = moves stiffly with it
    low: tuple                         # the box the shape fits in, with two cells to spare
    high: tuple
    step: tuple                        # cell size per axis (m); the triangle count follows from it
    mirror: bool = False               # sculpt the left (+X) one; the right one and its bones are made from it
    detail: Optional[Callable] = None  # (face, a, b, column, row) -> palette index or None; a, b = metres right and up


def humanoid(middle, left, prefix="mixamorig:"):
    """The "bones" list from (name, parent, joint, tail or None) rows, parents first; the right side is mirrored."""
    swap = lambda text: text.replace("Left", "Right")
    right = [(swap(n), swap(p), (-at[0],) + at[1:], t and (-t[0],) + t[1:]) for n, p, at, t in left]
    result = []
    for name, parent, at, tail in middle + left + right:
        bone = {"name": prefix + name}
        if parent:
            bone["parent"] = prefix + parent
        bone["position"] = list(at)
        if tail:
            bone["tail"] = list(tail)
        result.append(bone)
    return result


def write(out, name, parts, bones, palette, base, density=64, noise=0.27, roughness=0.55, smooth_angle=75, falloff=5, seed=7):
    """
    Builds every part and writes the .omodel. palette runs dark to light (4 to 10 colours); base is the index of the
    ordinary surface colour, at least 3 with two lighter ones after it. noise is how many pixels differ from it.
    """
    def body(p):
        q = p.copy()
        q[:, 0] = np.abs(q[:, 0])
        return np.minimum.reduce([part.field(q if part.mirror else p) for part in parts])

    rng = np.random.default_rng(seed)
    items, vertices, triangles = [], 0, 0
    for part in parts:
        try:
            points, faces = mesh(part.field, part.low, part.high, part.step)
        except SystemExit as error:
            raise SystemExit(f"{part.name}: {error}")
        points = np.round(points, 4)
        item = {"name": part.name, "shape": "mesh", "material": "main", "bones": part.bones}
        if part.mirror:
            item["mirror"] = ["x"]
        item["paint"] = paint(part.name, points, faces, shade(points, part.field, body), part.detail, rng,
                              density, palette, base, noise)
        item["vertices"] = points.tolist()
        item["faces"] = faces
        items.append(item)
        copies = 2 if part.mirror else 1
        vertices += len(points) * copies
        triangles += len(faces) * 2 * copies
        print(f"{part.name:12} {len(points):5} vertices" + (" x 2" if part.mirror else ""))
    spec = {
        "version": 1, "name": name, "smoothAngle": smooth_angle,
        "texture": {"style": "pixel", "density": density, "palette": palette},
        "materials": {"main": {"color": palette[base], "roughness": roughness}},
        "rig": {"falloff": falloff, "bones": bones},
        "parts": items,
    }
    out = os.path.abspath(out)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    text = json.dumps(spec, separators=(",", ":"))
    # One line per part, bone and picture row keeps it readable and small.
    for mark in ('{"name":', '"rows":[', '"vertices":', '"faces":', '"paint":', '{"id":'):
        text = text.replace(mark, "\n" + mark)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text + "\n")
    print(f"wrote {out}: {vertices} vertices, {triangles} triangles, {os.path.getsize(out) // 1024} KB (limit 1024)")
