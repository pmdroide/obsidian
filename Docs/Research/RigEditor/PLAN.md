# Rigging and Animation in the Model Editor: Implementation Plan

> **How to use this document.** It is written for an implementing agent (Sonnet). Do the tasks **in order, one at a time**. Do not start a task until the one before it is verified. Record progress, measurements and every deviation in `Docs/Research/RigEditor/PROGRESS.md` (task 0.1). **[HUMAN]** marks a step that needs a person. If a "verified fact" turns out to be wrong, stop, write what you found in PROGRESS.md and adapt the smallest part of the plan. Do not redesign.
>
> **Status:** not started.
>
> **Four parts, one foundation.** Part A (phases 0-4) rigs generated models. Part B (phase 5) adds keyframe clips, Part C (phase 6) IK, Part D (phase 7) imported models. Finish Part A first. B comes before C, because posing with IK is saved as keys. D needs only A, but its clip steps need B. Each part is useful alone, so stopping between parts is fine.

## Goal

A **Rig** mode in Anvil's Model Editor, beside Paint. A person or an assistant can give a generated model (`.omodel`) a skeleton, see and correct which bone moves what, bend it to test it, and import it as a skinned model. That model then works with everything that already takes a skeleton: the Animator (including the shared Mixamo clips), Armature posing, ragdolls and dismemberment.

**The test that matters:** build a T-pose figure from capsules, press **Humanoid**, import, place, add an Animator with source `GameObjects/Player/Walking`, press Play, and it walks.

**After that:** make your own clips on a timeline (B), pose by dragging hands and feet and keep feet on the ground in the game (C), and do all of it on imported FBX/OBJ models, including ones that come with a skeleton (D).

**Not in this plan:** bone roll, blend shapes, editing the keys of an imported clip (they can be played and mixed, not changed), exporting to FBX. If one seems necessary, stop and ask.

## Design decisions (already made; do not reopen)

| Decision | Why |
|---|---|
| The rig lives in the `.omodel` (`"rig"` block) and is edited only through `SpecDocument` operations | Undo, history, recovery, conflicts and MCP come for free |
| **No content pipeline changes for generated models** (7.1 changes the processor for FBX files that bring a skeleton). The OBJ is still written and built as today; when a model has a rig, the engine builds the skinned `Model` in memory from the `.omodel` and puts it in the `ModelDefinition` | OBJ cannot carry weights, writing FBX is a project of its own, and `ApplyMaterials` already rebuilds the spec at import and at every start |
| Weights are **computed**, never stored per vertex | Vertex numbers change whenever a part is edited |
| Bone positions are absolute, in **spec space** (metres, Z up, before the pivot offset) | Same space as top-level part positions; `ModelBuildResult.PivotOffset` moves both together |
| Bind rotations are identity (translation-only bind matrices) | `AnimationPlayer` retargets model-space rotation *changes*, so bind orientation does not matter, and there is no bone roll to explain |
| Human bones use Mixamo names (`mixamorig:LeftArm`) | Clips are matched by name; `RagdollRig` recognises them too |
| The pose used for testing is view state, not saved in the spec (it is saved only as a key of a clip, Part B) | Posing a placed model is already Armature > `BonePose` |
| `Model.Tag` holds the `SkinningData`; owned GPU buffers move out of it | `SkinningData.From` reads `Model.Tag`, and everything else depends on that |

## Verified facts about the repo (checked when this plan was written)

- `GeneratedModelFactory` stores its private `Buffers` (owned resources, paint texture) in `Model.Tag`. `PaintTexture`, `CreateModel` and `Dispose` cast it. **This collides with `SkinningData`.**
- `SkinnedMeshInstance` (CPU skinning) needs a vertex declaration with `BlendIndices` as `Byte4` and `BlendWeight` as `Vector4`, usage index 0, next to `Vector3` position/normal/tangent/binormal. `Resolve(sharedBuffer)` gives the posed buffer. `PosedVertexData` (internal) gives the bytes.
- `VoxelVertex` (position, normal, UV, tangent, binormal; 56 bytes) is what generated models use now.
- `SkinningData` = names, parent indices, local bind, inverse bind, `RootTransform`, clips. Parents must come **before** children. `AnimationPlayer` takes the first bone without a parent as the root and scales root motion by its distance from the origin, so there must be one root and it must not lie on the origin.
- `AnimationPlayer.Overrides` takes a `BonePose`; `BonePose.Load(name -> Quaternion)` works without an entity. That is all the test pose needs.
- Y Bot is Z-up, in metres, in a T-pose; `Walking` travels along **-Y**, the same front as an `.omodel`. The character's **left is +X**.
- `ModelDefinition.Model` is a public settable field. `AssetPath` stays right when only `Model` is swapped.
- Generated materials are applied in two places: `GeneratedModelImporter.Import` and `Assets.ApplyGeneratedMaterials` (every start). Both call `GeneratedModelFactory.ApplyMaterials`.
- `AnimatorComponent.LoadSkeleton` finds another model's clips with `Globals.content.Load<Model>(path)`. For a rigged generated model that returns the static OBJ build, without a skeleton.
- `.omodel` files are already copied to the output and to published games (`Engine.csproj`).
- **Cylinders and capsules have no edge loops along their length**: an arm made of one capsule has no vertices at the elbow and cannot bend. Task 1.2 fixes this.
- `SpecDocument.Edit` handles operations in one `switch`; `OpException` is private, but `ArgumentException` is reported as an error of that operation. `Difference(...)` counts everything outside `parts` as one item, `$document`.
- `ModelBuilder` copies parts through `array`, `radialArray` and `mirror`; a copy is named `leg_1`. `GenMesh.Part` is the copy's name.
- The Avalonia viewport draws handles over a picture, using `GetModelPreviewViewProjection()`. Paint mode (`ModelEditorViewModel.Paint.cs`, `ModelEditorView.Paint.cs`) is the pattern for a mode: partial classes, a toggle, its own left and right panels.
- `Docs/Agent/Model_Authoring.md` is embedded in Anvil and served by `models_get_schema`, one `## topic` at a time. The list of topics is written out in two strings in `ModelTools.Schema`, the list of views in `ModelTools.Views`.

