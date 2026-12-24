# FBX in the Model Editor: Implementation Plan

> **How to use this document.** It is written for an implementing agent (Sonnet). Do the tasks **in order, one at a time**, and verify each before the next. Record progress, measurements and deviations in `Docs/Research/FbxExchange/PROGRESS.md` (task 0.1). **[HUMAN]** marks a step that needs a person. If a "verified fact" turns out wrong, stop, write what you found in PROGRESS.md and adapt the smallest part. Do not redesign.
>
> **Status:** not started. The writer (phase 1) and the import conversion (phase 3) were prototyped on 2026-12-24; the code is in `prototype/`. **Phase 4 was designed from reading the code and is not prototyped**, so it starts with a spike.

## Goal

1. **Export:** a button in the Model Editor saves the open model as `.fbx`: meshes, UVs, materials, painted textures, skeleton, weights and clips.
2. **Import:** the Model Editor's **Load** also opens `.fbx` and `.obj`. The model arrives upright, in metres, with its parts where they belong.
3. **Edit:** what was loaded is an ordinary `.omodel` document. Everything the editor can do to a model made here works on it: move, turn, size, duplicate, mirror and delete parts, add shapes, change materials, paint over its textures, change bones and weights, edit clips, undo, save, import as asset, export again.

**The test that matters:** export the **Rigged figure**, open it in Blender and see it wave; export it from Blender, **Load** that file, and it still stands 1.75 m tall and waves. Then delete a hand, put a box in its place, paint the shirt, change a key of Wave, undo and redo all of it, save, restart, import as asset, and it plays in the scene.

**Not in this plan:** dragging single vertices, edges or faces, sculpting and UV editing (the editor has these for **no** model; they would be a plan of their own), normal maps, blend shapes, cameras, lights, MCP tools for export, FBX import by the shipped game. If one seems necessary, stop and ask.

## Design decisions (already made; do not reopen)

| Decision | Why |
|---|---|
| Our own small binary FBX 7.4 writer, no library | AssimpNetter 5.4.3.3 writes every animation key at time 0 (tested), and would add a native DLL to the engine. The prototype writer is about 200 lines and works. |
| Binary, not ASCII | Blender does not open ASCII FBX. |
| Export is Z up, metres (`UpAxis` 2, `FrontAxis` 1 / sign -1, `UnitScaleFactor` 100), vertices untouched | It is the engine's own space, so nothing is converted. Blender reads it at scale 1, rotation 0. |
| One FBX mesh per part, corners at the same position welded | Parts keep their names. Without welding, every hard edge is a crack in Blender. |
| Every clip has a track for **every** bone | Otherwise a bone a clip does not name keeps the previous clip's pose in Blender (tested: 4 cm off). |
| **Load** builds the file in a temporary folder and converts it to an `.omodel`; nothing is added to the project until **Import as Asset** | Trying a file leaves no trace, and it cannot collide with a model's name. |
| Geometry and long clips are binary side files named by their content hash, in the document's `.paint` folder | An `.omodel` may be 1 MB and a `mesh` part 10 000 vertices. Brush pictures already work this way: files never change, so undo is just the old text, and Save, recovery and import already move that folder. |
| The file's texture becomes the bottom paint layer | One texture path: painting over it, several materials, import as asset and export all work without special cases. |
| Models already in Assets keep opening in Rig mode, with a new **Make editable** button | Their `.rig` and placed instances must not change by themselves. |
| Units, axes and node transforms are converted in `SkinnedModelProcessor` behind a new parameter `EngineSpace`, **default false** | Models already in `Content.mgcb` must not change size. Only newly imported FBX files get it. |
| Export runs in Anvil on a worker thread, without the bridge | Building and writing are pure CPU work. |

## Verified facts

Measured with the prototype on `figure.omodel`, `chest_pixel.omodel`, `Y Bot.fbx` and files made by Blender 5.2.

