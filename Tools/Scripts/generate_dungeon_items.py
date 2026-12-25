"""The weapons and attachments of the Bone City (PunchDungeon), written as .omodel files.

    python Tools/Scripts/generate_dungeon_items.py <out folder>
    cd Engine/bin/Debug/net10.0-windows; ./Engine.exe --model <out folder>/*.omodel --preview sheet.png [--import]

Grip at 0,0,0, front towards +Y, Z up (as pistol.omodel). No metal anywhere: roughness is 0.9 or more. About 1.3 times
real size, because they are seen from 12 m. Attachments are modelled around their socket: muzzle parts grow towards +Y,
optics sit on +Z, magazines and under-barrel parts hang down, stocks grow towards -Y.

The gun sockets are written to Engine/Content/Scripts/DungeonSockets.cs, so the numbers exist once. The revolver is the
one gun made by hand in the Model Editor (Tool feedback), so only its sockets are listed here.
"""
import json
import os
import sys

CONTENT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Engine", "Content"))

# Dark to light.
BASE = ["#14161F", "#2B3042", "#4A5270", "#8C94AE", "#D9D2C5"]
MELEE = ["#1B120C", "#4A3524", "#8A6A48", "#CDBE9E", "#F4ECD8"]
ACCENT = {"Sidearm": "#E0C25A", "SMG": "#4FC7B8", "Rifle": "#7BC257", "Shotgun": "#C84A3A", "Precision": "#4F9BE0",
          "Heavy": "#E08030", "Explosive": "#CC4FC0", "Attachment": "#4FC7B8"}
ROUGH = 0.93


class Model:
    def __init__(self, key, palette, accent=None):
        self.key, self.parts = key, []
        self.palette = list(palette) + ([accent] if accent else [])
        names = ["dark", "mid", "body", "light", "bone"] + (["accent"] if accent else [])
        self.materials = {}
        for name, colour in zip(names, self.palette):
            edge = palette[0] if name != "dark" else palette[2]
            self.materials[name] = {"color": colour, "roughness": ROUGH,
                                    "paint": [{"id": "edge", "kind": "edges", "color": edge, "width": 0.016, "opacity": 1.0}]}

    def _add(self, part):
        part["name"] = f"{part['name']}{len(self.parts)}"
        self.parts.append(part)
        return self

    def box(self, mat, at, size, rot=None, bevel=0.006, mirror=False, name="box"):
        part = {"name": name, "shape": "box", "size": list(size), "position": list(at), "material": mat, "bevel": round(min(bevel, min(size) * 0.4), 4)}
        if rot:
            part["rotation"] = list(rot)
        if mirror:
            part["mirror"] = ["x"]
        return self._add(part)

    def tube(self, mat, at, radius, length, axis="y", top=None, segments=10, name="tube"):
        """A cylinder lying along y (the default), x or z. top: the radius at the far (+axis) end."""
        part = {"name": name, "shape": "cylinder", "radius": radius, "height": length, "position": list(at),
                "material": mat, "segments": segments}
        if top is not None:
            del part["radius"]
            part["radiusBottom"], part["radiusTop"] = radius, top
        if axis == "y":
            part["rotation"] = [-90, 0, 0]
        elif axis == "x":
            part["rotation"] = [0, 90, 0]
        return self._add(part)

    def grip(self, mat="mid", size=(0.06, 0.09, 0.18)):
        return self.box(mat, (0, -0.02, -0.035), size, rot=(-15, 0, 0), bevel=0.012, name="grip")

    def guard(self):
        return self.box("dark", (0, 0.055, -0.035), (0.02, 0.085, 0.018), name="guard")

    def spec(self):
        return {"version": 1, "name": self.key, "key": self.key, "pivot": "origin", "smoothAngle": 40,
                "texture": {"style": "pixel", "density": 64, "palette": self.palette},
                "materials": self.materials, "parts": self.parts}


def gun(key, cls):
    return Model("dg_" + key, BASE, ACCENT[cls])


def sockets(muzzle, optic, magazine, under, stock):
    return {"muzzle": muzzle, "optic": optic, "magazine": magazine, "under": under, "stock": stock}


