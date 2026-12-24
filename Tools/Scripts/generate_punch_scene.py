"""Builds the PunchTest scene and the PunchEnemy prefab (the "Loose Limbs" rooftop brawl).

    python Tools/Scripts/generate_punch_scene.py

Writes Engine/Content/Scenes/PunchTest.obsc and Engine/Content/Prefabs/PunchEnemy.prefab and PunchSkeleton.prefab. Edit the layout below and
run it again. Z is up; a Cube's Scale is HALF its size (a Scale of 13 is 26 m wide).

Layout: a 26 x 26 m roof whose top is at Z = 12 over a 70 x 70 m street at Z = 0 (a 12 m fall lands at about 15 m/s,
over the 11 m/s burst limit). A 0.5 m parapet runs round the roof with a 5 m gap on every side, marked with yellow
paint. A 1.5 m plant platform with a ramp (its drop must NOT burst anyone), two air-conditioning units, a stairwell
hut with two warm lamps, four "Enemy Spawn" pads, and three warm-up dummies near the start.
"""
import json
import math
import os
import uuid

ROOT = os.path.join(os.path.dirname(__file__), "..", "..", "Engine", "Content")
ROOF_TOP = 12.0
HALF = 13.0            # roof half size
GAP = 2.5              # half of the 5 m gaps
PARAPET_H = 0.5
START = (0.0, -9.0, ROOF_TOP + 1.0)

_next_id = [1]


def guid(seed):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "punchtest/" + seed))


def new_id():
    i = _next_id[0]
    _next_id[0] += 1
    return i


def physics(body="Static", mass=1.0, freeze=False, size=None):
    d = {"BodyType": body, "Mass": mass, "Buoyancy": False, "BuoyancyStrength": 2.0, "WaterDrag": 3.0, "IsTrigger": False,
         "FreezeRotation": freeze, "Enabled": True}
    if size:
        d["ColliderSizeX"], d["ColliderSizeY"], d["ColliderSizeZ"] = size
    return d


def material(color, roughness=0.8, emissive=0.0, shadows=True):
    return {"MaterialType": 0, "Red": color[0], "Green": color[1], "Blue": color[2], "Roughness": roughness, "Metallic": 0.0,
            "EmissiveStrength": emissive, "CastShadows": shadows, "Enabled": True}


def comp(kind, data, seed):
    return {"Type": kind, "InstanceId": guid(seed + kind), "Data": data}


def entity(name, model, pos, scale=(1, 1, 1), rot=None, components=(), enabled=True):
    e = {"Id": new_id(), "Name": name, "ModelKey": model, "Position": list(pos), "Scale": list(scale),
         "Components": list(components), "IsEnabled": enabled}
    if rot:
        e["Rotation"] = list(rot)
    return e


def box(name, center, half, color, rough=0.85, emissive=0.0, rot=None, collide=True):
    comps = []
    if collide:
        comps.append(comp("physics", physics(), name))
    comps.append(comp("material", material(color, rough, emissive), name))
    return entity(name, "Cube", center, half, rot, comps)


def quat_y(angle_deg):
    a = math.radians(angle_deg) / 2
    return (0.0, math.sin(a), 0.0, math.cos(a))


def skeleton_components(seed):
    """The skeleton enemy (generate_skeleton_model.py): the same fighter in its own painted material, purple inside."""
    parts = [c for c in enemy_components(seed) if c["Type"] != "material"]
    for c in parts:
        if c["Type"] == "animator":
            c["Data"]["FrameRate"] = 8.0        # choppy, like its pixels
        if c["Type"] == "dismember":
            c["Data"].update({"InteriorColor": [52, 18, 122, 255], "Effect": "Dust", "EffectColor": [150, 110, 235, 255]})
    return parts


def enemy_components(seed, dummy=False):
    npc = {"WalkSpeed": 2.0, "RunSpeed": 4.0, "TurnSpeed": 360.0, "Acceleration": 20.0, "Radius": 0.0, "Idle": "Stand",
           "WanderRadius": 4.0, "WaitTime": 1.0, "PatrolPoints": "", "Target": "Player", "SightRange": 40.0, "FieldOfView": 360.0,
           "HearingRange": 40.0, "EyeHeight": 1.6, "ModelYaw": 180.0, "ReactionTime": 0.3, "MemoryTime": 30.0, "Reaction": "Chase",
           "AttackRange": 1.8, "AttackCooldown": 1.4, "AttackForce": 0.0, "FollowDistance": 2.5, "FleeDistance": 12.0,
           "SearchTime": 4.0, "ShowDebug": False, "Enabled": not dummy}
    script = {"ScriptId": "punch-enemy", "Enabled": True, "Fields": {"Dummy": True} if dummy else {}}
    return [
        comp("physics", physics("Dynamic", 80.0, True, (0.5, 0.4, 1.8)), seed),
        comp("material", material((0.78, 0.55, 0.48), 0.7), seed),
        comp("animator", {"ClipSource": "GameObjects/Player/Walking", "ClipName": "", "Speed": 0.25, "Loop": True, "InPlace": True,
                          "Enabled": True}, seed),
        comp("ragdoll", {"Mass": 70.0, "ActiveOnStart": False, "ImpactThreshold": 0.0, "JointFriction": 0.2, "Enabled": True}, seed),
        comp("npc", npc, seed),
        comp("dismember", {"PiecesPerPart": 4, "BreakForce": 4.0, "DebrisLifetime": 8.0, "FallBurstSpeed": 11.0, "ChainTime": 0.25,
                           "InteriorColor": [110, 10, 12, 255], "Effect": "Blood", "EffectColor": [120, 8, 10, 255],
                           "EffectAmount": 1.0, "Enabled": True}, seed),
        comp("script-behaviour", script, seed),
    ]


