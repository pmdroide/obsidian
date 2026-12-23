# Performance results

Target: p95 at or under 16.7 ms at 1920x1080 Release. How to reproduce: [Performance.md](../../markdown/Performance.md).

## Baseline

Run `20261222-204649-baseA` (2026-12-22), commit 760b037+dirty, 3 runs per scene, medians.
AMD Ryzen 7 5700G with Radeon Graphics, NVIDIA GeForce RTX 3060, Microsoft Windows 10.0.26300, .NET 10.0.7.

| Scene | Runs | p50 ms | p95 ms (spread) | GPU ms | CPU ms | KB/frame | Bound | Hitches |
|---|---|---|---|---|---|---|---|---|
| LookDev | 3 | 7.32 | 8.17 (0.11) | 7.25 | 1.06 | 56.1 | gpu | 0 |
| SceneLoadingArena | 3 | 7.78 | 11.85 (1.20) | 7.76 | 7.65 | 1166.6 | gpu | 39 |
| PunchTest | 3 | 16.62 | 18.39 (0.69) | 16.51 | 6.96 | 90.6 | gpu | 6 |
| DemolitionTest | 3 | 5.53 | 6.39 (0.22) | 5.46 | 0.70 | 25.4 | gpu | 1 |
| VoxelTest | 3 | 5.83 | 11.07 (0.04) | 5.74 | 0.98 | 55.4 | gpu | 44 |
| WaterTest | 3 | 7.61 | 13.13 (0.21) | 7.52 | 1.22 | 97.0 | gpu | 45 |
| FoliageTest | 3 | 6.30 | 11.84 (0.20) | 6.22 | 0.47 | 31.6 | gpu | 41 |
| NpcTest | 3 | 5.28 | 5.88 (0.03) | 5.22 | 0.64 | 43.1 | gpu | 1 |
| ParticleTest | 3 | 5.10 | 10.63 (0.04) | 5.01 | 0.85 | 98.0 | gpu | 78 |
| WeatherTest | 3 | 7.95 | 13.35 (0.04) | 7.86 | 0.78 | 76.6 | gpu | 39 |

A second run of the same build compared as "same" on every scene. Only **PunchTest** misses the target, and it is
unsteady: its p50 was 16.6 ms in one run and 13.1 ms in the other (Shadows and `AnimatorComponent`).

Most expensive scopes per scene (average ms):

| Scene | Bound | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|---|
| LookDev | GPU | FroxelFog GPU 1.14 | Compose GPU 1.14 | Shadows GPU 0.77 | EnvironmentMap GPU 0.74 | DeferredLights GPU 0.64 |
| SceneLoadingArena | GPU | Compose GPU 1.65 | GBuffer CPU 1.54 | Shadows CPU 1.20 | FroxelFog GPU 1.15 | CubeMap GPU 0.58 |
| PunchTest | GPU | Shadows GPU 8.88 | AnimatorComponent CPU 4.30 | GBuffer GPU 1.89 | Compose GPU 1.06 | FroxelFog GPU 0.97 |
| DemolitionTest | GPU | Compose GPU 1.18 | FroxelFog GPU 1.14 | Shadows GPU 0.41 | AutoExposure GPU 0.40 | GBuffer GPU 0.39 |
| VoxelTest | GPU | Compose GPU 1.16 | FroxelFog GPU 1.06 | CubeMap CPU 0.60 | Shadows GPU 0.60 | Bloom GPU 0.40 |
| WaterTest | GPU | Weather GPU 1.58 | Compose GPU 1.18 | FroxelFog GPU 1.04 | CubeMap CPU 0.65 | PhysicsStep CPU 0.51 |
| FoliageTest | GPU | Compose GPU 1.24 | FroxelFog GPU 1.03 | GBuffer GPU 0.81 | CubeMap CPU 0.70 | Shadows GPU 0.55 |
| NpcTest | GPU | Compose GPU 1.23 | FroxelFog GPU 1.08 | GBuffer GPU 0.61 | AutoExposure GPU 0.39 | Bloom GPU 0.35 |
| ParticleTest | GPU | Compose GPU 1.26 | FroxelFog GPU 0.97 | CubeMap GPU 0.62 | GBuffer GPU 0.42 | AutoExposure GPU 0.39 |
| WeatherTest | GPU | Weather GPU 1.75 | Compose GPU 1.22 | FroxelFog GPU 0.97 | CubeMap CPU 0.69 | GBuffer GPU 0.68 |

## Limits (stress, phase 3)