**Export**
- Blender: 12 meshes, 22 bones, clips `Idle` (frames 1-91) and `Wave` (1-61). At 0 s, 0.4 s and 1 s of `Wave` the bounds of the skinned mesh equal the engine's to 4 decimals.
- Engine (mgcb, then `ImportedModel.Read`): every vertex's position, normal and UV is in the source, 0 of 11 076 triangles are wound wrong, both clips are there and the pose at 0.4 s is the same.
- Painted chest: base colour, roughness and metallic pictures land in the right Blender sockets, and the roughness and metallic numbers arrive.
- `ClipBaker.Degrees` already gives FBX's Euler order (X, then Y, then Z).
- `AnimationStack` and `AnimationLayer` need the 13-byte end marker **even without children**. Without it Blender still reads the clips, but Assimp (so our importer) silently drops them.

**Import today**
- The renderer ignores an FBX's node transforms and units. Three separate Blender cubes all land on the origin; a Mixamo character is 180 m long and lies down. The built-in `Y Bot` and `Walking` only work because their `Content.mgcb` entries have `RotationX=90` and `Scale=0.01` typed in by hand.
- A **Z-up** FBX with a skeleton breaks when animated: Assimp turns the root to Y-up, and the processor applies that turn to the bones but not to the meshes.

**Import with `EngineSpace`** (`prototype/pipeline.diff`)
- Blender's cubes, one nested and one mirrored, match Blender's own bounds, with no wrong winding.
- Y Bot is 1.80 m tall and upright. `Walking` plays on it with the hips at 0.92-0.98 m.
- The figure after Blender export and import again: same bounds, and `Wave` poses the same to 0.01 mm.
- Blender's armature object arrives as an extra root bone (23 instead of 22). Poses are right, but a shared clip such as `Walking` then loses the hips' up and down movement. Accept this and document it.

**In the repo** (by reading, not run)
- `ImportFbx` copies into `GameObjects/Models/{key}/` without checking who owns that folder. Exporting `figure` and loading `figure.fbx` would write into the generated model's folder and build two sources to one `figure.xnb`.
- `ImportFbx` copies **every** picture in the source folder and all its subfolders. Loading a file from Downloads would copy all of Downloads.
- `RegisterErrorFallback` returns a normal key when a build fails. `EnqueueReadImportedModel` gives null for it.

---

## Phase 0

### 0.1 Progress file
Create `PROGRESS.md` with one checkbox per task and a Notes section.

---

## Phase 1: The writer (pure CPU)

### 1.1 `FbxWriter`
New `Engine/Recources/ModelGeneration/FbxWriter.cs`, from `prototype/FbxOut.cs.txt`. The prototype is right but dense: keep what it writes, and rewrite it in the style of the files beside it (named locals, one statement per line, short comments that say why). Split the node tree and binary encoding into `FbxBinary.cs`.

```csharp
/// <summary>Writes a build as a binary FBX: Z up, metres. Pure CPU: any thread. Returns the files written.</summary>
public static IReadOnlyList<string> Write(ModelBuildResult build, SkinningData skeleton, string path,
    IReadOnlyList<string> paintFolders = null)
```

- `skeleton` is null for a model without bones. The caller makes it (task 2.1).
- **Materials:** one per `(Material, Painted)` pair, as `GeneratedModelFactory.Create` does. An empty name (imported meshes) becomes `material`; the painted twin of a name is `name_painted`.
- **Textures:** `build.Textures(paintFolders)`, enlarged with `ModelPainter.Enlarge` exactly as `GeneratedModelImporter` does, saved beside the FBX as `<file name>_BaseColor.png`, `_Roughness.png`, `_Metallic.png`. The FBX refers to them by bare file name.
- **Welding:** join corners with the same position **and** the same four bone indices and weights (the prototype compares positions only, which is not enough for weights a file brought).
- **Root transform:** multiply `RootTransform` into bones without a parent, and into their keys (in the prototype).
- **Rotation keys:** stay continuous, by choosing the equivalent Euler angles nearest the previous key (in the prototype).
- **Safe writing:** write to `path + ".tmp"`, then `File.Move(..., overwrite: true)`, like `ObjWriter.WriteAtomic`. A failed export must not destroy the old file.
- Skip meshes without triangles. Numbers never depend on the system's language.

