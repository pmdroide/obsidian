# Writing maps (`.omap`)

A map is a list of **nodes** in **metres**, **Z up**. +X is east, +Y is north. Compile errors name the node and the JSON field.

## tools

`maps_get_schema` -> `maps_create` (template or spec) -> rooms and levels with `maps_edit` -> `maps_preview` ->
doors, windows, stairs -> `maps_check` -> `assets_describe`, then props -> lights -> `scene_capture` -> fix ->
`scene_save`.

Block out rooms and doors first and get `maps_check` clean before decorating.

**Without the editor:** a scene loads a map file when its `.obsc` has `"Map": {"Path": "Maps/x.omap", "Hash": ""}`;
the empty hash makes the engine build the map when the scene loads. `Engine.exe --map` checks, draws and edits a
map file without the editor:

```bash
./Engine.exe --map Maps/x.omap                                  # compile errors, warnings, playability; exit 1 on an error
./Engine.exe --map x.omap --plan plan.png --camera-frame 0,20   # labelled top view; outline of what the game camera sees
./Engine.exe --map x.omap --walk hall kitchen                   # or two points: 0,0 4,12
./Engine.exe --map x.omap --edit ops.json --dry-run             # the operations of maps_edit; without --dry-run it saves
```

Map writes take `sceneGeneration` (from `editor_get_status` or `maps_create`), `docId` and `baseRevision` (from
`maps_get`). A person may be editing the same map: on `REVISION_CONFLICT` read again and apply your change to what is
there. Nodes marked `"locked": true` were locked by a person; leave them alone. `documents_undo` takes a map back.

## examples

```jsonc
{
  "version": 1,
  "name": "Corner Shop",
  "seed": 7,                                  // same seed = same scatter
  "levels": { "ground": 0, "upper": 3.2 },    // named floor heights
  "materials": {
    "brick": { "color": "#9A5A44", "roughness": 0.85 },   // or { "mat": "Materials/RedBrick.mat" }
    "tiles": { "color": "#C9C2B4", "roughness": 0.4 }
  },
  "defaults": { "wallHeight": 3, "wallThickness": 0.2, "wall": "brick", "floor": "tiles" },
  "nodes": [
    { "id": "shop",    "type": "room", "rect": [-6, -4, 2, 4] },
    { "id": "storage", "type": "room", "rect": [ 2, -4, 6, 4] },        // shares a wall with "shop"
    { "id": "front_door", "type": "door", "in": "shop", "wall": "south", "at": 0.5, "width": 1.2 },
    { "id": "back_door",  "type": "door", "between": ["shop", "storage"], "at": 0.3 },
    { "id": "window", "type": "window", "in": "shop", "wall": "west", "width": 2 },
    { "id": "counter", "type": "place", "asset": "cube", "size": [2.4, 0.7, 1.05], "in": "shop", "against": "north", "at": 0.3 },
    { "id": "lamp",  "type": "light", "in": "shop", "height": 2.6, "intensity": 8 },
    { "id": "start", "type": "spawn", "at": [0, -9], "facing": "north" }
  ]
}
```

Six complete maps are in `Engine/Content/Maps/Templates/`.

## nodes

Common fields: `id` (unique, a-z, 0-9, `_`, at most 48), `type`, `name`, `level` (a name from `levels` or a height; default 0), `locked`, `tags`, `components` (`[{ "type": "...", ... }]` as scenes store them).