# ---------------------------------------------------------------------------------------------------------------------
#  Guns. Every one has its own outline.

def pistol():
    m = gun("pistol", "Sidearm").grip().guard()
    m.box("body", (0, 0.07, 0.085), (0.08, 0.30, 0.09), bevel=0.015)          # slide
    m.box("accent", (0, 0.07, 0.035), (0.085, 0.26, 0.025))
    m.tube("dark", (0, 0.235, 0.085), 0.022, 0.05)
    m.box("light", (0, -0.04, 0.14), (0.04, 0.035, 0.025))
    m.box("light", (0, 0.19, 0.14), (0.02, 0.025, 0.025))
    return m, sockets((0, 0.255, 0.085), (0, 0.05, 0.135), (0, -0.04, -0.11), (0, 0.15, 0.02), (0, -0.09, 0.07))


def revolver_sockets():
    return sockets((0, 0.40, 0.09), (0, 0.04, 0.145), (0, 0.07, -0.01), (0, 0.22, 0.02), (0, -0.09, 0.05))


def smg():
    m = gun("smg", "SMG").grip().guard()
    m.box("body", (0, 0.07, 0.07), (0.10, 0.34, 0.12), bevel=0.02)
    m.box("accent", (0, 0.07, 0.14), (0.07, 0.30, 0.022))
    m.box("dark", (0, 0.13, -0.12), (0.05, 0.07, 0.30), name="mag")           # long straight magazine
    m.box("mid", (0, 0.13, -0.005), (0.07, 0.10, 0.04))
    m.tube("mid", (0, 0.28, 0.07), 0.038, 0.08)
    m.tube("dark", (0, 0.34, 0.07), 0.022, 0.06)
    m.box("mid", (0, -0.14, 0.09), (0.03, 0.10, 0.03))
    m.box("mid", (0, -0.19, 0.045), (0.05, 0.025, 0.13))
    return m, sockets((0, 0.37, 0.07), (0, 0.04, 0.155), (0, 0.13, -0.10), (0, 0.23, 0.01), (0, -0.20, 0.07))


def rifle():
    m = gun("rifle", "Rifle").grip().guard()
    m.box("body", (0, 0.06, 0.075), (0.09, 0.40, 0.11), bevel=0.015)
    m.box("accent", (0, 0.38, 0.07), (0.10, 0.26, 0.09), bevel=0.02)          # handguard
    m.tube("dark", (0, 0.60, 0.085), 0.024, 0.22)
    m.box("light", (0, 0.66, 0.13), (0.022, 0.03, 0.07))                      # front sight
    m.box("mid", (0, 0.16, -0.05), (0.055, 0.09, 0.16), rot=(12, 0, 0))       # curved magazine
    m.box("mid", (0, 0.20, -0.16), (0.055, 0.09, 0.12), rot=(30, 0, 0))
    m.box("mid", (0, -0.23, 0.07), (0.075, 0.22, 0.08))                       # stock
    m.box("body", (0, -0.34, 0.035), (0.08, 0.05, 0.19), bevel=0.015)
    return m, sockets((0, 0.71, 0.085), (0, 0.08, 0.14), (0, 0.16, -0.07), (0, 0.40, 0.02), (0, -0.36, 0.05))


def burst():
    m = gun("burst", "Rifle").grip().guard()
    m.box("body", (0, 0.02, 0.075), (0.10, 0.46, 0.13), bevel=0.012)
    m.box("body", (0, 0.38, 0.075), (0.11, 0.30, 0.11), bevel=0.012)
    m.box("accent", (0, 0.02, 0.21), (0.035, 0.30, 0.035))                    # carry handle
    m.box("accent", (0, -0.11, 0.165), (0.035, 0.04, 0.06))
    m.box("accent", (0, 0.15, 0.165), (0.035, 0.04, 0.06))
    m.tube("dark", (0, 0.60, 0.08), 0.03, 0.16)
    m.box("dark", (0, 0.13, -0.08), (0.06, 0.11, 0.17), name="mag")
    m.box("mid", (0, -0.31, 0.04), (0.085, 0.20, 0.17), bevel=0.02)           # solid stock
    return m, sockets((0, 0.68, 0.08), (0, 0.04, 0.235), (0, 0.13, -0.08), (0, 0.38, 0.01), (0, -0.41, 0.06))


