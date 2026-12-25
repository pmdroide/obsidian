"""The "skeleton" enemy of PunchDemolition, recreated from Docs/Research/ModelRecreation and written as an .omodel.

    python Tools/Scripts/generate_skeleton_model.py out.omodel
    cd Engine/bin/Debug/net10.0-windows; ./Engine.exe --model <out.omodel> --preview sheet.png [--import]

T-pose, facing -Y. The numbers are measured from the pictures (4.5 mm per picture pixel). The sculpting and painting is
in omodel_sculpt.py; this file is only this character. Without an argument it overwrites the imported model's source,
and with it anything changed there in the Model Editor. How to make another one: Docs/Agent/Character_From_Reference.md.
"""
import os
import sys

import numpy as np

import omodel_sculpt
from omodel_sculpt import CONTENT, Part, V, box, cone, ellipsoid, polygon, smax, smin, turn

DENSITY = 64                       # texture pixels per metre
# Dark to light; the pictures below use the index. BASE is the ordinary surface.
PALETTE = ["#12042E", "#220A55", "#33117F", "#4619AB", "#5722CF", "#6A2EEA", "#8449F7", "#A677FF", "#D6C2FF"]
BASE = 5

# ---------------------------------------------------------------------------------------------------------------------
#  Shapes

EYE_SIDE = [(-0.108, 1.612), (0.045, 1.655), (0.026, 1.572), (-0.092, 1.497)]     # (y, z)
EYE_FRONT = (0.078, 1.507, 1.618)                                                # half width, bottom, top


def face_front(z):
    """Where the front of the face is (y) at a height: it slopes back to the chin."""
    return -0.186 + (1.62 - z) * 0.22


def skull(p):
    q = p.copy()
    q[:, 0] = np.abs(q[:, 0])
    x, y, z = q.T
    d = ellipsoid(q - V(0, -0.004, 1.652), (0.151, 0.166, 0.149))
    d = smin(d, cone(q, V(0, 0.035, 1.58), V(0, 0.043, 1.42), 0.105, 0.072), 0.05)
    # The face: a block that narrows to the chin.
    taper = np.interp(z, [1.40, 1.50, 1.62], [0.072, 0.093, 0.112])
    g = np.stack([x * 0.1 / taper, y - face_front(z) - 0.085, z - 1.515], axis=1)
    d = smin(d, box(g, (0.1, 0.085, 0.115), 0.035), 0.035)
    d = smin(d, box(q - V(0, -0.078, 1.418), (0.077, 0.066, 0.045), 0.026), 0.022)
    # Flat eye panels sunk into the front and the temples.
    w, low, high = EYE_FRONT
    front = np.maximum(np.maximum(x - w, np.maximum(low - z, z - high)), y - face_front(z) - 0.011)
    d = smax(d, -front, 0.006)
    side = np.maximum(polygon(y, z, EYE_SIDE) - 0.006, 0.1175 + (z - 1.57) * 0.12 - x)
    d = smax(d, -side, 0.014)
    return d


def neck(p):
    return smin(cone(p, V(0, 0.035, 1.345), V(0, 0.042, 1.46), 0.066, 0.068),
                box(p - V(0, 0.035, 1.37), (0.13, 0.05, 0.028), 0.026), 0.04)


# Height, half height, half width, half depth, y of the middle.
RIBS = [(1.352, 0.035, 0.176, 0.080, 0.018), (1.288, 0.027, 0.197, 0.083, 0.016), (1.233, 0.027, 0.206, 0.085, 0.015),
        (1.178, 0.027, 0.212, 0.085, 0.015), (1.122, 0.028, 0.212, 0.083, 0.016),
        (1.060, 0.037, 0.200, 0.072, 0.030), (0.995, 0.036, 0.143, 0.060, 0.040)]


def ribcage(p):
    q = p.copy()
    q[:, 0] = np.abs(q[:, 0])
    x, y, z = q.T
    d = box(q - V(0, 0.017, 1.235), (0.178, 0.062, 0.135), 0.03)
    d = np.minimum(d, box(q - V(0, 0.035, 1.05), (0.12, 0.045, 0.09), 0.03))
    for i, (h, hh, w, depth, middle) in enumerate(RIBS):
        droop = 0 if i == 0 else 0.07 * x        # ribs hang a little towards the sides
        round_ = 0.02 if i == 0 else hh * 0.92
        d = smin(d, box(np.stack([x, y - middle, z + droop - h - 0.006 * (i > 0)], axis=1), (w, depth, hh), round_), 0.006)
    # Below the breastbone the ribs part around the spine.
    gap = np.maximum(np.maximum(x - 0.05, y - 0.03), z - 1.085)
    d = smax(d, -gap, 0.012)
    d = smin(d, box(q - V(0, -0.074, 1.232), (0.037, 0.026, 0.145), 0.014), 0.005)
    d = smin(d, box(q - V(0, 0.104, 1.195), (0.034, 0.024, 0.185), 0.014), 0.005)
    return d


