# Writing `.omodel` specs

An `.omodel` is a 3D model written as JSON: a list of **parts** (shapes) with materials. The engine builds it in
memory in milliseconds, shows it in the Model Editor and imports it as a normal model asset.

**Units are metres and degrees. Z is up, +X is east/right, +Y is north/back, the front faces -Y.**
`Cube` elsewhere in the engine is 2 m wide at scale 1; a `box` here is exactly its `size`.

## examples

```jsonc
{
  "version": 1,
  "name": "Stool",                       // the asset key is a slug of this ("stool") unless "key" is given
  "params": { "h": 0.45, "r": 0.18 },    // named numbers; use them as "=h" or "=h*0.5"
  "materials": {
    "wood":  { "color": "#8A5A32", "roughness": 0.8 },
    "steel": { "color": "#9A9A9A", "roughness": 0.35, "metallic": 1.0 }
  },
  "parts": [
    { "name": "leg", "shape": "cylinder", "radius": 0.02, "height": "=h-0.04", "material": "steel",
      "position": ["=r*0.6", "=r*0.6", "=(h-0.04)/2"], "mirror": ["x", "y"] },
    { "name": "seat", "shape": "cylinder", "radius": "=r", "height": 0.04, "material": "wood",
      "position": [0, 0, "=h-0.02"] }
  ]
}
```

More samples ship in `Engine/Content/ModelSpecs/`: crate, table (mirror), barrel (lathe), lamp_post (sweep),
stairs (array), window_frame (extrude with a hole).

## parts