def shotgun():
    m = gun("shotgun", "Shotgun").grip().guard()
    m.box("body", (0, 0.03, 0.07), (0.11, 0.30, 0.12), bevel=0.025)
    m.tube("mid", (0, 0.47, 0.11), 0.038, 0.60)
    m.tube("dark", (0, 0.42, 0.035), 0.034, 0.50)
    m.tube("accent", (0, 0.40, 0.035), 0.055, 0.22, segments=8)               # pump
    m.box("accent", (0, -0.18, 0.04), (0.08, 0.20, 0.10), rot=(-8, 0, 0))
    m.box("accent", (0, -0.31, 0.0), (0.085, 0.10, 0.16), bevel=0.02)
    return m, sockets((0, 0.78, 0.11), (0, 0.05, 0.14), (0, 0.10, -0.02), (0, 0.55, -0.01), (0, -0.36, 0.01))


def autoshotgun():
    m = gun("autoshotgun", "Shotgun").grip().guard()
    m.box("body", (0, 0.07, 0.085), (0.14, 0.42, 0.16), bevel=0.035)
    m.box("accent", (0, 0.07, 0.19), (0.05, 0.36, 0.045))
    m.tube("mid", (0, 0.36, 0.10), 0.075, 0.20, segments=8)                   # fat shroud
    m.tube("dark", (0, 0.49, 0.10), 0.045, 0.07)
    m.tube("accent", (0, 0.14, -0.08), 0.13, 0.11, axis="x", segments=12)     # drum
    m.tube("dark", (0, 0.14, -0.08), 0.05, 0.13, axis="x")
    m.box("mid", (0, -0.21, 0.07), (0.09, 0.16, 0.13), bevel=0.02)
    return m, sockets((0, 0.53, 0.10), (0, 0.05, 0.215), (0, 0.14, -0.08), (0, 0.34, 0.02), (0, -0.29, 0.07))


def sniper():
    m = gun("sniper", "Precision").grip().guard()
    m.box("body", (0, 0.05, 0.07), (0.085, 0.42, 0.095), bevel=0.012)
    m.box("accent", (0, 0.32, 0.045), (0.09, 0.22, 0.06))
    m.tube("mid", (0, 0.72, 0.085), 0.024, 0.90)                              # very long barrel
    m.tube("dark", (0, 1.19, 0.085), 0.045, 0.07, segments=8)
    m.box("dark", (0.07, 0.40, -0.06), (0.02, 0.025, 0.22), rot=(0, -28, 0), mirror=True)   # bipod
    m.box("mid", (0, 0.06, -0.01), (0.06, 0.10, 0.08), name="mag")
    m.tube("light", (0.07, -0.04, 0.09), 0.018, 0.07, axis="x")                   # bolt
    m.box("accent", (0, -0.27, 0.06), (0.08, 0.28, 0.08))
    m.box("accent", (0, -0.30, 0.125), (0.06, 0.16, 0.045))                   # cheek rest
    m.box("body", (0, -0.43, 0.03), (0.085, 0.05, 0.20), bevel=0.015)
    return m, sockets((0, 1.22, 0.085), (0, 0.06, 0.13), (0, 0.06, -0.01), (0, 0.42, 0.01), (0, -0.45, 0.05))


def lmg():
    m = gun("lmg", "Heavy").grip("mid", (0.07, 0.10, 0.19)).guard()
    m.box("body", (0, 0.04, 0.09), (0.13, 0.46, 0.15), bevel=0.02)
    m.box("accent", (0, 0.04, 0.185), (0.09, 0.26, 0.045))                    # feed cover
    m.box("accent", (0, 0.11, -0.09), (0.17, 0.20, 0.19), bevel=0.015, name="mag")     # box magazine
    m.box("light", (0, 0.11, 0.01), (0.08, 0.10, 0.02))
    m.tube("mid", (0, 0.47, 0.10), 0.05, 0.40, segments=8)
    m.tube("dark", (0, 0.76, 0.10), 0.028, 0.20)
    m.box("dark", (0.09, 0.66, -0.045), (0.025, 0.03, 0.30), rot=(0, -28, 0), mirror=True)
    m.box("body", (0, -0.28, 0.07), (0.09, 0.18, 0.11))
    m.box("mid", (0, -0.39, 0.03), (0.10, 0.06, 0.21), bevel=0.02)
    return m, sockets((0, 0.87, 0.10), (0, 0.04, 0.21), (0, 0.11, -0.12), (0, 0.50, 0.03), (0, -0.42, 0.06))