### 1.2 Checks
New `Tests/Components/FbxChecks.cs`, `Run()` called beside `RigChecks.Run()` in **both** places in `Program.cs`. Include a tiny FBX reader in the check (node tree and zlib arrays, about 60 lines).
- Header, version 7400, and every node's end offset lands exactly on the next node.
- `figure`: 12 geometries, 22 `LimbNode` models, 2 animation stacks, 22 x 9 curves per stack, key times rising, the last one equal to the clip's length.
- Per control point the cluster weights add up to 1 (within 1e-4).
- An empty `AnimationLayer` has its end marker.
- `crate` (no rig) has no deformer, pose or animation. `chest_pixel` writes three PNGs and refers to them.
- A path that cannot be written throws and leaves the existing file as it was.

**Verify:** `--modelgen` passes. Then in Blender (script in `prototype/`), with a figure exported by the new code:
`& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --python Docs\Research\FbxExchange\prototype\blender_check.py -- <file.fbx>`
REST is `[-0.8794, -0.1663, 0] [0.8794, 0.1663, 1.75]`; WAVE 0.4 is `[-0.436, -0.1663, 0] [0.4104, 0.1663, 1.9826]`.

---

## Phase 2: Export in the editor

### 2.1 View model
New `Editor/Anvil/ViewModels/ModelEditorViewModel.Fbx.cs` with `public async Task ExportFbx(string path)`:
- Take the document's text and, for an imported model, `_imported`, **before** leaving the UI thread.
- On `Task.Run`: a generated model is `ModelBuilder.Build(text)` with `GeneratedModelFactory.Skeleton(build.Bones, build.Spec.Clips)` when it has bones. An imported one is `RigFile.Build(text, imported)` with `GeneratedModelFactory.ImportedSkeleton(imported, build)`.
- Paint folders come from `SpecDocumentStore.PaintFolders(document, _bridge.ContentSourceRoot)`.
- Errors or no meshes: say so in `Status` and write nothing.
- Success: `Exported figure.fbx (11 076 triangles, 22 bones, 2 clips, 3 textures)`. Leave out what is zero. For an imported model that has a texture, add that its textures are not exported.
- Exporting does **not** clear the `*`: the FBX is not the source.
- Catch `IOException` and `UnauthorizedAccessException`, as `SaveTo` does.

### 2.2 Button
In `ModelEditorView.axaml`, after **Load**: an icon button, `Icon="FileOutput"`, tooltip and automation name **Export FBX**, enabled by `HasDocument`. The handler sits beside `OnSave` and follows it: `SaveFilePickerAsync`, type `*.fbx`, suggested name like Save's, and the same guard against the document changing while the dialog is open. Start in the folder of the last export this session, otherwise the system's default (not `SpecsFolder`: that is engine content).

**Verify:** with the `run-obsidian` skill, export the figure and the pixel chest from Anvil and run both through Blender. Export an imported model with a saved rig too.

---

## Phase 3: Import

### 3.1 `EngineSpace` in the content pipeline
Apply the idea of `prototype/pipeline.diff` to `SkinnedModelProcessor` and `FbxAnimationReader`. When `EngineSpace` is true and the source is an `.fbx`:
1. Read `UnitScaleFactor` from the Assimp scene's metadata (missing = 1, centimetres).
2. Bake each mesh's absolute transform into its vertices. Take the meshes **out of the tree first**: `TransformScene` also moves whatever hangs below a node, which moved nested meshes twice.
3. Fold every transform above the root bone into that bone and its keys, so `RootTransform` is identity. Without it, shared clips move the hips along the wrong axis.
4. `RotationX = 90`, `Scale = unit * 0.01`, and let `ModelProcessor` apply them. Assimp has already turned the file Y-up, whatever its own up axis is.
5. Name clips by what follows the last `|` (Blender writes `Armature|Wave`), kept unique with `UniqueName`.

Leave out the prototype's `UpAxis` method and log line. Files without a skeleton must take this path too (they return early today).

**Verify:** before you start, copy the built `.xnb` of `Y Bot`, `Walking`, `Silly Dancing` and `Wolf`. After the change and a full build they are **byte-identical** (parameter off).

