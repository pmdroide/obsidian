# Writes Engine/Content/Maps/BoneCity.omap (one node per line, meant to be edited by hand afterwards).
import json
import os
import sys

MAP = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Engine", "Content", "Maps", "BoneCity.omap")
nodes = []
def add(**n): nodes.append(n); return n
def floor(i, rect, level=0, mat="street"): add(id=i, type="floor", rect=rect, level=level, thickness=0.4, material=mat)
def wall(i, a, b, h=0.9, mat="stone", t=0.4): add(id=i, type="wall", points=[a, b], height=h, thickness=t, material=mat)
def room(i, rect, h=3.0, mat="plaster", walls=None):
    n = add(id=i, type="room", rect=rect, height=h, wall=mat, floor="boards", ceiling=False)
    if walls: n["walls"] = walls
def door(i, r, side, at=0.5, width=2.4, h=3.0): add(id=i, type="opening", **{"in": r}, wall=side, at=at, width=width, height=h)
def prop(i, asset, x, y, rot=0, z=None, scale=1.0):
    n = add(id=i, type="place", asset="model:" + asset, at=[x, y] if z is None else [x, y, z], rotate=rot)
    if z is not None: n["drop"] = False
    if scale != 1.0: n["scale"] = scale
def block(i, x, y, size, mat="trim", z=None, glow=None):
    n = add(id=i, type="place", asset="cube", size=size, at=[x, y] if z is None else [x, y, z], material=mat)
    if z is not None: n["drop"] = False
    if glow:
        n["components"] = [{"Type": "material", "Data": {"MaterialType": 3, "Red": glow[0], "Green": glow[1], "Blue": glow[2],
                            "Roughness": 0.9, "Metallic": 0.0, "EmissiveStrength": 3.0, "CastShadows": False, "Enabled": True}}]
def lamp(i, x, y, lx=None, ly=None):
    prop(f"post_{i}", "dg_streetlamp", x, y)
    add(id=f"light_{i}", type="light", kind="point", at=[x if lx is None else lx, y if ly is None else ly], height=3.0,
        color="#FFB060", intensity=20, radius=10)
def house(i, rect, h, mat, windows, roof=True):
    """Scenery: closed walls, a pitched roof and lit windows on the given (x, y, facing-x) spots."""
    cx, cy, w = (rect[0] + rect[2]) / 2, (rect[1] + rect[3]) / 2, rect[2] - rect[0]
    add(id=i, type="block", size=[w, rect[3] - rect[1], h], at=[cx, cy], material=mat)
    if roof: prop(f"{i}_roof", "dg_roof_10x10", cx, cy, z=h, scale=round(w / 10, 2))
    for k, (x, y, along_x, z) in enumerate(windows):
        block(f"{i}_pane{k}", x, y, [0.7, 0.08, 0.8] if along_x else [0.08, 0.7, 0.8], z=z, glow=(1.0, 0.62, 0.2))

floor("south_side", [-22, 0, 22, 44]); floor("bridge", [-4, 44, 4, 60]); floor("north_side", [-22, 60, 22, 118])
floor("canal", [-60, -10, 60, 130], level=-14, mat="canal")
wall("edge_s", [-22, 0], [22, 0])
for i, x in (("w", -22), ("e", 22)):
    wall(f"edge_{i}1", [x, 0], [x, 44], 3.0); wall(f"edge_{i}2", [x, 60], [x, 118], 3.0)
wall("edge_n", [-22, 118], [22, 118], 3.0)
for i, y in (("s", 44), ("n", 60)):
    wall(f"quay_{i}1", [-22, y], [-4, y]); wall(f"quay_{i}2", [4, y], [22, y])
for i, y in (("a", 20), ("b", 92)):
    wall(f"bar_{i}1", [-22, y], [-4, y]); wall(f"bar_{i}2", [4, y], [22, y])

# Gate Street: the bakery (first chest) and the tailor, both open to the sky; their south walls are low.
for i, rect, side in (("bakery", [-16, 3, -4, 13], "east"), ("tailor", [4, 3, 16, 13], "west")):
    room(i, rect, walls=["north", "east", "west"])
    door(i + "_in", i, side)
    wall(i + "_low", [rect[0], rect[1]], [rect[2], rect[1]], 0.9, "plaster")
