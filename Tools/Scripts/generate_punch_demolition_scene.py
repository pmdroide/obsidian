"""Builds the PunchDemolition scene: the Part A punch game at street level with destructible buildings.

    python Tools/Scripts/generate_punch_demolition_scene.py

Writes Engine/Content/Scenes/PunchDemolition.obsc (the PunchEnemy and PunchSkeleton prefabs come from generate_punch_scene.py). Z is up.
A house to punch holes in, a three-storey building on four pillars with enemies on its roof (knock out a pillar and it comes
down, and they burst when they land), and a water tower on wooden legs. The Part A waves run with at most 5 enemies at once;
a building brought down scores 500. The player also has a
pistol and a shotgun (PunchGunScript, keys 1-3). The roof-fall check of the rooftop level is off here (RoofHeight 0).
"""
import json
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
import generate_punch_scene as g  # noqa: E402

g._next_id[0] = 1
BUILDING_POS = (8.0, 10.0, 0.0)          # lowest corner; 10 x 10 m, roof top at 8.4 m
HOUSE_POS = (-18.0, 4.0, 0.0)
TOWER_POS = (-4.0, -14.0, 0.0)           # beside the spawn area


def structure(name, file, pos, strength=1.0):
    data = {"Source": "StructureFile", "Structure": file, "Material": "Concrete", "VoxelSize": 0.2, "Anchor": "Bottom",
            "Collapse": True, "StrengthScale": strength, "ToughnessScale": 1.0, "DustAmount": 1.0, "Enabled": True}
    return g.entity(name, "Cube", pos, (0.1, 0.1, 0.1), components=[g.comp("destructible", data, name)])


def build():
    ents = [g.box("Street", (0, 0, -0.25), (32, 32, 0.25), (0.6, 0.6, 0.58), 0.9)]
    ents.append(structure("House", "house", HOUSE_POS))
    ents.append(structure("Pillar Building", "pillar_building", BUILDING_POS))
    ents.append(structure("Water Tower", "water_tower", TOWER_POS))

    # Street props and throwable crates.
    ents.append(g.box("Car 1", (-4, 18, 0.55), (2.2, 0.95, 0.55), (0.55, 0.15, 0.12), 0.35))
    ents.append(g.box("Car 2", (22, -6, 0.55), (0.95, 2.2, 0.55), (0.18, 0.3, 0.5), 0.35))
    for i, (x, y) in enumerate([(-3.0, -6.0), (3.0, -6.0), (0.0, -9.0), (-8.0, 2.0), (4.0, 4.0), (12.0, 3.0)]):
        ents.append(g.entity(f"Crate {i + 1}", "Cube", (x, y, 0.3), (0.3, 0.3, 0.3), components=[
            g.comp("physics", g.physics("Dynamic", 12.0), f"crate{i}"), g.comp("material", g.material((0.62, 0.46, 0.28), 0.8), f"crate{i}")]))

    # Enemy spawn pads at the edges of the lot (street level).
    for i, (x, y) in enumerate([(-26, -20), (26, -20), (-26, 22), (26, 22)]):
        ents.append(g.box(f"Enemy Spawn {i + 1}", (x, y, 0.01), (0.4, 0.4, 0.01), (0.9, 0.45, 0.15), 0.6, collide=False))

    # Enemies on the pillar building's roof (they count for wave 1; their NPC cannot reach the player up there).
    cx, cy = BUILDING_POS[0] + 5.0, BUILDING_POS[1] + 5.0
    for i, (dx, dy) in enumerate([(-2.0, -1.0), (2.0, 1.5), (0.0, 2.5)]):
        skeleton = i == 1
        ents.append(g.entity(f"Roof Enemy {i + 1}", "skeleton" if skeleton else "PlayerYBot", (cx + dx, cy + dy, 8.5),
                             components=(g.skeleton_components if skeleton else g.enemy_components)(f"roof{i}")))

    start = (0.0, -20.0, 1.0)
    ents.append(g.entity("Player", "Capsule", start, components=[
        g.comp("physics", g.physics("Dynamic", 80.0, True), "player"),
        g.comp("material", g.material((0.31, 0.64, 1.0), 0.45), "player"),
        g.comp("script-behaviour", {"ScriptId": "punch-player", "Enabled": True,
                                    "Fields": {"RoofHeight": 0.0, "BunnyHop": False}}, "player"),
        g.comp("script-behaviour", {"ScriptId": "punch-gun", "Enabled": True, "Fields": {}}, "player-gun"),
        g.comp("script-behaviour", {"ScriptId": "pause-menu", "Enabled": True, "Fields": {}}, "player-pause"),
    ]))
    ents.append(g.entity("Game Manager", "Cube", (0, 0, 6.0), (0.05, 0.05, 0.05), components=[
        g.comp("script-behaviour", {"ScriptId": "punch-game", "Enabled": True,
                                    "Fields": {"MaxAlive": 5, "CollapseScore": 500,
                                               "EnemyPrefab": "PunchEnemy, PunchSkeleton"}}, "manager"),
        g.comp("script-behaviour", {"ScriptId": "demolition-test", "Enabled": True, "Fields": {}}, "manager-blast"),
    ]))

    sun = {"Id": 100, "Name": "Sun", "Direction": [0.55, 0.35, -0.38], "Position": [0, 0, 40], "Color": [255, 214, 170, 255],
           "Intensity": 90, "CastShadows": True, "ShadowSize": 50, "ShadowDepth": 90, "ShadowResolution": 2048, "ShadowFiltering": 1}
    return {
        "Version": 2, "Name": "PunchDemolition", "Entities": ents, "PointLights": [], "DirectionalLights": [sun], "Decals": [],
        "EnvironmentSample": {"Position": [0, 0, 3], "SpecularStrength": 1, "DiffuseStrength": 0.4, "AutoUpdate": True},
        "Environment": {"DayNightCycle": False, "TimeOfDay": 16},
        "MainCamera": {"Position": [start[0], start[1], start[2] + 0.7], "Forward": [0, 1, 0], "FieldOfView": 1.134,
                       "NearPlane": 0.1, "Components": []},
    }


if __name__ == "__main__":
    scene = build()
    path = os.path.join(g.ROOT, "Scenes", "PunchDemolition.obsc")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(scene, f, indent=1)
    print("wrote", os.path.normpath(path), len(scene["Entities"]), "entities")