def minigun():
    m = gun("minigun", "Heavy")
    m.grip("mid", (0.07, 0.10, 0.19))
    m.box("body", (0, -0.02, 0.09), (0.22, 0.34, 0.22), bevel=0.05)
    m.tube("accent", (0, 0.19, 0.09), 0.13, 0.08, segments=12)
    for i, (x, z) in enumerate([(0, 0.085), (0.074, 0.043), (0.074, -0.043), (0, -0.085), (-0.074, -0.043), (-0.074, 0.043)]):
        m.tube("mid", (x, 0.56, 0.09 + z), 0.028, 0.68, segments=8, name=f"barrel{i}x")
    m.tube("accent", (0, 0.62, 0.09), 0.125, 0.04, segments=12)
    m.tube("dark", (0, 0.89, 0.09), 0.125, 0.045, segments=12)
    m.box("dark", (0, 0.0, 0.25), (0.04, 0.22, 0.04))                         # top handle
    m.box("dark", (0, -0.09, 0.215), (0.04, 0.035, 0.07))
    m.box("dark", (0, 0.09, 0.215), (0.04, 0.035, 0.07))
    m.box("accent", (0, -0.02, -0.07), (0.18, 0.20, 0.12), bevel=0.02, name="mag")
    return m, sockets((0, 0.92, 0.09), (0, -0.02, 0.29), (0, -0.02, -0.13), (0, 0.30, -0.07), (0, -0.20, 0.09))


def grenadelauncher():
    m = gun("grenadelauncher", "Explosive").grip().guard()
    m.box("body", (0, 0.0, 0.08), (0.11, 0.24, 0.13), bevel=0.02)
    m.tube("accent", (0, 0.20, 0.07), 0.12, 0.19, segments=12)                # revolving drum
    for i, (x, z) in enumerate([(0, 0.065), (0.056, 0.032), (0.056, -0.032), (0, -0.065), (-0.056, -0.032), (-0.056, 0.032)]):
        m.tube("dark", (x, 0.30, 0.07 + z), 0.026, 0.02, segments=8, name=f"hole{i}x")
    m.tube("mid", (0, 0.46, 0.11), 0.07, 0.32, segments=10)                   # wide short barrel
    m.tube("dark", (0, 0.63, 0.11), 0.085, 0.045, segments=10)
    m.box("mid", (0, -0.20, 0.05), (0.07, 0.18, 0.09), rot=(-10, 0, 0))
    m.box("body", (0, -0.31, 0.01), (0.08, 0.05, 0.17), bevel=0.015)
    return m, sockets((0, 0.66, 0.11), (0, 0.0, 0.155), (0, 0.20, -0.06), (0, 0.46, 0.02), (0, -0.33, 0.04))


def rocketlauncher():
    m = gun("rocketlauncher", "Explosive").grip("mid", (0.07, 0.10, 0.20))
    m.tube("body", (0, 0.10, 0.15), 0.12, 1.05, segments=12)                  # big tube over the shoulder
    m.tube("dark", (0, 0.66, 0.15), 0.12, 0.09, top=0.175, segments=12)
    m.tube("dark", (0, -0.47, 0.15), 0.19, 0.11, top=0.12, segments=12)
    m.tube("accent", (0, 0.42, 0.15), 0.135, 0.07, segments=12)
    m.tube("accent", (0, -0.22, 0.15), 0.135, 0.07, segments=12)
    m.tube("accent", (0, 0.73, 0.15), 0.085, 0.14, top=0.01, segments=10)     # the rocket peeking out
    m.box("mid", (0, 0.24, -0.02), (0.05, 0.06, 0.15), rot=(-12, 0, 0))       # front grip
    m.box("light", (0.13, 0.06, 0.21), (0.035, 0.16, 0.07))
    return m, sockets((0, 0.76, 0.15), (0, 0.06, 0.27), (0, 0.10, 0.02), (0, 0.33, 0.02), (0, -0.53, 0.15))