add(id="bakery_win", type="window", **{"in": "bakery"}, wall="north", at=0.35, width=1.6)
add(id="tailor_win", type="window", **{"in": "tailor"}, wall="north", at=0.65, width=1.6)
block("bakery_counter", -12, 11.6, [3.0, 0.8, 1.05], "boards")
block("bakery_oven", -15.2, 8, [1.0, 2.0, 1.6], "brick")
block("bakery_table", -9, 6, [1.6, 1.0, 0.75], "boards")
block("tailor_table", 9, 7, [2.4, 1.2, 0.8], "boards")
block("tailor_shelf", 15.3, 9, [0.6, 3.0, 1.8], "boards")
house("house_s1", [-12, 14, -6, 19], 3.0, "brick", [(-9, 13.92, True, 1.6)])
house("house_s2", [-20, 14, -14, 19], 4.0, "plaster", [(-17, 13.92, True, 1.8)])
house("house_s3", [6, 14, 12, 19], 4.0, "plaster", [(9, 13.92, True, 1.7)])
house("house_s4", [14, 14, 20, 19], 3.0, "brick", [(17, 13.92, True, 1.5)])

# Market: fountain, stalls, the inn (wood chest) and the bank behind its brick front (gold chest).
prop("fountain", "dg_fountain", 0, 31)
for i, (x, y, r) in enumerate(((-6, 25, 0), (5.8, 23.5, 180), (-5.5, 39.5, 0), (5.5, 41, 180))):
    prop(f"stall_{i + 1}", "dg_stall", x, y, r)
prop("cart_1", "dg_cart", -6.5, 33, 70); prop("bench_1", "dg_bench", 3.5, 35.5, 90); prop("bench_2", "dg_bench", -3.5, 26.5, 270)
room("inn", [-20, 28, -9, 42], 3.0, "brick", walls=["north", "east", "west"])
door("inn_in", "inn", "east")
wall("inn_low", [-20, 28], [-9, 28], 0.9, "brick")
wall("inn_wall", [-20, 35], [-15, 35], 3.0, "plaster", 0.2)
block("inn_bar", -17.5, 40.5, [3.5, 0.8, 1.1], "boards")
block("inn_table1", -13, 32, [1.2, 1.2, 0.75], "boards"); block("inn_table2", -12, 38, [1.2, 1.2, 0.75], "boards")
room("bank", [9, 25, 20, 39], 3.0, "brick", walls=["north", "east"])
wall("bank_low", [9, 25], [20, 25], 0.9, "brick")
wall("bank_w1", [9, 25], [9, 29], 3.0, "brick"); wall("bank_w2", [9, 35], [9, 39], 3.0, "brick")
add(id="bank_front", type="structure", structure="Structures/brick_wall.structure", at=[9.2, 29], rotate=90)
block("bank_desk", 16, 32, [0.8, 4.0, 1.0], "boards")
house("house_m1", [-20, 21, -14, 26], 3.0, "plaster", [(-13.92, 23.5, False, 1.6)])
house("house_m2", [12, 20.8, 18, 24.5], 3.0, "brick", [(11.92, 22.5, False, 1.6)], roof=False)

# The bridge over the pit.
prop("bridge_post_a", "dg_signpost", 4.8, 43, 0)

# Tower plaza: two tall houses, the open house with the iron chest, the watchtower and the shed.
house("house_nw1", [-20, 64, -10, 74], 6.0, "plaster", [(-9.92, 67, False, 2.0), (-9.92, 71, False, 4.2), (-14, 63.92, True, 2.0)])
room("house_nw2", [-20, 78, -10, 88], 3.0, "brick", walls=["north", "east", "west"])
door("house_nw2_in", "house_nw2", "east")
wall("house_nw2_low", [-20, 78], [-10, 78], 0.9, "brick")
block("nw2_table", -14, 85, [2.0, 1.0, 0.75], "boards"); block("nw2_bed", -18.6, 82, [1.6, 2.4, 0.55], "trim")
house("house_ne1", [10, 63, 20, 71], 6.0, "brick", [(9.92, 66, False, 2.0), (9.92, 68.5, False, 4.2), (15, 62.92, True, 2.0)], roof=False)
prop("house_ne1_roof", "dg_roof_10x10", 15, 67, z=6.0, scale=0.9)
house("house_ne2", [11, 76, 20, 85], 4.0, "plaster", [(10.92, 80.5, False, 1.8)])
add(id="watchtower", type="structure", structure="Structures/watchtower.structure", at=[5.2, 81])
add(id="shed", type="structure", structure="Structures/shed.structure", at=[-7.5, 88])
for i, (x, y, r) in enumerate(((-6, 66, 0), (3, 66, 0), (-3, 70, 90))):
    block(f"cover_{i + 1}", x, y, [1.8, 0.8, 1.0])
