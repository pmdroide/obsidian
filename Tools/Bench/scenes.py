"""Stress scenes for bench.py: one load type per scenario, `n` of it, a camera that sees all of it and one sun.

    python Tools/Bench/scenes.py <scenario> <n>

writes Tools/Bench/out/scenes/<scenario>_<n>.obsc (git-ignored, opens in Anvil). Same n, same file: the random seed
is fixed. Z is up; a Cube's Scale is HALF its size. Component data that is long (particles) is read from the sample
scene it belongs to.
"""
import json
import math
import os
import random
import sys
import uuid

HERE = os.path.dirname(os.path.abspath(__file__))
CONTENT = os.path.join(HERE, "..", "..", "Engine", "Content")
OUT = os.path.join(HERE, "out", "scenes")
SEED = 1234
FOV = 0.8  # vertical, radians

STATIC_MATERIAL = {"DiffuseColor": [0.42, 0.41, 0.4], "Roughness": 0.6}


class Scene:
    def __init__(self, name):
        self.name = name
        self.entities = []
        self.lights = []
        self.random = random.Random(SEED)

    def component(self, kind, data):
        return {"Type": kind, "InstanceId": str(uuid.UUID(int=self.random.getrandbits(128), version=4)), "Data": data}

    def add(self, name, model, position, scale=(1, 1, 1), components=(), **extra):
        entity = {"Id": len(self.entities) + 1, "Name": name, "ModelKey": model, "Position": [round(v, 4) for v in position],
                  "Scale": list(scale), "Components": list(components), "IsEnabled": True}
        entity.update(extra)
        self.entities.append(entity)
        return entity

    def physics(self, body="Static", mass=1.0, freeze=False):
        return self.component("physics", {"BodyType": body, "Mass": mass, "Buoyancy": False, "BuoyancyStrength": 2.0,
                                          "WaterDrag": 3.0, "IsTrigger": False, "FreezeRotation": freeze, "Enabled": True})

    def material(self, color, roughness=0.8):
        return self.component("material", {"MaterialType": 0, "Red": color[0], "Green": color[1], "Blue": color[2],
                                           "Roughness": roughness, "Metallic": 0.0, "EmissiveStrength": 0.0,
                                           "CastShadows": True, "Enabled": True})

    def ground(self, half, physics=False):
        self.add("Ground", "Cube", (0, 0, -0.5), (half, half, 0.5), [self.physics()] if physics else [],
                 Material={"DiffuseColor": [0.18, 0.19, 0.2], "Roughness": 0.95})

    def light(self, position, radius, color, shadows):
        self.lights.append({"Id": 100000 + len(self.lights), "Name": f"Light {len(self.lights)}",
                            "Position": [round(v, 4) for v in position], "Radius": radius, "Color": color + [255],
                            "Intensity": 6, "CastShadows": shadows, "ShadowResolution": 256, "IsVolumetric": False})

    def save(self, path, half, camera=None):
        """`half` is the half-size of the loaded square around the origin."""
        if camera is None:
            # Looking down at 40 degrees from far enough that the whole square is in the frame.
            distance = max(8.0, half / math.tan(FOV / 2) * 1.15)
            pitch = math.radians(40)
            camera = ((0, -distance * math.cos(pitch), distance * math.sin(pitch)), (0, math.cos(pitch), -math.sin(pitch)))
        position, forward = camera
        size = max(20.0, half * 2.5)
        sun = {"Id": 200000, "Name": "Sun", "Direction": [0.55, 0.35, -0.7], "Position": [0, 0, size], "Color": [255, 244, 225, 255],
               "Intensity": 90, "CastShadows": True, "ShadowSize": size, "ShadowDepth": size * 2, "ShadowResolution": 2048,
               "ShadowFiltering": 1}
        data = {"Version": 2, "Name": self.name, "Entities": self.entities, "PointLights": self.lights,
                "DirectionalLights": [sun], "Decals": [],
                "EnvironmentSample": {"Position": [0, 0, 5], "SpecularStrength": 1, "DiffuseStrength": 0.3, "AutoUpdate": True},
                "Environment": {"DayNightCycle": False, "TimeOfDay": 15},
                "MainCamera": {"Position": [round(v, 3) for v in position], "Forward": [round(v, 4) for v in forward],
                               "FieldOfView": FOV, "NearPlane": 0.1, "Components": []}}
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            json.dump(data, f, separators=(",", ":"))