### 3.2 The importer
In `AssetImporter`:
- `AppendMgcbEntries` writes `/processorParam:EngineSpace=True` for a **new** `.fbx` built with `SkinnedModelProcessor`. Not for `.obj`, not for `ModelProcessor`, and `ReimportWithSkeleton` does not add it (placed instances would change size).
- **Textures:** copy a picture only when its file name appears in the model file (search the bytes as UTF-8, ignoring case) or starts with the model's file name. When none does, fall back to the convention-named pictures (`ClassifyTexture`) in the model's own folder and its direct subfolders. Keep relative paths as today.

### 3.3 Whose folder is it
In `EditorBridge.ImportModelNow`, choose the key before importing. Try `name`, `name_2`, `name_3`... and take the first that is:
- **free:** no registered model and no folder; or
- **the same import:** the folder holds `{key}` with the same extension and no `.omodel`. Replace it in place, keeping the instances, as is done today for a model with a `.rig`. (Without a `.rig` the file on disk is already overwritten today, while the running editor keeps showing the old one.)

A generated model is never touched. Refuse to import during Play, with a log line like the other operations.

### 3.4 Checks
`ImportedChecks`, with `zz_` keys and the manifest put back afterwards, as the file already does. **Read its existing expectations first:** a new import of `Y Bot.fbx` is now 1.80 m, not 180.
- `figure` written by `FbxWriter` and imported: bounds within 1 mm, 22 bones, both clips by name, the pose at 0.4 s of `Wave` within 1 mm of the source, `RootTransform` identity.
- Y Bot: height 1.75-1.85 m, `Walking` keeps the hips between 0.85 and 1.05 m.
- A static file with separate parts: add Blender's cubes as `Tests/Components/Fixtures/parts.fbx` (made with `prototype/blender_make_static.py`, a few KB), copied to the output. Expected bounds per part: `base` -0.5..0.5, -0.5..0.5, 0..1; `far` 2..4, -0.5..0.5, 1.5..2.5; `child` 2..4, 0.5..1.5, 1.5..2.5; `mirror` -3.5..-2.5, -0.5..0.5, 0.5..1.5.
- A key owned by a generated model gives `_2` and leaves the generated folder's files unchanged. Importing the same file again gives the same `_2`.
- An unrelated picture beside the FBX is not copied; a referenced one in a subfolder is.

**Verify:** `--modelgen --graphics`, then the whole suite once. By hand in Anvil: drag a Blender file and a Mixamo file into Assets and place them.

---

## Phase 4: Load and fully edit

### 4.1 Spike: is painting fast enough on a real mesh?
Painting lays a part out by the six directions its faces look in. That is fine for a box, but unknown for a character with 28 000 vertices. In a throwaway check, turn `Y Bot` and `Wolf` into `PolyMesh`es and run `PaintLayout.Build` and `ModelPainter.Bake`. Write down the number of charts, the density that fits, and the times.

- **Goal:** a rebuild while dragging a part under 50 ms, a first build under 2 s.
- Expected fix: cache the unwrap by side-file name, since that geometry never changes.
- If the charts do not fit at a useful density (under 256 pixels per metre on a 1.8 m figure), lay out imported parts by **their own UVs** instead: one chart per UV island, and only where islands overlap by direction. Decide here and write it down before going on.

### 4.2 The side files
New `MeshFiles.cs` in `ModelGeneration`:
- `.omesh`: a version, points, triangles, and per corner a normal and a UV. Optionally four bone slots and weights per point.
- `.oclip`: a version, duration, and per bone name the key times and rotations, plus the root bone's translations.
- Names, atomic saving and never overwriting are the same as `PaintFiles.Save`.
- Lookup is a static, thread-safe list of folders with a cache. A content hash cannot find the wrong file, so `ModelBuilder.Build(json)` keeps its signature and its many callers. Register a document's folders where `SpecDocumentStore.PaintFolders` is used, and a model's folder at import and at start.
- Reject broken files (wrong version, sizes past the end, indices out of range, numbers that are not finite) with an error, never a crash.

