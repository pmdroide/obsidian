"""Builds the Bone City scene and its enemy prefabs (PunchDungeon).

    python Tools/Scripts/generate_punch_dungeon_scene.py
    python Tools/Scripts/generate_punch_dungeon_scene.py --bot <room> <out.obsc> [--trial keys] [--show gun]

Writes Engine/Content/Scenes/PunchDungeon.obsc and Engine/Content/Prefabs/Dungeon*.prefab. The city itself is the map
Content/Maps/BoneCity.omap, made in the Map Editor and not touched here. --bot writes a test variant with
DungeonBotScript; the room "yard" is a bare test floor that needs no map.
"""
import json
import math
import os
import sys

import generate_punch_scene as punch
from generate_punch_scene import ROOT, box, comp, entity, material, physics, skeleton_components

# name: (scale, armour, toughness factor, run speed, damage, extra NPC data, extra script fields)
ENEMIES = {
    "DungeonSkeleton": (1.0, 0, 1.0, 4.0, 10, {}, {}),
    "DungeonRunner": (0.85, 0, 0.6, 5.6, 6, {}, {}),
    "DungeonArcher": (1.0, 0, 0.8, 3.0, 9, {"AttackRange": 11.0, "AttackCooldown": 2.2}, {"ProjectileSpeed": 13.0}),
    "DungeonBrute": (1.35, 25, 2.0, 2.6, 22, {"AttackRange": 2.1}, {}),
    "DungeonBoss": (1.8, 260, 5.0, 3.0, 28, {"AttackRange": 2.6, "AttackCooldown": 2.0}, {}),
}
def enemy(kind, seed, awake=True):
    scale, armour, tough, run, damage, npc, fields = ENEMIES[kind]
    parts = skeleton_components(seed)
    for part in parts:
        data = part["Data"]
        if part["Type"] == "npc":
            data.update({"WalkSpeed": run * 0.55, "RunSpeed": run, "SightRange": 30.0, "FieldOfView": 360.0,
                         "HearingRange": 30.0, "Enabled": awake})
            data.update(npc)
        if part["Type"] == "script-behaviour":
            data["Fields"] = {"Damage": float(damage), "Armor": float(armour), "HeadToughness": 4.0 * tough,
                              "ArmToughness": 8.0 * tough, "LegToughness": 10.0 * tough, "TorsoToughness": 14.0 * tough,
                              **fields}
        if part["Type"] == "dismember":
            data["DebrisLifetime"] = 5.0
    if kind == "DungeonBoss":
        for part in parts:
            if part["Type"] == "script-behaviour":
                # It ends by losing its head: nothing else knocks it out.
                part["Data"]["Fields"].update({"Unstaggerable": True, "TorsoToughness": 100000.0, "LegToughness": 100000.0})
        parts.append(script("dungeon-boss", seed))
    return parts


def prefab(kind):
    scale = ENEMIES[kind][0]
    e = entity(kind, "skeleton", (0, 0, 0), (scale, scale, scale), components=enemy(kind, kind))
    e["Id"] = 1
    return {"Version": 1, "GameObject": e}


def script(script_id, seed, fields=None):
    return comp("script-behaviour", {"ScriptId": script_id, "Enabled": True, "Fields": fields or {}}, seed + script_id)


def character_controller(seed):
    """Contacts cannot throw the body into the air."""
    return comp("character-controller", {"Enabled": True, "MaxContactRise": 1.0, "GroundProbe": 0.15}, seed)


def player(start):
    return entity("Player", "Capsule", start, components=[
        comp("physics", physics("Dynamic", 80.0, True), "player"),
        character_controller("player"),
        script("dungeon-player", "player"),
        script("dungeon-weapon", "player"),
        script("pause-menu", "player"),
    ])


def manager(extra=()):
    return entity("Game Manager", "Cube", (0, 0, -30.0), (0.05, 0.05, 0.05),
                  components=[script("dungeon-effects", "manager"), *extra])


def marker(name, pos):
    return entity(name, "Cube", pos, (0.05, 0.05, 0.05), components=[], enabled=False)


