# Model Editor + Map Editor: Implementation Plan

> **How to use this document.** It is written for an implementing agent (Sonnet). Do the tasks **in order, one at a time**. Each task lists its goal, the files to touch, the spec, how to verify it and when it is done. Do not move to the next task until the current one is verified. Record progress in `Docs/Research/ModelGen/PROGRESS.md` (create it in task 0.1). **[HUMAN]** marks a step that needs a person, such as a visual sign-off. If a "verified fact" below turns out to be wrong, stop, write what you found in PROGRESS.md and adapt the smallest part of the plan. Do not redesign.
>
> **Status:** phases 0-9 and Part C (phases 11-13) are built. See `PROGRESS.md` for the gaps and the human checks still open.
>
> **Three parts, one foundation.** Part C (phases 11-13) paints the models of Part A. Part A (phases 0-4) is 3D modelling. Part B (phases 5-8) is the map (level) editor. Both edit a JSON document through the same operations, undo history and MCP pattern (task 1.6), so finish phases 0-2 before starting Part B. Phases 3-4 and Part B can then be done in either order.

## Goal

Make it easy for **a person and an AI assistant** (Claude, Codex, or any MCP client) to create and edit **3D models** and **whole maps** in Obsidian, working on the same thing at the same time.

| | 3D models | Maps |
|---|---|---|
| Source document | `.omodel` (JSON) | `.omap` (JSON) |
| Made of | parts: primitives, lathes, extrusions, sweeps, raw meshes | nodes: rooms, walls, doors, stairs, terrain, paths, placed assets, scatter, lights, zones |
| A person uses | the **Model Editor** tab: shape palette, part tree, drag handles, number fields, profile drawing | the **Map Editor** tab: a top-down plan to draw on, next to the live 3D viewport |
| An assistant uses | `models_*` MCP tools: small edits, labelled pictures, a build report | `maps_*` MCP tools: small edits, a labelled plan picture, a playability check |
| Result | a normal model asset | normal gameobjects in the open scene (`.obsc`) |

The loop is the same for both, whoever is driving:

1. **Start** from a template, an existing asset or map, or an empty document.
2. **Edit** with small operations (add, set, remove, duplicate, move). A drag in the editor and an MCP call produce the same operation.
3. **See** the result at once. Building happens in memory, with no mgcb.
4. **Check**: errors point to the exact field, and warnings catch what is easy to miss (a floating part, a door too narrow to walk through, a room with no way in).
5. **Undo** any step, including the assistant's.
6. **Finish**: import the model as an asset, or save the scene with its map.

What makes it easy, and must hold in every task below:

- **Nobody has to write JSON.** A person can do everything with the mouse and number fields. The JSON pane is there for those who want it.
- **Nobody has to calculate centres.** Parts and props can be placed relative to others (`"on": "body.top"`, `"in": "kitchen"`).
- **Small edits stay small.** Changing one door never means resending a map.
- **Real units.** Metres and degrees everywhere, sizes shown on screen and in pictures, with a 1.75 m figure for scale.

Out of scope: skinned or animated models, hand-made UV layouts (Part C lays textures out automatically), boolean/CSG operations, sculpting models, AI text-to-3D networks, streaming open worlds, several people editing over a network. For organic or detailed hero assets, Blender MCP (`Docs/Agent/Blender.md`) stays the tool. Models here are props, architecture pieces, blockouts and kit pieces.

## Design decisions (already made; do not reopen)

| Decision | Choice | Why |
|---|---|---|
| Authoring format | Declarative JSON spec (`.omodel`), not code | An MCP client can send it, it is safe to run (no code execution), deterministic, easy to diff, and readable by the next AI that edits it. |
| Where meshes are built | C# in the engine (`Engine/Recources/ModelGeneration/`) | The engine needs it in memory for preview. Tests in `Tests/Components` can call it directly. No Python dependency. |
| Persisted format | OBJ + MTL written next to the source spec, imported through the existing `AssetImporter`/mgcb path | That path already gives persistence, boot re-registration (`Assets.ReimportExistingModels`), deletion and shipping. The vase (`GameObjects/Vase/Source/generate_vase.cs`) is precedent: generated OBJ, Z-up, metres, base at the origin. |
| Preview rendering (models) | An engine-side offscreen render target (simple lit clay/colour shading), read back and shown in an Avalonia `Image` | No second HWND or GraphicsDevice, and it works while the main viewport is busy. The same code produces the PNGs returned over MCP. Full-quality look: "Place in Scene", or a `LookDevCapture` shot. |
| AI entry point | New MCP tools in `Editor/Anvil/Mcp/Tools/` following the `materials_generate` pattern | The MCP server, auth, read-only policy and operation polling already exist. |
| Coordinates | Z up, metres, right-handed. Rotations are in degrees. North = +Y, east = +X; "front" = the side facing -Y. | Matches the engine (`CLAUDE.md`: Z up, gravity -Z). One set of direction words for views, faces and walls. |
| One edit path | Every change, by mouse, JSON pane or MCP, is a list of operations applied to a shared document with a revision number (task 1.6) | Gives undo, live co-editing and conflict detection once, for both editors. The engine has no working undo today. |
| Map source | A declarative `.omap` file next to the scenes (`Content/Maps/`), compiled into **ordinary gameobjects** of the open scene | Lighting bakes, physics, scripts, Play, saving and shipping already work on gameobjects. Nothing at runtime needs to know about maps. |
| Map geometry | Meshes are rebuilt in memory from the `.omap` when the scene loads, under model keys `map:<map>/<node>/<part>`. They never go through mgcb. | mgcb runs synchronously on the game thread and freezes the editor for seconds (`ISSUES.md`). A wall drag must feel instant. |
| Doors and windows | Walls are generated as panels **around** their openings | No boolean operations needed. |
| Map geometry vs. hand edits | The map owns only the objects it generated. Everything else in the scene is untouched. | People can dress a generated map by hand and still rebuild it. |
| Plan view | Drawn by Avalonia as vectors, not rendered by the engine | Crisp at any zoom, instant hit-testing, and no second native window. |

## Verified facts about the repo (checked when this plan was written)

- `Engine/Recources/AssetImporter.cs`: `ImportFbx(sourceModelPath, requestedKey, out textures)` accepts `.obj`. It copies the file and its sibling textures to `GameObjects/Models/<key>/`, appends an mgcb block (`FbxImporter` + `ModelProcessor`, `GenerateTangentFrames=True`, no rotation, `Scale=1`), runs mgcb, loads the result and calls `Assets.RegisterModel`. `DeleteModelContent(key)` removes it again. It must run on the engine thread.
- `Assets.RegisterModel(key, ModelDefinition)` appends `_2`, `_3` ... when a key is taken. `Assets.FindModel(key)` resolves both built-in and dynamic keys. `Assets.UnregisterModel(key)` exists. `Assets.ReimportExistingModels` re-registers every `GameObjects/Models/<key>/<key>.xnb` on boot.
- **In-memory meshes that go through the deferred renderer already exist:** `VoxelVertex` (`Engine/Voxels/VoxelMesher.cs`: position, normal, UV, tangent, binormal, 56 bytes) and the `ModelMeshPart` setup in `VoxelSystem.cs` (~line 281). Reuse that vertex layout.
- **Winding:** engine models and BEPU's one-sided triangles expect triangles **clockwise seen from outside** (`VoxelMesher` summary). OBJ and the specs use counter-clockwise, so the in-memory path flips the winding when it fills the index buffer.
- A material with a normal map on a mesh without tangents crashes the renderer (`ISSUES.md`), so generated meshes always need tangents.
- `ModelDefinition(Model model, BoundingBox box)` exists for models built in memory (`AssetPath` stays null).
- `Assets.BindEmbeddedTextures` / `ProcessModel` turn each mesh part's `BasicEffect` into a `MaterialEffect` and copy `DiffuseColor`. MTL `Kd` therefore survives as a per-part colour. Roughness and metallic are **not** carried by MTL.
- `IEditorBridge` already has `EnqueueImportModel`, `EnqueueDeleteModelAsset`, `IsDeletableModel`, `GetModelAssetPath`, and a model-registry-changed event. Anvil refreshes its Assets panel from it (`MainWindowViewModel.cs` ~line 1498).
- MCP tools live in `Editor/Anvil/Mcp/Tools/EditorReadTools.cs` and `EditorWriteTools.cs`. They are routed through `Editor/Anvil/Mcp/EditorAutomationService.cs`, and the contracts live in `EditorMcpContracts.cs`. Long jobs return an `EditorOperationStatus` that the client polls with `editor_get_operation` (see `materials_generate`). Writes need `requestId` and the read-only policy turned off.
- Workspace tabs: `MainWindowViewModel.AvailableWorkspacePanels` + `IsWorkspace*View` properties + `MainWindow.axaml`. The MCP tab (`Kind = "Mcp"`) is a good template.
- `Engine/Logic/LookDevCapture.cs`: `Engine.exe --scene <scene> --shot out.png [--camera ...]` renders a full-quality screenshot.
- `IdAndOutlineRenderer` already does `RenderTarget2D.GetData`, so readback works on this device. `LookDevCapture.AfterDraw` shows how to save the finished frame (`GetBackBufferData` before Present).
- **`Cube` is 2 m wide at scale 1** (its bounds are -1..1), so a Cube's scale is *half* its size. Assistants get this wrong; tool texts must say it.
- **MCP limits** (`Docs/markdown/Editor_MCP.md`): request body 256 KiB, tool result 4 MiB, 10 s wait per command, 4 automation operations per frame. `Tests/Components/McpChecks.cs` asserts the exact tool count (13 today), so update it with every added tool.
- **There is no undo.** Anvil's Undo menu item has no command. The viewport has single selection, no snapping, and `EditorLogic` duplicates with Insert/Ctrl+C and deletes with Delete by editing the scene lists directly.
- **Scene loading skips gameobjects whose `ModelKey` is unknown** (`SceneSerialization.RestoreEntity`), and saving drops those whose `ModelDefinition` isn't registered (`CaptureEntity`). Map models must therefore be registered before the entities are built, and stay registered while the scene is open.
- `SceneSerialization.ReadFile` runs on a worker thread and creates no engine objects. `SceneBuilder` runs in budgeted steps on the game thread. Lightmaps are matched by gameobject ID, and script gameobject fields use scene IDs, so rebuilds must keep IDs.
- Gameobjects have no parent/child hierarchy, and a prefab holds exactly one gameobject.
- Physics: `Static` uses the model's exact triangle mesh. `NavGrid` keeps **only the topmost surface**, so NPCs cannot navigate under a roof or on lower storeys. It holds at most 160 000 cells (100 x 100 m at 0.25 m), then uses coarser ones.
- Existing pieces a map can use: `.structure` files (destructible buildings, `StructureFile` reports errors by JSON path), prefabs, the voxel world (`EnvironmentSettings.Voxel*`), Water (`GameObjectRole.Water` + Water material), `.mat` materials with `TilingU/V`, `FoliageWind` and `Lod` components, `LightmapStatic`.
- `MainWindow.axaml`: the engine viewport and every workspace panel are siblings in the `WorkspacePanel` grid and are switched by visibility, which keeps the native host alive. Avalonia controls cannot be drawn on top of the native viewport.