## The format

```jsonc
"rig": {
  "falloff": 4,                        // optional, 1-12: higher = tighter joints
  "bones": [
    { "name": "mixamorig:Hips",  "position": [0, 0, "=h*0.53"] },
    { "name": "mixamorig:Spine", "parent": "mixamorig:Hips", "position": [0, 0, "=h*0.59"] },
    { "name": "mixamorig:Head",  "parent": "mixamorig:Neck", "position": [0, 0, 1.52], "tail": [0, 0, 1.75] }
  ]
},
"parts": [
  { "name": "arm", "shape": "capsule", "loops": 8, "...": "..." },   // no "bones": automatic
  { "name": "helmet", "bones": ["mixamorig:Head"], "...": "..." },   // one bone: rigid
  { "name": "sleeve", "bones": ["mixamorig:LeftArm", "mixamorig:LeftForeArm"], "...": "..." } // only these
]
```

Rules (errors carry the exact JSON path and "did you mean", like the rest of the parser):

- Bone names: 1-64 characters, no spaces or dots, unique. `:` is allowed.
- 1 to 128 bones, exactly **one** bone without a parent, no cycles, every parent exists. The order in the file is free; `ModelSpec` stores them parents first.
- `tail` is optional and only matters for drawing and weights. Default: the mean of the children's positions; for a bone without children, half the parent bone's length in the parent's direction (0.1 m if there is no parent). Never shorter than 0.01 m.
- A part's `bones` names existing bones and needs a `rig`. A group's `bones` counts for its children unless they have their own.
- `loops` (0-32, default 0) is a common part field.
- Without `rig`, a model builds **byte for byte** as today.

### Operations

