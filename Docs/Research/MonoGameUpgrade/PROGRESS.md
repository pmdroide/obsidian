# Progress on PLAN.md

Branch: `monogame-3.8.6`. Machine: RTX 3060 (driver 621.47), .NET SDK 10.0.203.

## Phase 0: Baseline (done 2026-12-24)

Checks on 3.8.4.1: `--graphics` 2148 passes, `--destruction --graphics` 58, `--forward-graphics` 23, `--modelgen --graphics` clean.

Why checks were failing before (all three were problems with the checks, not the engine):

- Pause menu: expected 9 settings rows; 3 volume rows were added later (11), which also moved the row the check changes.
- "Three heavy punches": asked for more than 60 voxels. At 0.2 m voxels a heavy punch breaks a hole about 0.3 m across; 8 voxels in three punches is the intended behaviour. The check had never been run.
- Behind it, "a hit removes voxels" forgot the voxels the punches had already removed.
- `--modelgen --graphics` passes in the real checkout.

Reference material (git-ignored, in `reference/`): `base/` pictures and `*.bench.json`, `models_384/` built models.
Take and compare: `python tools/capture.py reference/<name> [--bench]`, `python tools/compare.py reference/base reference/<name>`.

Two runs of the same build differ only in `particles` (mean 1.4 of 255, 4 % of pixels over 8) and slightly in `weather` (mean 0.4). That is the noise floor.

## Phase 1: MonoGame 3.8.6.1 on DirectX 11 (done 2026-12-24)

Same check counts as phase 0, plus the new ones. All 22 models within 0.1 mm (`tools/ModelCompare`). Frame times within 3 %. Published build, and resize, maximise, picking, gizmo, Play in Anvil.

Surprises, beyond what the plan expected:

- **The new Assimp loses scale as well as rotation** in bone offsets, and meshes of one rig can be in different spaces. The prototype's fix (multiply the root bone by the first mesh) is not enough; `BindToScene` places every bone from its own mesh. Tested against 3.8.4.1 with five Blender files.
- **Static single-mesh FBX + Engine Space crashed** `SkinnedModelProcessor` (hung on 3.8.4.1). Fixed; this is what Import does with every new `.fbx`.
- **`mgcb` 3.8.6.1 was coming from an old temporary folder** (tool resolver cache, left by the planning session). See `ISSUES.md`.
- The animation workaround in `FbxAnimationReader` is still needed: without it the legs of the Mixamo walk stretch 43 cm.
- **Wolf's unexplained bytes:** float rounding (under 4e-7) in bind matrices, all inside the skinning block.
- `ERRORText`, `arrow`, `arrowRound`: same polygons, cut into triangles along other diagonals.

Picture differences against `base`, all explained:

- Text: font glyphs now record a left bearing (same advance), so text sits a few pixels right. MonoGame's change; kept.
- Textures: JPEG decoding is now close to libjpeg (it was off by 7 of 255 on average for one normal map), `sky.dds` is recompressed (mean 0.05), mip levels use another filter.
- `animation`: ragdolls settle a few pixels apart (rounding in bind poses, amplified by the physics).

`reference/p1/` holds the pictures on 3.8.6.1: compare later phases against these.

## Phase 2: ready for other backends, still DirectX 11 (done 2026-12-24)

All 53 files built from `Content/Shaders` are byte-identical to phase 1's on DirectX 11. All check groups pass. All shaders build for `DesktopVK`, and the engine compiles for Vulkan (not yet run). Frame times unchanged.

Surprises:

- **HLSL `const` without `static` is a parameter.** `OUTPUTCONST` (point lights) and `CLIP_VALUE` (alpha test) would have been 0 on Vulkan. The DX11 comparison check found them; 194 values now match MonoGame's.
- One default is a quotient (`float2(1.0f / 1280.0f, ...)`), so the parser reads `a / b`.
- mgcb defines `SM4` on DirectX 11, `SM6` on Vulkan (with `VULKAN`) and DX12 (with `HLSL`).
- **The `menu` picture is not deterministic**: several variants from one build (the dancing figure's pose), up to mean 1.6. Compare against more than one capture before blaming a change.
- Git Bash rewrites mgcb's `/switch` arguments: run mgcb by hand from the `Content` folder with relative paths, or from PowerShell.