---

## Phase 0: Spike and schema (small; de-risks everything)

### 0.1 Progress file
Create `Docs/Research/ModelGen/PROGRESS.md` with one checkbox per task in this plan.
**Done when:** the file exists.

### 0.2 Spike: OBJ round trip through the importer
Write a throwaway OBJ by hand: a 1 m cube with its base at the origin, two `usemtl` groups (red top, grey sides), counter-clockwise faces and per-face normals. Import it in Anvil (Assets > Import, or the `EnqueueImportModel` path). Check and write down in PROGRESS.md:
1. It stands on Z = 0 with the top at Z = 1 (no axis swap).
2. Faces are not inside-out (the winding is right). If they are, the OBJ writer must flip the winding. Write down which.
3. Each `usemtl` group is its own mesh part with its own colour.
4. The model's mesh and mesh-part names (`o` / `g` / `usemtl`) as MonoGame reports them. Task 2.3 needs these to match part names.

5. `new ModelDefinition(model, box)` leaves `SDF` null. Draw one such model as a normal gameobject (with physics Static, shadows and a normal-mapped material) and check nothing breaks. Part B depends on this.

**Done when:** all five answers are in PROGRESS.md, with a screenshot.

### 0.3 Spec schema document
Write `Docs/Agent/Model_Authoring.md` (agent-facing) from the schema below. (The map equivalent, `Map_Authoring.md`, is task 5.1.) It is the contract that AIs read. Keep it short, with examples first.

---

# Part A: 3D models

## The `.omodel` spec (v1)

```jsonc
{
  "version": 1,
  "name": "Wooden Crate",          // display name; key = slug ("wooden_crate") unless "key" is given
  "key": "wooden_crate",           // optional; ^[a-z0-9_]{1,48}$
  "pivot": "base",                 // base (bbox bottom centre at origin, default) | center | origin (keep as authored)
  "smoothAngle": 30,               // default auto-smooth angle in degrees; 0 = flat everywhere, 180 = smooth everywhere
  "params": { "size": 1.0, "band": 0.08 },   // optional named numbers; the editor shows them as sliders
  "materials": {
    "wood":  { "color": "#8A5A32", "roughness": 0.8, "metallic": 0.0 },
    "metal": { "color": "#9A9A9A", "roughness": 0.35, "metallic": 1.0, "mat": "Materials/Iron.mat" }
  },
  "parts": [
    { "name": "body", "shape": "box", "size": ["=size", "=size", "=size"], "material": "wood", "bevel": 0.02 },
    { "name": "band", "shape": "box", "size": ["=size+0.02", "=size+0.02", "=band"], "position": [0, 0, -0.35], "material": "metal",
      "array": { "count": 2, "offset": [0, 0, 0.7] } },
    { "name": "foot", "shape": "cylinder", "radius": 0.04, "height": 0.1, "segments": 12,
      "on": "body.bottom", "position": [0.4, 0.4, 0], "mirror": ["x", "y"] },
    { "name": "handle", "on": "body.top", "rotation": [0, 0, 45], "children": [ /* parts */ ] }
  ]
}
```

### Common part fields
`name` (string; the part's ID for edits, so unique after array/mirror expansion; generated copies get `_1`, `_2`...), `shape`, `position` [x,y,z] (default 0), `rotation` [x,y,z] in degrees (applied X, then Y, then Z, about the part's own origin), `scale` [x,y,z] (default 1), `material` (key into `materials`; default `"default"` = mid grey, roughness 0.6), `smoothAngle` (override), `uvScale` (metres per UV unit, default 1; used by box-projected UVs), `array` `{count, offset:[x,y,z], rotation:[x,y,z]}`, `radialArray` `{count, axis:"z", angle:360}`, `mirror` (list of `"x"`,`"y"`,`"z"`: mirrors about the parent origin and fixes the winding), `children` (a group; a part with `children` and no `shape` is a pure transform node).

**Placing without arithmetic: `on`.** `"on": "<part>.<face>"` puts this part against that face of a sibling, centred and touching. Faces are `top`, `bottom`, `left` (-X), `right` (+X), `front` (-Y), `back` (+Y), plus `center` (same centre). `position` then becomes an offset from there. It uses the target's bounds after its own transform but before `array`/`mirror`. The target must be a sibling. A cycle, an unknown name or a target rotated by anything but multiples of 90 degrees is an error.

**Numbers can be formulas: `params`.** Any number may be a string starting with `=`, using param names, `+ - * / ( )`, `min` and `max`. A param may refer to params above it. There are no other functions, so it stays safe and easy to check. A person changes "seat height" with a slider, and an assistant changes one number instead of ten.

### Shapes (every shape is built centred on its own origin unless stated otherwise)
| shape | parameters | notes |
|---|---|---|
| `box` | `size` [x,y,z], `bevel` (m, 0 = sharp; one chamfer segment) | box-projected UVs |
| `plane` | `size` [x,y] | faces +Z; single-sided |
| `cylinder` | `radius` or `radiusTop`/`radiusBottom`, `height`, `segments` (3–128, default 24), `caps` (default true) | axis Z |
| `cone` | `radius`, `height`, `segments` | a cylinder with radiusTop 0 |
| `sphere` | `radius`, `segments` (default 24), `rings` (default 16) | UV sphere |
| `capsule` | `radius`, `height` (total), `segments`, `rings` | axis Z |
| `torus` | `radius`, `tube`, `segments`, `sides` | in the XY plane |
| `lathe` | `profile` [[r,z],...], `segments`, `angle` (default 360), `hardPoints` [indices] | revolved about Z; a profile that starts and ends at r = 0 is closed (vases, bottles, chess pieces) |
| `extrude` | `outline` [[x,y],...] (counter-clockwise), `holes` [[[x,y],...]], `depth`, `bevel` | caps triangulated with ear clipping (holes bridged); extruded along +Z from 0 to depth |
| `sweep` | `profile` [[x,y],...] (closed loop), `path` [[x,y,z],...], `closedPath` (bool), `twist` (degrees) | pipes, rails, cables; rotation-minimising frames |
| `mesh` | `vertices` [[x,y,z],...], `faces` [[i,j,k(,l...)],...] (counter-clockwise seen from outside), optional `uvs` | escape hatch; n-gons are fan-triangulated; box UVs if no `uvs` |

### Limits (validation errors, not crashes)
At most 200 parts after expansion, 200 000 triangles in total, 10 000 vertices per `mesh` part, a file of 1 MB (an MCP request is limited to 256 KiB, so build bigger models with several edits), and segments between 3 and 128. Every number must be finite. Every size must be > 0 and ≤ 1000 m.

### Build result (returned to the UI and over MCP)
```jsonc
{ "ok": true, "key": "wooden_crate", "triangles": 1240, "vertices": 980,
  "bounds": { "min": [-0.51,-0.51,0], "max": [0.51,0.51,1.1], "size": [1.02,1.02,1.1] },
  "parts": [ { "name": "body", "material": "wood", "triangles": 44, "min": [-0.5,-0.5,0.1], "max": [0.5,0.5,1.1] } ],
  "materials": ["wood", "metal"],
  "openEdges": 0,                     // 0 = watertight (needed by Breakable / Liquid)
  "errors":   [ { "path": "parts[2].radius", "message": "must be > 0" } ],
  "warnings": [ "'foot_1' overlaps 'foot' exactly (duplicate mirror?)", "'handle' floats 3 cm above 'body' and touches nothing", "model is 12 m tall: did you mean centimetres?" ] }
```
Error paths are JSON paths, so an assistant can fix exactly the right field and the editor can highlight it. An unknown name or field suggests the closest valid one ("unknown shape 'cilinder', did you mean 'cylinder'?").

---