def grid(n, spacing):
    """n positions in a centred square grid, and its half-size."""
    side = math.ceil(math.sqrt(n))
    offset = (side - 1) * spacing / 2
    return [((i % side) * spacing - offset, (i // side) * spacing - offset) for i in range(n)], side * spacing / 2


def cubes(scene, n, spacing=1.0, size=0.4, z=0.4, components=lambda i: [], material=True):
    points, half = grid(n, spacing)
    for i, (x, y) in enumerate(points):
        extra = {"Material": STATIC_MATERIAL} if material else {}
        scene.add(f"Cube {i}", "Cube", (x, y, z), (size, size, size), components(i), **extra)
    return half


def static_same(scene, n):
    half = cubes(scene, n)
    scene.ground(half + 2)
    return half, None, {"objects": n + 1}


def static_unique(scene, n):
    def own_material(i):
        color = [round(scene.random.uniform(0.1, 0.9), 3) for _ in range(3)]
        return [scene.material(color, round(scene.random.uniform(0.2, 0.9), 3))]
    half = cubes(scene, n, components=own_material, material=False)
    scene.ground(half + 2)
    return half, None, {"MaterialComponent": n}


def offscreen(scene, n):
    # The camera stands at the origin looking +Y; every cube is behind it.
    points, half = grid(n, 1.0)
    for i, (x, y) in enumerate(points):
        scene.add(f"Cube {i}", "Cube", (x, y - half - 6, 0.4), (0.4, 0.4, 0.4), Material=STATIC_MATERIAL)
    scene.add("Marker", "Cube", (0, 12, 1), (1, 1, 1), Material=STATIC_MATERIAL)
    scene.ground(max(30.0, half * 2 + 8))
    return half + 8, ((0, 0, 3), (0, 0.98, -0.2)), {"objects": n + 2}


def moving(scene, n):
    half = cubes(scene, n, spacing=1.4,
                 components=lambda i: [scene.component("script-behaviour", {"ScriptId": "spin-example", "Enabled": True})])
    scene.ground(half + 2)
    return half, None, {"ScriptBehaviourComponent": n}


def lights(scene, n):
    scene.ground(20)
    points, _ = grid(100, 4.0)
    for i, (x, y) in enumerate(points):
        scene.add(f"Post {i}", "Cube", (x, y, 1), (0.25, 0.25, 1), Material=STATIC_MATERIAL)
    spots, _ = grid(n, 40.0 / math.ceil(math.sqrt(n)))
    for x, y in spots:
        color = [scene.random.randint(80, 255) for _ in range(3)]
        scene.light((x, y, 2.5), 4, color, shadows=False)
    return 20, None, {"pointLights": n}


def lights_shadow(scene, n):
    scene.ground(20)
    points, _ = grid(200, 2.6)
    for i, (x, y) in enumerate(points):
        scene.add(f"Cube {i}", "Cube", (x, y, 0.5), (0.4, 0.4, 0.5), Material=STATIC_MATERIAL)
    spots, _ = grid(n, 36.0 / math.ceil(math.sqrt(n)))
    for x, y in spots:
        scene.light((x, y, 3), 7, [255, 220, 180], shadows=True)
    return 20, None, {"pointLights": n}


def physics_pile(scene, n):
    side = max(6, math.ceil(n ** (1 / 3) * 1.5))  # boxes per side of a layer
    pit = side * 0.6 / 2 + 0.3
    layers = math.ceil(n / (side * side))
    height = max(1.5, layers * 0.5 + 0.5)  # low enough to see into the pit
    scene.ground(pit + 4, physics=True)
    for name, x, y, sx, sy in (("West", -pit - 0.25, 0, 0.25, pit), ("East", pit + 0.25, 0, 0.25, pit),
                               ("South", 0, -pit - 0.25, pit, 0.25), ("North", 0, pit + 0.25, pit, 0.25)):
        scene.add(f"Wall {name}", "Cube", (x, y, height / 2), (sx, sy, height / 2), [scene.physics()], Material=STATIC_MATERIAL)
    offset = (side - 1) * 0.6 / 2
    for i in range(n):
        layer, cell = divmod(i, side * side)
        x = (cell % side) * 0.6 - offset + scene.random.uniform(-0.05, 0.05)
        y = (cell // side) * 0.6 - offset + scene.random.uniform(-0.05, 0.05)
        scene.add(f"Box {i}", "Cube", (x, y, 1.0 + layer * 0.6), (0.25, 0.25, 0.25), [scene.physics("Dynamic", 1.0)],
                  Material=STATIC_MATERIAL)
    return pit + 1 + min(height, 20) / 3, None, {"PhysicsComponent": n + 5}


def ragdolls(scene, n):
    points, half = grid(n, 1.8)
    for i, (x, y) in enumerate(points):
        ragdoll = scene.component("ragdoll", {"Mass": 70.0, "ActiveOnStart": True, "ImpactThreshold": 0.0,
                                              "JointFriction": 0.2, "Enabled": True})
        scene.add(f"Ragdoll {i}", "PlayerYBot", (x, y, 0.3 + scene.random.uniform(0, 0.6)), components=[ragdoll])
    scene.ground(half + 3, physics=True)
    return half + 1, None, {"RagdollComponent": n}


def animated(scene, n):
    points, half = grid(n, 1.4)
    for i, (x, y) in enumerate(points):
        animator = scene.component("animator", {"ClipSource": "GameObjects/Player/Walking", "ClipName": "",
                                                "Speed": round(scene.random.uniform(0.8, 1.2), 3), "Loop": True,
                                                "InPlace": True, "Enabled": True})
        scene.add(f"Walker {i}", "PlayerYBot", (x, y, 0), components=[animator])
    scene.ground(half + 3)
    return half + 1, None, {"AnimatorComponent": n}


def npcs(scene, n):
    scene.ground(32, physics=True)
    for i, (x, y) in enumerate(((-20, -20), (20, -20), (20, 20), (-20, 20))):
        scene.add(f"Post {i + 1}", "Cube", (x, y, 0.02), (0.35, 0.35, 0.02), [scene.material([0.95, 0.75, 0.2], 0.5)])
    for i, (x, y) in enumerate(((-10, 0), (10, 0), (0, -10), (0, 10))):
        scene.add(f"Block {i}", "Cube", (x, y, 1), (2.5, 2.5, 1), [scene.physics()], Material=STATIC_MATERIAL)
    spots, _ = grid(n, min(3.0, 56.0 / math.ceil(math.sqrt(n))))
    posts = ["Post 1", "Post 2", "Post 3", "Post 4"]
    for i, (x, y) in enumerate(spots):
        order = posts[i % 4:] + posts[:i % 4]
        npc = scene.component("npc", {"WalkSpeed": 2.5, "RunSpeed": 5.0, "TurnSpeed": 360.0, "Acceleration": 20.0,
                                      "Idle": "Patrol", "WaitTime": 0.5, "PatrolPoints": ", ".join(order), "Target": "",
                                      "SightRange": 14.0, "FieldOfView": 100.0, "HearingRange": 2.5, "EyeHeight": 0.7,
                                      "Enabled": True})
        scene.add(f"Npc {i}", "Capsule", (x + 0.5, y + 0.5, 1), components=[
            scene.physics("Dynamic", 70.0, freeze=True), scene.material([0.55, 0.13, 0.11], 0.5), npc])
    return 30, None, {"NpcComponent": n}


def particles(scene, n):
    with open(os.path.join(CONTENT, "Scenes", "ParticleTest.obsc"), encoding="utf-8-sig") as f:
        samples = {e["Name"]: c["Data"] for e in json.load(f)["Entities"] for c in e.get("Components", [])
                   if c["Type"] == "particles"}
    kinds = [samples["Campfire"], samples["Campfire Smoke"]]
    points, half = grid(n, 2.5)
    for i, (x, y) in enumerate(points):
        scene.add(f"Fire {i}", "IsoSphere", (x, y, 0.2), (0.15, 0.15, 0.15), [scene.component("particles", kinds[i % 2])])
    scene.ground(half + 3)
    return half + 2, None, {"ParticleSystemComponent": n}


def breakables(scene, n):
    # Dropped from 11 m: they land 1.5 s after Play starts, which with 30 warm-up frames is frame 60 of measuring.
    points, half = grid(n, 1.2)
    for i, (x, y) in enumerate(points):
        breakable = scene.component("breakable", {"Pieces": 12, "ImpactSpeed": 3.0, "ImpactMomentum": 2.0, "BreakForce": 2.0,
                                                  "DebrisLifetime": 12.0, "Density": 1500.0, "Effect": "Dust",
                                                  "EffectAmount": 1.0, "Enabled": True})
        scene.add(f"Vase {i}", "Vase", (x, y, 11.3), (0.85, 0.85, 0.85),
                  [scene.physics("Dynamic", 1.6), scene.material([0.59, 0.25, 0.15], 0.55), breakable])
    scene.ground(half + 4, physics=True)
    return half + 2, None, {"BreakableComponent": n}


# name: (builder, first n of the search, warm-up frames, measured frames, fails on the slowest frame too)
SCENARIOS = {
    "static_same": (static_same, 500, 300, 600, False),
    "static_unique": (static_unique, 500, 300, 600, False),
    "offscreen": (offscreen, 1000, 300, 600, False),
    "moving": (moving, 500, 300, 600, False),
    "lights": (lights, 64, 300, 600, False),
    "lights_shadow": (lights_shadow, 8, 300, 600, False),
    "physics_pile": (physics_pile, 250, 30, 600, False),
    "ragdolls": (ragdolls, 8, 30, 600, False),
    "animated": (animated, 16, 300, 600, False),
    "npcs": (npcs, 16, 300, 600, False),
    "particles": (particles, 8, 300, 600, False),
    "breakables": (breakables, 8, 30, 600, True),
}


def generate(scenario, n):
    """Writes the scene and returns (path, counts the benchmark's JSON must show)."""
    scene = Scene(f"{scenario}_{n}")
    half, camera, expected = SCENARIOS[scenario][0](scene, n)
    path = os.path.join(OUT, f"{scenario}_{n}.obsc")
    scene.save(path, half, camera)
    return path, expected


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in SCENARIOS:
        sys.exit("usage: scenes.py <" + "|".join(SCENARIOS) + "> <n>")
    print(generate(sys.argv[1], int(sys.argv[2]))[0])