def scene(name, entities, start, lights=(), map_path=None):
    moon = {"Id": 100, "Name": "Moon", "Direction": [0.4, 0.55, -0.73], "Position": [0, 50, 40], "Color": [160, 180, 255, 255],
            "Intensity": 28, "CastShadows": True, "ShadowSize": 40, "ShadowDepth": 90, "ShadowResolution": 2048,
            "ShadowFiltering": 1}
    result = {
        "Version": 2, "Name": name, "Entities": entities, "PointLights": list(lights), "DirectionalLights": [moon], "Decals": [],
        "EnvironmentSample": {"Position": [start[0], start[1], 4], "SpecularStrength": 0.2, "DiffuseStrength": 0.4,
                              "AutoUpdate": False},
        "Environment": {"DayNightCycle": False, "TimeOfDay": 22, "GroundFog": 0.25, "GroundFogHeight": 1.0,
                        "GroundFogBase": -3.0},
        "MainCamera": {"Position": [start[0], start[1] - 9.5, start[2] + 11.5], "Forward": [0, 0.64, -0.77],
                       "FieldOfView": 0.698, "NearPlane": 0.5, "Components": []},
    }
    if map_path:
        result["Map"] = {"Path": map_path, "Hash": ""}
    return result


def lamp(index, pos, color=(255, 190, 120), radius=7, intensity=5):
    return {"Id": 200 + index, "Name": f"Lamp {index}", "Position": list(pos), "Radius": radius,
            "Color": [*color, 255], "Intensity": intensity, "CastShadows": False}


def turned(angle):
    """A rotation about Z (quaternion x, y, z, w), in degrees."""
    a = math.radians(angle) / 2
    return (0.0, 0.0, math.sin(a), math.cos(a))


def model(name, key, pos, angle=0, components=()):
    return entity(name, key, pos, rot=turned(angle) if angle else None, components=list(components))


def chest(name, kind, pos, angle, tier, locked=False):
    """Body and lid; the lid's pivot is the hinge at the back top edge (0.36 behind, 0.55 up)."""
    a = math.radians(angle)
    hinge = (pos[0] - math.sin(a) * 0.36, pos[1] + math.cos(a) * 0.36, pos[2] + 0.55)
    body = model(name, f"dg_chest_{kind}", pos, angle, [
        comp("physics", physics(), name),
        comp("interactable", {"Prompt": "E  Open", "Range": 2.0, "Enabled": True}, name),
        script("dungeon-chest", name, {"Tier": tier, "Locked": locked}),
    ])
    return [body, model(name + " Lid", f"dg_chest_{kind}_lid", hinge, angle)]


def room(name, area, waves, gates="", chest_name=""):
    x0, y0, x1, y1 = area
    return entity(f"{name} Room", "Cube", ((x0 + x1) / 2, (y0 + y1) / 2, -30.0), ((x1 - x0) / 2, (y1 - y0) / 2, 0.1),
                  components=[script("dungeon-room", name, {"Title": name, "Waves": waves, "Gates": gates, "Chest": chest_name})])


ROOMS = (
    # name, trigger area, waves, gates, reward chest, spawn points per wave
    ("Market", (-8.5, 22.5, 8.5, 43), "DungeonSkeleton*4; DungeonRunner*3, DungeonSkeleton*2", "Gate South,Gate Bridge",
     "Inn Chest", [[(-7, 40), (7, 40), (-6.5, 34), (7, 30)], [(-11, 33), (-11, 37), (-14, 34), (-12, 40.5), (-10.5, 30)]]),
    ("Bridge", (-4, 46.5, 4, 58), "DungeonSkeleton*3, DungeonArcher*1", "", "",
     [[(-2.5, 58), (2.5, 58), (0, 56), (0, 62)]]),
    ("Plaza", (-9.5, 62, 9.5, 90), "DungeonSkeleton*4; DungeonBrute*1, DungeonRunner*2", "Gate Plaza,Gate Hall",
     "Plaza Chest", [[(-7, 80), (-4, 87), (-6, 85), (6, 68)], [(0, 88), (-8, 70), (8, 67)]]),
    ("Town Hall", (-9.5, 95, 9.5, 109), "DungeonBoss*1", "Gate Hall", "Boss Chest", [[(0, 106)]]),
)
PERCHES = {"Plaza": [(6.2, 82.0, 3.5), (8.2, 82.0, 3.5), (7.2, 84.0, 3.5)]}
GATES = {"Gate South": 20, "Gate Bridge": 44, "Gate Plaza": 60, "Gate Hall": 92}
ROUTE = [(0, 9), (-8, 8), (0, 14), (0, 26), (-8, 36), (-13, 37), (0, 40), (0, 47), (0, 57), (0, 66), (-8, 83), (-13, 83),
         (-6, 84), (0, 90), (0, 100), (0, 106)]


