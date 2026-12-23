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
(metres per texture repeat), `children`.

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

## from the command line

No editor needed (from `Engine/bin/Debug/net10.0-windows`, after a build):

```powershell
.\Engine.exe --model pistol shotgun --preview C:\temp\guns.png            # build report + a "sheet" picture each
.\Engine.exe --model C:\path\stool.omodel --import                        # same as Import as Asset
```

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
- For organic or detailed hero assets use Blender instead (`Docs/Agent/Blender.md`).