## Phase 1: Mesh builder and shared document (engine, pure CPU, no GPU)

All new engine code goes in `Engine/Recources/ModelGeneration/` (keep the `Recources` spelling), namespace `Engine.Recources.ModelGeneration`. Follow the older Engine style (nullable disabled).

### 1.1 Spec model + parser
`ModelSpec.cs`: POCOs for the spec. `ModelSpecParser.cs`: `System.Text.Json` with comments and trailing commas allowed and case-insensitive names. It collects **all** errors with JSON paths instead of throwing on the first one. Unknown fields become warnings. Unknown shapes become errors. It also evaluates `params` formulas.
**Verify:** checks in `Tests/Components/ModelGenChecks.cs` (register them like `TexGenChecks.cs`): a valid spec parses, a broken spec reports `parts[1].size` with a useful message, and formulas evaluate (including an error for a cycle and for division by zero).

### 1.2 `GenMesh` + shape generators
`GenMesh.cs`: positions, normals, UVs, triangle indices (counter-clockwise from outside, as task 0.2 found), material name and part name. `Shapes/*.cs`: one static builder per shape. Each one emits **hard edges as split vertices** using the part's `smoothAngle` (compute face normals, then for each vertex average only the faces within the angle).
**Verify (ModelGenChecks):** for each shape, the triangle count matches the formula. Closed shapes (box, closed cylinder, sphere, capsule, torus, closed lathe, extrude) have **0 open edges** after welding positions. All normals have unit length and point outward: the dot product of the normal with (face centroid − shape centre) > 0 for convex shapes. The bounds match the parameters within 1e-4.

### 1.3 Transforms, `on`, arrays, mirror, groups, pivot
`ModelBuilder.Build(ModelSpec) -> ModelBuildResult` (meshes grouped by material + stats + errors/warnings). A mirror flips the winding. The pivot is applied last. Warnings: total size > 50 m or < 1 cm ("units?"), exact duplicate parts, parts entirely below Z = 0 when the pivot is `origin`, and **floating parts**: group parts whose bounds come within 2 mm of each other, and report every group not connected to the largest one.
**Verify:** a mirrored part is still outward-facing (0 inside-out faces). An array of 4 gives 4× the triangles. The pivot `base` puts min Z at 0. `on: body.top` makes the bounds touch. A part lifted 3 cm is reported as floating.

### 1.4 OBJ/MTL writer
`ObjWriter.Write(result, dir, key)` writes `key.obj` with a header comment (generated by Obsidian ModelGen, Z up, metres), `mtllib`, one `o` per part, `usemtl` per material, `v`/`vt`/`vn`/`f`, and invariant culture with 6 decimals. It writes `key.mtl` with `Kd` from each material colour. The write is atomic: write to a temp file, then move it.
**Verify:** writing then re-reading the OBJ with a tiny parser in the check gives the same vertex and triangle counts.

### 1.5 Sample specs
Add `Engine/Content/ModelSpecs/` with 6 samples that double as AI examples: `crate`, `table`, `barrel` (lathe), `lamp_post` (cylinder + sweep arm + sphere), `stairs` (array), `window_frame` (extrude with a hole). Give each 2-4 `params`, because they are also the editor's templates. Do **not** add them to Content.mgcb (they are source, not content). Make sure `Engine.csproj` does not ship them unless the project already copies Content wholesale; check how `.mat` files are shipped and mirror that.
**Verify:** each sample builds with 0 errors and 0 warnings in ModelGenChecks.

