# Reflection noise: plan

For Sonnet. Goal: remove the speckle, blotches and stripes on reflective surfaces. Keep progress in `PROGRESS.md` beside
this file.

![before left, after right; SSR buffer below](before_after.png)

## Cause (tested 2026-12-22, LookDev, `--camera 4.6,-3.2,2.0,4.4,0,0.5`)

The noise comes from **screen-space reflections** (`Engine/Content/Shaders/ScreenSpace/ScreenSpaceReflections.fx`). It is
gone with `--set g_SSReflection=false`; SSAO on or off makes no difference. In the shader:

1. **3 steps for a ray across the whole screen** (`g_SSReflections_Samples`). Rays jump over objects: stripes on chrome.
2. **Depth constants far too big for a scene in metres**: `MinimumThickness = 70` and a `50.0f` offset in the refinement
   loop. Rays passing far behind an object still count as hits, and refinement stops at its first step.
3. **Poor randomness**: `randomNormal(uv * Time)` blends the normal towards a random direction instead of following the
   material's GGX lobe, and the start offset depends on `normal.x * Time`. Neighbours get unrelated rays, so rough metal
   gets isolated single-pixel hits that the 5x5 resolve and TAA cannot smooth.

More steps and a smaller thickness alone reduce it but do not fix it (tried 32/8 steps with 0.5 m).

## Proven fix

`prototype_ScreenSpaceReflections.fx` (here) replaces the `TAA` pixel shader. It was compiled and run in a copy of the
engine: 32 steps, 6 bisection steps, 0.3 m thickness, GGX visible-normal sampling, interleaved gradient noise, 1 ray.

| LookDev | shipped | prototype, 1 ray | 4 rays | SSR off |
|---|---|---|---|---|
| Pixels changing by more than 8/255 between frames 90 and 91 | 12,710 | 404 | 182 | 94 |
| SSR GPU time, 1920x1080, RTX 3060 | 0.13 ms | 0.74 ms | 3.03 ms | - |

Use **1 ray**. No SSR artifacts seen in still pictures of LookDev's dark room, PunchTest (near plane 0.1), WeatherTest,
Source2MaterialTest and WaterTest. Not tested: a moving camera, Anvil, rain puddles.

## Phase 1: the ray march

1. Take "before" pictures (commands below).
2. Port the prototype into `ScreenSpaceReflections.fx`. Clean it up to match the file; delete the old march, the old
   `randomNormal`/`Random_Final` and commented-out code. Keep the file and technique names `TAA` and `Default`: C# looks
   them up. Both should share one trace function:
   - `TAA` = stochastic (GGX lobe).
   - `Default` = mirror ray only (no lobe), and must work with noise off (`Time` 0: start offset fixed at 0.5).
3. Wire the settings to it instead of the prototype's constants (`GameSettings.cs`):
   - `g_SSReflections_Samples` = steps, default **32**.
   - `g_SSReflections_RefinementSamples` = bisection steps, default **6**.
   - `g_SSReflections_MinThickness` = metres, default **0.3**.
   - `ApplySettings()` runs these setters again, so change the backing fields.
   - The values also exist as shader defaults: change both, or the first frame uses the old ones.
4. Replace `floor(Time * 60)` with a real frame counter: new `FrameIndex` parameter (0-63), cached in `Shaders.cs`, set in
   `Renderer.DrawScreenSpaceReflections`. The time version repeats a pattern above 60 FPS. When noise is off, keep it 0.
5. Anvil: the SSR sample fields already exist (`MainWindow.axaml` ~1373-1382, max 100). Only add **Thickness (m)**, through
   `PostProcessingViewModel` like the other SSR rows.

## Phase 2: the resolve (`GetSSR` in `DeferredEnvironmentMap.fx`)

Not prototyped. Compare each step with a picture and drop it if it doesn't help.

1. Weight the 5x5 samples by **normal** (`pow(saturate(dot(n, nSample)), 32)`) and **roughness** similarity as well as
   depth, so colours don't leak between surfaces.
2. Scale the blur with roughness: at roughness < 0.1 use only the centre pixel (mirrors get sharper), full 5x5 from 0.3.
3. With TAA off a faint diagonal pattern remains on rough metal. If 1 and 2 don't hide it, step the 5x5 kernel by 2 pixels
   when `g_taa` is off.

## Phase 3: motion

SSR reads **last frame's** TAA image at **this frame's** position, so reflections lag slightly when the camera turns.

1. Pass `_currentViewToPreviousViewProjection` to the SSR effect. Rebuild the hit's view-space position from its depth and
   uv, project it, and read `TargetMap` there. Outside the screen: coverage 0. Only with `g_taa` on; without TAA the source
   is `_renderTargetComposed`: keep the direct read, as today.
2. Play LookDev or PunchTest and move past the spheres: no trails, no crawling speckle.

Out of scope: a separate SSR history buffer, half-resolution SSR, Hi-Z tracing. Suggest them only if the result still
flickers or costs over 1 ms.

## Checks

Build the solution. From `Engine/bin/Debug/net10.0-windows/`, before and after, up to 4 captures at once:

```
./Engine.exe --scene Scenes/LookDev.obsc --shot a.png --size 1280x720 --camera 4.6,-3.2,2.0,4.4,0,0.5
   ... --rendermode SSR             (the raw buffer)
   ... --set g_taa=false
   ... --set g_SSReflectionTaa=false --set g_SSReflectionNoise=false
   ... --frames 90   and   --frames 91   (flicker)
./Engine.exe --scene Scenes/LookDev.obsc --shot b.png --size 1280x720 --camera 13,-4.5,1.6,16,0,0.6   (dark room)
./Engine.exe --scene Scenes/WaterTest.obsc --shot c.png --size 1280x720     (also WeatherTest, PunchTest --play)
```

GPU time, run alone (nothing else using the GPU): `--bench out.json --bench-frames 200 --size 1920x1080`, scope `SSR`.

Done when:
- chrome has no stripes and shows the neighbouring spheres and shadows; copper and rough iron have no speckle;
- fewer than 600 pixels in x 0-1050, y 170-500 change by more than 8/255 (largest channel) between frames 90 and 91;
- SSR costs at most 1 ms on the RTX 3060 at 1920x1080;
- turning SSR off in the pause menu and Anvil still works;
- WaterTest: the red ball at the right pool looked fainter in the prototype picture. Confirm it is only the ball moving
  (capture the same frame twice with the shipped shader), not SSR.

## Traps

- Depth is linear, 0-1, times `FarClip` (1000 m); view space looks along -Z. `DepthMap` is full resolution.
- Rays towards the camera must stop before the camera plane (the prototype clips them), or the projection flips.
- Don't raise the thickness to hide gaps: misses fall back to the reflection probes, which is correct.
- The darker reflections on the shadowed side are right: that is the real shadow being reflected.
- The working tree has other uncommitted work. Edit only what this plan names.

## Docs

- `Docs/markdown/Scene_Lighting_and_Fog.md`: the SSR notes (~269-275) and the "slightly blotchy at grazing angles" limit (~470).
- `Engine_Wiring.md` pass 10, `CHANGELOG.md` (signed), `README.md` patch version, `ISSUES.md` (remove the SSR entry).