def spine(p):
    d = box(p - V(0, 0.030, 1.035), (0.046, 0.044, 0.030), 0.014)
    d = smin(d, box(p - V(0, 0.027, 0.975), (0.051, 0.046, 0.030), 0.014), 0.008)
    d = smin(d, box(p - V(0, 0.022, 0.912), (0.056, 0.047, 0.032), 0.016), 0.008)
    return smin(d, cone(p, V(0, 0.015, 0.89), V(0, 0.01, 0.855), 0.044, 0.028), 0.02)


def pelvis(p):
    q = p.copy()
    q[:, 0] = np.abs(q[:, 0])
    d = ellipsoid(turn(q, V(0.082, -0.002, 0.846), 1, -20), (0.092, 0.063, 0.053))
    d = smin(d, cone(q, V(0.105, 0.012, 0.865), V(0.140, 0.03, 0.925), 0.046, 0.034), 0.03)
    # The hip bone's tip: a wedge that opens upwards.
    d = smin(d, box(turn(q, V(0.147, 0.03, 0.938), 1, 32), (0.043, 0.046, 0.019), 0.012), 0.022)
    return d


LEG = 0.115


def leg(p):
    d = cone(p, V(LEG, 0.0, 0.865), V(LEG, -0.004, 0.55), 0.037, 0.036)
    shin = cone(p, V(LEG, 0.0, 0.45), V(LEG, 0.012, 0.11), 0.042, 0.036)
    shin = smin(shin, ellipsoid(p - V(LEG + 0.022, 0.026, 0.335), (0.034, 0.042, 0.135)), 0.02)
    d = smin(d, shin, 0.02)
    return smin(d, ellipsoid(p - V(LEG, -0.018, 0.502), (0.054, 0.058, 0.056)), 0.028)


def foot(p):
    x, y, z = p[:, 0] - LEG, p[:, 1], p[:, 2]
    side = polygon(y, z, [(0.088, -0.02), (0.090, 0.045), (0.060, 0.100), (0.040, 0.135), (-0.028, 0.135), (-0.050, 0.108),
                          (-0.118, 0.082), (-0.122, 0.066), (-0.262, 0.026), (-0.275, -0.02)])
    width = np.interp(y, [-0.27, -0.16, -0.06, 0.02, 0.09], [0.034, 0.058, 0.060, 0.050, 0.040])
    width = width * np.interp(z, [0.03, 0.13], [1, 0.72])
    d = smax(side, (np.abs(x) - width) * 0.95, 0.03)
    return smax(d, -z, 0.008)


SHOULDER, ELBOW, WRIST, TIP, ARM_Z, ARM_Y = 0.235, 0.465, 0.695, 0.925, 1.335, 0.015


def arm(p):
    d = cone(p, V(0.225, ARM_Y, ARM_Z), V(ELBOW, ARM_Y, ARM_Z), 0.044, 0.041)
    d = smin(d, cone(p, V(ELBOW, ARM_Y, ARM_Z), V(WRIST + 0.01, ARM_Y, ARM_Z), 0.043, 0.034), 0.01)
    # A cuff on the shoulder, with a lip where the arm comes out.
    d = smin(d, box(turn(p, V(0.247, ARM_Y, ARM_Z + 0.002), 1, 6), (0.052, 0.053, 0.053), 0.022), 0.008)
    return d


def hand(p):
    x, y, z = p[:, 0], p[:, 1] - ARM_Y, p[:, 2] - ARM_Z
    top = polygon(x, y, [(0.672, -0.036), (0.725, -0.060), (0.815, -0.062), (0.912, -0.036), (0.927, 0.004), (0.900, 0.040),
                         (0.815, 0.058), (0.725, 0.055), (0.672, 0.036)])
    thick = np.interp(x, [0.67, 0.73, 0.825, 0.83, 0.93], [0.036, 0.034, 0.029, 0.025, 0.014])
    d = smax(top, np.abs(z) - thick, 0.022)
    return smin(d, cone(p, V(0.725, ARM_Y - 0.040, ARM_Z), V(0.810, ARM_Y - 0.112, ARM_Z - 0.006), 0.026, 0.019), 0.014)


# ---------------------------------------------------------------------------------------------------------------------
#  Drawn details: the palette index of a pixel, or None for the shaded surface. a and b are metres right and up.


def band(value, center, half=0.5 / DENSITY):
    return abs(value - center) <= half