Every part: `name` (unique, no spaces or dots), `shape`, and optionally `position` [x,y,z], `rotation` [x,y,z]
(applied X, then Y, then Z, about the part's own centre), `scale`, `material`, `smoothAngle`, `uvScale`
(metres per texture repeat), `children`, `bones` and `loops` (see rigging).

Top level: `pivot` `"base"` (default: bottom centre at the origin), `"center"` or `"origin"`; `smoothAngle`
(default 30; 0 = faceted, 180 = all smooth).

## shapes

Every shape is centred on its own origin, except `extrude` (z from 0 to `depth`) and `lathe`, `sweep`, `mesh`,
which use the coordinates you give.

| shape | parameters |
|---|---|
| `box` | `size` [x,y,z], `bevel` (chamfer in m; 0.01-0.02 reads well) |
| `plane` | `size` [x,y], faces up, one-sided |
| `cylinder` | `radius` or `radiusTop`/`radiusBottom`, `height`, `segments` (24), `caps` |
| `cone` | `radius`, `height`, `segments` |
| `sphere` | `radius`, `segments` (24), `rings` (16) |
| `capsule` | `radius`, `height` (total), `segments`, `rings` |
| `torus` | `radius`, `tube`, `segments`, `sides` (12); lies flat in XY |
| `lathe` | `profile` [[r,z],...] turned about Z, `segments`, `angle`, `hardPoints` [point numbers to crease] |
| `extrude` | `outline` [[x,y],...], `holes` [[[x,y],...]], `depth`, `bevel` |
| `sweep` | `profile` [[x,y],...] (closed cross section), `path` [[x,y,z],...], `closedPath`, `twist` |
| `mesh` | `vertices` [[x,y,z],...], `faces` [[i,j,k,...],...] counter-clockwise from outside, `uvs` |

A lathe profile that starts and ends at `r` = 0 is closed (vases, bottles). `extrude` draws in XY; rotate it
`[90,0,0]` to stand it up as a wall, window or sign.

## placing

`"on": "<part>.<face>"` puts a part against a face of a **sibling**, centred and touching, so nobody has to add up
heights. Faces: `top`, `bottom`, `left`, `right`, `front`, `back`, `center`. `position` then offsets from there.
The target must not be turned by anything but 90 degree steps.

- `mirror`: `["x"]` mirrors about the parent's origin; `["x","y"]` makes four.
- `array`: `{ "count": 4, "offset": [x,y,z], "rotation": [x,y,z] }`.
- `radialArray`: `{ "count": 6, "axis": "z", "angle": 360 }` turns copies about the parent's origin.
- `children`: a group; the children are placed relative to it. A part with children needs no shape.

Copies are named `leg`, `leg_1`, `leg_2`...

## operations

Edit an open document with a list of operations; a batch with an error changes nothing.

| op | fields |
|---|---|
| `add` | `item`, optional `parent`, `after` (a name is generated when missing) |
| `set` | `id` (part name), `fields` (merged; `null` removes a field) |
| `move` | `ids`, `by` [x,y,z], optional `rotateZ` |
| `duplicate` | `ids`, `by`, optional `count` |
| `remove` | `ids`; parts placed `on` them need `cascade: true` |
| `rename` | `id`, `to` |
| `reparent` | `ids`, `parent` (omit for the top level); world position is kept |
| `document` | `fields` such as `params`, `materials`, `name` |
| `replace` | `spec` (the whole document) |
| `layer` | `target` (part name or `material:<name>`), `action` (`add`, `set`, `remove`, `move`), `id`, `fields`, `index` |
| `rig` | `action`: `preset` (with `preset`: `humanoid`, `quadruped`, `chain`, `single`; fitted to the model) or `clear` |
| `bone` | `action`: `add` (`id`, `fields`), `set` (`id`, `fields`), `move` (`id`, `by`, `only`), `rename` (`id`, `to`), `remove` (`id`), `mirror` (`id`) |

## painting

Parts have one flat colour until they get **paint layers**. Layers sit on the material's colour, bottom first, and are
baked into textures. Put them on a material (every part that uses it) or on a part (on top of the material's):

```jsonc
"texture": { "style": "default", "density": 512, "seed": 4 },   // optional; density = pixels per metre (64-1024)
"materials": { "wood": { "color": "#7E5230", "roughness": 0.8, "paint": [
  { "id": "planks", "kind": "stripes", "width": 0.11, "along": "x", "colors": ["#7E5230", "#875A36"], "gap": 0.006, "gapColor": "#2E1C10" },
  { "id": "grain", "kind": "noise", "color": "#4F3119", "scale": 0.012, "stretch": [14, 1], "opacity": 0.55 },
  { "id": "worn", "kind": "edges", "color": "#B98C5C", "width": 0.012, "opacity": 0.8, "breakup": 0.7 } ] } },
"parts": [ { "name": "lid", "shape": "box", "size": [1, 0.6, 0.2], "material": "wood", "paint": [
  { "id": "mark", "kind": "stroke", "face": "top", "color": "#A32B22", "size": 0.05, "points": [[0.4, 0.3], [0.6, 0.7]] } ] } ]
```

Every layer: `id` (unique in its list), `kind`, and optionally `face` (`front`, `back`, `left`, `right`, `top`,
`bottom`, `side` for the curved side of round shapes, default `all`), `rect` [x0,y0,x1,y1], `opacity`, `hidden`,
`roughness`, `metallic`.

| kind | fields |
|---|---|
| `fill` | `color` |
| `gradient` | `from`, `to` (may be `#RRGGBBAA`), `direction` (`up`, `right`) |
| `stripes` | `width` (m), `along` (`x`, `y`), `colors`, `gap`, `gapColor` |
| `noise` | `color`, `scale` (m), `stretch` [x,y], `threshold` |
| `edges` | `color`, `width` (m), `breakup` 0..1 |
| `stroke` | `points` [[x,y],...], `color`, `size` (m), `hardness` |
| `pixels` | `rows`, `colors`, `at` (see pixel_art) |
| `brush` | written by painting in the editor; leave it as it is |

Positions on a face (`points`, `rect`, `at`) run 0..1 from the **lower left as seen from outside**; lengths are metres.
Copies (`array`, `radialArray`, `mirror`) share their original's paint. At most 16 layers per list.

Change one layer with the `layer` op, not by replacing the list:
`{"op":"layer","target":"material:wood","action":"set","id":"grain","fields":{"opacity":0.3}}`.
Look at the result with `models_preview` views `iso` and `texture`.

## pixel_art

`"texture": { "style": "pixel", "density": 32, "dither": 0.35, "palette": ["#1B120C", "..."] }` gives few big, sharp
pixels (density 8-64). Every pixel becomes the nearest palette colour (at most 64), so pick layer colours from it. Layer
edges are hard. Draw pictures as rows of characters, one character per pixel, `.` see-through:

```jsonc
{ "id": "face", "kind": "pixels", "face": "front", "at": [0.5, 0.5], "colors": { "o": "#1B120C", "w": "#F2D27A" },
  "rows": [ "w..w",
            "o..o",
            "....",
            ".oo." ] }
```

`at` is where the picture's centre goes. A face is `size x density` pixels (a 0.5 m face at 32 is 16 wide): the
`texture_grid` preview view shows each face's size in pixels and a grid.

A small whole example:

```jsonc
{ "name": "Mushroom", "texture": { "style": "pixel", "density": 32, "palette": ["#C8503A", "#FFFFFF", "#E3DF8A", "#1B120C"] },
  "materials": { "cap": { "color": "#C8503A", "paint": [ { "id": "spots", "kind": "noise", "color": "#FFFFFF", "scale": 0.09, "threshold": 0.68 } ] },
                 "stem": { "color": "#E3DF8A" } },
  "parts": [
    { "name": "stem", "shape": "box", "size": [0.25, 0.25, 0.3], "material": "stem", "paint": [
      { "id": "face", "kind": "pixels", "face": "front", "colors": { "o": "#1B120C" }, "rows": ["o..o", "....", ".oo."] } ] },
    { "name": "cap", "shape": "box", "size": [0.6, 0.6, 0.25], "material": "cap", "on": "stem.top" } ] }
```

## rigging

A `rig` turns the model into a skinned model: it can use an Animator, be posed by its bones and be a ragdoll.

```jsonc
"rig": {
  "falloff": 4,                       // 1 soft joints .. 12 tight
  "bones": [                          // parents first, one root
    { "name": "root", "position": [0, 0, 0.1] },
    { "name": "tip", "parent": "root", "position": [0, 0, 0.6], "tail": [0, 0, 1] }
  ]
}
```

- `position` is the joint, in the model's space before the pivot (metres, Z up). Formulas work. A bone runs from its
  joint to its children; `tail` is only needed to say where a last bone ends. At most 128 bones.
- Weights are computed: each vertex follows the nearest bone and that bone's parent and children. A part's
  `"bones": ["mixamorig:Head"]` limits it to those (one name = it moves rigidly with that bone, as a helmet does).
- A part can only bend where it has vertices. `"loops": 8` cuts extra rings across a box, cylinder or capsule.
- `humanoid` uses Mixamo names, so the engine's character clips (walk and so on) play on it. Model the figure in a
  **T-pose** (arms level along X), standing on Z = 0 and facing the front view.
- Sides are read from names: `Left`/`Right`, or `_L`/`_R`. `bone mirror` copies a side to the other.
- `bone move` also moves everything below the joint unless `only` is true.
- Look with the views `rig` (bones and names) and `bend` (every bone turned 35 degrees).

**Imported models** (`models_list` source `imported`): `models_open` with the `modelKey` opens a `.rig` document. It
takes the same `rig`, `bone` and `clip` operations. Its items are the model's meshes (the reply lists `meshes`); `add`
`{"name": "<mesh>", "bones": [...]}` once, then `set` it. `scale` (a number) and `rotation` (degrees) are set with the
`document` operation when the model is the wrong size or lies down. There are no shapes, materials or layers.
`models_import` saves it. When the reply says `ownSkeleton`, only clips can be added.

A two-bone post that bends in the middle:

```json
{ "version": 1, "name": "post",
  "rig": { "bones": [ { "name": "lower", "position": [0, 0, 0] },
                      { "name": "upper", "parent": "lower", "position": [0, 0, 0.5], "tail": [0, 0, 1] } ] },
  "parts": [ { "name": "stick", "shape": "capsule", "radius": 0.08, "height": 1, "position": [0, 0, 0.5], "loops": 8 } ] }
```

## animation

`clips` stands beside `rig` and needs one. The Animator plays them by name; an empty name means the longest clip.

```jsonc
"clips": [
  { "name": "Wave", "duration": 1.6, "loop": true, "keys": [
    { "time": 0,   "pose": { "mixamorig:LeftArm": [0, 60, 0] } },
    { "time": 0.4, "pose": { "mixamorig:LeftArm": [0, 60, 0], "mixamorig:LeftForeArm": [0, 40, 0] }, "ease": "smooth" },
    { "time": 0.8, "root": [0, 0, -0.03] }
  ] }
]
```

- `pose` is degrees (X, then Y, then Z, like a part's `rotation`) in the bone's own space on top of its rest pose. `root` moves the root bone, in metres.
- A key lists only what it changes. Each bone goes from one key that names it to the next; before the first and after the last it holds.
- `ease`, for the way to the next key: `smooth` (default), `linear`, `hold`.
- `loop` closes the clip back to the first key. In the game the Animator's own Loop decides.
- At most 32 clips, 60 s and 300 keys each.
- On the humanoid rig (facing front, arms out): +Y lowers the left arm and raises the right; -X swings a thigh forward, +X bends a knee.

The `clip` operation:

| `action` | fields |
|---|---|
| `add`, `set`, `remove`, `rename`, `duplicate` | `id` (clip name), `fields` or `to` |
| `key` | `time`; `pose` and `root` merge into the key there (made if missing); a bone set to `null` leaves it; `ease` |
| `removeKey`, `moveKey` | `time`, `to` |

```json
{ "op": "clip", "action": "add", "id": "Nod", "fields": { "duration": 1, "loop": true } }
{ "op": "clip", "action": "key", "id": "Nod", "time": 0.5, "pose": { "mixamorig:Head": [20, 0, 0] } }
```

Look at it with `models_preview` views `clip:Nod` or `clip:Nod@0.5`.

## imported parts (from a loaded FBX or OBJ)

Load in the editor writes these; an assistant can move, scale, repaint and re-rig them but not write their geometry.

```json
{ "name": "body", "shape": "imported", "file": "<hash>.omesh", "material": "skin",
  "skin": ["Hips", "Spine"],
  "paint": [ { "id": "original", "kind": "image", "files": { "base": "<hash>.png" } } ] }
```

- `file`: the geometry, in `<key>.paint` beside the document. No limit on vertices; 200 000 triangles a model.
- `skin`: the bones the file's weights refer to, in the file's order (`""` = none). Without it, or once `bones` is set,
  weights are automatic.
- `image` paint layer: fills the part from a picture through its own UVs; `files` has `base` and optionally
  `roughness` and `metallic`. Paint over it, hide it or reorder it like any layer.
- A clip may have `"file": "<hash>.oclip"` instead of `keys` (and `"bones"`: which bone each track moves).


## from the command line

No editor needed (from `Engine/bin/Debug/net10.0-windows`, after a build):

```powershell
.\Engine.exe --model pistol shotgun --preview C:\temp\guns.png            # build report + a "sheet" picture each
.\Engine.exe --model C:\path\stool.omodel --import                        # same as Import as Asset
```

`--view` picks what `--preview` shows and may be repeated (one file each): `sheet`, `front`, `rig`, `bend`, `texture`,
`clip:Wave` (six moments) or `clip:Wave@0.2`; an unknown name lists what the model has. A too large `bevel`, and `bones`
or `skin` before there is a rig, are warnings that name the part, not errors.

A model is a spec's path, or a name in `Content/GameObjects/Models` or `Content/ModelSpecs`. `--size` sets the picture size
(256-1024). The exit code is 1 when something failed. Don't `--import` while Anvil is open: both write `Content.mgcb`.
An imported model's source is `Content/GameObjects/Models/<key>/<key>.omodel`: edit that file, not a copy.

Things held in the hand use `"pivot": "origin"` with the grip at 0,0,0 and the front toward +Y; the "entirely below Z = 0"
warning is then expected. `PunchGunScript` shows this with `pistol` and `shotgun`.

## checking

The build report gives triangles, size, open edges (0 = watertight), errors with JSON paths
(`parts[2].radius: must be > 0`) and warnings: floating parts, exact duplicates, a size that looks like the wrong
unit. Fix warnings unless they are intended.

## tips

- Big forms first, then details. Keep parts touching or slightly overlapping.
- Real sizes: door 2.0 x 0.9 m, table height 0.75 m, chair seat 0.45 m, stair step 0.18 m.
- Make the numbers you will tune into `params`.
- Limits: 200 parts after copies, 200 000 triangles, 10 000 vertices per `mesh`, 1 MB per file.
- Characters and other organic shapes, also from reference pictures: `Docs/Agent/Character_From_Reference.md` (sculpting script, no Blender).
- For detailed hero assets use Blender instead (`Docs/Agent/Blender.md`).