Everything that moves brush pictures must move these too: the file pattern in `SaveTo`, `GeneratedModelImporter` (it copies them **before** a re-import deletes the folder), and recovery. The built folder needs them as well, because a rigged model is rebuilt from its spec at start: extend `CopySpecBesideBuild`, and ship them in `Engine.csproj` like the `.omodel` files.

### 4.3 The `imported` shape
```jsonc
{ "name": "body", "shape": "imported", "file": "3f0c...9a.omesh", "material": "skin",
  "skin": ["mixamorig:Hips", "mixamorig:Spine"],            // bones the file's weights refer to; without it: automatic
  "paint": [ { "id": "original", "kind": "image", "files": { "base": "81b2...07.png" } } ] }
```
- `Shapes.Build` returns a `PolyMesh`, so placing, mirroring, arrays, painting and picking need nothing special. `PolyMesh` gets optional normals per corner; `Finish` uses them (turned, and flipped with the winding for mirrored copies) unless the part sets `smoothAngle`.
- `GenMesh` remembers which point each vertex came from, so the file's weights can be applied after `RigWeights.Bind`.
- **Weights:** `skin` maps the file's bone slots to bones by name. Renaming a bone renames it there, and removing one puts its parent there. A mirrored copy swaps sides, as `bones` does. Choosing bones by hand under **Follows** removes `skin`; a **Use the file's weights** button brings it back while the file has them.
- The 10 000 vertex limit does not apply to it; 200 000 triangles per model still does.
- A missing file is an error on that part that names the file.

### 4.4 The `image` paint layer
Fills a part from a picture through the mesh's **own** UVs: for every triangle, go over its texels in the paint layout, interpolate the original UV and sample the picture (repeating outside 0..1; nearest in `pixel` style, otherwise bilinear). Extend the edges into the padding so no seams show. `files` has `base`, and optionally `roughness` and `metallic`. It can be hidden, reordered and painted over like any layer.

### 4.5 Clips with a file
A clip may have `"file": "....oclip"` instead of `keys`. It plays, loops, can be renamed and deleted, and shows in the timeline as one grey bar. **Edit keys** turns it into ordinary keys: start from the first and last, and add the worst time until every bone is within 0.5 degrees. At `ClipSpec.MaxKeys` it stops and says how far off the result is. `ClipBaker` handles both kinds.

### 4.6 The converter
New `ImportedModelConverter.cs`: `ImportedModel` (and optionally its `.rig` build) in, `.omodel` text plus side files out.
- **Parts:** one per mesh and material, names made valid and unique. Over `ModelSpecParser.MaxParts`: merge by material.
- **Materials:** the colour of the `BasicEffect`, roughness 0.6.
- **Pictures:** draw the material's texture into a render target and read it back, which works for every format. Game thread. Prefer convention-named roughness and metallic pictures when they were found.
- **Rig:** `RigFile.Bones` gives the joints. Bone names may not have spaces or dots: use `_`, keep them unique, and rename in `skin` and the clips too (`Arm.L` becomes `Arm_L`, which mirroring understands). More than one root: add a `root` bone above them. More than `RigSpec.MaxBones`: load without the skeleton and say so.
- **Clips:** an `.omodel` skeleton has no rest rotations, so bake each clip through `AnimationPlayer`, which already maps between skeletons with different rest poses. Bones that change length during a clip lose that.
- `pivot` is `origin`, so nothing moves.

### 4.7 Load, and Make editable
- The Load dialog takes `*.omodel`, `*.fbx` and `*.obj`: one "Models" filter, then one each. Extensions compare without case.
- New bridge call `EnqueueReadModelFile(path, paintFolder, onCompleted)`. On a worker thread: make a temp folder, copy the model and its pictures (rule of 3.2), write a one-entry `.mgcb` and run mgcb there. Then on the game thread: load with a separate `ContentManager`, read, convert, unload. Always delete the temp folder. Share the entry text, the process call and the picture rule with `AssetImporter`; do not copy them.
- The result opens as a new, unsaved document (`*`), named after the file. If another document was opened meanwhile, do not replace it; say that the file is ready and keep it in the list of open documents.
- `Status` says what came in and what did not: `Loaded wolf.fbx: 4 parts, 41 bones, 3 clips, 1.10 m. Normal maps are not kept.` A failure shows the reason, not only "see the Console".
- **Size and direction** (as in Rig mode) also for a loaded document, for files with wrong units: scales or turns all parts, joints and root keys in **one** undo step.
- **Make editable:** on an imported model open in Rig mode, converts it with its rig as it is now. It opens as a new document; the asset and its placed instances stay as they are, and **Import as Asset** makes a second model.