GUNS = [pistol, smg, rifle, burst, shotgun, autoshotgun, sniper, lmg, minigun, grenadelauncher, rocketlauncher]


# ---------------------------------------------------------------------------------------------------------------------
#  Melee: the grip at the origin, the business end towards +Y.

def melee(key):
    return Model("dg_" + key, MELEE)


def knife():
    m = melee("knife")
    m.tube("mid", (0, 0.0, 0), 0.028, 0.17, segments=8)
    m.box("body", (0, 0.095, 0), (0.035, 0.03, 0.13))
    m.box("light", (0, 0.24, 0.008), (0.02, 0.27, 0.09), bevel=0.004)
    m.box("bone", (0, 0.41, 0.008), (0.018, 0.09, 0.055), bevel=0.004)
    return m


def sword():
    m = melee("sword")
    m.tube("mid", (0, -0.01, 0), 0.03, 0.22, segments=8)
    m.box("body", (0, -0.14, 0), (0.07, 0.06, 0.07), bevel=0.02)
    m.box("body", (0, 0.12, 0), (0.06, 0.05, 0.30))                           # crossguard
    m.box("light", (0, 0.55, 0), (0.028, 0.82, 0.11), bevel=0.006)
    m.box("bone", (0, 0.55, 0), (0.034, 0.80, 0.025))
    m.box("light", (0, 0.98, 0), (0.026, 0.078, 0.078), rot=(45, 0, 0), bevel=0.004)
    return m


def axe():
    m = melee("axe")
    m.tube("mid", (0, 0.33, 0), 0.032, 0.90, segments=8)
    m.box("body", (0, 0.66, 0.09), (0.07, 0.17, 0.13), bevel=0.01)
    m.box("light", (0, 0.66, 0.21), (0.05, 0.27, 0.13), bevel=0.01)
    m.box("bone", (0, 0.66, 0.29), (0.03, 0.36, 0.05), bevel=0.008)           # the edge
    m.box("body", (0, 0.66, -0.06), (0.06, 0.11, 0.08))
    m.box("body", (0, -0.13, 0), (0.075, 0.05, 0.075), bevel=0.015)
    return m


def spear():
    m = melee("spear")
    m.tube("mid", (0, 0.45, 0), 0.028, 1.60, segments=8)
    m.box("body", (0, 1.27, 0), (0.09, 0.07, 0.09), bevel=0.02)
    m.box("light", (0, 1.42, 0), (0.03, 0.17, 0.17), rot=(45, 0, 0), bevel=0.01)
    m.box("bone", (0, 1.57, 0), (0.02, 0.14, 0.07))
    m.box("body", (0, 1.17, 0), (0.05, 0.05, 0.19))
    return m


def hammer():
    m = melee("hammer")
    m.tube("mid", (0, 0.36, 0), 0.036, 0.98, segments=8)
    m.box("body", (0, 0.86, 0), (0.24, 0.24, 0.42), bevel=0.035)
    m.box("light", (0, 0.86, 0.23), (0.20, 0.20, 0.05), bevel=0.01)
    m.box("light", (0, 0.86, -0.23), (0.20, 0.20, 0.05), bevel=0.01)
    m.box("bone", (0, 0.86, 0), (0.26, 0.05, 0.44), bevel=0.008)
    m.box("body", (0, -0.14, 0), (0.09, 0.06, 0.09), bevel=0.02)
    return m


