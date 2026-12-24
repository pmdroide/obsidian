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

## Phase 3: the game on Vulkan (started 2026-12-24, stopped at a decision)

No Vulkan frame has been shown yet. DirectX 11 is unchanged: shaders byte-identical, all `--graphics` checks pass.

Fixed or worked around so far:

- Shader resources without `register` get slot -32 (shown as 224). `ShaderRegisters` adds registers when building for Vulkan or DX12.
- A vertex shader using `SV_VertexID` is listed as wanting `TEXCOORD0`. The full-screen triangle declares a dummy one on Vulkan.
- Bool parameters are typed `Int32`, so `SetValue(bool)` and `GetValueBoolean` throw. `ShaderDefaults` retypes them; defaults lists every bool.
- A `Load`-only texture named in an unused `sampler_state` is dropped. Those bindings are left out under `SM6`.
- A texture with two samplers becomes two parameters, `sampler+texture`. `TextureParameter` sets both.

**MonoGame 3.8.6.1 only binds a texture and its sampler when both have the same slot** (slot 0 may be shared).
Separate samplers are not implemented in `MGG_Vulkan.cpp`, and `develop` has the same code. Chosen on 2026-12-24
(**[HUMAN]**): fit our shaders to it. `ShaderRegisters` does that when building for Vulkan or DX12: a sampler per texture,
and a second texture declaration where one texture has two samplers. All 49 shaders build and follow the rule.
`Forward` (15 textures) and `DeferredEnvironmentMap` (16) are at or near the limit of 16.

**Now stopped: the GPU faults.** The game runs and off-screen targets have content, but the window is black.

- Windows logged `nvlddmkm` event 153 (NVIDIA driver error) 23 times while the Vulkan build was being run, none before.
- With early returns in `Renderer.Draw` the screen stays good until the environment cube capture, and stays good when
  its `DrawGBuffer` call is skipped. The cause inside that draw is not known.
- With the Vulkan SDK's validation layer (installed 2026-12-24) the device is lost (`VK_ERROR_DEVICE_LOST`). Before
  that: render targets sampled in the wrong layout and an image view destroyed while in use, both inside MonoGame.
  The problems are listed in `MONOGAME_BUGS.md`; the log is `reference/vulkan-validation.log`.

Phase 3 cannot be finished from the engine's side on 3.8.6.1. It needs a fixed or patched MonoGame.

Also found: `Texture2D.GetData` on a render target only flushes when the target was also sampled, so it can return old
pixels. Distance field generation reads targets this way.

## Phase 5: DirectX 12 (tried 2026-12-24, not finished)

Builds with `-p:ObsidianBackend=DX12` and draws the game. Much further than Vulkan, but not usable yet.

Fixed to get there (DirectX 11 shader files are byte-identical, 53 of 53):

- Every `Load`-only texture needs a sampler, so each `Load` is rewritten to also name one (`ShaderRegisters`).
- MonoGame could not read some of DXC's reflection text, losing parameters in 7 shaders (`DirectX12ReflectionFix`).
- DXC does not treat a vertex shader's `POSITION` output as `SV_Position`; without that the first full-screen draw failed with `E_INVALIDARG` (`ShaderRegisters`).
- `SV_VertexID` needs a dummy element in the full-screen triangle's vertex declaration.

Against the DirectX 11 pictures in `reference/p1` (mean difference out of 255, taken after 180 frames):

| Scene | Mean | Scene | Mean |
|---|---|---|---|
| glass | 0.2 | menu | 1.2 |
| lookdev | 0.2 | particles | 1.3 |
| godrays | 0.4 | animation | 1.8 |
| source2 | 0.5 | uishowcase | 3.4 |
| materials | 0.5 | foliage, water | 29, 56 (geometry black) |

Fixes since the first run: particles (vertex offset), `uishowcase` stripes (DXC reorders floating-point maths, so pixel shader results are now `precise`), and no generated mipmaps on cube captures (lookdev was 1.2, materials 1.8).

`weather` crashed (`SEHException` in a draw) and the NVIDIA driver logged 12 errors (`nvlddmkm` 153 and 13) at that moment. Do not run it on DirectX 12 until that is understood. No other run logged errors.

Black geometry (`FoliageTest`, 1280x720):

- Depends on the frame number, the same every run: correct at 120 and 180 frames, black at 300, correct or partly correct at others.
- At 300 frames every geometry pixel reaching temporal anti-aliasing is invalid (NaN or infinity); the sky is fine.
- Turning off screen-space reflections or anti-aliasing avoids it. The G-buffer, sun, shadows and HDR view are correct.
- Turning off the froxel passes (`g_FroxelsEnabled`) also avoids it; turning off only the fog composite (`g_FroxelFogEnabled`) does not.
- Any edit to `DeferredCompose.fx` that tests its inputs for NaN makes it go away without flagging a pixel, so the shader itself may not be at fault.
- Filtering NaN out of the reflection shader's output does not help, so the source is elsewhere. Not found.

With the D3D12 debug layer (Graphics Tools installed; enabled from a .NET startup hook calling `ID3D12Debug::EnableDebugLayer`, messages read from `OutputDebugString`):

- It found the two mipmap faults in `MONOGAME_BUGS.md`. With cube mipmaps off on DirectX 12 its only remaining errors are six render targets used before being cleared. The black geometry is still there.
- `g_environmentmapping=false` avoids it. Marking `DeferredEnvironmentMap`'s values showed its diffuse/occlusion terms invalid on all geometry, but splitting the test further made the fault vanish (ground equal to DirectX 11).
- So it moves with shader code shape and frame number. Unproven guess: shaders reading wrong data (MonoGame's constant or descriptor upload) rather than bad maths.

Next: check what MonoGame uploads for the environment pass (constants, descriptors), for example with a PIX capture of a black frame.
