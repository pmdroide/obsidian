# Model Generation + Model Viewer: Implementation Plan

> **How to use this document.** It is written for an implementing agent (Sonnet). Do the tasks **in order, one at a time**. Each task lists its goal, the files to touch, the spec, how to verify it and when it is done. Do not move to the next task until the current one is verified. Record progress in `Docs/Research/ModelGen/PROGRESS.md` (create it in task 0.1). **[HUMAN]** marks a step that needs a person, such as a visual sign-off. If a "verified fact" below turns out to be wrong, stop, write what you found in PROGRESS.md and adapt the smallest part of the plan. Do not redesign.

## Goal

Let an AI assistant (Claude, Codex, or any MCP client) **create 3D models for Obsidian by writing a small, readable JSON model spec**. It can then look at the result, fix it and import it as a normal model asset. People get the same workflow in the Anvil editor through a new **Model Viewer** tab.

The loop we want:

1. The AI writes or edits a `.omodel` spec (primitives, lathes, extrusions, raw meshes, materials).
2. The engine **builds the mesh in memory** (milliseconds, no mgcb) and shows it in the Model Viewer.
3. The AI asks for **preview images from several angles** (returned as images over MCP) and reads back the stats: triangles, size in metres, open edges, warnings.
4. It iterates on the spec until the model looks right.
5. **Import** writes `GameObjects/Models/<key>/<key>.obj` + `.mtl` + the source `.omodel`, then reuses the existing `AssetImporter` path. The model becomes a normal model key: it is saved in scenes, re-registered on boot and shipped in builds.

Out of scope: skinned or animated models, UV unwrapping of arbitrary meshes, boolean/CSG operations, sculpting, AI text-to-3D networks. For organic or detailed hero assets, Blender MCP (`Docs/Agent/Blender.md`) stays the tool. This feature is for props, architecture pieces, blockouts and kit pieces.

## Design decisions (already made; do not reopen)

| Decision | Choice | Why |
|---|---|---|
| Authoring format | Declarative JSON spec (`.omodel`), not code | An MCP client can send it, it is safe to run (no code execution), deterministic, easy to diff, and readable by the next AI that edits it. |
| Where meshes are built | C# in the engine (`Engine/Recources/ModelGeneration/`) | The engine needs it in memory for preview. Tests in `Tests/Components` can call it directly. No Python dependency. |
| Persisted format | OBJ + MTL written next to the source spec, imported through the existing `AssetImporter`/mgcb path | That path already gives persistence, boot re-registration (`Assets.ReimportExistingModels`), deletion and shipping. The vase (`GameObjects/Vase/Source/generate_vase.cs`) is precedent: generated OBJ, Z-up, metres, base at the origin. |
| Viewer rendering | An engine-side offscreen render target (simple lit clay/colour shading), read back and shown in an Avalonia `Image` | No second HWND or GraphicsDevice, and it works while the main viewport is busy. The same code produces the PNGs returned over MCP. Full-quality look: "Place in Scene", or a `LookDevCapture` shot. |
| AI entry point | New MCP tools in `Editor/Anvil/Mcp/Tools/` following the `materials_generate` pattern | The MCP server, auth, read-only policy and operation polling already exist. |
| Coordinates | Z up, metres, right-handed. Rotations are in degrees. | Matches the engine (`CLAUDE.md`: Z up, gravity -Z). |

## Verified facts about the repo (checked when this plan was written)