| type | main fields | makes |
|---|---|---|
| `room` | `rect` [x0,y0,x1,y1] or `outline` [[x,y],...], `height`, `thickness`, `wall`/`floor`/`ceiling` material, `ceiling: false` for open air, `walls` (which sides), `scenery: true` (nobody has to get in: no walking, door or light check), `roof: "gable"` + `roofHeight` (rect rooms; replaces the flat ceiling, 0.3 m overhang) | floor, walls, ceiling |
| `wall` | `points`, `height`, `thickness`, `closed`, `material` | a free wall or fence |
| `door`, `window`, `opening` | `in` + `wall` (`north`/`east`/`south`/`west`, or an edge index for outlines), or `between` [roomA, roomB], or `on` a wall node + `segment`; `at` 0..1 along the wall (0.5 = middle) or `offset` in metres from its west/south end; `width`, `height`, `sill`, `asset` | a hole, plus the asset in it |
| `floor` | `rect` or `outline`, `thickness`, `material`; the top is at `level` | a slab, platform or roof |
| `stairs`, `ramp` | `from`, `to` as [x,y,z] (from is the lower end), or [x,y] with `rise`: ["ground","upper"]; `width`, `step` | steps or a ramp, and the hole in the slab above |
| `block` | `size`, `at`, `rotate`, `material` | a box for blockouts and cover |
| `terrain` | `rect`, `cell` (0.5-4), `features`, `material`, `slopeMaterial` + `slopeAngle`, `sculpt` | a height field |
| `path` | `points`, `width`, `smooth`, `flattenTerrain`, `material` | a road following the ground |
| `water` | `rect`, `surface` (Z), `depth`, `material` | a water sheet |
| `place` | `asset`, `at` [x,y] or [x,y,z]; or `in` a room with `against` a side and `at` 0..1 along it; `rotate` (degrees), `scale`, `drop` (default true), `array` {count, offset}, `size` (for `cube`), `material` | props |
| `structure` | `structure` (a `.structure` path), `at`, `rotate`, `anchor`: `"corner"` (default: `at` is its least corner) or `"centre"` (`at` is the middle of its footprint, and it turns around it) | a destructible building |
| `scatter` | `assets` (names or {asset, weight}), `rect`/`outline`, `count` or `density`, `minDistance`, `scale` [min,max], `avoid` (node ids) | many props |
| `light` | `kind` (`point`, `spot`, `sun`), `at` or `in`, `height`, `color`, `intensity`, `radius`, `angle`, `target`, `shadows` | a light |
| `zone` | `rect`, `height`, `script`, `components` | an invisible trigger volume |
| `spawn` | `at`, `facing`, `kind` (`player` or a free name) | a marker; `player` is where the walking check starts, and the scene's camera moves there unless `"camera": false` |
| `group` | `at`, `rotate`, `children`; or `use` (another group's id) | moves nodes together; `use` repeats a group |

`asset` is `model:<key>`, `prefab:<path>` or `cube` (with `size` in metres). A missing asset is a warning: a grey box stands in until the model exists, so lay the map out first.

Terrain features: `{ "kind": "hill" | "valley", "at", "radius", "height" }`, `{ "kind": "ridge", "points", "radius", "height" }`, `{ "kind": "flatten", "rect", "height", "falloff" }`, `{ "kind": "noise", "scale", "height" }`. They apply in order.

## rules

- A material may have `"emissive"` (0-8): the surface glows.
- `rect` runs along the **middle** of the walls. Rooms that share an edge share one wall.
- A floor in the height band of the ceiling below it replaces that ceiling. With 3 m walls put the next level at 3.2.
- Children of a group are measured from the group's `at`.

## sizes

Door 0.9 x 2.1 m (at least 0.8 x 1.9). Corridor 1.5 m. Room height 2.7-3 m. Step 0.18 m; stairs at most 40 degrees, so run at least 1.2 x rise. Road lane 3 m. Cover 1.1 m. Table 0.75 m high, chair seat 0.45 m. Player 1.75 m tall.

## operations

`add` {item, parent?, after?}, `set` {id, fields}, `move` {ids, by, rotateZ?}, `duplicate` {ids, by, count?}, `remove` {ids, cascade?}, `rename` {id, to}, `reparent` {ids, parent}, `document` {fields} (name, seed, levels, materials, defaults), `replace` {spec}. One batch is one undo step. A `locked` node takes only `"locked": false`.

## checking

The playability check walks from the player spawn over floors, stairs and ground and reports: rooms and zones nobody can reach, narrow doors, blocked doors, props that overlap or float, rooms without door or light, steep stairs, terrain through floors, holes, and NPCs under a roof (NPC navigation only sees the topmost surface).

Light `intensity`: the sun about 90, a room lamp 4-10.

A good order: template or empty ground → rooms and levels → look at the plan → doors, windows, stairs → check → props → lights → pictures → save.