def scythe():
    m = melee("scythe")
    m.tube("mid", (0, 0.40, 0), 0.028, 1.35, segments=8)
    m.box("mid", (0.07, 0.12, 0), (0.12, 0.04, 0.04))                         # side handle
    m.box("body", (0, 1.06, 0.03), (0.09, 0.11, 0.11), bevel=0.02)
    # The blade curves down and back, in two segments and a tip.
    m.box("light", (0, 1.07, 0.24), (0.025, 0.14, 0.36), rot=(8, 0, 0), bevel=0.004)
    m.box("light", (0, 0.93, 0.44), (0.022, 0.36, 0.11), rot=(-28, 0, 0), bevel=0.004)
    m.box("bone", (0, 0.68, 0.50), (0.018, 0.22, 0.06), rot=(-6, 0, 0), bevel=0.004)
    return m


MELEES = [knife, sword, axe, spear, hammer, scythe]


# ---------------------------------------------------------------------------------------------------------------------
#  Attachments, each around its socket.

def part(key):
    return Model("dg_" + key, BASE, ACCENT["Attachment"])


def compensator():
    m = part("compensator")
    m.box("mid", (0, 0.055, 0), (0.085, 0.11, 0.085), bevel=0.012)
    m.box("accent", (0, 0.04, 0.045), (0.05, 0.02, 0.012))
    m.box("accent", (0, 0.08, 0.045), (0.05, 0.02, 0.012))
    return m


def choke():
    m = part("choke")
    m.tube("accent", (0, 0.045, 0), 0.042, 0.09, top=0.062, segments=10)
    m.tube("dark", (0, 0.095, 0), 0.064, 0.02, segments=10)
    return m


def longbarrel():
    m = part("longbarrel")
    m.tube("mid", (0, 0.13, 0), 0.028, 0.26)
    m.tube("accent", (0, 0.03, 0), 0.042, 0.06)
    m.tube("dark", (0, 0.255, 0), 0.038, 0.04)
    return m


def reddot():
    m = part("reddot")
    m.box("mid", (0, 0, 0.012), (0.06, 0.10, 0.025))
    m.box("body", (0.032, 0.02, 0.055), (0.012, 0.03, 0.07), mirror=True)
    m.box("body", (0, 0.02, 0.095), (0.076, 0.03, 0.014))
    m.box("accent", (0, 0.02, 0.055), (0.02, 0.012, 0.02))
    return m


def scope():
    m = part("scope")
    m.box("dark", (0, -0.06, 0.02), (0.035, 0.04, 0.04))
    m.box("dark", (0, 0.07, 0.02), (0.035, 0.04, 0.04))
    m.tube("body", (0, 0.0, 0.075), 0.038, 0.30, segments=10)
    m.tube("body", (0, 0.17, 0.075), 0.056, 0.08, segments=10)
    m.tube("body", (0, -0.16, 0.075), 0.048, 0.06, segments=10)
    m.tube("accent", (0, 0.213, 0.075), 0.045, 0.012, segments=10)
    return m


def skullsight():
    m = part("skullsight")
    m.box("mid", (0, 0, 0.012), (0.05, 0.08, 0.025))
    m.box("bone", (0, 0.0, 0.085), (0.11, 0.05, 0.09), bevel=0.028)
    m.box("bone", (0, 0.0, 0.038), (0.065, 0.045, 0.035))
    m.box("dark", (0.025, -0.027, 0.085), (0.028, 0.012, 0.028), mirror=True)
    return m


def extended():
    m = part("extended")
    m.box("mid", (0, 0, -0.09), (0.06, 0.085, 0.24), rot=(8, 0, 0))
    m.box("accent", (0, 0.015, -0.21), (0.07, 0.095, 0.035), rot=(8, 0, 0))
    return m


def quickmag():
    m = part("quickmag")
    m.box("mid", (0.035, 0, -0.07), (0.055, 0.08, 0.17), mirror=True)          # two magazines taped together
    m.box("accent", (0, 0, -0.06), (0.15, 0.09, 0.045))
    return m


def drum():
    m = part("drum")
    m.tube("mid", (0, 0, -0.12), 0.125, 0.10, axis="x", segments=14)
    m.tube("accent", (0, 0, -0.12), 0.055, 0.12, axis="x", segments=10)
    m.box("body", (0, 0, -0.01), (0.055, 0.08, 0.04))
    return m