Run `20261222-210415-stress`. Over budget means p95 above 16.7 ms; breakables also when one frame is above 50 ms.

| Scenario | Max n at 60 FPS | Bound at the limit | What grows or spikes | Growth (1 = linear) |
|---|---|---|---|---|
| static_same | 2750 | CPU | `Scripts` CPU (no scripts in the scene) | Scripts 1.98 |
| static_unique | 1187 | GPU | `Bridge` CPU spike every 6th frame, `Scripts` | Scripts 1.76 |
| offscreen | 3000 | CPU | `Scripts` CPU | Scripts 1.94, Shadows CPU 1.36 |
| moving | 1625 | CPU | `Shadows` CPU, `Scripts` | Shadows GPU 3.15, Scripts 1.85 |
| lights | 5632 | GPU | `DeferredLights` GPU | 0.99 |
| lights_shadow | 416 | GPU | `DeferredLights` GPU | 0.99 |
| physics_pile | 1187 | CPU | CPU: physics, `Scripts`, shadows | Shadows GPU 2.43, Scripts 1.83 |
| ragdolls | 5 | GPU | Spikes; `Shadows` GPU, `PhysicsEvents` | 0.8 |
| animated | 5 | GPU | `Shadows` GPU, `AnimatorComponent` CPU | 0.97 |
| npcs | 352 | CPU | `PhysicsStep` CPU | PhysicsEvents 1.45, Scripts 1.40 |
| particles | 256 | GPU | `Bridge` CPU spike every 6th frame | Particles 1.41 |
| breakables | **0** (one is over) | GPU | One frame of 186 to 289 ms when they break | - |

The full tables (n against p50, p95, CPU, GPU) are in `Tools/Bench/out/20261222-210415-stress/stress.md`.

## Feature costs (sweep, LookDev)

Sweep on Scenes/LookDev.obsc; reference p95 8.13 ms, GPU 7.24 ms, CPU 1.04 ms (spread of the reference: GPU 0.08, CPU 0.04).

| Run | GPU ms | GPU difference | CPU ms | CPU difference | p95 ms |
|---|---|---|---|---|---|
| reference | 7.24 | +0.00 | 1.04 | +0.00 | 8.13 |
| g_ssao_draw=false (1) | 7.03 | -0.21 | 1.04 | +0.00 | 7.92 |
| g_SSReflection=false | 7.10 | -0.14 | 1.07 | +0.03 | 8.39 |
| g_FroxelsEnabled=false | 5.13 | -2.11 | 1.03 | -0.01 | 5.93 |
| g_taa=false | 7.10 | -0.14 | 1.06 | +0.02 | 7.97 |
| g_fxaa=false | 7.24 | -0.00 | 1.10 | +0.06 | 8.13 |
| g_BloomEnable=false | 6.82 | -0.42 | 1.06 | +0.02 | 7.65 |
| g_AutoExposure=false | 6.81 | -0.43 | 1.05 | +0.01 | 7.64 |
| g_environmentmapping=false | 6.51 | -0.73 | 0.99 | -0.05 | 7.33 |
| g_forwardenable=false | 6.64 | -0.60 | 0.85 | -0.19 | 7.54 |
| g_drawdecals=false | 7.11 | -0.13 | 1.04 | -0.00 | 8.02 |
| p_physics=false | 7.25 | +0.01 | 1.04 | -0.00 | 8.14 |
| g_taa=false g_fxaa=false | 6.95 | -0.29 | 1.08 | +0.04 | 7.83 |
| g_occlusionculling=true | 7.00 | -0.24 | 1.11 | +0.07 | 7.90 |
| g_batchbymaterial=true | 7.26 | +0.02 | 1.07 | +0.03 | 8.22 |
| 1280x720 | 4.19 | -3.05 | 0.90 | -0.14 | 4.88 |
| 2560x1440 | 11.07 | +3.83 | 1.10 | +0.06 | 12.27 |

(1) Measured in a second run (`20261222-214603-sweep-ssao`, difference -0.21 against its own reference): the first
attempt crashed the engine, see below.

- GPU time follows the pixel count (4.2 / 7.2 / 11.1 ms at 720p / 1080p / 1440p): LookDev is limited by full-screen passes.
- The most expensive feature is volumetric fog (`g_FroxelsEnabled`, 2.1 ms of 7.2). Then environment mapping 0.7,
  forward 0.6, bloom and auto exposure 0.4 each.
- `p_physics`, `g_batchbymaterial` and `g_fxaa` (with TAA on) make no difference here.

## Leaks and hitches (soak)