def skull_detail(face, a, b, c, r):
    px = 1.0 / DENSITY
    if face == "front":
        w, low, high = EYE_FRONT
        x = abs(a)
        if low - px < b < high + px and x < w + px:
            # The nose arch: dark outline, light middle.
            if x < 2 * px and b < low + 2.6 * px:
                return 7 if x < px and b > low - px * 0.4 else 1
            if x < px and b < low + 3.6 * px:
                return 1
            if x > w - px * 0.35 or b < low + px * 0.35 or b > high - px * 0.35:
                return 1
            return 7 if b > low + (high - low) * 0.45 else 6
        mouth = 1.420 + x * x * 3
        if x < 0.085 and abs(b - mouth) < px:
            return (8 if b > mouth else 7) if c % 2 else 1
    if face in ("left", "right"):
        y = a if face == "right" else -a
        d = polygon(np.array([y]), np.array([b]), EYE_SIDE)[0]
        if d < px * 0.45:
            if d > -px * 0.55:
                return 1
            return 7 if b > 1.575 else 6
        mouth = 1.437 + (y + 0.135) * 0.42
        if -0.17 < y < -0.035 and abs(b - mouth) < px:
            return (8 if b > mouth else 7) if c % 2 else 1
    return None


def foot_detail(face, a, b, c, r):
    # The line where the toes start.
    if face == "top" and band(b, -0.118):
        return 1
    if face == "top" and b < -0.13 and band((a - LEG + 0.045) % 0.03, 0.015, 0.006) and b < -0.2:
        return 2
    return None


def hand_detail(face, a, b, c, r):
    x = a if face in ("top", "front") else -a
    if face in ("top", "bottom") and band(x, 0.828) and b > ARM_Y - 0.07:
        return 1
    if face in ("top", "bottom") and x > 0.836 and band(abs(b - ARM_Y), 0.018, 0.0075):
        return 2
    return None


# ---------------------------------------------------------------------------------------------------------------------
#  Parts and bones


def limb(*names):
    return ["mixamorig:" + n for n in names]


PARTS = [
    Part("skull", skull, limb("Head"),
         (-0.18, -0.21, 1.34), (0.18, 0.20, 1.83), (0.0150, 0.0150, 0.0150), detail=skull_detail),
    Part("neck", neck, limb("Spine2", "Neck", "Head"),
         (-0.17, -0.08, 1.24), (0.17, 0.15, 1.56), (0.021, 0.021, 0.019)),
    Part("ribcage", ribcage, limb("Spine1", "Spine2"),
         (-0.27, -0.13, 0.91), (0.27, 0.16, 1.43), (0.0245, 0.0150, 0.0113)),
    Part("spine", spine, limb("Hips", "Spine", "Spine1"),
         (-0.10, -0.06, 0.79), (0.10, 0.12, 1.10), (0.017, 0.017, 0.0115)),
    Part("pelvis", pelvis, limb("Hips"),
         (-0.24, -0.10, 0.75), (0.24, 0.12, 1.01), (0.0150, 0.0165, 0.0135)),
    Part("leg", leg, limb("LeftUpLeg", "LeftLeg", "LeftFoot"),
         (0.02, -0.12, 0.04), (0.22, 0.12, 0.94), (0.0165, 0.0165, 0.024), mirror=True),
    Part("foot", foot, limb("LeftFoot"),
         (0.02, -0.31, -0.04), (0.21, 0.13, 0.18), (0.0165, 0.018, 0.0135), mirror=True, detail=foot_detail),
    Part("arm", arm, limb("LeftArm", "LeftForeArm"),
         (0.15, -0.08, 1.24), (0.78, 0.11, 1.43), (0.0215, 0.0165, 0.0165), mirror=True),
    Part("hand", hand, limb("LeftHand"),
         (0.62, -0.17, 1.27), (0.97, 0.11, 1.40), (0.0145, 0.0145, 0.0115), mirror=True, detail=hand_detail),
]

# name, parent, joint, end (last bones only)
MIDDLE = [("Hips", None, (0, 0.02, 0.90), None), ("Spine", "Hips", (0, 0.025, 0.975), None),
          ("Spine1", "Spine", (0, 0.025, 1.055), None), ("Spine2", "Spine1", (0, 0.025, 1.20), None),
          ("Neck", "Spine2", (0, 0.035, 1.375), None), ("Head", "Neck", (0, 0.035, 1.435), (0, 0, 1.80))]
LEFT = [("LeftShoulder", "Spine2", (0.06, ARM_Y, ARM_Z), None), ("LeftArm", "LeftShoulder", (SHOULDER, ARM_Y, ARM_Z), None),
        ("LeftForeArm", "LeftArm", (ELBOW, ARM_Y, ARM_Z), None), ("LeftHand", "LeftForeArm", (WRIST, ARM_Y, ARM_Z), (TIP, ARM_Y, ARM_Z)),
        ("LeftUpLeg", "Hips", (LEG, 0, 0.86), None), ("LeftLeg", "LeftUpLeg", (LEG, -0.005, 0.50), None),
        ("LeftFoot", "LeftLeg", (LEG, 0.012, 0.10), (LEG, -0.265, 0.02))]

if __name__ == "__main__":
    target = sys.argv[1] if len(sys.argv) > 1 else os.path.join(CONTENT, "GameObjects", "Models", "skeleton", "skeleton.omodel")
    omodel_sculpt.write(target, "skeleton", PARTS, omodel_sculpt.humanoid(MIDDLE, LEFT), PALETTE, BASE, DENSITY, roughness=0.95)