INVENTORY_AT = float(__import__("os").environ.get("DUNGEON_INVENTORY", "0"))

def city(start=(0.0, 2.0, 1.05), extra_manager=(), route=False, rooms=True):
    punch._next_id[0] = 1
    ents = []
    for name, y in GATES.items():
        ents.append(entity(name, "dg_gate", (0, y, -3.4), components=[comp("physics", physics(), name)]))
        # The bars are a thin mesh a dash can get through; this hidden slab (moved with the gate) is what stops it.
        ents.append(entity(name + " Block", "Cube", (0, y, -1.8), (4.0, 0.3, 1.6),
                           components=[comp("physics", physics(), name + " Block")]))

    ents += chest("Bakery Chest", "wood", (-10.5, 9.0, 0.0), 0, "Wood")
    ents += chest("Inn Chest", "wood", (-16.0, 38.0, 0.0), 90, "Wood", True)
    ents += chest("Bank Chest", "gold", (17.6, 32.0, 0.0), -90, "Gold")
    ents += chest("Plaza Chest", "iron", (-17.0, 83.0, 0.0), 90, "Iron", True)
    ents += chest("Boss Chest", "gold", (-3.0, 106.5, 0.0), 0, "Boss", True)

    # The first skeleton looks up the street, away from the player.
    sentry = enemy("DungeonSkeleton", "sentry")
    for part in sentry:
        if part["Type"] == "npc":
            part["Data"].update({"FieldOfView": 100.0, "HearingRange": 3.0, "SightRange": 12.0})
    ents.append(entity("Street Skeleton", "skeleton", (0.5, 15.0, 0.02), rot=turned(180), components=sentry))

    for i, (x, y) in enumerate(((6.0, 29.0), (-4.0, 63.5), (5.0, 72.0), (6.5, 96.0), (-6.5, 97.0))):
        ents.append(model(f"Barrel {i + 1}", "dg_barrel", (x, y, 0.02), components=[
            comp("physics", physics("Dynamic", 30.0), f"barrel{i}"), script("dungeon-barrel", f"barrel{i}")]))
    for i, (x, y) in enumerate(((-3.0, 27.0), (-2.0, 27.8), (4.0, 37.0), (-7.0, 62.5), (3.0, 12.0))):
        ents.append(model(f"Crate {i + 1}", "dg_crate", (x, y, 0.04), i * 25, [comp("physics", physics("Dynamic", 14.0), f"crate{i}")]))

    for name, area, waves, gates, reward, spawns in ROOMS:
        if rooms:
            ents.append(room(name, area, waves, gates, reward))
        for w, points in enumerate(spawns):
            for i, (x, y) in enumerate(points):
                ents.append(marker(f"{name} Spawn {w + 1}.{i + 1}", (x, y, 0.0)))
        for i, pos in enumerate(PERCHES.get(name, ())):
            ents.append(marker(f"{name} Perch {i + 1}", pos))
    if route:
        for i, (x, y) in enumerate(ROUTE):
            ents.append(marker(f"Bot Way {i + 1}", (x, y, 0.1)))

    ents.append(player(start))
    ents.append(manager([script("dungeon-pickup", "manager"), script("dungeon-game", "manager"),
                         script("dungeon-hud", "manager", {"ShowInventoryAt": INVENTORY_AT}), *extra_manager]))
    result = scene("PunchDungeon", ents, start, map_path="Maps/BoneCity.omap")
    result["Environment"].update({"GroundFog": 0.5, "GroundFogHeight": 4.0, "GroundFogBase": -14.0})
    return result