def foregrip():
    m = part("foregrip")
    m.box("mid", (0, 0, -0.015), (0.06, 0.09, 0.03))
    m.tube("accent", (0, 0, -0.095), 0.032, 0.14, axis="z", segments=8)
    m.tube("dark", (0, 0, -0.17), 0.04, 0.025, axis="z", segments=8)
    return m


def bayonet():
    m = part("bayonet")
    m.box("mid", (0, 0.03, -0.03), (0.045, 0.07, 0.05))
    m.box("bone", (0, 0.20, -0.055), (0.015, 0.30, 0.055), bevel=0.003)
    m.box("light", (0, 0.37, -0.055), (0.014, 0.06, 0.03), bevel=0.003)
    return m


def grenadetube():
    m = part("grenadetube")
    m.box("dark", (0, 0, -0.02), (0.04, 0.10, 0.04))
    m.tube("mid", (0, 0.04, -0.08), 0.052, 0.24, segments=10)
    m.tube("accent", (0, 0.165, -0.08), 0.06, 0.035, segments=10)
    return m


def lightstock():
    m = part("lightstock")
    m.box("accent", (0, -0.10, 0.025), (0.025, 0.20, 0.025))
    m.box("accent", (0, -0.10, -0.06), (0.025, 0.21, 0.025), rot=(-8, 0, 0))
    m.box("mid", (0, -0.205, -0.02), (0.05, 0.028, 0.14))
    return m


def heavystock():
    m = part("heavystock")
    m.box("body", (0, -0.09, 0.0), (0.095, 0.18, 0.12), bevel=0.02)
    m.box("mid", (0, -0.20, -0.02), (0.11, 0.07, 0.21), bevel=0.025)
    m.box("accent", (0, -0.09, 0.065), (0.06, 0.14, 0.018))
    return m


def springstock():
    m = part("springstock")
    m.tube("dark", (0, -0.11, 0.0), 0.02, 0.22)
    for i in range(4):
        m.tube("accent", (0, -0.045 - i * 0.042, 0.0), 0.047, 0.02, segments=10, name=f"coil{i}x")
    m.box("mid", (0, -0.23, -0.015), (0.065, 0.04, 0.16), bevel=0.012)
    return m


ATTACHMENTS = [compensator, choke, longbarrel, reddot, scope, skullsight, extended, quickmag, drum, foregrip, bayonet,
               grenadetube, lightstock, heavystock, springstock]


# ---------------------------------------------------------------------------------------------------------------------

def write_sockets(all_sockets):
    def v(p):
        return "new(" + ", ".join(f"{c:g}f" for c in p) + ")"

    lines = ["// Generated by Tools/Scripts/generate_dungeon_items.py. Change the numbers there, not here.",
             "using Microsoft.Xna.Framework;", "", "namespace Engine.Scripting;", "",
             "/// <summary>Where the attachments of each gun sit, in metres from the grip (front +Y, up +Z).</summary>",
             "public static class DungeonSockets", "{",
             "    public readonly record struct Gun(Vector3 Muzzle, Vector3 Optic, Vector3 Magazine, Vector3 Under, Vector3 Stock);", "",
             "    public static readonly IReadOnlyDictionary<string, Gun> All = new Dictionary<string, Gun>", "    {"]
    for key, s in all_sockets.items():
        lines.append(f'        ["{key}"] = new({v(s["muzzle"])}, {v(s["optic"])}, {v(s["magazine"])}, {v(s["under"])}, {v(s["stock"])}),')
    lines += ["    };", "}", ""]
    with open(os.path.join(CONTENT, "Scripts", "DungeonSockets.cs"), "w", encoding="utf-8", newline="\r\n") as f:
        f.write("\n".join(lines))


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    models, all_sockets = [], {}
    for make in GUNS:
        model, where = make()
        models.append(model)
        all_sockets[model.key[3:]] = where
    all_sockets["revolver"] = revolver_sockets()
    models += [make() for make in MELEES + ATTACHMENTS]
    for model in models:
        with open(os.path.join(out, model.key + ".omodel"), "w", encoding="utf-8", newline="\n") as f:
            json.dump(model.spec(), f, indent=1)
    write_sockets(all_sockets)
    print("wrote", len(models), "models to", os.path.abspath(out))


if __name__ == "__main__":
    main()
