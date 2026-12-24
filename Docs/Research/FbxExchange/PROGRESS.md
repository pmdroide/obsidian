# FBX in the Model Editor: progress

## Tasks

- [x] 0.1 Progress file
- [x] 1.1 FbxWriter
- [x] 1.2 Checks
- [x] 2.1 View model
- [x] 2.2 Button
- [x] 3.1 EngineSpace
- [x] 3.2 Importer
- [x] 3.3 Whose folder is it
- [x] 3.4 Checks
- [x] 4.1 Spike: painting real meshes
- [x] 4.2 Side files
- [x] 4.3 `imported` shape
- [x] 4.4 `image` paint layer
- [x] 4.5 Clips with a file
- [x] 4.6 Converter
- [x] 4.7 Load, Make editable
- [x] 4.8 Checks
- [x] 5 Docs

## Notes
- Phase 1: Blender 5.2 bounds of the new writer's figure equal the plan's (REST and WAVE 0.4).
- Painted material names get `_painted` only when the plain material is exported too.
- 3.1: Y Bot, Walking, Silly Dancing and Wolf are byte-identical after a forced rebuild.
- 3.2: for an .obj the .mtl is searched as well, or its pictures would never be named.
- 3.3: a failed re-import now restores the earlier file instead of deleting the folder.
- Still to do by hand: the Export button in Anvil, and dragging a Blender and a Mixamo file into Assets.
- 4.1 spike (Release, `PaintLayout.Build`/`Bake` on the file's triangles): Y Bot 2 meshes, 27 850 points, 55 320
  triangles: 833 charts, density 512 (fits), layout 2.2 s, bake 66 ms, rebuild 2.0 s. Wolf 1 036 points,
  2 060 triangles: 79 charts, 7 ms. Decision: direction charts stay (no own-UV layout); the unwrap of an imported
  part is cached by its geometry file, made at scale 1 and stretched by the part's scale, and parts unwrap in parallel.
- 4.8: all checks pass. Found by them: a static Z-up FBX loaded with Y up, because `BakeMeshes` baked the root's
  transform and also left it on the root; fixed for files without a skeleton.
- Deviation in 4.6: a picture found only by its name replaces the base colour only of white or grey materials (another
  model's `_BaseColor` in the same folder painted over the figure's colours).
- Top test in Anvil with a Blender re-export of the figure: loads at 1.75 m, waves, Edit keys (33 keys, within 0.5
  degrees), delete hand, add box, undo/redo, import, place, asset loads after a restart. Export FBX button works.
- Still for a person [HUMAN]: paint on a loaded model with the brush, save/reload by hand, drag Blender and Mixamo files
  into Assets, a textured Blender prop, `--build` with a loaded model in a scene, Unity/Unreal/Autodesk.