def build():
    ents = []
    pale = (0.78, 0.76, 0.72)

    # Street and building.
    ents.append(box("Street", (0, 0, -0.25), (35, 35, 0.25), (0.62, 0.62, 0.6), 0.9))
    ents.append(box("Building", (0, 0, ROOF_TOP / 2), (HALF, HALF, ROOF_TOP / 2), pale, 0.85))
    ents.append(box("Roof Surface", (0, 0, ROOF_TOP - 0.02), (HALF - 0.01, HALF - 0.01, 0.02), (0.84, 0.83, 0.8), 0.9, collide=False))

    # Parapet: every side has a 5 m gap in the middle.
    seg_len = (HALF - GAP) / 2           # half length of one segment
    seg_mid = GAP + seg_len
    t = 0.2                              # half thickness
    z = ROOF_TOP + PARAPET_H / 2
    for sign in (1, -1):
        for side in (1, -1):
            ents.append(box(f"Parapet N{'+' if sign > 0 else '-'}{'a' if side > 0 else 'b'}", (side * seg_mid, sign * (HALF - t), z),
                            (seg_len, t, PARAPET_H / 2), pale, 0.9))
            ents.append(box(f"Parapet E{'+' if sign > 0 else '-'}{'a' if side > 0 else 'b'}", (sign * (HALF - t), side * seg_mid, z),
                            (t, seg_len, PARAPET_H / 2), pale, 0.9))
    # Yellow paint on the floor at each gap.
    yellow = (0.95, 0.78, 0.1)
    ents.append(box("Gap Paint N", (0, HALF - 0.6, ROOF_TOP + 0.005), (GAP, 0.35, 0.005), yellow, 0.6, collide=False))
    ents.append(box("Gap Paint S", (0, -HALF + 0.6, ROOF_TOP + 0.005), (GAP, 0.35, 0.005), yellow, 0.6, collide=False))
    ents.append(box("Gap Paint E", (HALF - 0.6, 0, ROOF_TOP + 0.005), (0.35, GAP, 0.005), yellow, 0.6, collide=False))
    ents.append(box("Gap Paint W", (-HALF + 0.6, 0, ROOF_TOP + 0.005), (0.35, GAP, 0.005), yellow, 0.6, collide=False))

    # Low drop: a 1.5 m plant platform with a ramp (must NOT burst anyone).
    ents.append(box("Plant Platform", (-7.5, 3.0, ROOF_TOP + 0.75), (2.5, 2.0, 0.75), (0.7, 0.74, 0.66), 0.9))
    slope = math.degrees(math.atan2(1.5, 4.0))
    ramp_len = math.hypot(1.5, 4.0) / 2
    ents.append(box("Plant Platform Ramp", (-3.0, 3.0, ROOF_TOP + 0.75), (ramp_len, 2.0, 0.08), (0.7, 0.74, 0.66), 0.9,
                    rot=quat_y(slope)))
    for i, (x, y) in enumerate([(-9.0, 4.2), (-6.0, 1.8)]):
        ents.append(box(f"Planter {i + 1}", (x, y, ROOF_TOP + 1.5 + 0.35), (0.5, 0.5, 0.35), (0.3, 0.45, 0.25), 0.9))

    # Cover: two AC units and a stairwell hut (paths stay >= 1 m wide).
    ac = (0.72, 0.74, 0.77)
    ents.append(box("AC Unit 1", (7.0, 6.0, ROOF_TOP + 0.6), (1.2, 0.8, 0.6), ac, 0.5))
    ents.append(box("AC Unit 2", (-8.0, -3.0, ROOF_TOP + 0.6), (1.2, 0.8, 0.6), ac, 0.5))
    ents.append(box("Stairwell Hut", (8.5, -8.0, ROOF_TOP + 1.4), (2.5, 2.0, 1.4), (0.82, 0.8, 0.76), 0.9))
    ents.append(box("Hut Door", (8.5, -5.98, ROOF_TOP + 0.9), (0.55, 0.03, 0.9), (0.35, 0.25, 0.2), 0.7, collide=False))

    # Street props.
    ents.append(box("Car 1", (-16, -8, 0.55), (2.2, 0.95, 0.55), (0.55, 0.15, 0.12), 0.35))
    ents.append(box("Car 2", (17, 6, 0.55), (0.95, 2.2, 0.55), (0.18, 0.3, 0.5), 0.35))
    ents.append(box("Crate Stack", (0, 18, 0.6), (1.2, 1.2, 0.6), (0.55, 0.45, 0.3), 0.9))

    # Throwable crates (F picks one up, F again throws it; a direct hit knocks an enemy down).
    for i, (x, y) in enumerate([(-3.0, -7.0), (3.0, -7.0), (0.0, -11.0), (-6.0, 6.0), (6.0, 2.0), (0.0, 6.0)]):
        ents.append(entity(f"Crate {i + 1}", "Cube", (x, y, ROOF_TOP + 0.3), (0.3, 0.3, 0.3),
                           components=[comp("physics", physics("Dynamic", 12.0), f"crate{i}"), comp("material", material((0.62, 0.46, 0.28), 0.8), f"crate{i}")]))

    # Enemy spawn pads on the roof.
    for i, (x, y) in enumerate([(-9, 9), (9, 9), (-10, -6), (10, 1)]):
        ents.append(box(f"Enemy Spawn {i + 1}", (x, y, ROOF_TOP + 0.01), (0.4, 0.4, 0.01), (0.9, 0.45, 0.15), 0.6, collide=False))

    # Warm-up dummies (their NPC component is off): the tutorial and the fixed set-up for testing.
    for i, x in enumerate((-2.5, 0.0, 2.5)):
        ents.append(entity(f"Dummy {i + 1}", "PlayerYBot", (x, -1.5 + (i % 2), ROOF_TOP), components=enemy_components(f"dummy{i}", True)))

    # Player and the game manager.
    ents.append(entity("Player", "Capsule", START, components=[
        comp("physics", physics("Dynamic", 80.0, True), "player"),
        comp("material", material((0.31, 0.64, 1.0), 0.45), "player"),
        comp("script-behaviour", {"ScriptId": "punch-player", "Enabled": True, "Fields": {}}, "player"),
        comp("script-behaviour", {"ScriptId": "pause-menu", "Enabled": True, "Fields": {}}, "player-pause"),
    ]))
    ents.append(entity("Game Manager", "Cube", (0, 0, 6.0), (0.05, 0.05, 0.05), components=[
        comp("script-behaviour", {"ScriptId": "punch-game", "Enabled": True, "Fields": {}}, "manager"),
        comp("script-behaviour", {"ScriptId": "punch-intro", "Enabled": True, "Fields": {}}, "manager-intro"),
    ]))

    sun = {"Id": 100, "Name": "Sun", "Direction": [0.55, 0.35, -0.38], "Position": [0, 0, 40], "Color": [255, 196, 150, 255],
           "Intensity": 90, "CastShadows": True, "ShadowSize": 36, "ShadowDepth": 90, "ShadowResolution": 2048, "ShadowFiltering": 1}
    lamps = [
        {"Id": 200, "Name": "Hut Lamp 1", "Position": [6.3, -5.4, ROOF_TOP + 2.6], "Radius": 8, "Color": [255, 196, 130, 255],
         "Intensity": 9, "CastShadows": False},
        {"Id": 201, "Name": "Hut Lamp 2", "Position": [10.7, -5.4, ROOF_TOP + 2.6], "Radius": 8, "Color": [255, 196, 130, 255],
         "Intensity": 9, "CastShadows": False},
    ]
    scene = {
        "Version": 2, "Name": "PunchTest", "Entities": ents, "PointLights": lamps, "DirectionalLights": [sun], "Decals": [],
        "EnvironmentSample": {"Position": [0, 0, ROOF_TOP + 3], "SpecularStrength": 1, "DiffuseStrength": 0.4, "AutoUpdate": True},
        "Environment": {"DayNightCycle": False, "TimeOfDay": 18},
        "MainCamera": {"Position": [START[0], START[1], START[2] + 0.7], "Forward": [0, 1, 0], "FieldOfView": 1.134,
                       "NearPlane": 0.1, "Components": []},
    }
    return scene


def build_prefab(name="PunchEnemy", model="PlayerYBot", components=None):
    e = entity(name, model, (0, 0, 0), components=components or enemy_components("prefab"))
    e["Id"] = 1
    return {"Version": 1, "GameObject": e}


def main():
    scene = build()
    path = os.path.join(ROOT, "Scenes", "PunchTest.obsc")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(scene, f, indent=1)
    print("wrote", os.path.normpath(path), len(scene["Entities"]), "entities")
    prefabs = os.path.join(ROOT, "Prefabs")
    os.makedirs(prefabs, exist_ok=True)
    for prefab in (build_prefab(), build_prefab("PunchSkeleton", "skeleton", skeleton_components("skeleton-prefab"))):
        path = os.path.join(prefabs, prefab["GameObject"]["Name"] + ".prefab")
        with open(path, "w", encoding="utf-8") as f:
            json.dump(prefab, f, indent=1)
        print("wrote", os.path.normpath(path))


if __name__ == "__main__":
    main()
