"""Builds the DemolitionTest scene: a flat lot with one of each destructible structure.

    python Tools/Scripts/generate_demolition_scene.py

Writes Engine/Content/Scenes/DemolitionTest.obsc. Z is up; a Cube's Scale is HALF its size. Each structure is an
object with a Destructible component whose origin is the structure's lowest corner (see Content/Structures/*.structure).
The punch player is the player (left mouse punches, hold for heavy); E blows up what you look at, hold Space to bunny hop (strafe in the air to gain speed) (DemolitionTestScript).
"""
import json
import os
import uuid

ROOT = os.path.join(os.path.dirname(__file__), "..", "..", "Engine", "Content")
_next_id = [1]


def guid(seed):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "demolitiontest/" + seed))


def new_id():
    i = _next_id[0]
    _next_id[0] += 1
    return i


def comp(kind, data, seed):
    return {"Type": kind, "InstanceId": guid(seed + kind), "Data": data}


def physics(body="Static", mass=1.0, freeze=False):
    return {"BodyType": body, "Mass": mass, "Buoyancy": False, "BuoyancyStrength": 2.0, "WaterDrag": 3.0, "IsTrigger": False,
            "FreezeRotation": freeze, "Enabled": True}


def material(color, roughness=0.85):
    return {"MaterialType": 0, "Red": color[0], "Green": color[1], "Blue": color[2], "Roughness": roughness, "Metallic": 0.0,
            "EmissiveStrength": 0.0, "CastShadows": True, "Enabled": True}


def entity(name, model, pos, scale, components):
    return {"Id": new_id(), "Name": name, "ModelKey": model, "Position": list(pos), "Scale": list(scale),
            "Components": list(components), "IsEnabled": True}


def structure(name, file, pos, strength=1.0):
    data = {"Source": "StructureFile", "Structure": file, "Material": "Concrete", "VoxelSize": 0.2, "Anchor": "Bottom",
            "Collapse": True, "StrengthScale": strength, "ToughnessScale": 1.0, "DustAmount": 1.0, "Enabled": True}
    # The model is hidden by the component; a tiny cube marks the origin corner in the editor.
    return entity(name, "Cube", pos, (0.1, 0.1, 0.1), [comp("destructible", data, name)])


def build():
    ents = [entity("Ground", "Cube", (0, 0, -0.25), (40, 40, 0.25),
                   [comp("physics", physics(), "ground"), comp("material", material((0.55, 0.57, 0.5), 0.95), "ground")])]
    # Row along y = 12, each with room around it. Positions are the structures' lowest corners.
    ents.append(structure("Brick Wall", "brick_wall", (-12, 6, 0)))
    ents.append(structure("Wooden Shed", "shed", (-4, 8, 0)))
    ents.append(structure("House", "house", (4, 10, 0)))
    ents.append(structure("Shelf", "shelf", (-14, -2, 0)))
    ents.append(structure("Table", "table", (-10, -2, 0)))
    ents.append(structure("Balcony Wall", "balcony", (-6, -4, 0)))
    ents.append(structure("Pillar Building", "pillar_building", (8, -16, 0)))
    ents.append(structure("Water Tower", "water_tower", (-6, -16, 0)))
    ents.append(entity("Player", "Capsule", (0, -6, 1.0), (1, 1, 1), [
        comp("physics", physics("Dynamic", 80.0, True), "player"),
        comp("material", material((0.31, 0.64, 1.0), 0.45), "player"),
        comp("script-behaviour", {"ScriptId": "punch-player", "Enabled": True, "Fields": {"RoofHeight": 0.0, "BunnyHop": True, "ThirdPerson": False, "AllowViewToggle": True}}, "player"),
        comp("script-behaviour", {"ScriptId": "pause-menu", "Enabled": True, "Fields": {}}, "player-pause"),
    ]))
    ents.append(entity("Game Manager", "Cube", (0, 0, 6.0), (0.05, 0.05, 0.05), [
        comp("script-behaviour", {"ScriptId": "demolition-test", "Enabled": True, "Fields": {}}, "manager"),
    ]))
    sun = {"Id": 100, "Name": "Sun", "Direction": [0.55, 0.35, -0.38], "Position": [0, 0, 40], "Color": [255, 214, 170, 255],
           "Intensity": 90, "CastShadows": True, "ShadowSize": 40, "ShadowDepth": 90, "ShadowResolution": 2048, "ShadowFiltering": 1}
    return {
        "Version": 2, "Name": "DemolitionTest", "Entities": ents, "PointLights": [], "DirectionalLights": [sun], "Decals": [],
        "EnvironmentSample": {"Position": [0, 0, 3], "SpecularStrength": 1, "DiffuseStrength": 0.4, "AutoUpdate": True},
        "Environment": {"DayNightCycle": False, "TimeOfDay": 16},
        "MainCamera": {"Position": [0, -6, 1.7], "Forward": [0, 1, 0], "FieldOfView": 1.134, "NearPlane": 0.1, "Components": []},
    }


def main():
    scene = build()
    path = os.path.join(ROOT, "Scenes", "DemolitionTest.obsc")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(scene, f, indent=1)
    print("wrote", os.path.normpath(path), len(scene["Entities"]), "entities")


if __name__ == "__main__":
    main()
