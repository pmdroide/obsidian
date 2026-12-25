"""The hero of the Bone City (dg_hero): a stocky fighter with big gloves, 1.75 m, T-pose, facing -Y.

    python Tools/Scripts/generate_dungeon_hero.py base <out.omodel>            # parts only, no rig
    (open it in the Model Editor, apply the humanoid rig preset, copy the JSON to a file)
    python Tools/Scripts/generate_dungeon_hero.py clips <rigged.omodel> <out.omodel>   # adds Idle, Dash, Swing, Smash

The finished model's source is Content/GameObjects/Models/dg_hero/dg_hero.omodel. Walking comes from the Y Bot's clip.
"""
import json
import sys

PALETTE = ["#1B120C", "#5A2E12", "#A8541C", "#E08A2E", "#F6C66A", "#FFF1CF"]
LEFT = "mixamorig:Left"


def edge(colour="#1B120C", width=0.016):
    return {"id": "edge", "kind": "edges", "color": colour, "width": width}


def material(colour, *layers):
    return {"color": colour, "roughness": 0.93, "paint": list(layers) or [edge()]}


MATERIALS = {
    "skin": material("#F6C66A", edge("#A8541C")),
    "shirt": material("#E08A2E"),
    "pants": material("#5A2E12"),
    "boots": material("#1B120C", edge("#5A2E12")),
    "glove": material("#A8541C"),
    "hair": material("#5A2E12"),
    "belt": material("#FFF1CF", edge("#A8541C")),
}


def box(name, mat, at, size, bones, bevel=0.03, **extra):
    part = {"name": name, "shape": "box", "size": list(size), "position": list(at), "material": mat,
            "bevel": bevel, "bones": [f"mixamorig:{b}" for b in bones]}
    part.update(extra)
    return part


def capsule(name, mat, at, radius, height, bones, rotation=None, loops=8, **extra):
    part = {"name": name, "shape": "capsule", "radius": radius, "height": height, "position": list(at), "material": mat,
            "segments": 12, "rings": 8, "loops": loops, "bones": [f"mixamorig:{b}" for b in bones]}
    if rotation:
        part["rotation"] = rotation
    part.update(extra)
    return part


FACE = [{"id": "face", "kind": "pixels", "face": "front", "at": [0.5, 0.42], "colors": {"o": "#1B120C", "w": "#FFF1CF"},
         "rows": ["ooo....ooo", "owo....owo", "ooo....ooo", "..........", "..........", "...oooo..."]}]


def base():
    parts = [
        box("hips", "pants", (0, 0.01, 0.89), (0.40, 0.27, 0.18), ["Hips"], bevel=0.05),
        box("belt", "belt", (0, 0.01, 0.975), (0.43, 0.29, 0.06), ["Hips", "Spine"], bevel=0.015),
        box("buckle", "glove", (0, -0.14, 0.975), (0.10, 0.03, 0.08), ["Hips", "Spine"], bevel=0.008),
        box("chest", "shirt", (0, 0.01, 1.215), (0.52, 0.32, 0.45), ["Spine", "Spine1", "Spine2"], bevel=0.08, loops=6),
        box("neck", "skin", (0, 0.01, 1.455), (0.17, 0.16, 0.08), ["Spine2", "Neck", "Head"], bevel=0.02),
        box("head", "skin", (0, -0.005, 1.61), (0.31, 0.29, 0.26), ["Head"], bevel=0.06, paint=FACE),
        box("hair", "hair", (0, 0.015, 1.735), (0.33, 0.31, 0.06), ["Head"], bevel=0.02),
        box("hair_back", "hair", (0, 0.14, 1.63), (0.31, 0.05, 0.19), ["Head"], bevel=0.015),
        capsule("leg", "pants", (0.12, 0.01, 0.52), 0.092, 0.80, ["LeftUpLeg", "LeftLeg"], mirror=["x"]),
        box("boot", "boots", (0.12, -0.035, 0.085), (0.19, 0.30, 0.17), ["LeftFoot"], bevel=0.05, mirror=["x"]),
        capsule("arm", "skin", (0.47, 0.01, 1.34), 0.072, 0.56, ["LeftArm", "LeftForeArm"], rotation=[0, 90, 0],
                mirror=["x"]),
        box("shoulder", "shirt", (0.29, 0.01, 1.35), (0.14, 0.22, 0.20), ["Spine2", "LeftShoulder", "LeftArm"], bevel=0.06,
            mirror=["x"]),
        box("cuff", "belt", (0.705, 0.01, 1.34), (0.06, 0.19, 0.19), ["LeftForeArm"], bevel=0.015, mirror=["x"]),
        box("glove", "glove", (0.84, 0.0, 1.34), (0.22, 0.21, 0.21), ["LeftHand"], bevel=0.07, mirror=["x"]),
        box("thumb", "glove", (0.81, -0.12, 1.325), (0.09, 0.07, 0.08), ["LeftHand"], bevel=0.025, mirror=["x"]),
    ]
    return {"version": 1, "name": "dg_hero", "key": "dg_hero", "smoothAngle": 45,
            "texture": {"style": "pixel", "density": 64, "palette": PALETTE}, "materials": MATERIALS, "parts": parts}