prop("cart_2", "dg_cart", 7.5, 87, 30); prop("rubble_1", "dg_rubble", -8.5, 75, 20); prop("rubble_2", "dg_rubble", 8, 69, 110)

# Town hall square: the boss.
house("town_hall", [-12, 110, 12, 117.5], 8.0, "plaster",
      [(x, 109.92, True, z) for x in (-9, -5, 5, 9) for z in (2.2, 5.2)], roof=False)
prop("town_hall_roof", "dg_roof_24x8", 0, 113.75, z=8.0)
house("chapel", [-20, 98, -11, 108], 4.5, "brick", [(-10.92, 101, False, 2.4), (-10.92, 105, False, 2.4)])
house("archive", [11, 98, 20, 108], 4.5, "brick", [(10.92, 101, False, 2.4), (10.92, 105, False, 2.4)])
for i, (x, y) in enumerate(((-6, 99), (6, 99), (-6, 105), (6, 105))):
    block(f"cover_{i + 5}", x, y, [1.8, 0.8, 1.0])

# Behind the side walls: more roofs, so the city does not stop at the edge of the streets.
for k, (x, y, s) in enumerate(((-27, 8, 0.8), (27, 12, 1.0), (-28, 34, 1.0), (28, 40, 0.8), (-27, 70, 1.0), (27, 80, 1.0),
                               (-28, 102, 0.8), (28, 104, 1.0))):
    block(f"far{k}_body", x, y, [10 * s, 10 * s, 4.0], "brick" if k % 2 else "plaster", z=-4.0 if False else 0.0)
    prop(f"far{k}_roof", "dg_roof_10x10", x, y, z=4.0, scale=s)

lamps = [(-3.6, 2), (3.6, 9), (-3.6, 18.5), (3.6, 21.5), (-8, 27), (8, 24), (-8, 43), (8, 43), (-4.6, 45), (4.6, 59),
         (-8, 63), (8, 62), (-9, 91), (9, 91), (-8, 94), (8, 94), (-10, 108.5), (10, 108.5)]
for i, (x, y) in enumerate(lamps): lamp(i + 1, x, y)
for i, (x, y, h) in enumerate(((-12, 8, 2.4), (-15, 33, 2.6), (15, 32, 2.6), (-15, 83, 2.6))):
    add(id=f"indoor_{i + 1}", type="light", kind="point", at=[x, y], height=h, color="#FF9848", intensity=6, radius=7)
for i, (x, y) in enumerate(((-4.6, 0.8), (4.6, 0.8), (-20.5, 45.5), (20.5, 61.5), (-20.5, 95), (20.5, 112))):
    prop(f"skulls_{i + 1}", "dg_skullpile", x, y, i * 55)

colours = {"stone": "#3D4668", "trim": "#4A5478", "canal": "#0B0D18", "brick": "#4B4A6E", "boards": "#2E2F48"}
materials = {k: {"color": v, "roughness": 0.95} for k, v in colours.items()}
materials["street"] = {"mat": "Materials/City/CityStreet.mat"}
materials["plaster"] = {"mat": "Materials/City/CityWall.mat"}
body = ",\n".join("    " + json.dumps(n) for n in nodes)
text = ('{\n  "version": 1,\n  "name": "BoneCity",\n  "materials": ' + json.dumps(materials) +
        ',\n  "defaults": {"wallHeight": 3, "wallThickness": 0.4, "wall": "plaster", "floor": "boards"},\n  "nodes": [\n' + body + "\n  ]\n}\n")
open(MAP, "w", encoding="utf-8").write(text)
# A copy with a player spawn, so the walking check has a start (a spawn in the real map would move the camera).
check = text.replace('"nodes": [\n', '"nodes": [\n    {"id": "check_start", "type": "spawn", "kind": "player", "at": [0, 1]},\n')
if len(sys.argv) > 1:  # a copy with a player spawn, for the map check's walk test
    open(sys.argv[1], "w", encoding="utf-8").write(check)
print(len(nodes), "nodes")