### 4.8 Checks
`FbxChecks` (CPU) and `ImportedChecks` (graphics):
- Side files: round trip, broken files give errors, a missing file names the part.
- `figure` exported, read back and converted: bounds and posed vertices within 1 mm of the source at three times of `Wave`; weights within 0.01.
- Y Bot converted: its own clip and `Walking` pose the joints within 5 mm of the unconverted model.
- An image layer on the painted chest: the baked colours match the source picture at 100 sample points.
- Edit, then undo, gives the same text; redo too. Bone rename and removal keep the weights valid (they add up to 1).
- Import as asset, new `Assets` (a restart), and it still has its geometry, weights, texture and clips. Re-import keeps the side files.
- Loading leaves `Content.mgcb` and `GameObjects/Models` byte-identical, and no temp folder.

**Verify:** the test at the top of this plan, by hand in Anvil, with the figure, a Mixamo character and a textured prop from Blender. `--build` once: the published game still has a loaded, rigged model.

---

## Phase 5: Docs and the end of the session
- `Docs/markdown/Model_Editor.md`: an "FBX" section (export, load, edit, limits), and "Rig a model from Blender or the web" rewritten for **Load** and **Make editable**.
- `Docs/Agent/Model_Authoring.md`: `imported`, `skin`, `image` layers and clips with a `file`.
- `Importing Structure.md`, `Skeletal_Animation.md` (`EngineSpace`), `Engine_Wiring.md`, `Repo_Map.md`.
- `ISSUES.md`: remove the FBX entry this fixes, add what stays open.
- `CHANGELOG.md`, and `README.md`: Obsidian 1.37.0, Editor 1.27.0 (or the next minor versions, if those are taken).
- **[HUMAN]** Try an exported file in the program you use besides Blender. Unity, Unreal and Autodesk's own reader were not tested.

## Known limits to document

- A model opened in Rig mode exports without its textures; **Make editable** first keeps them. A material linked to a `.mat` exports its own colour, not the `.mat`'s.
- An FBX dragged into **Assets** gets one material for the whole model, so a texture meant for some parts lands on all. **Load** keeps materials apart; check this in 4.6.
- Loading does not keep normal maps, blend shapes, or bones that change length during a clip.
- Clips export as keys at 30 per second, without easing curves.
- Blender's armature becomes an extra root bone, so shared clips lose the hips' up and down movement.

## Risks

| Sign | Do |
|---|---|
| Clips are there in Blender but not in the engine | The end marker of empty `AnimationStack`/`AnimationLayer` nodes. |
| A model is 100 times too big or small | `UnitScaleFactor`: 1 means centimetres. |
| An animated model tears apart, but stands right at rest | Meshes and bones were not turned the same way: 3.1 steps 2 and 3. |
| Existing scenes change size | `EngineSpace` reached an old entry. It must be off unless the entry says otherwise. |
| A loaded model is right until a restart | Side files were not copied to the built folder (4.2). |
| `mgcb` cannot load the pipeline DLL | It must stay net8.0. |

## Commands

```powershell
dotnet build Engine.slnx /property:GenerateFullPaths=true "/consoleloggerparameters:NoSummary;ForceNoAlign"
dotnet run --project Tests\Components\Components.csproj -- --modelgen
dotnet run --project Tests\Components\Components.csproj -- --modelgen --graphics
```

Close Anvil and the engine before building; they lock the output.

## Definition of done

- The test at the top passes, by hand and in the checks.
- `Y Bot`, `Walking`, `Silly Dancing` and `Wolf` build byte-identical to before.
- No generated model can be overwritten by importing a file, and loading one changes nothing in the project.
- Docs, changelog, versions and `ISSUES.md` are updated.
