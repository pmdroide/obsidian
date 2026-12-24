"""Pictures for making a model from references: the references enlarged, and the imported model in the real renderer.

    python Tools/Scripts/model_look.py refs <folder or picture> out.png [--crop x0,y0,x1,y1]
    python Tools/Scripts/model_look.py shots <model key> out.png [--walk] [--height 1.8] [--build Debug]

refs puts the pictures enlarged, all at one scale, with a ruler in ORIGINAL pixels, for measuring.
shots shows front, side, back and a three-quarter close-up of the top (with --walk: the shared walk clip at two moments,
front and side). It needs a built engine and an imported model. The scene it uses only exists in the build output, and is
deleted afterwards. The capture camera cuts off everything nearer than 1 m. Needs Pillow.
"""
import argparse
import glob
import json
import math
import os
import subprocess
import tempfile
import uuid
from concurrent.futures import ThreadPoolExecutor

from PIL import Image, ImageDraw

ENGINE = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Engine"))


def refs(source, out, crop):
    files = sorted(glob.glob(os.path.join(source, "*.*"))) if os.path.isdir(source) else [source]
    files = [f for f in files if f.lower().endswith((".png", ".jpg", ".jpeg", ".webp", ".bmp"))]
    if not files:
        raise SystemExit("no pictures in " + source)
    tiles, pictures = [], [(file, Image.open(file).convert("RGB")) for file in files]
    columns = min(2, len(files))
    widest = crop[2] - crop[0] if crop else max(picture.width for _, picture in pictures)
    scale = max(1, min(8, 1600 // (widest * columns)))
    for file, picture in pictures:
        x0, y0, x1, y1 = crop or (0, 0) + picture.size
        tile = picture.crop((x0, y0, x1, y1)).resize(((x1 - x0) * scale, (y1 - y0) * scale), Image.LANCZOS)
        draw = ImageDraw.Draw(tile)
        step = 10 if (y1 - y0) <= 150 else 50
        for y in range(-(-y0 // step) * step, y1, step):
            draw.line([(0, (y - y0) * scale), (12, (y - y0) * scale)], fill="yellow")
            draw.text((14, (y - y0) * scale - 6), str(y), fill="yellow")
        for x in range(-(-x0 // step) * step, x1, step):
            draw.line([((x - x0) * scale, 0), ((x - x0) * scale, 12)], fill="yellow")
            draw.text(((x - x0) * scale + 2, 12), str(x), fill="yellow")
        tiles.append(tile)
        print(os.path.basename(file), picture.size, f"shown at {scale}x")
    paste(tiles, columns, out)


def paste(tiles, columns, out):
    w, h = max(t.width for t in tiles), max(t.height for t in tiles)
    sheet = Image.new("RGB", (w * columns, h * math.ceil(len(tiles) / columns)))
    for i, tile in enumerate(tiles):
        sheet.paste(tile, (i % columns * w, i // columns * h))
    sheet.save(out)
    print("wrote", os.path.abspath(out))


def component(kind, **data):
    return {"Type": kind, "InstanceId": str(uuid.uuid4()), "Data": {"Enabled": True, **data}}


def scene(name, key, spacing, walk):
    ground = component("material", MaterialType=0, Red=.35, Green=.36, Blue=.38, Roughness=.9, Metallic=0,
                       EmissiveStrength=0, CastShadows=True)
    entities = [{"Id": 1, "Name": "Ground", "ModelKey": "Cube", "Position": [0, 0, -.25], "Scale": [spacing * 6, spacing * 6, .25],
                 "Components": [ground], "IsEnabled": True}]
    for i, yaw in enumerate((0, -90, 180)):
        half = math.radians(yaw) / 2
        entities.append({
            "Id": 10 + i, "Name": f"Model {i}", "ModelKey": key, "Position": [i * spacing, 0, 0], "Scale": [1, 1, 1],
            "Rotation": [0, 0, math.sin(half), math.cos(half)], "IsEnabled": True,
            "Components": [component("animator", ClipSource="GameObjects/Player/Walking", ClipName="", Speed=1.0, Loop=True,
                                     InPlace=True)] if walk else []})
    sun = {"Id": 100, "Name": "Sun", "Direction": [.45, .6, -.6], "Position": [0, 0, 40], "Color": [255, 240, 225, 255],
           "Intensity": 90, "CastShadows": True, "ShadowSize": 20, "ShadowDepth": 90, "ShadowResolution": 2048, "ShadowFiltering": 1}
    return {"Version": 2, "Name": name, "Entities": entities, "PointLights": [], "DirectionalLights": [sun], "Decals": [],
            "EnvironmentSample": {"Position": [0, -2, 2], "SpecularStrength": 1, "DiffuseStrength": .6, "AutoUpdate": True},
            "Environment": {"DayNightCycle": False, "TimeOfDay": 14},
            "MainCamera": {"Position": [0, -6, 1.3], "Forward": [0, 1, 0], "FieldOfView": .9, "NearPlane": .1, "Components": []}}


def shots(key, out, walk, height, build):
    folder = os.path.join(ENGINE, "bin", build, "net10.0-windows")
    exe = os.path.join(folder, "Engine.exe")
    if not os.path.exists(exe):
        raise SystemExit("build the engine first: dotnet build Engine/Engine.csproj")
    if not os.path.isdir(os.path.join(folder, "Content", "GameObjects", "Models", key)):
        raise SystemExit(f"'{key}' is not imported into this build")
    name = "ModelLook_" + uuid.uuid4().hex[:8]
    path = os.path.join(folder, "Content", "Scenes", name + ".obsc")
    spacing, far, middle = height * 2.4, max(1.5, height * 1.45), height * .52
    views = [(i * spacing, -far, height * .6, i * spacing, 0, middle) for i in range(3)]
    views.append((-height * .5, -max(1.4, height * .95), height * .9, 0, 0, height * .78))
    jobs = [(view, None) for view in views]
    if walk:
        jobs = [(views[i], frames) for frames in (40, 58) for i in (0, 1)]

    with tempfile.TemporaryDirectory() as temp:
        def shoot(job):
            i, (view, frames) = job
            png = os.path.join(temp, f"{i}.png")
            command = [exe, "--scene", f"Scenes/{name}.obsc", "--shot", png, "--size", "800x900",
                       "--camera", ",".join(f"{v:.3f}" for v in view)]
            if frames:
                command += ["--play", "--frames", str(frames)]
            subprocess.run(command, cwd=folder, timeout=90, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            if not os.path.exists(png):
                raise SystemExit(r"no picture was made, see %LOCALAPPDATA%\Anvil\Logs\anvil-bridge.log")
            return Image.open(png).convert("RGB")

        try:
            with open(path, "w", encoding="utf-8") as f:
                json.dump(scene(name, key, spacing, walk), f)
            # The first one alone: two engines that both have to write a new model's .sdft can crash.
            work = list(enumerate(jobs))
            tiles = [shoot(work[0])]
            with ThreadPoolExecutor(2) as pool:
                tiles += pool.map(shoot, work[1:])
        finally:
            if os.path.exists(path):
                os.remove(path)
    paste(tiles, 2, out)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    one = commands.add_parser("refs")
    one.add_argument("source")
    one.add_argument("out")
    one.add_argument("--crop", type=lambda t: tuple(int(v) for v in t.split(",")))
    two = commands.add_parser("shots")
    two.add_argument("key")
    two.add_argument("out")
    two.add_argument("--walk", action="store_true")
    two.add_argument("--height", type=float, default=1.8)
    two.add_argument("--build", default="Debug")
    a = parser.parse_args()
    if a.command == "refs":
        refs(a.source, a.out, a.crop)
    else:
        shots(a.key, a.out, a.walk, a.height, a.build)