def yard(bot_fields):
    """A bare walled floor with six skeletons, for checks."""
    punch._next_id[0] = 1
    ents = [box("Floor", (0, 0, -0.25), (14, 14, 0.25), (0.09, 0.1, 0.17), 1.0)]
    for name, centre, half in (("Wall N", (0, 14, 1), (14, 0.3, 1)), ("Wall E", (14, 0, 1), (0.3, 14, 1)),
                               ("Wall W", (-14, 0, 1), (0.3, 14, 1)), ("Wall S", (0, -14, 0.45), (14, 0.3, 0.45))):
        ents.append(box(name, centre, half, (0.2, 0.22, 0.34), 1.0))
    start = (0.0, -6.0, 1.05)
    if not bot_fields.get("Trial") and not bot_fields.get("Show"):
        for i, (x, y) in enumerate([(-6, 5), (-2, 8), (2, 9), (6, 6), (-8, 0), (8, 1)]):
            e = entity(f"Yard Skeleton {i + 1}", "skeleton", (x, y, 0.02), components=enemy("DungeonSkeleton", f"yard{i}"))
            ents.append(e)
    ents.append(marker("Bot Way 1", (0, 2, 0.1)))
    ents.append(player(start))
    ents.append(manager([script("dungeon-bot", "bot", bot_fields)]))
    return scene("DungeonYard", ents, start, [lamp(0, (-5, 2, 3.5)), lamp(1, (5, -3, 3.5))])


def write(path, data):
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=1)
    print("wrote", os.path.normpath(path))


def main(args):
    os.makedirs(os.path.join(ROOT, "Prefabs"), exist_ok=True)
    if args[:1] == ["--bot"]:
        room, out = args[1], args[2]
        fields = {}
        for option, field in (("--trial", "Trial"), ("--show", "Show")):
            if option in args:
                fields[field] = args[args.index(option) + 1]
        if room == "yard":
            write(out, yard(fields))
            return
        if room in ("tower", "bank"):
            fields.update({"tower": {"Demolish": "5.6,81.4,1.2;8.8,81.4,1.2", "Structure": "watchtower", "Gun": "rifle"},
                           "bank": {"Demolish": "9.2,31.6,0.7;9.2,32,0.7;9.2,32.4,0.7", "Structure": "bank_front"}}[room])
            start = {"tower": (6.0, 74.5, 1.05), "bank": (8.0, 32.0, 1.05)}[room]
            write(out, city(start, [script("dungeon-bot", "bot", fields)], rooms=False))
            return
        starts = {"city": (0.0, 2.0, 1.05), "market": (0.0, 21.5, 1.05), "bridge": (0.0, 45.0, 1.05),
                  "plaza": (0.0, 61.0, 1.05), "hall": (0.0, 98.0, 1.05)}
        # From a later room on, the bot's route starts there.
        first = {"city": 0, "market": 3, "bridge": 7, "plaza": 9, "hall": 14}[room]
        ROUTE[:] = ROUTE[first:]
        if "--quit" in args:
            fields["QuitWhenDone"] = True
        if "--arsenal" in args:
            fields["Arsenal"] = True
        if "--gun" in args:
            fields["Gun"] = args[args.index("--gun") + 1]
        write(out, city(starts[room], [script("dungeon-bot", "bot", fields)], route=True))
        return
    for kind in ENEMIES:
        punch._next_id[0] = 1
        write(os.path.join(ROOT, "Prefabs", kind + ".prefab"), prefab(kind))
    write(os.path.join(ROOT, "Scenes", "PunchDungeon.obsc"), city())


if __name__ == "__main__":
    main(sys.argv[1:])