- `Engine/Recources/AssetImporter.cs`: `ImportFbx(sourceModelPath, requestedKey, out textures)` accepts `.obj`. It copies the file and its sibling textures to `GameObjects/Models/<key>/`, appends an mgcb block (`FbxImporter` + `ModelProcessor`, `GenerateTangentFrames=True`, no rotation, `Scale=1`), runs mgcb, loads the result and calls `Assets.RegisterModel`. `DeleteModelContent(key)` removes it again. It must run on the engine thread.
- `Assets.RegisterModel(key, ModelDefinition)` appends `_2`, `_3` ... when a key is taken. `Assets.FindModel(key)` resolves both built-in and dynamic keys. `Assets.UnregisterModel(key)` exists. `Assets.ReimportExistingModels` re-registers every `GameObjects/Models/<key>/<key>.xnb` on boot.
- `ModelDefinition(Model model, BoundingBox box)` exists for models built in memory (`AssetPath` stays null).
- `Assets.BindEmbeddedTextures` / `ProcessModel` turn each mesh part's `BasicEffect` into a `MaterialEffect` and copy `DiffuseColor`. MTL `Kd` therefore survives as a per-part colour. Roughness and metallic are **not** carried by MTL.
- `IEditorBridge` already has `EnqueueImportModel`, `EnqueueDeleteModelAsset`, `IsDeletableModel`, `GetModelAssetPath`, and a model-registry-changed event. Anvil refreshes its Assets panel from it (`MainWindowViewModel.cs` ~line 1498).
- MCP tools live in `Editor/Anvil/Mcp/Tools/EditorReadTools.cs` and `EditorWriteTools.cs`. They are routed through `Editor/Anvil/Mcp/EditorAutomationService.cs`, and the contracts live in `EditorMcpContracts.cs`. Long jobs return an `EditorOperationStatus` that the client polls with `editor_get_operation` (see `materials_generate`). Writes need `requestId` and the read-only policy turned off.
- Workspace tabs: `MainWindowViewModel.AvailableWorkspacePanels` + `IsWorkspace*View` properties + `MainWindow.axaml`. The MCP tab (`Kind = "Mcp"`) is a good template.
- `Engine/Logic/LookDevCapture.cs`: `Engine.exe --scene <scene> --shot out.png [--camera ...]` renders a full-quality screenshot.
- `IdAndOutlineRenderer` already does `RenderTarget2D.GetData`, so readback works on this device.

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

**Done when:** all four answers are in PROGRESS.md, with a screenshot.

### 0.3 Spec schema document
Write `Docs/Agent/Model_Authoring.md` (agent-facing) from the schema below. It is the contract that AIs read. Keep it short, with examples first.

---

## The `.omodel` spec (v1)

```jsonc
{
  "version": 1,
  "name": "Wooden Crate",          // display name; key = slug ("wooden_crate") unless "key" is given
  "key": "wooden_crate",           // optional; ^[a-z0-9_]{1,48}$
  "pivot": "base",                 // base (bbox bottom centre at origin, default) | center | origin (keep as authored)
  "smoothAngle": 30,               // default auto-smooth angle in degrees; 0 = flat everywhere, 180 = smooth everywhere
  "materials": {
    "wood":  { "color": "#8A5A32", "roughness": 0.8, "metallic": 0.0 },
    "metal": { "color": "#9A9A9A", "roughness": 0.35, "metallic": 1.0, "mat": "Materials/Iron.mat" }
  },
  "parts": [
    { "name": "body", "shape": "box", "size": [1, 1, 1], "position": [0, 0, 0.5], "material": "wood", "bevel": 0.02 },
    { "name": "band", "shape": "box", "size": [1.02, 1.02, 0.08], "position": [0, 0, 0.15], "material": "metal",
      "array": { "count": 2, "offset": [0, 0, 0.7] } },
    { "name": "leg",  "shape": "cylinder", "radius": 0.04, "height": 0.6, "segments": 12,
      "position": [0.4, 0.4, 0.3], "mirror": ["x", "y"] },
    { "name": "group", "position": [0, 0, 1], "rotation": [0, 0, 45], "children": [ /* parts */ ] }
  ]
}
```