def pose(**bones):
    return {"mixamorig:" + name: value for name, value in bones.items()}


# Degrees about X, then Y, then Z on the T-pose. +Y lowers the left arm and raises the right; -X swings a thigh forward;
# +Z turns the right arm towards the front.
DOWN = dict(LeftArm=[0, 68, 0], RightArm=[0, -68, 0], LeftForeArm=[0, 0, -18], RightForeArm=[0, 0, 18])
CLIPS = [
    {"name": "Idle", "duration": 1.6, "loop": True, "keys": [
        {"time": 0, "root": [0, 0, 0], "pose": pose(**DOWN, Spine=[0, 0, 0])},
        {"time": 0.8, "root": [0, 0, -0.02], "pose": pose(LeftArm=[0, 63, 0], RightArm=[0, -63, 0], Spine=[4, 0, 0])},
    ]},
    {"name": "Dash", "duration": 0.25, "loop": False, "keys": [
        {"time": 0, "pose": pose(**DOWN)},
        {"time": 0.08, "root": [0, 0, -0.12], "pose": pose(
            Spine=[35, 0, 0], Head=[-18, 0, 0], LeftArm=[0, 55, 55], RightArm=[0, -55, -55],
            LeftUpLeg=[-65, 0, 0], LeftLeg=[70, 0, 0], RightUpLeg=[35, 0, 0], RightLeg=[30, 0, 0])},
        {"time": 0.25, "root": [0, 0, 0], "pose": pose(**DOWN, Spine=[8, 0, 0], Head=[0, 0, 0], LeftUpLeg=[0, 0, 0],
                                                      LeftLeg=[0, 0, 0], RightUpLeg=[0, 0, 0], RightLeg=[0, 0, 0])},
    ]},
    {"name": "Swing", "duration": 0.4, "loop": False, "keys": [
        {"time": 0, "pose": pose(**DOWN)},
        {"time": 0.1, "pose": pose(Spine=[0, 0, -30], RightArm=[0, 5, -45], RightForeArm=[0, 0, 35])},
        {"time": 0.2, "pose": pose(Spine=[10, 0, 35], RightArm=[0, -5, 105], RightForeArm=[0, 0, 10])},
        {"time": 0.4, "pose": pose(**DOWN, Spine=[0, 0, 0])},
    ]},
    {"name": "Smash", "duration": 0.6, "loop": False, "keys": [
        {"time": 0, "pose": pose(**DOWN)},
        {"time": 0.22, "pose": pose(Spine=[-15, 0, 0], RightArm=[0, 75, 40], RightForeArm=[0, 0, 40],
                                    LeftArm=[0, 20, -40])},
        {"time": 0.33, "root": [0, 0, -0.1], "pose": pose(Spine=[30, 0, 0], RightArm=[0, -30, 90],
                                                          RightForeArm=[0, 0, 5], LeftArm=[0, 50, -20])},
        {"time": 0.6, "root": [0, 0, 0], "pose": pose(**DOWN, Spine=[0, 0, 0])},
    ]},
]


def main():
    mode = sys.argv[1]
    if mode == "base":
        # A model without a rig refuses "bones", so they are added back after the preset (clips mode).
        spec, out = base(), sys.argv[2]
        for part in spec["parts"]:
            del part["bones"]
    elif mode == "clips":
        with open(sys.argv[2], encoding="utf-8-sig") as f:
            spec = json.load(f)
        bones = {part["name"]: part["bones"] for part in base()["parts"]}
        for part in spec["parts"]:
            if part["name"] in bones:
                part["bones"] = bones[part["name"]]
        spec["clips"], out = CLIPS, sys.argv[3]
    else:
        raise SystemExit(__doc__)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(spec, f, indent=1)
    print("wrote", out)


if __name__ == "__main__":
    main()