### 1.6 Shared document: operations, revisions, undo
`Engine/Recources/SpecDocuments/` (used by Part A and Part B, no knowledge of either format beyond a small adapter that says where the list is and what an item's ID field is: `parts`/`name`, `nodes`/`id`).

- `SpecDocument`: `DocId`, `Kind` (model/map), JSON text, `Revision` (starts at 1, +1 per applied batch), `FilePath`, `IsDirty`, `Changed` event.
- `Apply(baseRevision, ops, author, label)`: **all or nothing**. If any operation or the resulting build has an *error*, the document stays as it was and the report comes back. Warnings do not block. An old `baseRevision` is accepted when none of the items it touches changed since; otherwise it fails with `REVISION_CONFLICT` and lists those items. A person dragging a chair must not break an assistant that is editing the roof.
- Operations:

| op | fields | does |
|---|---|---|
| `add` | `item`, optional `parent`, `after` | adds a part/node; a missing ID is generated from its type (`box_3`) |
| `set` | `id`, `fields` | merges fields into the item; `null` removes a field |
| `move` | `ids`, `by` [x,y,z], optional `rotateZ` | moves/turns items together, about their common centre |
| `duplicate` | `ids`, `by`, optional `count` | copies with new IDs |
| `remove` | `ids` | removes; items placed `on`/`in` them are listed in the error unless `cascade: true` |
| `rename` | `id`, `to` | also updates every reference |
| `reparent` | `ids`, `parent` | keeps the world position |
| `document` | `fields` | sets top-level fields (`params`, `materials`, `name`...) |
| `replace` | `spec` | the whole document (used by the JSON pane) |

- **Undo/redo:** a snapshot of the JSON text per revision (at most 100), with the author and label ("Claude: add 3 windows"). Undo is itself a new revision, so clients never see the number go back. A mouse drag is one step: the preview follows live, and one `move` is applied on release.
- **Text in the file:** keep the author's key order. Comments are lost on the first operation edit; say so once in the JSON pane.
- **Crash safety:** write a dirty document to `%LOCALAPPDATA%/Anvil/Recovery/` 2 s after the last change, and offer it on the next start.

**Verify (`SpecDocumentChecks.cs`):** each operation; a failing batch changes nothing; undo then redo gives identical text; two clients editing different items both succeed; the same item gives `REVISION_CONFLICT`; `rename` updates `on` references.

---

## Phase 2: Engine runtime (preview model, renderer, import)

### 2.1 In-memory GPU model
`GeneratedModelFactory.CreateModel(GraphicsDevice, ModelBuildResult) -> ModelDefinition`. Use the `VoxelVertex` layout (move it to a shared name if that reads better; keep the voxel code working) and compute tangents and binormals from the UVs, with an arbitrary perpendicular as the fallback. Flip the winding to clockwise. Compare the result with an imported OBJ's mesh parts so both draw the same way. Create one `ModelMesh` per part with `MaterialEffect`s (`Assets.MakeMaterial(color, roughness, metallic)`) and use the `ModelDefinition(Model, BoundingBox)` constructor. Dispose old buffers when a model is replaced. **Part B draws these models as real gameobjects**, so this is not preview-only code.
**Verify:** a GPU check (`--graphics` mode of Tests/Components) builds the crate and draws it, both into a render target and as a gameobject in a scene with a normal-mapped material, without exceptions.

### 2.2 `ModelPreviewRenderer`
`Engine/Renderer/Helper/Editor/ModelPreviewRenderer.cs` (or next to `IdAndOutlineRenderer`). It owns a `RenderTarget2D` (default 768×768, Color, Depth24, MSAA 4 if supported) and draws the preview model with a `BasicEffect` clone per part: 3 directional lights (key, fill, rim), the part's diffuse colour, ambient 0.25, and specular from roughness. There is a background gradient, a ground grid at Z = 0 (1 m cells, optional) and optional overlays: wireframe (a second pass with `FillMode.WireFrame`), normals (short lines), bounds box, and the pivot axis (X red, Y green, Z blue). The camera orbits (yaw, pitch, distance), auto-framed from the bounds and **Z up**. API:
- `SetModel(ModelDefinition, ModelBuildResult)`, `SetCamera(yaw, pitch, distanceScale)`, `SetOptions(PreviewOptions)`.
- `RenderIfDirty()`: called from the engine draw on the engine thread, only while the viewer is visible or a capture is pending. It sets `Dirty = false` and bumps `FrameId`.
- `GetViewProjection()` and `Pick(x, y) -> part name` (CPU ray against the build result's triangles), for the editor's selection and handles.
- `Highlight(partNames)`: these parts keep their colour, the rest are dimmed.
- `CaptureSheet(size)`: one image with front, right, top and iso in a 2x2 grid. Orthographic for the first three, with the size in metres along the edges, part names on the iso view (skipped for parts too small to label) and a 1.75 m figure outline beside the model. One picture is cheaper for an assistant than four. Draw the text onto the PNG on the CPU side, not with an engine font.
- `ReadPixels(byte[] bgra)` (GetData) and `CapturePng(view, size) -> byte[]` for named views `front`, `back`, `left`, `right`, `top`, `iso` (yaw 35, pitch 25) and `iso_back`.
It must restore all render state and the render target afterwards. Hook it into `Renderer` or `ScreenManager` **after** the main frame so it never changes the main image. Own and dispose the target the way `CLAUDE.md` describes for render targets.
**Verify:** a GPU check renders the crate and finds a non-background pixel in the centre and background pixels in the corners. Save `crate_iso.png` to the scratch/test output folder and attach it to PROGRESS.md.

### 2.3 Import (commit)
`GeneratedModelImporter.Import(spec json, ModelBuildResult) -> key`:
1. Pick the key (the spec's key or the slug of its name). If the key exists **and** is a generated model (its folder holds a `.omodel`), it is a **re-import**: keep the key, delete the old content with `AssetImporter.DeleteModelContent`, write the new files and import. Placed instances must pick up the new model. Find out how instances resolve their `ModelDefinition` (by key on load, `MainSceneLogic`), then re-point every entity whose model key matches and re-register it in the `MeshMaterialLibrary`. If the key belongs to a non-generated asset, append `_2`.
2. Write `GameObjects/Models/<key>/<key>.omodel` (the source, pretty-printed) plus the `.obj`/`.mtl` (task 1.4) into a temp folder, then call `AssetImporter.ImportFbx(objPath, key, ...)`.
3. After load, apply per-part roughness and metallic (MTL cannot carry them) by matching mesh-part names (task 0.2 findings) to spec materials, and set them on each part's `MaterialEffect`. The same code must run when `Assets.ReimportExistingModels` re-registers a generated model on boot: if `<key>.omodel` exists, re-apply them. A material with `"mat"` loads that `.mat` asset's values for those parts (use `MaterialAsset` loading; skip with a warning if it is missing).
**Verify:** import the crate, restart Anvil, and the `wooden_crate` key still exists with metal bands that look metallic. Place it, save the scene, reload, and it is still there. Re-import with a changed band colour: the placed instance updates without being deleted.

### 2.4 Bridge API
Add to `IEditorBridge` + `EditorBridge` (all engine work queued to the engine thread, as the other `Enqueue*` methods do):
```csharp
void EnqueueBuildModelPreview(string specJson, Action<ModelBuildReport> onCompleted);   // parse + build + set preview
void EnqueuePreviewExistingModel(string modelKey, Action<ModelBuildReport> onCompleted); // view any model key (stats only, no spec)
void SetModelPreviewVisible(bool visible);
void SetModelPreviewCamera(float yawDeg, float pitchDeg, float distanceScale);
void SetModelPreviewOptions(ModelPreviewOptions options);   // wireframe, normals, bounds, grid, pivot, highlighted parts
string PickModelPreviewPart(float x, float y);   // from the last build, null = background
bool TryGetModelPreviewFrame(ref int lastFrameId, byte[] buffer, out int width, out int height); // BGRA copy, false if unchanged
void EnqueueCaptureModelPreview(string[] views, int size, Action<IReadOnlyList<byte[]>> onPngs);
void EnqueueImportGeneratedModel(string specJson, Action<ModelImportReport> onCompleted);
string GetGeneratedModelSpec(string modelKey);   // the .omodel text, or null if not a generated model
```
`ModelBuildReport` / `ModelImportReport` are immutable records shaped like the build result JSON above (plus `key` / `error`). Raise the existing model-registry-changed event after an import.
**Verify:** a component check drives the bridge headlessly if the existing checks already do that for other `Enqueue*` calls; otherwise verify through Anvil in Phase 3.

---

## Phase 3: Anvil Model Editor tab

### 3.1 Workspace tab
Add `new WorkspaceTabViewModel("ModelEditor", "Model Editor")` to `AvailableWorkspacePanels`, with `IsWorkspaceModelEditorView` (also listed in the `NotifyPropertyChangedFor` attribute), and a `ModelEditorViewModel` (MVVM source generators, nullable enabled, like `GenerateMaterialViewModel`). Add the view `Views/ModelEditorView.axaml`. Call `SetModelPreviewVisible(true/false)` when the tab is shown or hidden. The view model holds a `SpecDocument` (1.6) and changes it **only** through operations.

### 3.2 Layout and viewing
- **Left: part tree.** Parts with a shape icon, name and colour swatch. Rename (F2), drag to reorder or into a group, hide while editing, and a right-click menu (Duplicate, Mirror X/Y, Array..., Group, Delete). Above it is the **shape palette**: one button per shape. A click adds the shape at a sensible size (0.5 m), `on` the top of the selected part.
- **Centre: preview.** An `Image` backed by a `WriteableBitmap`, refreshed by a `DispatcherTimer` (~30 Hz) that calls `TryGetModelPreviewFrame`, so only changed frames are copied. Right-drag orbits, middle-drag pans, the wheel zooms, F frames the selection, double-click on the background frames everything. Toolbar: Wireframe, Normals, Bounds, Grid, Pivot, Scale figure, and Front/Side/Top/Iso. Resize the engine target to the control, clamped to 256-1536, after resizing settles.
- **Right: properties of the selected part**, built from a table of the shape's fields (label, unit, limits), so a new shape needs no new XAML. Number fields accept a formula and show its value. With nothing selected it shows the model: name, pivot, smooth angle, `params` as sliders, materials (colour, roughness, metallic, optional `.mat`), triangles, size (W x D x H) and watertight yes/no.
- **Bottom:** the issues list (click = select the part and focus the field), then **Import as Asset** / **Re-import**, and **Place in Scene** (imports if needed, `EnqueueAddBasicEntity` in front of the editor camera, then switches to the Engine tab).
- **JSON pane:** hidden by default (toggle `{ }`). A monospace `TextBox` that sends one `replace` 400 ms after typing stops. Text that does not parse is shown as an error and never overwrites the document. Do not add packages.

### 3.3 Direct manipulation
- Click selects a part (`PickModelPreviewPart`), Ctrl+click adds, Esc clears.
- **Handles are drawn by Avalonia on top of the image**, using `GetViewProjection()`: this works because the preview is a picture, not a native window. Move (W), rotate (E), size (R). **Size changes the shape's real fields** (`size`, `radius`, `height`), not `scale`, and dragging a face keeps the opposite face in place. If the field is a formula, ask once whether to change the param or replace the formula.
- Snapping: 1 / 5 / 10 / 50 cm and 5 / 15 / 45 degrees, plus faces and centres of other parts, with a guide line. Alt turns snapping off. The current size is shown next to the cursor.
- **Profile editor** for `lathe`, `extrude` and `sweep`: a 2D canvas with the points on a grid. Click a segment to add a point, drag to move, Delete to remove, with the live 3D result beside it. A shape nobody can draw by hand in JSON becomes a 30-second job.
- Keys: Ctrl+Z / Ctrl+Y, Ctrl+D duplicate, Ctrl+C/V (also between documents), Delete, arrow keys nudge by the snap step.

### 3.4 Working with an assistant
- A strip shows who changed what last ("Claude: add 3 legs, 10 s ago") with an **Undo** button. Parts changed by someone else flash once.
- **History** lists the revisions with author and label. Clicking one goes back to it.
- If an MCP client opens or edits a document that is not on screen, its tab gets a dot. Never take focus away from someone who is working.

### 3.5 Entry points
- Assets panel right-click on a model: **Open in Model Editor**. A generated model loads its `.omodel`. Other models are view-only ("Imported model: not generated from a spec").
- Assets right-click > **New Model...** opens the tab with the template picker (Empty + the 6 samples, with pictures).
- The Window menu / workspace "+" menu lists Model Editor.

**Verify:** use `run-obsidian` (skill) or the Tester agent. **Without opening the JSON pane:** open the barrel sample, change its height with the slider, add a box on top, drag it, resize it, undo twice, edit the lathe profile, enter a negative radius and see it listed, fix it, Import, Place in Scene. Take screenshots. **[HUMAN]** sign-off on the look and the feel.

---

## Phase 4: MCP tools for models

Add `Editor/Anvil/Mcp/Tools/ModelTools.cs` (`[McpServerToolType]`), routed through `EditorAutomationService`, with contracts in `EditorMcpContracts.cs`. Follow the existing patterns exactly: `requestId` on writes, `McpException("CODE: message")` for errors, writes refused while read-only, and long work as an operation polled with `editor_get_operation`. Model documents are not part of the scene, so they use `docId` + `baseRevision` instead of `sceneGeneration`.

| Tool | ReadOnly | What it does |
|---|---|---|
| `models_get_schema` | yes | The format, operations and one example (from `Docs/Agent/Model_Authoring.md`, embedded as a resource so it ships with Anvil). Optional `topic` (`shapes`, `placing`, `operations`, `examples`) to keep answers short. |
| `models_list` | yes | Generated models, samples and open documents, with name, triangles and size, paged like `assets_list_models`. |
| `models_open` | no | From `{ "new": name }`, `{ "sample": key }`, `{ "modelKey": key }` or `{ "spec": {...} }`. Returns `docId`, `revision` and the report. Opens a tab in the background. |
| `models_get` | yes | The spec text of a `docId` or `modelKey`; optional `ids` for some parts only. |
| `models_edit` | no | `docId`, `baseRevision`, `ops` (task 1.6), `label`, optional `preview` (views). Returns the new revision, the report and, if asked, the pictures: **edit and look in one call**. `dryRun: true` only validates. |
| `models_preview` | yes | Pictures of a `docId`, any `modelKey`, or an inline `spec`. `views`: `sheet` (default), `front`, `back`, `left`, `right`, `top`, `iso`, `iso_back`. `size` 256-1024 (default 768), optional `highlight` (part names). Changes neither the scene nor files, so it works in read-only mode. |
| `models_import` | no | Imports or re-imports the document as an asset (operation; poll). Returns `modelKey` and the report. |
| `documents_undo` | no | `docId`, `steps` (default 1) or `toRevision`. Works for models and maps. |

Placing the model uses the existing `scene_create_object`, or a `place` node in a map.

**Images over MCP:** return PNGs as image content blocks (in the C# SDK 2.2.0, check `ImageContentBlock` / `DataContent` and how a tool returns mixed content: `IEnumerable<ContentBlock>` or `CallToolResult`), with the report as a text/JSON block next to them. If mixed content is impossible with `UseStructuredContent`, drop structured content for these tools only. Base64 adds a third, so keep the total under 3 MiB (the host cuts off at 4) and lower the size rather than fail. Fallback if images cannot be returned at all: write them to `%LOCALAPPDATA%/Anvil/Mcp/previews/<requestId>_<view>.png` and return the paths. Document whichever path you take.

**Reports are written for the next step:** always say what is wrong, where (`id` + field) and what would fix it. Never return the whole document after an edit.

Update `Docs/markdown/Editor_MCP.md` (tool count and table), the count in `McpChecks.cs`, and the tool descriptions. The descriptions are what an assistant reads, so state the units (metres), Z up, pivot `base`, and "call `models_get_schema` first".

**Verify:** with Anvil running and MCP enabled, from Claude Code: get the schema, open the barrel sample, send a broken edit (see the field path, and that nothing changed), make it 20 cm taller with one `set`, see the sheet, import it, place it, save. Then have a person move a part while the assistant edits another one, and check both changes survive. Record a summary in PROGRESS.md.

---

# Part B: Maps

## The `.omap` format (v1)

A map is a list of **nodes** in metres. This is a complete small map:

```jsonc
{
  "version": 1,
  "name": "Corner Shop",
  "seed": 7,                                  // scatter and other random choices; same seed = same map
  "levels": { "ground": 0, "upper": 3.2 },    // named floor heights
  "materials": {
    "brick": { "mat": "Materials/RedBrick.mat" },
    "tiles": { "color": "#C9C2B4", "roughness": 0.4 },
    "grass": { "color": "#4F6B35", "roughness": 0.95 }
  },
  "defaults": { "wallHeight": 3, "wallThickness": 0.2, "wall": "brick", "floor": "tiles" },
  "nodes": [
    { "id": "ground", "type": "terrain", "rect": [-30, -30, 30, 30], "cell": 1, "material": "grass",
      "features": [ { "kind": "hill", "at": [20, 18], "radius": 10, "height": 3 },
                    { "kind": "flatten", "rect": [-8, -6, 8, 6], "height": 0, "falloff": 3 } ] },

    { "id": "shop",    "type": "room", "rect": [-6, -4, 2, 4] },
    { "id": "storage", "type": "room", "rect": [ 2, -4, 6, 4] },     // shares a wall with "shop"

    { "id": "front_door", "type": "door",   "in": "shop", "wall": "south", "at": 0.5, "width": 1.2 },
    { "id": "back_door",  "type": "door",   "between": ["shop", "storage"], "at": 0.3 },
    { "id": "window",     "type": "window", "in": "shop", "wall": "west", "at": 0.5, "width": 2, "sill": 0.9, "height": 1.2 },

    { "id": "counter", "type": "place", "asset": "model:shop_counter", "in": "shop", "against": "north", "at": 0.3 },
    { "id": "lamp",    "type": "light", "in": "shop", "kind": "point", "height": 2.6, "radius": 7, "intensity": 8 },
    { "id": "street",  "type": "path",  "points": [[-30, -10], [30, -10]], "width": 5, "material": "asphalt_grey" },
    { "id": "trees",   "type": "scatter", "assets": ["prefab:Prefabs/Tree.prefab"], "rect": [-28, 8, 28, 28],
      "count": 40, "minDistance": 2.5, "scale": [0.8, 1.2], "avoid": ["shop", "storage", "street"] },
    { "id": "start",   "type": "spawn", "at": [0, -9], "facing": "north" }
  ]
}
```
(`asphalt_grey` is missing from `materials`, so this map reports an error with the exact path. It is here on purpose, as the first example in the authoring doc.)

### Nodes
Common fields: `id` (unique, `^[a-z0-9_]{1,48}$`), `type`, `name`, `level` (a name from `levels` or a height; default 0), `locked` (the editor and the operations refuse changes unless unlocked), `tags`, `components` (a list in the scene's component format, for example an `npc` or a script, checked against `ComponentRegistry`).

| type | main fields | makes |
|---|---|---|
| `room` | `rect` [x0,y0,x1,y1] or `outline` [[x,y],...], `height`, `wall`/`floor`/`ceiling` material, `ceiling: false` for open air, `walls` (which sides, default all) | floor, walls, ceiling |
| `wall` | `points`, `height`, `thickness`, `closed` | a free wall or fence line |
| `door`, `window`, `opening` | `in` + `wall` (`north`/`east`/`south`/`west`, or an index for outlines), or `between` [roomA, roomB], or `on` a wall node + `segment`; `at` 0..1 along the wall (or `offset` in metres); `width`, `height`, `sill`, optional `asset` for a frame or door | a hole in the wall, plus the asset |
| `floor` | `rect` or `outline`, `thickness` | a slab, platform or roof |
| `stairs`, `ramp` | `from` [x,y,z], `to` [x,y,z] or `rise` between two levels, `width`, `step` (default 0.18) | steps or a ramp, and the hole in the slab above |
| `block` | `size`, `at`, `rotate` | a plain box for blockouts and cover |
| `terrain` | `rect`, `cell` (0.5-4 m), `features` (`hill`, `ridge`, `valley`, `flatten`, `noise`), `slopeMaterial` + `slopeAngle`, `sculpt` (file with brush strokes) | a height-field ground |
| `path` | `points`, `width`, `smooth`, `flattenTerrain` | a road or path that follows the ground |
| `water` | `rect`, `surface` (Z), `depth` | a gameobject with the Water role and material |
| `place` | `asset`, `at` [x,y] or [x,y,z], or `in` a room with `against` a wall or `at` inside it; `rotate`, `scale`, `drop` (default true: rests on the floor or terrain below), `array` | one prop, or a row or grid of props |
| `structure` | `structure` (a `.structure` name), `at`, `rotate` | a destructible building |
| `scatter` | `assets` (optional weights), `rect`/`outline`, `count` or `density`, `minDistance`, `scale`, `alignToSlope`, `avoid` | many props |
| `light` | `kind` (`point`, `spot`, `sun`), `color`, `intensity`, `radius`, `angle`, `target`, `shadows` | a light |
| `zone` | `rect`, `height`, `script`/`components` | an invisible Static trigger volume |
| `spawn` | `at`, `facing`, `kind` (`player` or a free name) | a named marker; `player` is also where the walkability check starts |
| `group` | `at`, `rotate`, `children`, optional `use` (the ID of another group) | moves nodes together; `use` repeats a group elsewhere (row houses) |

`asset` is `model:<key>`, `prefab:<path>` or `cube`. `cube` takes `size` in metres, so nobody meets the "Cube is 2 m" trap. **An asset or `.mat` that does not exist is a warning, not an error:** the map gets a grey labelled box (1 m, or the node's `size`) or a grey material in its place. A map can be laid out before its models are made, and the box is replaced as soon as the model is imported.

### Rules that keep it simple
- **`rect` runs along the middle of the walls.** Two rooms that share an edge share **one** wall, and `between` cuts one hole. This is what makes "add a room next to the kitchen" easy to say and to draw.
- Walls turn corners with a mitre. At a T-junction the longer wall runs through and the other stops at its face, so no surfaces overlap (overlaps flicker and spoil lightmaps).
- A floor and the ceiling right under it, in the same height band, become one slab.
- `drop` looks at map geometry only (terrain, floors, blocks), so it works without physics and always gives the same answer.
- Limits: 2 000 nodes, 1 500 generated gameobjects (scatter items count), 512 x 512 terrain cells split into chunks of 64 x 64, 500 000 triangles, 1 km in each direction, 2 MB per file. These are errors that say what to reduce. Correct them after the measurement in 6.4.

### Map report
Like the model report (`ok`, `errors`, `warnings`, counts), with node `id`s, plus for each room its area, height, doors and what is `in` it. `rooms` is how an assistant "reads" a map without looking at a picture.

---

## Phase 5: Map compiler (engine, pure CPU, no GPU)

Code in `Engine/Maps/`, namespace `Engine.Maps`. It reuses `GenMesh`, the extrude shape, the material table and `SpecDocument` from Part A.

### 5.1 Parser and authoring doc
`MapSpec.cs`, `MapSpecParser.cs` (same error rules as 1.1) and `Docs/Agent/Map_Authoring.md`: examples first, then the tables above, then typical sizes (door 0.9 x 2.0 m, corridor 1.5 m, room height 2.7-3 m, step 0.18 m, road lane 3 m, cover 1.1 m high, player 1.75 m tall).
**Verify:** `Tests/Components/MapChecks.cs`: the shop above parses and reports exactly the missing material; a door in an unknown room reports `nodes[3].in` and suggests the closest ID.

### 5.2 Rooms, walls, openings, slabs, stairs
`MapCompiler.Compile(MapSpec) -> MapBuildResult`: a list of `MapObject { NodeId, Part, Mesh or AssetRef, Transform, Material, Components, Physics }`. Collect all wall segments first, merge the shared ones, resolve the junctions, then cut each wall into panels around its openings. **One object per node and surface** (`shop/walls`, `shop/floor`, `shop/ceiling`), because a gameobject has one Material component. A shared wall belongs to the first room in the file; if the rooms have different wall materials, each side gets its own. UVs are in metres, so `.mat` tiling keeps its real size.
**Verify:** two rooms sharing an edge give one wall; every wall is watertight; no two coplanar faces overlap; an opening bigger than its wall and two overlapping openings are errors; stairs make their hole and arrive exactly at the upper floor.

### 5.3 Terrain, paths, water, placing, scatter
Terrain height = features in order + sculpt strokes. The strokes live in `<map>.sculpt` (16-bit heights, same grid) and are applied last, so an assistant can change a hill without losing what a person sculpted. The slope material is chosen per triangle (hard edge; no blending in v1). Chunks share their border vertices and normals, so no seams show. Scatter uses its own seeded generator per node, so editing one node never moves another node's trees.
**Verify:** the same file always gives identical output (hash it); chunk borders match; `drop` rests on the terrain within 1 cm; `avoid` holds; `minDistance` holds.

### 5.4 Playability check
`MapCheck.Run(MapBuildResult) -> issues`, each with a severity, the `id`, a position and a suggestion:
- **Can a player get there?** Flood-fill a 0.25 m grid **per level** from the `player` spawn (radius 0.4 m, height 1.8 m, step 0.45 m), joined by stairs, ramps and terrain. Report rooms and zones that cannot be reached. Do not use `NavGrid` here: it only sees the topmost surface.
- Doors under 0.8 m wide or 1.9 m high, a prop blocking a door, a spawn inside geometry, props that overlap or float, a room without a door or light, stairs steeper than 40 degrees, terrain poking through a floor, holes a player can fall through at the map edge.
- NPCs under a roof or on a lower storey: "NPCs cannot navigate here (NavGrid sees only the topmost surface)".

**Verify:** a map with one fault of each kind reports each exactly once, and every template reports none.

### 5.5 Plan data
`MapPlan.Build(MapBuildResult, level)` returns 2D shapes per level: wall outlines, door arcs, window lines, floor areas, stairs with an arrow, prop footprints, light circles, zones, terrain contour lines, each with its node ID. The Map Editor and the plan pictures for assistants both draw this, so **both see the same map**.

### 5.6 Templates
`Engine/Content/Maps/Templates/`: `empty_ground`, `small_house` (2 floors), `corner_shop`, `arena` (cover and spawns), `street_block` (paths, structures, `use` groups), `island` (terrain, water, scatter). Use only assets in the repo. Add `.omap` and `.sculpt` to `Engine.csproj` the way `.structure` files are shipped.
**Verify:** each compiles with 0 errors, 0 warnings and a clean `MapCheck`.

---

## Phase 6: Maps in the engine

### 6.1 Scene link and loading
- `Scene.MapPath` and `SceneDocument.Map { Path, Hash }`; `BasicEntityRecord.MapNode` (`shop/walls`, `trees#17`), and the same field on lights. Write them only when set, so existing scenes do not change.
- `SceneSerialization.ReadFile` also reads and compiles the `.omap` (worker thread, CPU only). `SceneBuilder` uploads the meshes in its budgeted steps and registers them as `map:<map>/<node>/<part>` **before** building entities.
- `Assets` needs a way to **replace** a registered model (`RegisterModel` would append `_2`). During an async load the old and new scene may use the same map, so count users and free the models with the last one. Hide `map:` keys from the Assets panel and `assets_list_models`.
- If `Hash` differs from the file, synchronise after loading. If the `.omap` is missing, load what can be loaded and log a clear warning. **Refuse to overwrite the scene file in that state** unless the user confirms, because saving would drop the map geometry.

**Verify:** save, restart, load: identical, including after `--build`. Old scenes load and save byte-for-byte as before.

### 6.2 Synchronising with the scene
`MapSceneSync.Apply(scene, old, new)` on the game thread, comparing by `MapNode`:
- same → leave alone; changed → update **in place, keeping the gameobject ID**; new → create; gone → delete.
- Generated objects get: physics Static (triangle mesh), `LightmapStatic` for level geometry, a material component, and the node's `components`. **Components a person added in the Inspector stay.**
- Moving a generated prop or light with the viewport gizmo writes a `move` operation back to the map when the drag ends. Moving a wall that way snaps back with a hint to use the Map Editor. Deleting a generated object removes its node.
- **Detach from Map** (Hierarchy right-click) turns a generated prop into an ordinary gameobject and removes its node. For level geometry it is not offered.
- Changed geometry marks its baked lighting as stale. Say "Lighting needs a rebake" once instead of on every edit.
- Refuse edits during Play, as other scene edits are.

**Verify (`MapChecks`):** edit one door in the shop: only the touched wall is rebuilt and all IDs stay. A script field that points at a map prop still works after ten edits. A hand-added component survives.

### 6.3 Bridge API
```csharp
void EnqueueCreateMap(string template, string name, bool discardUnsaved, Action<MapReport> onCompleted); // new scene + map
void EnqueueAttachMap(string mapPath, Action<MapReport> onCompleted);      // add a map to the open scene
void EnqueueApplyMap(string mapJson, int revision, Action<MapReport> onCompleted); // compile off-thread, sync on the game thread
string CurrentMapPath { get; }
event Action<IReadOnlyList<MapGizmoEdit>> MapObjectsMoved;                  // gizmo write-back
void EnqueueCaptureView(ViewCaptureRequest request, Action<byte[]> onPng);  // task 6.5
```
While dragging, only the newest revision matters: drop older queued ones. Saving the scene also saves the `.omap`/`.sculpt` (write a temp file, then move it).

### 6.4 Measure
Build a test map near the limits. Record in PROGRESS.md: compile time, sync time for one changed wall (goal: under 50 ms), load time, frame time with 1 500 objects. If scatter is the bottleneck, merge scatter items without components per 32 m cell into one mesh. Adjust the limits to what was measured.

### 6.5 Scene pictures
`EnqueueCaptureView`: put the real editor camera at a given position/target (or `frame` a node), hide grid, gizmos and stats, wait until exposure settles (LookDev uses 90 frames; find a smaller number that is good enough), copy the back buffer as `LookDevCapture.AfterDraw` does, and restore everything. The viewport visibly jumps while this runs, so show "Capturing...". The engine must be drawing for this, so check what happens when the viewport is hidden or Anvil is minimised, and return a clear error if it cannot work.

---

## Phase 7: Anvil Map Editor tab

### 7.1 Tab and split view
Workspace tab `MapEditor`. **The plan is on the left and the live engine viewport on the right**, with a draggable splitter. The native viewport must not be re-parented: put `EngineViewport` in the right column and show it for both the Engine and Map Editor tabs. Do this first, because it carries the UI risk. If resizing misbehaves, fall back to full-width plan / full-width 3D with a Tab-key switch, and note it in PROGRESS.md.

A scene without a map shows two buttons: **New Map...** (template picker with plan pictures) and **Add a map to this scene**.

### 7.2 Plan canvas
`Controls/MapPlanCanvas.cs`: draws `MapPlan`. Wheel zooms at the cursor, middle-drag or Space+drag pans, F frames. Metre grid with rulers, room names and areas, the size of whatever is being drawn or dragged, and the position of the 3D camera (drag it to look around). A level picker shows the level below in grey. Selection is shared with the 3D viewport and the Hierarchy in both directions.

### 7.3 Tools (one key each, Esc returns to Select)
| Tool | How it works |
|---|---|
| Select (V) | Click, Ctrl+click, drag a box. Drag to move, corner and edge handles to resize a room. **Dragging a shared wall resizes both rooms**, and doors stay where they are along the wall. |
| Room (R) | Drag a rectangle; it sticks to the walls of neighbouring rooms. Typing `4 Tab 3 Enter` sets exact metres. Hold Shift for corner-by-corner outlines. |
| Wall (W), Floor (F), Path (P) | Click points, Enter or double-click to finish. |
| Door (D), Window (N) | Hover a wall to see it, click to place, drag along the wall. |
| Stairs (S) | Drag from the lower to the upper end; the length follows from the levels. |
| Place (A) | Pick from the asset palette (models, prefabs, structures, with search), click to place; keeps going until Esc. R turns by 45 degrees, props snap to walls. |
| Scatter (C) | Pick assets, draw an area, set the count. |
| Light (L), Zone (Z), Spawn (O) | Click or drag. |
| Terrain (T) | Brushes: raise, lower, smooth, flatten; size and strength on the wheel with Ctrl/Shift. One stroke = one undo step. |

Snapping: grid (0.1 / 0.25 / 0.5 / 1 m), wall ends, centres and alignment with neighbours, 15 degrees. Alt turns it off. Ctrl+Z/Y, Ctrl+D, Ctrl+C/V (also between maps), arrow keys, Delete. Dragging an asset from the Assets panel onto the plan places it.

### 7.4 Panels
- **Outline:** nodes grouped by level and room, with search, hide and lock.
- **Properties:** the table-driven panel from 3.2 for the selected node(s). Several selected nodes show the shared fields.
- **Issues:** errors, warnings and `MapCheck` results. Click to go to the place. Offer a one-click **Fix** only when the fix is certain (make the door 0.9 m wide, drop a floating prop).
- **Play from here:** right-click on the plan starts Play with the player at that point.
- History, author strip and JSON pane as in 3.2 and 3.4.

**Verify:** through `run-obsidian` or the Tester agent, **without the JSON pane**: a new map from `empty_ground`, two joined rooms, a door between them and one outside, a window, stairs to a second floor, five props, a hill, scattered trees, lights, a spawn. Undo and redo it all, save, reload, Play and walk through every door. Then the Player agent plays it. **[HUMAN]** someone who has not read this plan builds a two-room house within ten minutes. Note where they get stuck and fix that first.

---

## Phase 8: MCP tools for maps and scenes

`Editor/Anvil/Mcp/Tools/MapTools.cs`, same rules as Phase 4. A map belongs to the open scene, so map writes take `sceneGeneration` as well as `docId` + `baseRevision`.

| Tool | ReadOnly | What it does |
|---|---|---|
| `maps_get_schema` | yes | Format, operations, sizes and an example, with an optional `topic`. |
| `maps_list` | yes | Maps and templates, with size and node counts. |
| `maps_create` | no | New scene with a map from a `template` or `spec`. Fails with `UNSAVED_CHANGES` if the open scene is dirty, unless `discardUnsaved: true`. With `attach: true` it adds a map to the open scene instead. |
| `maps_get` | yes | `outline` (default: IDs, types, rooms with sizes and contents; short) or full `nodes`, filtered by `ids`, `type`, `level` or `rect`. |
| `maps_edit` | no | `ops`, `label`, optional `preview`, `dryRun`. Up to 200 operations per call. Returns the revision, the changed IDs, the report and new issues only. |
| `maps_preview` | yes | A labelled plan picture per level (node IDs, metre grid with coordinates, north arrow), optionally cut to a `rect` or `focus` node. Drawn from `MapPlan`, so it is quick and does not disturb the viewport. |
| `maps_check` | yes | Runs `MapCheck`. With `from`/`to` (points or IDs) it also returns whether a player can walk there and how far it is. |
| `scene_open` | no | Opens a scene inside `Content/Scenes`, with the same `UNSAVED_CHANGES` rule. Today an assistant cannot open one at all. |
| `scene_capture` | yes | A picture of the real scene from `position` + `target`, or framing an object or node (operation; poll). Works for every scene. |
| `assets_describe` | yes | Size in metres, pivot, triangles and type for up to 50 models, prefabs or structures. An assistant cannot arrange furniture without knowing how big it is. |

`documents_undo` (Phase 4) and `scene_save` also cover maps. Add the 2 m Cube warning to the description of `scene_create_object`.

**A good order for assistants** (put it in `maps_get_schema`): template or empty → rooms and levels → `maps_preview` → doors, windows, stairs → `maps_check` → `assets_describe`, then props → lights → `scene_capture` → fix → `scene_save`.

**Verify:** from Claude Code with no repo access: "Build a small two-storey inn with a bar, a kitchen, three bedrooms upstairs and a yard with trees." It must finish with a clean `maps_check` and a person must be able to walk through it. Then "move the kitchen to the other side and make the bar 2 m wider" must take no more than a few calls and leave everything else as it was. Repeat while a person decorates the yard. Record the number of calls, what went wrong and what was unclear. Fix the texts and reports first, before adding tools.

---

## Phase 9: Docs and polish

1. `Docs/Agent/Model_Authoring.md` and `Docs/Agent/Map_Authoring.md` (final): the workflow for assistants, modelling tips (big forms first, keep parts touching, a bevel of 1-2 cm on boxes reads well in the Source 2 look, real sizes: door 2.0 x 0.9 m, table height 0.75 m, chair seat 0.45 m, step 0.18 m), level tips (block out first, check walking before decorating), the limits, and when to use Blender instead.
2. `Docs/markdown/Model_Editor.md` and `Docs/markdown/Map_Editor.md`: user docs with a five-minute first model and first map, and the shortcut list.
3. `Docs/Agent/Repo_Map.md`: one entry per feature (files, tools, samples, docs). `Docs/Agent/Recipes.md`: "Create a 3D model", "Create a map", "Add a new shape", "Add a new map node type".
4. `Docs/markdown/Engine_Wiring.md`: spec → document → builder → preview/importer → Assets, and map → compiler → scene sync → gameobjects.
5. `Docs/markdown/Editor_MCP.md`: final tool table and count; remove what is no longer "future work".
6. `CHANGELOG.md`, the README version (MINOR bump per part delivered) and `ISSUES.md` for anything left open, as `CLAUDE.md` requires.

## Phase 10 (optional, only if asked): later improvements
- Thumbnails for model tiles in the Assets panel (`CapturePng("iso", 128)`, cached by spec hash).
- Bevel segments > 1, per-part generated materials (`"texgen": "rusty iron"`), and using one `.omodel` as a part of another.
- Automatic LOD: lower-segment variants and a LOD component on Place.
- Curved walls, pitched roofs, blended terrain materials, map geometry as destructible structures.
- NPC navigation on several storeys (`NavGrid` layers). Useful beyond maps, but a project of its own.
- Undo for ordinary scene edits (Inspector, gizmo, hierarchy), using the same history panel.
- Turning an existing scene's Cubes into a map.

# Part C: Texture painting for 3D models

**Status: built** (`PROGRESS.md` lists the gaps). Part C builds on Part A only. Keep the rules at the top of this file: a person never has to write JSON, edits stay small, everything can be undone, and a person and an assistant can paint the same model.

## What it is

Today a part has one flat colour. Part C adds **paint layers**: planks, grain, rust, worn edges, brush strokes, pixel art. Layers sit on top of the material's base colour, in order, and are baked into textures when the model is built. There are two styles, chosen per model:

| | `default` | `pixel` |
|---|---|---|
| Look | smooth and detailed | few big, sharp pixels in a fixed palette |
| `density` | 512 pixels per metre (64-1024) | 32 pixels per metre (8-64) |
| Layer edges | soft, blended | hard, every pixel is one palette colour, optional dither |
| Brush | round, size in cm, soft or hard | whole pixels |

![Both examples](examples/comparison.png)

## The two examples

Both are complete files with the **same shapes**, so only the paint differs. Use them as the reference for the look, as the first tests, and later as the shipped samples.

| | File | Texture | Shows |
|---|---|---|---|
| 1. Default | [`chest_default.omodel`](examples/chest_default.omodel) | [picture](examples/chest_default_texture.png) | planks, stretched noise as wood grain, rust that is rough and not metallic, worn edges, dirt from the ground up, a painted X, a keyhole |
| 2. Pixelated | [`chest_pixel.omodel`](examples/chest_pixel.omodel) | [picture](examples/chest_pixel_texture.png) | the same ideas with a 15-colour palette and dither, one-pixel outlines, a skull and a lock drawn as rows of characters |

The pictures come from [`paint_prototype.py`](examples/paint_prototype.py) (boxes only, its own light). It is the reference for what each layer does. The engine must match its **look**, not its exact pixels. The files parse in today's editor, which ignores the paint with "unknown field" warnings.

## The format

```jsonc
"texture": { "style": "pixel", "density": 32, "seed": 4, "dither": 0.35, "palette": ["#1B120C", "..."] },
"materials": {
  "wood": { "color": "#7E5230", "roughness": 0.85, "paint": [ /* layers for every part that uses "wood" */ ] }
},
"parts": [ { "name": "lid", "paint": [ /* more layers, only on this part, on top of the material's */ ] } ]
```

Fields every layer has: `id` (unique in its list), `kind`, `face` (default `all`), `rect` [x0,y0,x1,y1] (limits it to part of the face), `opacity`, `hidden`, and optional `roughness` and `metallic`, which are painted with the same shape as the colour.

| kind | fields | for |
|---|---|---|
| `fill` | `color` | areas, borders |
| `gradient` | `from`, `to` (may have alpha), `direction` (`up`, `right`) | ground dirt, fades |
| `stripes` | `width`, `along` (`x`/`y`), `colors`, `gap`, `gapColor` | planks, bricks without offset, awnings |
| `noise` | `color`, `scale` (m), `stretch` [x,y], `threshold` | grain, dirt, rust, moss |
| `edges` | `color`, `width` (m), `breakup` 0..1 | worn or outlined edges |
| `stroke` | `points` [[x,y],...], `color`, `size` (m), `hardness` | lines, marks, keyholes |
| `pixels` | `rows` (strings), `colors` {char: colour}, `at` [x,y] | pixel art an assistant can write and read as text |
| `brush` | `files` {face: file} | what a person painted by hand (12.3) |

- **Faces** are the part's own sides before rotation: `front`, `back`, `left`, `right`, `top`, `bottom`, `all`, and `side` for the curved side of round shapes. Same words as `on`.
- **Positions on a face** (`points`, `rect`, `at`) run 0..1 from the **lower left as you look at it from outside**, so nothing is ever mirrored. Lengths (`size`, `width`, `scale`) are metres, so grain keeps its size when a part grows.
- **Copies** made with `array`, `radialArray` or `mirror` share the texture of their original. A mirrored copy shows mirrored writing; warn when a mirrored part has a `pixels` or `brush` layer.
- Without `texture` and without any `paint`, a model builds exactly as today.
- Limits: 16 layers per list, 64 x 64 per `pixels` layer, 64 palette colours, 2048 x 2048 texture. If the paint does not fit, lower the density for the whole model and say so in a warning.

## Verified facts for this part

- **Every surface sampler filters.** `Gbuffer.fx` and `Forward.fx` sample albedo anisotropically, so a 72-pixel texture would be a blur. Design: **enlarge pixel textures by a whole number with nearest-neighbour when saving** (72 → 1152). Pixels stay sharp in every pass without touching a shader.
- `Engine/Renderer/Lighting/LightmapUnwrap.cs` already cuts a mesh into flat charts that never overlap (CPU, deterministic, coordinates in model units) and gives the source vertex of each new vertex. It ignores the **sign** of the normal, so half of its charts are mirrored: turn them with the `FACES` table in the prototype.
- Vertices have one UV set (`VoxelVertex`), and lightmaps use their own unwrap. A painted part can therefore swap its metre UVs for texture UVs. It then no longer tiles.
- `ObjWriter` writes `1 - V`. `AssetImporter.ImportFbx` copies images beside the OBJ, and `ClassifyTexture` knows the endings `_BaseColor`, `_Roughness`, `_Metallic`, `_Normal`.
- The texture build has `ColorKeyEnabled=True` with magenta (255,0,255) and `PremultiplyAlpha=True`: that exact magenta becomes transparent. Write opaque images and shift that one colour by 1.
- `GeneratedModelFactory.ApplyMaterials` gives generated models their materials after an import **and** on every start. Textures must be bound there.
- The G-buffer has techniques for albedo + roughness and albedo + roughness + metallic without a normal map.
- `ModelPreviewRenderer` shows `AlbedoMap` with `LinearWrap`, but knows only one roughness and metallic value per part.
- `set` replaces a whole list. Editing one layer needs its own operation (11.1).

---

## Phase 11: Layers and baking (engine, CPU)

### 11.1 Parser and operation
Extend `ModelSpec`/`ModelSpecParser` (same error rules: exact path, "did you mean"). In the `pixel` style, colours outside the palette are a warning that names the nearest one. Add the operation `layer`: `target` (part name or `material:<name>`), `action` (`add`, `set`, `remove`, `move`), `id`, `fields`, `index`. `rename` and `duplicate` keep working.
**Verify (`PaintChecks.cs`):** both examples give 0 errors and 0 warnings. A `rows` list with uneven lengths and an unknown character each report their path. Undoing a `layer` operation restores the exact text.

### 11.2 Texture layout
`PaintLayout.Build(...)`: charts from `LightmapUnwrap` for flat shapes, turned upright. For the curved side of `cylinder`, `cone`, `capsule`, `lathe`, `torus` and `sweep`, use one unrolled chart from the shape's own UVs. `Shapes.cs` already gives those faces unrolled UVs (`PolyMesh.Uvs`, in metres); caps have none and use the flat charts. Pack by height into rows with 4 pixels of padding (1 in `pixel`), and fill the padding with the border colour so mipmaps do not bleed. In `pixel`, chart sides are a whole number of pixels.
**Verify:** no overlaps; every triangle lies inside its chart; the same spec gives the same layout; a round trip face → texture → face is within half a pixel; `front` and `back` are both readable, not mirrored.

### 11.3 Painter
`ModelPainter.Bake(ModelSpec, PaintLayout) -> base colour, roughness, metallic`, pure CPU, rows in parallel, on a worker thread. Port each layer kind from the prototype. The random seed comes from `seed` + layer id + face, so changing one layer never changes another. In `pixel`, quantise to the palette last. Mix colours as the prototype does (plain sRGB values), so numbers mean the same in both styles. Cache per part, keyed by its layers and size.
**Goals:** full bake of the default chest under 150 ms; one changed part under 30 ms.
**Verify:** identical bytes on two runs; the pixel chest contains only palette colours; roughness inside a rust spot differs from the iron around it; both pictures match the prototype side by side. **[HUMAN]** sign-off on the look.

## Phase 12: Showing, importing, painting by hand

### 12.1 Preview
Create the textures in `GeneratedModelFactory` (with mipmaps, disposed with the model). The preview uses `PointClamp` for `pixel` and shows base colour; add the views `texture` (the flat layout with part names) and `texture_grid`. The plain preview cannot show rust as rough next to shiny iron. Say so in the docs instead of writing a second renderer.

### 12.2 Import
Write `<key>_BaseColor.png`, `_Roughness.png` and `_Metallic.png` next to the OBJ, enlarged for `pixel` to at least 1024. Bind them in `ApplyMaterials`, at import and at start. On a re-import, unload the old textures too, or the content manager returns the cached ones. A material with both `.mat` and `paint`: use the `.mat` values as the base and warn that its textures are not used on painted parts.
**Verify (`--graphics`):** import both chests, restart, re-import with one changed colour: the placed chest changes. Pixel edges are sharp in a `scene_capture` from 1 m and calm from 20 m. Physics, shadows and a lightmap bake still work. The game build ships the textures.

### 12.3 Painting in the editor
A **Paint** button in the Model Editor switches to paint mode. The part tree gives way to the layer list, and Properties shows the layer or the brush.
- **Layers:** add from pictures of ready-made ones (Planks, Rust, Dirt, Worn edges, Outline...), drag to reorder, hide, opacity, and "This part / Whole material".
- **Tools:** Brush (B), Eraser (E), Fill a face (G), Line (L), Pick a colour (I, or hold Alt), size with `[` and `]`, X to mirror strokes left/right. Right-drag still orbits. In `pixel`, the brush is whole pixels, with a pixel grid and the palette as swatches.
- **Paint on the model or on the flat texture** beside it; both update live. Extend `Pick` to return part, face and position on the face. Interpolate fast strokes so they leave no gaps, and carry strokes across edges from the 3D hit points.
- **Storage:** strokes go into a `brush` layer with one PNG per face in `<key>.paint/`, **named by the hash of its content and never overwritten**. Undo is then just the old JSON pointing to the old file. One stroke = one operation, written on release. Delete unused files only when closing a saved document. Until the first save they live in the recovery folder. Import, and the shipped `.omodel`, need this folder too.
- When a painted part is resized, stretch its images in `default`. In `pixel`, keep the pixels and add or cut at the edges.
- While drawing, re-bake only the touched face and upload only that rectangle. **Goal:** the stroke follows the mouse at 30 frames per second.
- `texture` settings (style, density, palette, dither) appear when nothing is selected. Switching the style asks first if there are `brush` layers, because they are resampled.

**Verify (Tester agent, then [HUMAN]):** paint both looks from the plain crate without the JSON pane: planks, an outline, a sign on the front by hand, undo three strokes, save, restart, import.

## Phase 13: Assistants, samples, docs

- **No new MCP tools.** `models_edit` takes the `layer` operation, and `models_preview` gets the views `texture` and `texture_grid` (pixel coordinates and face names, needed to place pixels). `models_get` lists `brush` layers by name, without image data. Add the topics `painting` and `pixel_art` to `models_get_schema`, each with one of the chests cut down to the essentials.
- Ship both chests in `Content/ModelSpecs` with pictures in the template picker. Add three palettes (wood and iron, nature, 16 general colours) and the ready-made layers as a data file that people can extend.
- Update `Model_Authoring.md`, `Model_Editor.md`, `Engine_Wiring.md`, `Repo_Map.md`, `Editor_MCP.md`, the changelog and the version (MINOR).

**Verify:** from Claude Code without repo access: "Paint the table as old pine with a dark stain on top" and "Make a 16-pixel-style mushroom with a face". Each within five calls, and a person can then paint over the result without losing it.

### Later, only if asked
Normal maps from a height value per layer, real nearest-neighbour sampling (saves texture memory), layers from the texture generator (`Tools/TexGen`), text layers, texture painting on imported FBX models, animated textures.

---

## Risks and what to do

| Risk | Mitigation |
|---|---|
| In-memory models do not draw correctly in the deferred path, and Part B needs that | `VoxelVertex` already works there. Spike 0.2 point 5 and task 2.1 prove it before anything is built on top. |
| The OBJ importer swaps axes or the winding | Settled by spike 0.2 before any writer code. |
| Mesh-part names do not survive mgcb, so per-part roughness cannot be matched | Fall back to matching by material order (MTL order = part order). Write down which one works in PROGRESS.md. |
| Re-import breaks placed instances | Task 2.3 makes this explicit. Test it before Phase 3. |
| The readback stalls the GPU | Read back only when dirty and only while the tab is visible. The size is capped at 1536 x 1536. |
| A spec from an assistant is huge or hostile | Hard limits, checked before building. No code execution. File references (`mat`, `asset`, `structure`, `sculpt`) must be Content-relative, without `..`; map paths are checked like scene paths (`ValidateAutomationScenePath`). |
| Saving a scene drops map geometry because its models are not registered | 6.1 registers them first and refuses to overwrite in the broken state. Test this case. |
| A person and an assistant overwrite each other | Operations on items, conflict only on the same item, and undo for both (1.6). |
| The split view upsets the native viewport | 7.1 comes first in its phase and has a fallback. |
| Wall junctions at odd angles make bad geometry | Right angles are the tested main case. Other angles get a mitre limit, then a plain butt joint and a warning. |
| Pixel art looks blurry in the engine | Enlarged when saving (12.2), checked with a picture of the real scene. |
| Hand painting is lost when a part changes size or on undo | One image per face, files never overwritten, resize rules in 12.3. Test all three. |
| Baking makes editing slow | Cache per part, bake on a worker, show the last texture until the new one is ready. Shape edits must never wait for paint. |
| Part B grows without end | Each phase is useful alone. After Phase 6 maps work from files, after 7 for people, after 8 for assistants. Stop there; the rest is Phase 10. |

## Definition of done
**Models.** An assistant connected to the Anvil MCP, with no repo access, can read the schema, build "a wooden market stall with a striped awning" with small edits, see it, fix its proportions in two or three rounds, import it, place it and save. A person can make the same stall in the Model Editor without touching JSON.

**Maps.** An assistant can build the inn from Phase 8 and change it on request. A person can build the house from Phase 7 without touching JSON. Both can work on the same map at once, and each can undo the other's step.

**Painting.** Both chests look like their pictures in the engine. A person can paint each look by hand, and an assistant can do it with layers. Models without paint are unchanged.

**All** survive an editor restart and a standalone build. Existing scenes are unchanged. `dotnet run --project Tests\Components\Components.csproj` passes (and `--graphics` for the GPU checks; `ISSUES.md` lists an older failure in the pause menu check that stops that run early).