### Common part fields
`name` (string, unique after array/mirror expansion; generated copies get `_1`, `_2`...), `shape`, `position` [x,y,z] (default 0), `rotation` [x,y,z] in degrees (applied X, then Y, then Z, about the part's own origin), `scale` [x,y,z] (default 1), `material` (key into `materials`; default `"default"` = mid grey, roughness 0.6), `smoothAngle` (override), `uvScale` (metres per UV unit, default 1; used by box-projected UVs), `array` `{count, offset:[x,y,z], rotation:[x,y,z]}`, `radialArray` `{count, axis:"z", angle:360}`, `mirror` (list of `"x"`,`"y"`,`"z"`: mirrors about the parent origin and fixes the winding), `children` (a group; a part with `children` and no `shape` is a pure transform node).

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
At most 200 parts after expansion, 200 000 triangles in total, 10 000 vertices per `mesh` part, a file of 1 MB, and segments between 3 and 128. Every number must be finite. Every size must be > 0 and ≤ 1000 m.

### Build result (returned to the UI and over MCP)
```jsonc
{ "ok": true, "key": "wooden_crate", "triangles": 1240, "vertices": 980,
  "bounds": { "min": [-0.51,-0.51,0], "max": [0.51,0.51,1.0], "size": [1.02,1.02,1.0] },
  "parts": [ { "name": "body", "material": "wood", "triangles": 44 } ],
  "materials": ["wood", "metal"],
  "openEdges": 0,                     // 0 = watertight (needed by Breakable / Liquid)
  "errors":   [ { "path": "parts[2].radius", "message": "must be > 0" } ],
  "warnings": [ "parts[4] 'leg_1' overlaps 'leg' exactly (duplicate mirror?)", "model is 12 m tall: did you mean centimetres?" ] }
```
Error paths are JSON paths, so an AI can fix exactly the right field.

---

## Phase 1: Mesh builder (engine, pure CPU, no GPU)

All new engine code goes in `Engine/Recources/ModelGeneration/` (keep the `Recources` spelling), namespace `Engine.Recources.ModelGeneration`. Follow the older Engine style (nullable disabled).

### 1.1 Spec model + parser
`ModelSpec.cs`: POCOs for the spec. `ModelSpecParser.cs`: `System.Text.Json` with comments and trailing commas allowed and case-insensitive names. It collects **all** errors with JSON paths instead of throwing on the first one. Unknown fields become warnings. Unknown shapes become errors.
**Verify:** checks in `Tests/Components/ModelGenChecks.cs` (register them like `TexGenChecks.cs`): a valid spec parses, and a broken spec reports `parts[1].size` with a useful message.

### 1.2 `GenMesh` + shape generators
`GenMesh.cs`: positions, normals, UVs, triangle indices (counter-clockwise from outside, as task 0.2 found), material name and part name. `Shapes/*.cs`: one static builder per shape. Each one emits **hard edges as split vertices** using the part's `smoothAngle` (compute face normals, then for each vertex average only the faces within the angle).
**Verify (ModelGenChecks):** for each shape, the triangle count matches the formula. Closed shapes (box, closed cylinder, sphere, capsule, torus, closed lathe, extrude) have **0 open edges** after welding positions. All normals have unit length and point outward: the dot product of the normal with (face centroid − shape centre) > 0 for convex shapes. The bounds match the parameters within 1e-4.

### 1.3 Transforms, arrays, mirror, groups, pivot
`ModelBuilder.Build(ModelSpec) -> ModelBuildResult` (meshes grouped by material + stats + errors/warnings). A mirror flips the winding. The pivot is applied last. Warnings: total size > 50 m or < 1 cm ("units?"), exact duplicate parts, and parts entirely below Z = 0 when the pivot is `base`.
**Verify:** a mirrored part is still outward-facing (0 inside-out faces). An array of 4 gives 4× the triangles. The pivot `base` puts min Z at 0.

### 1.4 OBJ/MTL writer
`ObjWriter.Write(result, dir, key)` writes `key.obj` with a header comment (generated by Obsidian ModelGen, Z up, metres), `mtllib`, one `o` per part, `usemtl` per material, `v`/`vt`/`vn`/`f`, and invariant culture with 6 decimals. It writes `key.mtl` with `Kd` from each material colour. The write is atomic: write to a temp file, then move it.
**Verify:** writing then re-reading the OBJ with a tiny parser in the check gives the same vertex and triangle counts.

### 1.5 Sample specs
Add `Engine/Content/ModelSpecs/` with 6 samples that double as AI examples: `crate`, `table`, `barrel` (lathe), `lamp_post` (cylinder + sweep arm + sphere), `stairs` (array), `window_frame` (extrude with a hole). Do **not** add them to Content.mgcb (they are source, not content). Make sure `Engine.csproj` does not ship them unless the project already copies Content wholesale; check how `.mat` files are shipped and mirror that.
**Verify:** each sample builds with 0 errors and 0 warnings in ModelGenChecks.

---

## Phase 2: Engine runtime (preview model, renderer, import)

### 2.1 In-memory GPU model
`GeneratedModelFactory.CreateModel(GraphicsDevice, ModelBuildResult) -> ModelDefinition`. It builds `VertexPositionNormalTexture`, or the vertex format the deferred G-buffer expects. **Check** the vertex declaration of an imported OBJ's mesh parts first, because the G-buffer shaders need tangents and binormals (`GenerateTangentFrames=True`). If tangents are required, compute them (UV-based, fall back to an arbitrary perpendicular) and use a custom vertex declaration that matches the content pipeline's element order. It creates one `ModelMesh` per part with `MaterialEffect`s (`Assets.MakeMaterial(color, roughness, metallic)`) and uses the `ModelDefinition(Model, BoundingBox)` constructor. Dispose old buffers when the preview is replaced.
**Verify:** a GPU check (`--graphics` mode of Tests/Components) builds the crate and draws it into a render target without exceptions.

### 2.2 `ModelPreviewRenderer`
`Engine/Renderer/Helper/Editor/ModelPreviewRenderer.cs` (or next to `IdAndOutlineRenderer`). It owns a `RenderTarget2D` (default 768×768, Color, Depth24, MSAA 4 if supported) and draws the preview model with a `BasicEffect` clone per part: 3 directional lights (key, fill, rim), the part's diffuse colour, ambient 0.25, and specular from roughness. There is a background gradient, a ground grid at Z = 0 (1 m cells, optional) and optional overlays: wireframe (a second pass with `FillMode.WireFrame`), normals (short lines), bounds box, and the pivot axis (X red, Y green, Z blue). The camera orbits (yaw, pitch, distance), auto-framed from the bounds and **Z up**. API:
- `SetModel(ModelDefinition, ModelBuildResult)`, `SetCamera(yaw, pitch, distanceScale)`, `SetOptions(PreviewOptions)`.
- `RenderIfDirty()`: called from the engine draw on the engine thread, only while the viewer is visible or a capture is pending. It sets `Dirty = false` and bumps `FrameId`.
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
void SetModelPreviewOptions(ModelPreviewOptions options);   // wireframe, normals, bounds, grid, pivot
bool TryGetModelPreviewFrame(ref int lastFrameId, byte[] buffer, out int width, out int height); // BGRA copy, false if unchanged
void EnqueueCaptureModelPreview(string[] views, int size, Action<IReadOnlyList<byte[]>> onPngs);
void EnqueueImportGeneratedModel(string specJson, Action<ModelImportReport> onCompleted);
string GetGeneratedModelSpec(string modelKey);   // the .omodel text, or null if not a generated model
```
`ModelBuildReport` / `ModelImportReport` are immutable records shaped like the build result JSON above (plus `key` / `error`). Raise the existing model-registry-changed event after an import.
**Verify:** a component check drives the bridge headlessly if the existing checks already do that for other `Enqueue*` calls; otherwise verify through Anvil in Phase 3.

---

## Phase 3: Anvil Model Viewer tab

### 3.1 Workspace tab
Add `new WorkspaceTabViewModel("ModelViewer", "Model Viewer")` to `AvailableWorkspacePanels`, with `IsWorkspaceModelViewerView` (also listed in the `NotifyPropertyChangedFor` attribute), and a `ModelViewerViewModel` (MVVM source generators, nullable enabled, like `GenerateMaterialViewModel`). Add the view `Views/ModelViewerView.axaml`. Call `SetModelPreviewVisible(true/false)` when the tab is shown or hidden.

### 3.2 Layout
- **Left (resizable, ~40%): spec editor.** A monospace `TextBox` (AcceptsReturn, AcceptsTab, wrap off). Use AvaloniaEdit only if Anvil already references it; do not add new packages. Above it: **New** (from a template picker with the 6 samples), **Open .omodel**, **Save**, **Rebuild** (Ctrl+Enter) and an **Auto** toggle (rebuild 400 ms after typing stops). Below it, an errors/warnings list: clicking an entry moves the caret to that JSON path if that is easy, otherwise it only shows the path.
- **Centre: preview.** An `Image` backed by a `WriteableBitmap` that is refreshed by a `DispatcherTimer` (~30 Hz) calling `TryGetModelPreviewFrame`, so only changed frames are copied. Left-drag orbits, middle-drag or Shift-drag pans if you add pan (optional), the wheel zooms, and double-click re-frames. Toolbar toggles: Wireframe, Normals, Bounds, Grid, Pivot, plus view buttons Front/Side/Top/Iso. Resize the engine target to the control size, clamped to 256–1536, after resizing settles.
- **Right: info.** Key, triangles, vertices, size in metres (W × D × H), watertight yes/no, a parts list (name, material, triangles; clicking one highlights it if cheap, otherwise skip) and a materials list with colour swatches.
- **Bottom bar:** **Import as Asset** (and **Re-import** when the key exists and is generated), **Place in Scene** (imports if needed, then `EnqueueAddBasicEntity(key, position in front of the editor camera)`, then switches to the Engine tab), and **Open in Scene View**.

### 3.3 Entry points
- Assets panel right-click on a model: **View in Model Viewer**. For a generated model it loads the `.omodel` into the editor. For other models it is view-only (the spec pane is disabled and shows "Imported model: not generated from a spec").
- Assets right-click > **New Model...** opens the tab with the template picker.
- The Window menu / workspace "+" menu lists Model Viewer.

**Verify:** run `run-obsidian` (skill) or the Tester agent: open the tab, load the barrel sample, orbit, toggle wireframe, introduce an error (a negative radius) and see it listed, fix it, Import, Place in Scene. Take screenshots. **[HUMAN]** sign-off on the look and the layout.

---

## Phase 4: MCP tools (the AI-facing surface)

Add `Editor/Anvil/Mcp/Tools/ModelGenTools.cs` (`[McpServerToolType]`), routed through `EditorAutomationService`, with contracts in `EditorMcpContracts.cs`. Follow the existing patterns exactly: `requestId` + `sceneGeneration` for scene writes, `McpException("CODE: message")` for errors, writes refused while read-only, and long work as an operation polled with `editor_get_operation`.

| Tool | ReadOnly | What it does |
|---|---|---|
| `models_get_spec_schema` | yes | Returns the schema summary + one example (the text of `Docs/Agent/Model_Authoring.md` sections, embedded as a resource string so it ships with Anvil). Lets any AI learn the format without repo access. |
| `models_validate_spec` | yes | Parses and builds on the engine (no GPU upload) and returns the build report. Cheap, so the AI can iterate on errors. |
| `models_preview` | yes* | Builds, shows the model in the Model Viewer tab (opening it if needed) and returns **images** for `views` (default `["iso","front","top"]`, `size` 256–1024, default 512) plus the build report. *Changes only the viewer, never the scene or disk, so it is allowed in read-only mode.* |
| `models_preview_existing` | yes | Same, for any existing model key (built-in or imported). |
| `models_import` | no | Imports or re-imports the spec as an asset (operation; poll). Returns `modelKey`, `assetPath` and the report. |
| `models_get_spec` | yes | Returns the `.omodel` text of a generated model key, so an AI can edit an existing asset. |
| `models_list_generated` | yes | Keys of generated models (with name, triangles and size), paged like `assets_list_models`. |

Placing the model uses the existing `scene_create_object` with the returned `modelKey`.

**Images over MCP:** return the PNGs as MCP image content blocks (in the C# SDK 2.2.0, check `ImageContentBlock` / `DataContent` and how a tool returns mixed content: `IEnumerable<ContentBlock>` or `CallToolResult`). The build report goes in as a text/JSON block next to them. If mixed content is impossible with `UseStructuredContent`, drop structured content for this tool only. Fallback if images cannot be returned at all: write the PNGs to `%LOCALAPPDATA%/Anvil/Mcp/previews/<requestId>_<view>.png` and return the paths. Document whichever path you take.

Update `Docs/markdown/Editor_MCP.md` (tool count and the table) and the tool descriptions. The descriptions are what an AI reads, so state the units (metres), Z up, pivot `base`, and "call `models_get_spec_schema` first".

**Verify:** with Anvil running and MCP enabled, call the tools from Claude Code: get the schema, validate a broken spec (see the paths), preview the barrel (images are visible to the model), import it, place it, save the scene. Record the transcript summary in PROGRESS.md.

---

## Phase 5: Docs and polish

1. `Docs/Agent/Model_Authoring.md` (final): a workflow for AIs (schema → validate → preview from 3 views → fix → import → place), modelling tips (build from big forms down to details, keep parts touching, a bevel of 1–2 cm on boxes reads well in the Source 2 look, real-world sizes: door 2.0 × 0.9 m, table height 0.75 m, chair seat 0.45 m, step rise 0.18 m), the limits, and when to use Blender instead.
2. `Docs/markdown/Model_Viewer.md`: a user doc for the tab.
3. `Docs/Agent/Repo_Map.md`: one entry (files, tools, samples, docs). `Docs/Agent/Recipes.md`: the recipe "Create a 3D model from a spec (AI or by hand)".
4. `Docs/markdown/Engine_Wiring.md`: how ModelGen connects (spec → builder → preview renderer/bridge → importer → Assets).
5. `CHANGELOG.md`, the README version (MINOR bump: new feature) and `ISSUES.md` for anything left open, as `CLAUDE.md` requires.

## Phase 6 (optional, only if asked): later improvements
- `quality: "engine"` previews: write a temp scene with the model + LookDev lighting and capture it via `LookDevCapture` for a full deferred-render image.
- Thumbnails for model tiles in the Assets panel (reuse `CapturePng("iso", 128)`, cached by spec hash).
- Simple booleans (box subtraction for doors/windows), bevel segments > 1, and per-part generated materials (`"texgen": "rusty iron"` calling the TexGen pipeline).
- Automatic LOD: emit lower-segment variants and add a LOD component on Place.

## Risks and what to do

| Risk | Mitigation |
|---|---|
| The vertex format for the in-memory model does not match what G-buffer shaders expect | Task 2.1 checks an imported OBJ's declaration first. The preview renderer uses `BasicEffect` anyway, so only "Place in Scene" of a non-imported model would be affected. Place always imports first (3.2), so the in-memory model never has to go through the deferred path. |
| The OBJ importer swaps axes or the winding | Settled by spike 0.2 before any writer code. |
| Mesh-part names do not survive mgcb, so per-part roughness cannot be matched | Fall back to matching by material order (MTL order = part order). Write down which one works in PROGRESS.md. |
| Re-import breaks placed instances | Task 2.3 makes this explicit. Test it before Phase 3. |
| The readback stalls the GPU | Read back only when dirty and only while the tab is visible. The size is capped at 1536². |
| Spec JSON from an AI is huge or hostile | Hard limits in 1.1 and 1.3. There is no code execution and no file paths in the spec except a `mat` asset path (validate it as Content-relative, with no `..`). |

## Definition of done
An AI connected to the Anvil MCP, with no repo access, can: read the schema, write a spec for "a wooden market stall with a striped awning", see it from 3 angles, fix proportions over two or three rounds, import it, place it in the open scene and save. A person can do the same in the Model Viewer tab. The model survives an editor restart and a standalone build. `dotnet run --project Tests\Components\Components.csproj` passes (and `--graphics` passes for the GPU checks).