600 s of Scenes/PunchDemolition.obsc, 61000 frames, 4 gen 2 collections.

| | first minute | last minute | change |
|---|---|---|---|
| p95 ms | 12.11 | 10.60 | -12 % |
| working set MB | 336 | 337 | +0 % |
| managed heap MB | 184.5 | 172.1 | -7 % |

20 reloads: working set 369 MB after the third load and 385 MB after the twentieth (+4 %), managed heap 41.1 to
41.3 MB. The longest frame of a reload is about 85 ms. **No leak found** (nothing grew by more than 10 %).

## What the numbers show

Confirmed in the code:

1. **The script update is n x n.** `PlayModeController.UpdateScripts` calls `BasicEntities.Contains(e)` for every
   entity (`Engine/Logic/PlayMode.cs:129`). 4 000 cubes without a single script cost 15 ms.
2. **The standalone game builds editor snapshots.** `EditorBridge.DrainAndPublish` publishes every 6th frame
   without checking `IsHostedByEditor`. It sets the p95 of `static_unique` and `particles` (`Bridge`, up to 20 ms).
3. **The environment cube is captured again every 0.5 s** while the day/night cycle runs (`EnvironmentSky`): one
   frame of about 20 ms CPU and GPU every 31 frames. It is why VoxelTest, WaterTest, FoliageTest, ParticleTest and
   WeatherTest have a p95 near twice their p50.
4. **The shadow redraw check is n x n** when a changed mesh group has nothing visible
   (`MeshMaterialLibrary.CheckShadowMapUpdateNeeds`): the inner loop doesn't use the outer index.

Measured, cause not yet traced:

5. **Animated characters are expensive**: about 1.7 ms GPU in `Shadows` and 0.8 ms CPU in `AnimatorComponent` each.
   Five is the limit, and it is why PunchTest misses the target.
6. **Breaking has a large first cost**: one vase gives a 186 ms frame, eight give 289 ms.
7. **Ragdolls spike** (frames up to 55 ms, p95 three times p50) with only four or five of them.

## Proposed fix order

| # | Fix | Expected gain | Size | Looks or architecture change |
|---|---|---|---|---|
| 1 | Script update without the list search | 15 ms at 4 000 objects; raises most object limits | Small | No |
| 2 | No editor snapshots in the standalone game | Removes the 6th-frame spike (static_unique, particles) | Small | No |
| 3 | Shadow redraw check: drop the outer loop | Offscreen and moving objects | Small | No |
| 4 | Skinned characters in shadows, then animation CPU | PunchTest under 16.7 ms | Investigate first | Maybe: shadow detail |
| 5 | Spread the environment capture over frames | Removes the 0.5 s spike in 5 of 10 core scenes | Medium | Slight: reflections update a face at a time |
| 6 | Trace and fix the breaking and ragdoll spikes | Frames of 55 to 290 ms | Investigate first | Unknown |
| 7 | Instancing for equal mesh and material | `GBuffer` CPU (4.4 ms at 4 000 cubes) | Large | **Architecture: design first** |
| 8 | Multithreaded physics | `PhysicsStep` (NPCs, piles) | Medium | Threading: needs your OK |

1 to 3 are safe and cheap. 4 is the only one needed to meet the target in the `core` scenes. 7 and 8, and any
volumetric fog quality trade-off, are your decisions.

## Found while testing

`--set g_ssao_draw=false` (and the other settings that write into a shader) crashed the engine at start, because
`--set` was applied before the content manager existed. Fixed in `Engine/Engine.cs`.

## Phase 4: fixes so far

The limits table above was measured **before** these; the stress runs have not been repeated (stopped by the owner).
Medians of 3 runs, before -> after.

| Fix | Measured | Verdict |
|---|---|---|
| 1. Script update without the list search (`PlayModeController.StillListed`) | static_same 4 000 p50 22.6 -> 7.2 ms; offscreen 4 000 18.4 -> 5.3; SceneLoadingArena 7.8 -> 6.4; nothing in `core` worse | kept |
| 2. No editor snapshots in the standalone game (`EditorBridge.PublishSnapshots`) | p95: particles 512 34.2 -> 7.3 ms; static_unique 2 000 24.6 -> 5.8; SceneLoadingArena 9.7 -> 8.3; less memory per frame in most `core` scenes | kept |
| 3. Shadow redraw check without the outer loop | 4 000 hidden moving cubes: `Shadows` CPU 5.21 -> 5.28 ms. It grows linearly, so the problem read in the code (point 4 above) doesn't show in practice | reverted |

All component checks passed with fixes 1 and 2.