| op | fields |
|---|---|
| `rig` | `action`: `preset` (`preset`: `humanoid`, `quadruped`, `chain`, `single`; replaces the bones, fitted to the model) or `clear` (also removes every part's `bones`) |
| `bone` | `action`, `id`, and: |
| - `add` | `fields` (`position`, `parent`, `tail`); a name is generated when `id` is missing |
| - `set` | `fields`, merged; `null` removes a field |
| - `move` | `by` [x,y,z]; its descendants and tails move along unless `"only": true` |
| - `rename` | `to`; updates parents and part `bones` |
| - `remove` | children go to the removed bone's parent; its name leaves every part's `bones` (an empty list is removed) |
| - `mirror` | makes or updates the same branch on the other side of X = 0, with swapped names |

**Side names:** one function, `RigNames.Swap(name)`: `Left`/`Right`, `left`/`right`, and the endings `_L`/`_R`, `_l`/`_r`. Null when a name has no side. Everything that mirrors uses it.

---

## Phase 0: Spike (de-risks everything)

### 0.1 Progress file
Create `PROGRESS.md` with one checkbox per task.

### 0.2 Spike: an in-memory skinned model walks
In `Tests/Components/RigChecks.Graphics.cs`, called from `ModelGenChecks.RunGraphics`: by hand, without parser or editor, make a `Model` with a new vertex type (below), a `SkinningData` in `Tag` with Hips, Spine, `LeftUpLeg`, `LeftLeg` (Mixamo names, positions of a 1.75 m person), and one box per bone.

New `Engine/Animation/SkinnedVertex.cs`: the fields of `VoxelVertex` in the same order, then `Byte4` BlendIndices 0 and `Vector4` BlendWeight 0 (76 bytes, `Pack = 1`).

**Verify:**
1. `SkinnedMeshInstance.HasSkinnedBuffers` is true.
2. With `Walking` on an `AnimationPlayer`, the knee turns over the clip, all positions stay finite, and the hips stay within 0.7-1.2 m of height with `InPlace`. This also proves the root translation needs no axis conversion. If the hips move sideways or lie down, write down both skeletons' `RootTransform` and stop.
3. Placed in a scene as in `ModelGenChecks.InScene`, it draws in the G-buffer and shadow passes with an Animator.

## Phase 1: Format, weights, operations (pure CPU, no GPU)

New files in `Engine/Recources/ModelGeneration/`. New checks in `Tests/Components/RigChecks.cs`, called where `PaintChecks.Run()` is called in `Program.cs` (both places).

### 1.1 Spec and parser
`RigSpec`, `BoneSpec` (`Name`, `Parent` index, `Position`, `Tail`) in `RigSpec.cs`; `ModelSpec.Rig` (null = none); `PartSpec.Bones` (null = automatic) and `PartSpec.Loops`. Read the rig in its own class, `RigSpecParser`, which takes a `SpecReader` and the root element, because Part D reads the same block from another file. `ModelSpecParser` calls it after `params`; add `rig` to `RootFields`, `bones` and `loops` to `CommonFields`.
**Verify:** formulas work in positions. Two roots, a cycle, an unknown parent, a duplicate name, 129 bones, a part naming a missing bone and `bones` without `rig` each give one error with the right path. Shuffled bones come out parents first.

### 1.2 Edge loops
`PolyMesh.CutAlongZ(int loops)`, called at the end of `Shapes.Build` so painting gets the same mesh: cut every face at `loops` evenly spaced planes between the shape's lowest and highest local Z. Faces are convex, so each plane gives two convex pieces. Share the new point of an edge between its two faces (dictionary on the ordered index pair), interpolate UVs along the edge, and use a point that already lies on the plane (within 1e-6 m) instead of making a new one.
**Verify:** cylinder, capsule, box, bevelled box and sweep with `loops: 5`: still watertight, same bounds, same volume (within 1e-4), more triangles. `loops: 0` changes nothing. A painted, looped cylinder has no overlapping charts.

### 1.3 Weights
`RigWeights.Bind(meshes, bones, falloff)`, called by `ModelBuilder.Build` after the pivot is applied (and by Part D for imported meshes), fills `GenMesh.BoneIndices` (`byte[]`, 4 per vertex) and `GenMesh.BoneWeights` (`Vector4[]`). Add the pivot offset to the bones first; keep the result in `ModelBuildResult.Bones` (name, parent, head, tail in built space).

For each vertex, in parallel per mesh:

```
allowed = the part's bones, or all bones
near    = the allowed bone whose segment head-tail is closest
candidates = near, its parent, its children      (automatic)
           = allowed                             (the part has a list)
w(b)    = 1 / (distance(vertex, segment b) + 0.001) ^ falloff
keep the 4 largest, drop those below 2 % of the largest, normalise to 1
```

Only looking at neighbours keeps a left thigh from pulling the right one. Weights depend on position only, so vertices split by hard edges and touching parts stay together.

A list on a **mirrored** copy: when the number of X mirrors above it (its own and its groups') is odd, use `RigNames.Swap` for each name where that bone exists. Carry this parity through `State.Group`/`Emit` into `GenMesh`. Copies from `array` keep the names.

**Verify:** weights are in 0..1 and sum to 1; a vertex halfway along a slender bone (radius at most a fifth of its length) has at least 95 % on it; on a two-bone capsule the ring at the joint is 45-55 %; a one-bone part is 100 % rigid; two thighs 2 cm apart share no weight; an arm with `"bones": ["LeftArm"]` and `mirror: ["x"]` gives `RightArm` for the copy; the same spec gives identical bytes twice. **Goal:** 20 000 vertices and 22 bones in under 15 ms in Release. Write down the measurement.

### 1.4 Presets
`RigPresets.cs`, a table in code (no files to ship). Positions are fractions, fitted to the model's bounds in spec space: Z by height from the lowest point, X and Y from the centre. `humanoid`, 22 bones, all prefixed `mixamorig:`:

| bone | parent | x | y | z |
|---|---|---|---|---|
| Hips | - | 0 | 0 | 0.53 |
| Spine, Spine1, Spine2 | chain | 0 | 0 | 0.59, 0.65, 0.72 |
| Neck, Head (tail z 1.0) | chain | 0 | 0 | 0.82, 0.87 |
| LeftShoulder | Spine2 | 0.035 | 0 | 0.80 |
| LeftArm, LeftForeArm, LeftHand (tail = arm reach) | chain | 0.10, 0.25, 0.40 | 0 | 0.80 |
| LeftUpLeg | Hips | 0.055 | 0 | 0.52 |
| LeftLeg, LeftFoot | chain | 0.055 | 0 | 0.285, 0.05 |
| LeftToeBase (tail y -0.12) | LeftFoot | 0.055 | -0.07 | 0.015 |

Right side: X negated, names swapped. X is a fraction of the height too, but from `LeftArm` outwards it is stretched so that the hand's tail reaches the side of the bounds (table value of that tail: 0.48). `quadruped`: hips, two spine bones, neck, head, two tail bones, and per leg upper, lower and foot, named so that `RagdollRig` picks Quadruped (read its `Has(...)` names first), head toward -Y. `chain`: 4 bones along the longest axis. `single`: one bone, `root`, at the centre. The root must not land on the origin.
**Verify:** each preset on a fitting box model parses without errors; `RagdollRig.Build` gives Humanoid and Quadruped; left and right are exact mirrors.

### 1.5 Operations
Add to `SpecAdapter`: `virtual bool TryRun(string op, JsonObject fields, JsonObject root, ISet<string> touched) => false`, and `virtual IEnumerable<(string id, JsonObject item)> ExtraItems(JsonObject root)` (empty). `SpecDocument.Edit.Run` tries `TryRun` before "unknown op". `Difference` lists `ExtraItems` on their own (`bone:<name>`) and leaves them out of `$document`, so two people can move different bones without a conflict. Implement both in `RigOperations.cs` as static functions that `ModelSpecAdapter` calls, so Part D's adapter can call them too. A bad request throws `ArgumentException` with a message that says what to send. `move` on a formula keeps the formula (use the existing `AddTo`). Maps must behave as before.
**Verify:** every action once, plus: undo gives back the exact text; `remove` on the root with two children is refused by the one-root rule; `rename` updates parents and parts; `mirror` twice changes nothing the second time; edits from the same base revision to different bones merge, to the same bone conflict; all of `SpecDocumentChecks` and the map checks still pass.

### 1.6 Report
Add `Bones` (name, parent, head, tail, number of vertices it moves most) to `ModelBuildReport`, as an init property with an empty default so callers keep compiling. Warnings:
- a bone moves no vertices (not for a bone that has children);
- a bone lies further outside the model's bounds than 10 % of its size;
- a part is bent by two or more bones but has no vertices near the joint: "add loops";
- `mixamorig:` arms that are more than 20 degrees from horizontal: "not a T-pose, shared Mixamo clips will bend the arms wrongly".

## Phase 2: Engine runtime

### 2.1 Skinned models from a build
1. In `GeneratedModelFactory`, move `Buffers` from `Model.Tag` to a `ConditionalWeakTable<Model, Buffers>`. Do this first, alone, and run `--modelgen --graphics`: nothing may change.
2. When the build has a rig: `SkinnedVertex` buffers, a `SkinningData` in `Tag` (translation-only binds, `RootTransform` identity, no clips), and bounding spheres x 1.5 as in `Assets.LoadSkinnedModel`.
3. Outside the preview, merge the parts of a rigged model into one mesh per (material, painted), so a character is not drawn as 40 meshes. The preview keeps one mesh per part, because highlighting and painting go by name. Use 32-bit indices when needed, as now.

**Verify:** `SkinningData.From` works on a built model; the bind pose skinned with identity equals the source vertices; `Dispose` frees everything, for static models too.

### 2.2 Import and start
New `GeneratedModelFactory.Complete(assets, definition, build, key)`, called at both places that call `ApplyMaterials` now: without a rig it calls `ApplyMaterials`; with a rig it builds the skinned model (built paint textures from `TextureNames(key)`, as `ApplyMaterials` does) and sets `definition.Model`. The bounds, SDF and `AssetPath` stay.
Re-import: the old in-memory model may only be disposed **after** `ImportGeneratedModelNow` has rebuilt the placed instances. Going from rigged to not rigged and back must work.
Clips from another rigged model: `Assets` keeps the skinned models it built, by asset path (`FindSkeleton(path)`); `AnimatorComponent.LoadSkeleton` asks there before `content.Load`. Find out how a component can reach `Assets`; if it cannot, use a static registry with weak references, filled by `Complete`.
**Verify (`--graphics`):** import the sample figure (task 4.1 moves here if you need it sooner), check the skeleton, load `Assets` again as a restart would and check it again; re-import with a moved bone while an instance is placed; the instance keeps its ID, Animator and `BonePose`. Clean up after the check like the existing import check does.

### 2.3 Preview: pose, bones, weights
In `ModelPreviewRenderer.Rig.cs`:
- **Pose:** `SetPose(IReadOnlyDictionary<string, Quaternion>)` through `BonePose` + `AnimationPlayer` + a `SkinnedMeshInstance` for the preview model. `DrawModel` uses `Resolve(buffer) ?? buffer`. A rebuilt model keeps the pose by bone name. Dispose the instance with its model.
- **Clip:** `SetClip(contentPath, playing)` plays a clip in place on the rig, redrawing every frame only while it plays and the tab is visible.
- **Weights:** option `WeightBone` in `ModelPreviewOptions`: colour the vertices by that bone's weight (dark blue 0, green 0.5, red 1), unlit, on the posed positions. An empty bone name with weights on: a distinct colour per dominant bone.
- **`GetBones()`:** posed heads and tails, locked like `GetViewProjection()`, for the editor's overlay.
- **Pictures:** view `rig` (front and right side by side, model at half brightness, bones and names on top) and view `bend` (every non-root bone turned 35 degrees about X, iso; it shows bad weights at a glance).

`Pick` and painting keep working on the **bind** pose: entering Paint or the part tools clears pose and clip.

### 2.4 Bridge
Add to `IEditorBridge` / `EditorBridge.ModelGen.cs`: `SetModelPreviewPose(...)`, `SetModelPreviewClip(string path, bool playing)`, `GetModelPreviewBones()`. Enqueue the first two like `SetModelPreviewOptions`. Check for other implementations with a search for `: IEditorBridge`.
**Verify (`--graphics`):** a bent elbow changes the frame and clearing the pose gives the first frame back; `rig` and `bend` give pictures; a static model gives null for both. Look at the pictures yourself.

## Phase 3: Rig mode in Anvil

`ModelEditorViewModel.Rig.cs`, `Views/ModelEditorView.Rig.cs`, following the Paint files. Colours, spacing and rows as in the existing panels.

### 3.1 The mode
A **Rig** toggle beside **Paint**; turning one on turns the other off. It is disabled without a document. Left: the bone tree in place of the part tree. Right: bone, part binding or rig settings. The part shapes palette and size tool are hidden.
With no rig yet, the left panel shows four buttons: **Humanoid**, **Four legs**, **Chain**, **Single bone**, with one line of help each ("Stand the figure in a T-pose, facing the front view").

### 3.2 Two tools: Edit bones / Test pose
| | Edit bones | Test pose |
|---|---|---|
| Click a joint | select it | select it |
| Drag | **W** moves the joint and what hangs below; Shift: only this joint | three rings turn the bone |
| Saved | yes, one undo step per drag | no |
| Buttons | Add child, Mirror, Delete, Rename | Reset bone, Reset all, Play walk |

- **Overlay** (`ModelViewport.Rig.cs`; make `ModelViewport` partial): bones as thin diamonds head to tail over the model, joints as dots, the selected one orange, its name beside it. Clicking takes the nearest joint within 10 pixels, else the nearest bone within 6, else the part under the mouse (to set its binding).
- **Dragging** reuses the part tools' pattern: `dryRun` + `Preview(text)` while moving, one `Apply` on release, Alt = no snapping. Also snap a joint to the middle of the limb on the two axes across it, using the bounds of the part under it.
- **Symmetry** checkbox (on by default): an edit to a bone with a `RigNames.Swap` partner also sends the mirrored edit, in the same batch, so it is one undo step.
- **Play walk** plays `GameObjects/Player/Walking` in the preview; enabled when at least 10 `mixamorig:` bones exist.
- Keys: **E** adds a child 10 cm along the bone and selects it, Delete, F2 renames, F frames, Esc deselects, **T** switches between Edit and Test. Part shortcuts (Ctrl+D, arrows on parts, R) must do nothing in this mode; arrows nudge the bone.

### 3.3 Weights
A **Show weights** checkbox: colours for the selected bone. For a selected part, the right panel has: **Follows** = Automatic / One bone / These bones (check list), and **Loops**. With nothing selected: falloff as a slider "Joint softness" (soft to tight), number of bones, Remove rig (asks first).
Warnings appear in the Issues list as they do now; clicking one that names a bone selects it.

### 3.4 After import
If a rigged model is placed, select it, so the Animator can be added right away. The status line says "Imported as ... with a skeleton (22 bones)".

**Verify (run-obsidian skill, or the Tester agent if the user asks for agents):** from the empty template to a walking figure in the scene without the JSON pane; undo and redo through the whole session; switch Paint > Rig > parts; open an unrigged model and an imported FBX (Rig disabled); an assistant edit while Rig mode is open. Screenshots in `Docs/Research/RigEditor/shots/`. **[HUMAN]** sign-off on look and feel.

## Phase 4: Sample, assistants, docs

### 4.1 Sample
`Content/ModelSpecs/figure.omodel`: a T-pose person of about 1.75 m from capsules with loops, `params` for the height, the humanoid rig, clean build (no warnings). Add it to `ModelEditorViewModel.Templates` and to the sample names in `ModelTools.Open`. Add a scene `Content/Scenes/RigTest.obsc` with the imported figure walking, one posed by its Armature and one as a ragdoll. Generated files go through the importer, never by hand.
**Verify:** Play the scene. All three behave, and the walk has no torn joints. `--build` a game with this scene as well: the figure walks there too.

### 4.2 MCP
No new tools: `models_edit` takes `rig` and `bone`. Add the views `rig` and `bend` to `ModelTools.Views` and the descriptions, the topic `rigging` to `Schema` (both strings), and `rig`, `bone` to the description of `models_edit`.
**Verify:** `McpChecks` pass; over the tools, "rig the figure and make the helmet follow the head" works in at most five calls.

### 4.3 Docs
- `Docs/Agent/Model_Authoring.md`: `## rigging` (format, operations, T-pose, loops at joints, one small whole example), `loops` under parts, the operations table.
- `Docs/markdown/Model_Editor.md`: a Rigging section and its keys; fix "No ... animation" under Limits.
- `Skeletal_Animation.md` (generated rigs as a source), `Engine_Wiring.md` (the diagram under Generated models), `Repo_Map.md`, `Recipes.md` ("rig a generated model").
- `CHANGELOG.md` signed, `README.md` version (MINOR), `ISSUES.md` for the gaps.

---

# Part B: Animation clips

## The format

`clips` stands beside `rig` and needs one.

```jsonc
"clips": [
  { "name": "Wave", "duration": 1.6, "loop": true, "keys": [
    { "time": 0,   "pose": { "mixamorig:LeftArm": [0, -60, 0] } },
    { "time": 0.4, "pose": { "mixamorig:LeftArm": [0, -60, 0], "mixamorig:LeftForeArm": [0, -40, 0] }, "ease": "smooth" },
    { "time": 0.8, "root": [0, 0, -0.03] }
  ] }
]
```

- `pose` gives degrees (X, then Y, then Z, like `rotation` of a part) in the bone's own space **on top of its rest pose**, the same meaning as `BonePose`. `root` moves the root bone, in metres.
- A key lists only what it changes. Each bone goes from one key that names it to the next; before the first and after the last it holds. A bone no key names stays at rest.
- `ease`, for the way to the next key: `smooth` (default), `linear`, `hold`.
- `loop` closes the clip: at `duration` every bone is back at its first key. It is also what the preview does. In the game, the Animator's own Loop decides.
- Limits: 32 clips, 60 s each, 300 keys each, unique names (ignoring case), times inside the duration, 1 ms apart.

| `clip` op, `action` | fields |
|---|---|
| `add`, `set`, `remove`, `rename`, `duplicate` | `id` (clip name), `fields` / `to` |
| `key` | `time`, `pose` and `root` merged into the key there (made if missing); a bone set to `null` leaves it; `ease` |
| `removeKey`, `moveKey` | `time`, `to` |

## Verified facts for this part

- `BoneTrack` interpolates linearly between keys and `AnimationPlayer` needs no change: **bake** the easing into tracks at 30 frames per second.
- `BonePose` applies `local = rotation * bind`. For a track that is `Quaternion.Concatenate(rotation, bindRotation)`, bind translation (plus `root`) and bind scale. This also holds for skeletons from files, whose binds are not identity.
- `AnimationClip`, `SkinningData.Clips`, `FindClip` and the Animator's `ClipName` / `Actions` already do the playing. An empty clip name means the longest clip.
- `Controls/CutsceneTimeline.cs` is a working timeline (scrub, drag keys, snapping, zoom of the end) to follow for drawing and mouse handling. Do not generalise it into a shared control.

## Phase 5: Keyframe clips

### 5.1 Parser, baking, operation
`ClipSpec` + `RigSpecParser.Clips`, `ClipBaker.Bake(ClipSpec, SkinningData) -> AnimationClip`, `clip` in `RigOperations`. Renaming, removing or mirroring a bone updates the poses that name it (`mirror` of a bone does not mirror animation). Clips are `ExtraItems` (`clip:<name>`). Fill `SkinningData.Clips` in `GeneratedModelFactory`. Keep neighbouring quaternions in the same hemisphere. Bake the exact key times as well as the 30 per second, so a quick hit is not lost; `hold` gets a key just before the jump.
**Verify:** at every key time the sampled pose equals the key within 0.01 degrees; `smooth` is at half way at half time and slower at both ends; `hold` jumps; the last frame of a loop equals the first; a non-identity bind gives the same pose as `BonePose` with the same rotation; every action once with undo; a clip retargets to Y Bot by name.

### 5.2 Animate in Rig mode
A third tool beside Edit bones and Test pose: **Animate**. A panel under the viewport (`Controls/ClipTimeline.cs`, `ModelEditorViewModel.Clips.cs`, `ModelEditorView.Clips.cs`):
- clip list (New, Duplicate, Rename, Delete), duration, loop, Play/Pause, speed, playhead, previous/next key;
- one row per bone with keys, plus **Root** and a summary row on top; only bones with keys and the selected one are listed.
- **Auto key** (on by default): turning a bone or moving the root at the playhead writes a key there. One drag is one undo step. When it is off, the change is shown but not kept until **Key** is pressed, and moving the playhead drops it.
- Drag keys to retime (snap 0.05 s, 0.1 s with Shift), box select, Ctrl+C / Ctrl+V at the playhead, **Paste mirrored** (names through `RigNames.Swap`; a mirror over X = 0 keeps the X rotation and negates Y and Z), Delete.
- **Onion skin** checkbox: the bones of the previous and next key as faint lines.
- Keys: Space plays, K keys the selected bone, comma and full stop step between keys.

The preview plays the baked clip through 2.3's clip support, extended to take a clip by name from the open document. `T` steps through the three tools.

### 5.3 Ready-made starts, pictures, docs
- Buttons that make an ordinary, editable clip for the humanoid rig: **Idle** (breathing, 3 s), **Wave**, **Jump** (from the crouch to the landing).
- `models_preview`: views `clip:<name>` (six moments in one picture, with their times) and `clip:<name>@<seconds>`. Topic `animation` in `Model_Authoring.md` and `Schema`; `clip` in the `models_edit` description.
- The sample figure gets Idle and Wave, and `RigTest.obsc` gets a figure that switches between them with Animator Actions. Docs as in 4.3.

**Verify:** make a wave by hand without JSON, import, `Animator.Play("Wave")` crossfades with the shared Walking clip; undo through the session; restart. **[HUMAN]** sign-off on the timeline.

---

# Part C: Inverse kinematics

## Phase 6: IK

### 6.1 Solver
`Engine/Animation/IkSolver.cs`, pure CPU, no allocation per call, working on model-space bone matrices and giving model-space rotation changes per bone:
- `TwoBone(root, mid, end, target, pole)`: exact, for arms and legs. The pole says which way the elbow or knee points; without one, keep the current bend, and for a straight limb use the clip-independent default: knees forward (-Y), elbows back (+Y).
- `Chain(bones, target, iterations)`: CCD for tails and tentacles, at most 8 bones, 10 rounds, stop within 1 mm.
- `LookAt(bone, target, forward, maxDegrees)`.

A target out of reach gives a stretched limb pointing at it, without snapping at full length (ease in over the last 2 %). Nothing may return NaN: target on the root joint, zero-length bones.

Add to `AnimationPlayer`: `RotateBone(int bone, Quaternion modelChange)` (turns it about its own joint and updates everything below) and `MoveRoot(Vector3 modelOffset)`. Both edit the last pose, so they go **after** `Evaluate` and `BlendFrom`.
**Verify:** 1 000 random reachable targets are met within 1 mm; bone lengths never change; the pole side holds; the awkward cases above; `RotateBone` equals a hand-made matrix.

### 6.2 Posing with IK in the editor
In Test pose and Animate: a hand, foot or the last bone of a chain also gets a **move** handle (**W** moves with IK, **E** turns). Dragging it solves the two bones above, or the chain. A pole handle shows while such a bone is selected.
**Pin** (key P): pinned hands and feet stay where they are while the root or spine moves; this is how a squat is made. Pins are view state, not saved.
The result is ordinary rotations of the bones in the limb, so it goes into the pose or the key like any other turn. Nothing about IK is stored in the clip.
Solve in the engine, since file skeletons have their own binds: bridge call `EnqueuePoseIk(bone, target, pole, pins, onCompleted)` that returns the new pose. While dragging, send the next request only when the last one has come back.
**Verify:** dragging a hand is smooth on the sample; a squat with pinned feet moves them less than 2 mm at the keys. Between keys feet may slide a little; say so in the docs and suggest a key in the middle.

### 6.3 IK in the game
`Engine/Components/IkComponent.cs`, type id `ik`, "Inverse Kinematics", following `Docs/Agent/Adding_Components.md` (engine type, registry, view model, editor registry, inspector template, checks). A list of goals:

| Field | |
|---|---|
| `Kind` | `Feet`, `Reach`, `LookAt` (saved by name) |
| `Bone` | end bone, or empty for Feet = found from the names (`RagdollRig`'s name rules) |
| `Target` | gameobject to reach or look at; scripts can set a world position instead |
| `Weight` | 0..1, blended over `BlendTime` when it changes |
| Feet | step height (0.35 m), sole height, turn feet to the ground, lower the hips |
| LookAt | maximum angle (70) and how much the spine shares |

- It does no skinning of its own. `AnimatorComponent.Pose()` calls it between the blend and `_skin.Update`. Without a playing Animator it does nothing and says so once in the log. While it is active the Animator must pose **every** frame, also when paused or finished, because the ground or target may move.
- **Feet:** for each foot, `ScenePhysics.Raycast` down from step height above it, ignoring the owner. The ground's height relative to the gameobject's own floor is added to the clip's foot height, so a lifted foot stays lifted. Lower the hips by the lowest foot's offset, solve both legs, then turn the foot to the normal (at most 35 degrees). Smooth the heights over 0.1 s. Fade the effect out when nothing is hit (a jump).
- Work in model space with the entity's scale and rotation taken into account.
- An active ragdoll owns the pose: skip IK. Collapsed and dismembered limbs: skip that goal.
- Script API: `SetTarget(goal, Vector3)`, `ClearTarget(goal)`, `SetWeight(goal, value)`.

**Verify:** checks for add via bridge, inspector edit, clone, save/load, goals on a hand-built skeleton with a flat, raised and missing ground; allocation-free per frame. `RigTest.obsc` gets stairs and a slope with a walking figure, one reaching for a moving ball and one looking at the player. Same for a Mixamo character. **Goal:** 20 characters with Feet under 1 ms in total in Release; write it down. **[HUMAN]** look at the stairs.

Docs: new `Docs/markdown/Inverse_Kinematics.md`, the component in `Gameobject_Components.md`, `Repo_Map.md`, `Engine_Wiring.md`.

---

# Part D: Imported models

Two different cases; the editor picks by itself:

| The imported file | What Rig mode does |
|---|---|
| has **no** skeleton (static FBX, OBJ) | everything of Part A: preset, joints, weights, clips |
| **has** a skeleton (Mixamo, Blender) | bones and weights are shown but locked; test pose, clips and IK work. "Replace the skeleton" is not offered |

## The `.rig` file

`Content/GameObjects/Models/<key>/<key>.rig`, beside the model, never changing the FBX itself:

```jsonc
{ "version": 1, "model": "robot",
  "scale": 0.01, "rotation": [90, 0, 0],     // optional: makes the model metres, Z up
  "rig": { "...": "as in an .omodel; left out when the file has its own skeleton" },
  "parts": [ { "name": "Helmet", "bones": ["mixamorig:Head"] } ],   // meshes by name, only those with a list
  "clips": [ ] }
```

## Verified facts for this part

- `AssetImporter.AppendMgcbEntries` writes `/processor:ModelProcessor` for **every** import, so an FBX's own skeleton and clips are lost today. `Content.mgcb` already references `Obsidian.ContentPipeline.dll`, so `SkinnedModelProcessor` can be used there.
- `SkinnedModelProcessor` builds a file without a skeleton like the stock one, **except** that `PromoteAnimatedNodes` turns the topmost animated node and everything under it into plain bones. For a static prop with an animated node (a door, a fan) that would throw its meshes away. 7.1 has to close this first.
- Imports use `Scale=1` and `Rotation=0`, so many FBX files come in centimetres, Y up, and are corrected on the placed gameobject.
- `ModelDataExtractor` and the scene draw vertices without the model's mesh-node transforms, while `ModelPreviewRenderer.DrawModel` applies `ParentBone`. A model with node transforms can therefore look different in the preview and in the scene. Rig what the **scene** draws: the raw vertices.
- `Assets.ReimportExistingModels` loads imported models at every start; `RegisterModel` in `AssetImporter.ImportFbx` does it at import. `Assets.LoadSkinnedModel` shows the two extra steps for skinned ones: embedded textures and bounding spheres x 1.5.
- Index data may be 16 or 32 bit, parts may share a vertex buffer with `VertexOffset` / `StartIndex`, and importer models are wound clockwise (`GenMesh` is counter-clockwise).
- `.rig` is a new loose file type: it needs `CopyToOutputDirectory` and `CopyToPublishDirectory` in `Engine.csproj`, like `.omodel`.

## Phase 7: Imported models

### 7.1 Keep the skeleton an FBX brings
1. In `SkinnedModelProcessor`: promote animated nodes only when the file contains no mesh at all. Rebuild Y Bot, Walking, Silly Dancing and Wolf and compare bones, clips and vertices with before.
2. New `.fbx` imports use `SkinnedModelProcessor` with the same parameters as now. OBJ stays on `ModelProcessor`. Existing entries in `Content.mgcb` are not touched.
3. When the loaded model has `SkinningData`, do the two extra steps from `LoadSkinnedModel` at both places. Without embedded textures, materials behave as now.
4. Assets right-click > **Re-import with Skeleton** for a model imported earlier: switches its entry to the new processor and rebuilds, keeping placed instances as 2.2 does.

**Verify:** a static FBX and one with an animated node import with the same vertices as before; a Mixamo character imported by dropping it into Assets plays its own clip, retargets Walking, works as a ragdoll and survives a restart. A failed build rolls back as now.

### 7.2 The document
`RigFileAdapter : SpecAdapter` (kind `rig`, list `parts`, id `name`) on the shared `RigSpecParser` and `RigOperations`, opened by `SpecDocumentStore.OpenRig(key)`. Check it against the model's meshes: names, bounds and bones are read once on the game thread and handed to the adapter, so `Check` stays pure and thread-safe. Two meshes with one name become `Name` and `Name#2`. Recovery files, history and "Recover unsaved" work as for models (`RecoveryFiles` only looks for `*.modelrecovery` now).

### 7.3 Rigging the meshes
`ImportedMeshes.Read(Model) -> List<GenMesh>` (positions, normals, UVs, and the original tangents and binormals; undo the winding and put it back on building). Apply `scale` and `rotation`, then `RigWeights.Bind`, then the same skinned model building as 2.1, but **keep each mesh part's own material**. `Complete` (2.2) swaps `definition.Model` when a `.rig` is beside the build, at import and at start. When the file has its own skeleton: do not rebuild; give the model a new `SkinningData` with the baked clips added after the file's own.
`scale` and `rotation` also change the bounds, so update `BoundingBox` and `BoundingBoxOffset` and drop the cached `.bbox` / `.sdft` values for that model. Without them nothing about size changes.
A broken or outdated `.rig` (a mesh that no longer exists) is logged and the model loads static. It never stops the start.

### 7.4 In the editor
- **Open in Model Editor** on an imported model now allows **Rig** (parts and Paint stay off). The button **Save rig** replaces Import as Asset: it writes the file and swaps the model live, keeping placed instances.
- When the model is taller than 10 m or lies on its back, offer **Set size and direction** (choose the up axis, type the height; shown beside the 1.75 m figure). If instances are placed, say how many will change size, and ask first.
- Presets are fitted to the bounds. A scan or a character with wide hair or a cape will be off, so the first message after a preset is: "Check shoulders, elbows, hips and knees".
- One mesh with everything in it is normal here. Then part lists cannot help, only falloff can. If real models show bad armpits or hips, that is the case for Phase 8.
- Over 100 000 vertices: weigh on a worker thread and show the old weights until it is done.

### 7.5 Assistants, sample, docs
`models_open` with a `modelKey` of an imported model opens its rig document; `models_edit`, `models_preview` and `documents_undo` work on it, and `models_import` saves it. `models_list` marks such models `imported`. Docs: `Importing Structure.md`, `Model_Editor.md` ("Rig a model from Blender or the web"), topic `rigging`, `Repo_Map.md`, `Engine_Wiring.md`. For the check, use a static copy of the sample figure's OBJ as an import, so no foreign asset is added to the repo.

**Verify:** the static figure is rigged without JSON and walks; its materials are unchanged; restart; `--build` game; deleting the model deletes the `.rig`; importing a newer FBX under the same key keeps the rig. **[HUMAN]** try one of your own models.

---

## Phase 8 (optional, only if asked): weight brush

Corrections stored as dabs in space, so they survive edits to the shapes: `rig.dabs`: `{ "bone", "at": [x,y,z], "radius", "strength" -1..1 }`, applied after 1.3 and before normalising, in the bind pose, at most 500. One stroke is one operation. Build it only if automatic weights, part bindings and falloff turn out not to be enough on real models.

---

## Risks and what to do

| Risk | Mitigation |
|---|---|
| Clips rotate the wrong way on identity binds | Spike 0.2 proves it before anything is built on it |
| Automatic weights look bad at shoulders and hips | `bend` view, part `bones` lists, falloff; then Phase 8. Do not replace the algorithm |
| Limbs fold like paper | `loops` and the "add loops" warning; the sample shows how |
| A dragged bone lags | A drag rebuilds the whole model. Measure with the sample; if over 33 ms, cache the unweighted meshes by the text without `rig` and only bind again |
| Vertex readers trip over the new layout | They look elements up in the declaration, as for Mixamo models. `ModelDataExtractor`, picking, lightmap bake and ragdoll are covered by the 4.1 scene |
| Re-import disposes buffers that are still drawn | Order in 2.2; tested with a placed instance |
| Euler angles jump when a bone turns more than 180 degrees between keys | Interpolation is on quaternions and takes the short way; the docs say to add a key in between |
| Feet jitter or the hips bounce with IK | Smoothing over 0.1 s, fade out without ground; test on stairs before tuning anything else |
| The new processor breaks static imports | 7.1 step 1 comes first, with before/after comparison; OBJ and old entries stay as they are |
| Imported models change size in finished scenes | `scale` / `rotation` are only written when chosen, after a question |
| The plan is long and context runs out | One phase per session. PROGRESS.md must be enough to continue from |
| Symmetry edits the wrong bone | Only pairs from `RigNames.Swap` where both bones exist |

## Commands

```powershell
dotnet build Engine.slnx /property:GenerateFullPaths=true "/consoleloggerparameters:NoSummary;ForceNoAlign"
dotnet run --project Tests\Components\Components.csproj -- --modelgen
dotnet run --project Tests\Components\Components.csproj -- --modelgen --graphics
```

Close Anvil and the engine first if you started them: they lock the build output. Do not import from the command line while Anvil is open. Do not commit unless asked. Run the whole check suite once at the end of each phase.

## Definition of done

Part A:
1. The test under **Goal** passes in Anvil, by hand, without the JSON pane.
2. The figure still walks after an editor restart and in a built game.
3. Ragdoll, Armature posing and shared clips work on it with no code of their own for generated models.
4. Models without a rig build, preview, paint and import exactly as before.
5. An assistant can rig a model over MCP and see the result.

Part B: a clip made by hand on the timeline plays from a script and crossfades with a Mixamo clip.

Part C: a squat can be posed by moving the hips with pinned feet, and a walking character's feet follow stairs in Play.

Part D: a static FBX can be rigged and walks, and an FBX with a skeleton keeps it on import.

Every part: all checks pass, its docs are updated, and its gaps are in PROGRESS.md and ISSUES.md. Changelog and a MINOR version per part.
