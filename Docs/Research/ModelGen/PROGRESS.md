# Model Editor + Map Editor: Progress

Plan: [PLAN.md](PLAN.md). Updated 2026-12-21.

## Tasks

- [x] 0.1 Progress file
- [x] 0.2 Spike: OBJ round trip
- [x] 0.3 Spec schema document (`Docs/Agent/Model_Authoring.md`)
- [x] 1.1 Spec model and parser
- [x] 1.2 `GenMesh` and shapes
- [x] 1.3 Transforms, `on`, arrays, mirror, groups, pivot
- [x] 1.4 OBJ/MTL writer
- [x] 1.5 Sample specs
- [x] 1.6 Shared document: operations, revisions, undo
- [x] 2.1 In-memory GPU model
- [x] 2.2 `ModelPreviewRenderer`
- [x] 2.3 Import
- [x] 2.4 Bridge API
- [x] 3.1 Workspace tab
- [x] 3.2 Layout and viewing (gaps below)
- [x] 3.3 Direct manipulation (gaps below)
- [x] 3.4 Working with an assistant (gaps below)
- [x] 3.5 Entry points (gaps below)
- [ ] 3 [HUMAN] sign-off on the look and the feel
- [x] 4 MCP model tools
- [ ] 4 verify from a real Claude Code client, with a person editing at the same time
- [x] 5.1 Map parser and authoring doc
- [x] 5.2 Rooms, walls, openings, slabs, stairs
- [x] 5.3 Terrain, paths, water, placing, scatter
- [x] 5.4 Playability check
- [x] 5.5 Plan data
- [x] 5.6 Templates
- [x] 6.1 Scene link and loading
- [x] 6.2 Scene synchronisation
- [x] 6.3 Bridge API
- [x] 6.4 Measure
- [x] 6.5 Scene pictures
- [x] 7.1-7.4 Map Editor tab (gaps below)
- [ ] 7 [HUMAN] two-room house within ten minutes; Player run
- [x] 8 MCP map and scene tools
- [ ] 8 verify with a real assistant ("build an inn") while a person edits
- [x] 9 Docs and polish

Part C, texture painting (planned; the two examples and a prototype are in `examples/`):

- [x] 11.1 Paint layers: parser and `layer` operation
- [x] 11.2 Texture layout
- [x] 11.3 Painter
- [ ] 11 [HUMAN] sign-off on the look
- [x] 12.1 Preview
- [x] 12.2 Import
- [x] 12.3 Painting in the editor
- [ ] 12 [HUMAN] paint both looks by hand
- [x] 13 Assistants, samples, docs

## Texture painting (Part C)

- One texture atlas per model. UVs are put on each part's shape before copies, so copies share them.
- Flat faces are charted with `LightmapUnwrap`, grouped by the face their normal points to; curved sides unroll from the shape's UVs. A face of several charts is measured as one rectangle.
- Release build, default chest (1396 x 1588): full bake 125 ms (goal 150), after changing the lid 48 ms (goal 30). Pixel chest 4 ms. Debug is about twice that.
- The preview bakes on the game thread, not a worker (the plan asked for a worker).
- While a stroke is drawn, its pixels are written straight into the preview texture; the layers are baked again on release.

Differences from the plan and gaps:

- Layers reorder with up/down buttons, not drag. Ready-made layers have no pictures, nor does the template picker.
- The flat texture is a switch that replaces the 3D view, not a view beside it. The pixel grid is only in the `texture_grid` picture.
- No brush outline under the mouse.
- Changing the style does not ask first: brush files are only resampled at bake time, so nothing is lost.
- Unused brush files are not deleted.
- A painted material with a `.mat` takes its base colour from the spec, not the `.mat`.
- `texture` settings are always at the bottom of the paint properties, not only when nothing is selected.
- Not checked: sharpness of a placed pixel model in `scene_capture` from 1 m and 20 m, a lightmap bake on a painted model, textures in a standalone game build, save and restart of a hand-painted model in Anvil, and the two assistant prompts of Phase 13 over a real MCP client.
- **[HUMAN]** sign-off on the look and on painting by hand.

## Maps (Phases 5 and 6)

Measured on this machine (Debug build):

| Map | Compile | Sync | Playability check |
|---|---|---|---|
| corner_shop (13 objects), edit two walls | 5-10 ms | 2 ms (30 ms with the first rebuild) | 120-140 ms |
| 1 427 objects (terrain and 1 400 boxes) | 88 ms | create 122 ms, one more item 55 ms | not timed |

Changes from the plan:

- The check flood-fills with radius 0.35 m on a 0.2 m grid. It runs only when `MapReport.Issues` is first read, because it is much slower than the edit.
- Generated model keys hold a hash of the content (`map:<name>/<hash>`), so equal meshes share one model and nothing needs replacing or counting.
- The map is compiled on the game thread (load and apply), not on a worker.
- Generated gameobjects get no Material component: the map owns their material, and a component would fight the sync.
- `EnqueueCreateMap` takes a name and the map's JSON. `EnqueueDetachMapObject` was added.
- A scene whose `.omap` cannot be read is not saved at all; there is no "save anyway".
- A scene with rotated objects may differ in the last digit of a rotation after load and save, as any scene does.
- One added item in the 1 400-object map is 55 ms (goal 50). Scatter is not merged per cell.

Not measured: frame time with 1 500 objects, loading a built game (`--build`).

## Map Editor tab (Phase 7)

Tried in Anvil: template into a new scene, draw a room beside another, add a door, resize a shared wall, place a prop,
undo/redo, history, Issues. It found a crash of the whole viewport (the distance field pass on generated models),
which is fixed.

Not done:

- No terrain brushes (terrain is edited as features in Properties or JSON).
- No typed dimensions, no Shift corner-by-corner rooms, no drag of walls or openings along a wall except in Select.
- No snapping to alignment with neighbours or to 15 degrees.
- No rulers beyond the grid numbers; the 3D camera is shown on the plan but cannot be dragged.
- Outline has lock but no hide.
- No "Play from here", no drag from the Assets panel onto the plan.
- Not exercised by hand: stairs, scatter, zone, save and reload, Play.

## MCP map and scene tools (Phase 8)

Ten tools, 31 in all. Changes from the plan:

- `scene_capture` answers with the picture itself instead of an operation to poll.
- `maps_preview` draws on the CPU (`Engine/Maps/PlanPicture.cs`), with its own small letters.
- `documents_undo` takes no `sceneGeneration`; it is refused unless the document is the open scene's map.
- An edit from an older revision is merged when it touches nothing that changed since (as for models).
- For node IDs, `maps_check` `from`/`to` tries several spots of the node, so a prop in the middle does not count as
  unreachable.

The tools are checked against a real engine scene (`MapChecks.Tools.cs`), not yet from a separate assistant session.

## Spike 0.2 answers (real mgcb build, FbxImporter + ModelProcessor)

1. Z stays up: a 0..1 m tall OBJ loads with bounds Z 0..1. No axis swap.
2. The importer turns the OBJ's counter-clockwise faces into the engine's clockwise winding, so `ObjWriter` does not flip. The in-memory path flips the indices itself.
3. Each `o`/`usemtl` part becomes its own `ModelMesh` with its own `Kd` colour.
4. Mesh names are the OBJ `o` names (`band`, `band_1`); bones are identity; vertex elements are Position, Normal, TexCoord, Tangent, Binormal.
5. An in-memory `ModelDefinition(model, box)` with no SDF works as a normal gameobject (deferred renderer, normal map, physics triangle read).

## Changes from the plan

- The preview renders **before** the main frame (`ScreenManager`): switching render targets afterwards discards the back buffer.
- Bridge: `EnqueueCaptureModelPreview` also takes a spec or model key and highlight names; `SetModelPreviewCamera` takes a pan; `GetModelPreviewViewProjection` was added for the handles.
- Dragging the face of a size that is a lone parameter (`"=height"`) changes the parameter, without asking; any other formula gets the amount added to it.
- MCP pictures are returned as image content blocks, smaller when they would pass about 3 MiB. The fallback to files was not needed.
- The editor calls assistant changes "Assistant" (the client's name is not known).

## Not done in Phase 3

- Part tree: no drag to reorder or group, no hide while editing, no shape icons.
- Clicking an issue selects the part but does not focus the field.
- The template picker has no pictures.
- Parts changed by someone else are written in gold instead of flashing once.

## Checks

- `dotnet run --project Tests/Components/Components.csproj`: all pass, including the model, document and MCP checks. One destruction timing check (50 ms budget) failed once under load and passed on the rerun.
- `... -- --modelgen --graphics`: passes (import, restart, re-import, preview, pictures over the MCP tools). `Content.mgcb` is restored afterwards.
- Anvil, driven by hand: opened samples, picked and dragged a part (its formula was kept), undo, added a shape on top of another, drew the barrel's profile, Place in Scene.
- `MapChecks` (parser, geometry, playability, templates, document edits) and, with `--graphics`, map scenes: create, edit with stable IDs, viewport move, save/load, changed and missing map, capture.
- `... -- --modelgen --graphics` also runs the map tool checks.
- Screenshots: [shots/](shots/).
