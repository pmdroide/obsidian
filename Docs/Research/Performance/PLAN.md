# Performance: benchmark, stress test, then optimise

> **How to use this document.** It is written for an implementing agent (Sonnet). Do the tasks in order, one at a time, and tick them in `PROGRESS.md` next to this file (create it in task 1.1). Each task says when it is done; do not start the next one before that. If a task turns out to be wrong or much bigger than described, stop and report instead of designing something else.
>
> **Status:** planned, nothing built.

## Goal

1. **Benchmark**: one command measures a scene and says how long a frame takes, where the time goes (CPU and GPU, per pass) and whether it got better or worse than last time.
2. **Stress test**: one command raises the load (objects, lights, bodies, NPCs...) until the frame budget breaks, and reports how many the engine can take.
3. **Optimise**: fix what the numbers show, largest first, with a before/after for each fix.

**Target:** p95 frame time at or under 16.7 ms (60 FPS) at 1920x1080, Release build, on the development PC (RTX 3060, Ryzen 7 5700G, 16 threads). This is an assumption the owner can change; keep it in one constant in `bench.py`.

Out of scope: an Anvil profiler panel, CI runs (no GPU there), Tracy/PIX integration, automatic quality scaling.

## What exists today (checked 2026-12-22)

- `LookDevCapture` (`Engine/Logic/LookDevCapture.cs`) already starts `Engine.exe` straight into a scene without intro, with `--scene --play --size --camera --set name=value`, runs while unfocused, and quits by itself. The benchmark extends it.
- `GameSettings.d_profiler` and the `GameStats.d_profile*` fields time some renderer passes on the CPU only, in raw ticks. Each value is "time since the previous marker", so work between two markers is billed to the wrong pass. Update, physics, forward, fog, particles, bloom and Present are not timed.
- There is **no GPU timing** and no history or percentiles. The stats overlay shows a smoothed FPS.
- `GraphicsDevice.Metrics` (MonoGame) counts draws, primitives, texture/shader/target changes per frame and resets in `Present`. Nothing reads it.

## Design decisions (already made; do not reopen)

| Decision | Why |
|---|---|
| Measure inside the engine, orchestrate from Python (`Tools/Bench/bench.py`, standard library only) | The engine writes one JSON per run. Python starts runs, repeats, compares and searches limits. The repo's scene generators are already Python. |
| One process per measurement | Many engine systems are static; a fresh process keeps runs independent. |
| Extend `LookDevCapture` with `--bench`, no second harness | Its `Active` flag already gates focus, intro and overlay in five places. |
| GPU time from D3D11 timestamp queries through SharpDX | Tried on this PC with MonoGame 3.8.4.1: `(SharpDX.Direct3D11.Device)GraphicsDevice.Handle` works, SharpDX comes with the MonoGame package (no new reference), and results are ready 2 frames later. |
| Simulated time is fixed at 1/60 s per frame, real time is only measured | Otherwise a slower build simulates different physics and AI than a faster one, and runs cannot be compared. |
| Stress scenes are generated `.obsc` files in a git-ignored folder | They use the normal loader, can be opened in Anvil, and don't add megabytes to the repo or to published games. |

### Traps (each one gives wrong numbers silently)

1. **Debug builds.** `ScreenManager` polls shaders for changes under `#if DEBUG`, and the JIT doesn't optimise. Always run Release; write the configuration into the JSON; `bench.py` refuses a Debug result.
2. **`Game.InactiveSleepTime` defaults to 20 ms** (confirmed), and MonoGame sleeps that long every frame while the window is not active. Set it to `TimeSpan.Zero` in benchmark runs.
3. **VSync / FPS cap** can come from `GameInfo.json`. Force `g_vsync = false`, `g_fixedfps = 0` after `ApplyGameInfo`.
4. **Reading a GPU query must never wait.** Use `AsynchronousFlags.DoNotFlush` and a ring of query sets; if a set isn't ready when it is needed again, drop that frame's GPU sample and count the drop.
5. **Present time is mostly waiting for the GPU** when GPU-bound. Report it separately; never count it as CPU work.
6. **`--shot` reads the back buffer.** Do it only after the last measured frame.
7. **Working directory.** `Engine.exe` crashes when started from another folder (`ISSUES.md`). `bench.py` sets `cwd` to the exe's folder and passes absolute paths.
8. **Settling physics.** A pile that falls asleep during warm-up costs nothing. Physics scenarios have their own short warm-up (task 3.1).
9. **Mouse and keyboard** of the person at the PC must not reach the game during a run.

---

## Phase 1: measure

### 1.1 `FrameProfiler`

New `Engine/Diagnostics/FrameProfiler.cs`, namespace `Engine.Diagnostics`, static, game thread only.

```csharp
public static bool Enabled;
public static void Initialize(GraphicsDevice device);      // GPU queries, created lazily on first enable
public static void BeginFrame();                           // top of Engine.Update
public static void EndFrame();                             // after Present
public static Scope Cpu(string name);                      // using (FrameProfiler.Cpu("Physics")) { ... }
public static Scope Gpu(string name);                      // CPU and GPU time of a render pass
public readonly struct Scope : IDisposable { ... }
public static FrameSample Last { get; }                    // latest complete frame, for the overlay
public static event Action<FrameSample> FrameCompleted;    // GPU results resolved, 2+ frames later
```

- Disabled cost is one `bool` test: `Scope` is a struct and the call returns `default`. No allocations when enabled either (preallocated arrays, scope names are constants).
- Per scope: name, depth, CPU ms, GPU ms (NaN for `Cpu` scopes), call count. The same name twice in a frame adds up.
- Per frame: wall ms (start of Update to start of the next Update), CPU work ms (wall minus Present), Present ms, GPU total ms (first to last timestamp of the frame), allocated bytes (`GC.GetAllocatedBytesForCurrentThread` difference), GC collections per generation, and `GraphicsDevice.Metrics` read just before Present.
- GPU: a ring of 5 query sets, each with one `TimestampDisjoint` and 2 x 64 `Timestamp` queries. Throw the frame's GPU values away when `Disjoint` is true.

```csharp
var context = ((SharpDX.Direct3D11.Device)graphicsDevice.Handle).ImmediateContext;
context.Begin(disjoint);  context.End(timestampA);  /* draw */  context.End(timestampB);  context.End(disjoint);
if (context.GetData(disjoint, AsynchronousFlags.DoNotFlush, out QueryDataTimestampDisjoint d) && !d.Disjoint)
    if (context.GetData(timestampA, AsynchronousFlags.DoNotFlush, out long a) && context.GetData(timestampB, AsynchronousFlags.DoNotFlush, out long b))
        ms = (b - a) * 1000.0 / d.Frequency;
```

**Done when:** it builds, and `Tests/Components` has a `FrameProfilerChecks` for the CPU side (nesting, same name adds up, disabled does nothing and allocates nothing).

### 1.2 Put scopes in the engine

- `Engine.cs`: `BeginFrame` first in `Update`; scopes `Update`, `Physics`, `Draw`; override `EndDraw` to time `base.EndDraw()` as `Present`, then `EndFrame`. Keep the frame bookkeeping balanced on the early `return`s.
- `ScreenManager.Update`: `Audio`, `EditorLogic`, `Scene`, `Lighting`, `GameUI`, `Bridge`. `ScreenManager.Draw`: `Render`, `GameUIDraw`, `DebugScreen`.
- `MainSceneLogic.Update`: `SceneLoad`, `Scripts` (this includes components such as NPCs and animators), `Cutscenes`, `FoliageWind`, `Liquid`, `BonePose`, `MaterialSync`, `Splashes`, `BreakBursts`. `UpdatePhysics`: `Voxels`, `Destructibles`, `ScenePhysics`. `ScenePhysics.Update`: `PhysicsSync` (the reconcile loop), `PhysicsStep` (`_physics.Step`), `PhysicsEvents` (everything after it).
- `PlayModeController.UpdateScripts`: one scope per component type if the type is known without allocating; otherwise leave `Scripts` as one number and note it in `PROGRESS.md`.
- `Renderer.Draw` with `Gpu` scopes, in drawing order: `EnvironmentSky`, `Shadows`, `SDF`, `CubeMap`, `ReflectionProbe`, `Culling` (`UpdateViewProjection`), `Cookies`, `GBuffer`, `OcclusionQueries`, `Decals`, `Lightmaps`, `SSR`, `SSAO`, `BilateralBlur`, `FroxelFog`, `DeferredLights`, `EnvironmentMap`, `PlanarReflections`, `Compose`, `Forward`, `Water`, `Particles`, `Weather`, `TAA`, `Bloom`, `AutoExposure`, `RetinaBurn`, `RenderFeatures`, `IdPass`, `FinalImage`, `EditorOverlays`, `FinalizeFrame`.
- Remove the old `_performanceTimer` blocks from `Renderer.cs`, the commented-out ones, and the `GameStats.d_profile*` fields. Only `Renderer` and `DebugScreen` use them. Keep the setting `GameSettings.d_profiler`: it now turns `FrameProfiler` on.
- `DebugScreen.LoadProfilerStrings`: list the scopes as `name  cpu ms  gpu ms`, averaged over 30 frames, indented by depth. Place it below the other stats lines so they don't overlap.

**Done when:** in LookDev the direct children of `Draw` add up to at least 90 % of `Draw`, both for CPU and GPU. If not, find the untimed part and give it a scope. A capture of LookDev before and after looks the same.

### 1.3 `--bench`

New `Engine/Logic/BenchmarkRun.cs`, called from `LookDevCapture`:

```
Engine.exe --scene <path> --bench <out.json> [--bench-warmup 300] [--bench-frames 1200] [--bench-label text] [--shot <png>] [existing options]
```

- `LookDevCapture.Active` becomes: scene given and (`--shot` or `--bench`). With both, the PNG is written after the last measured frame.
- In a bench run: traps 2, 3 and 9 (`GameInput.WindowActive = () => false`, and skip `Input.Update`'s keyboard and mouse reads the same way), `FrameProfiler.Enabled = true`.
- Fixed time: `Engine.Update` and `Engine.Draw` replace their `GameTime` with one that advances 1/60 s per Update.
- Seed `ScriptMath` with a constant. `FastRand` too if it isn't constant already.
- Warm-up: at least `--bench-warmup` frames, and not before pending voxel, destructible and scene load work is finished (stop waiting after 60 s and say so in the JSON). Then `GC.Collect()` once and start measuring.
- Keep samples in arrays allocated before measuring; write files only at the end.
- **JSON:** `schema` (1), label, git commit if passed in the label, configuration (Debug/Release), scene, arguments, resolution, CPU, GPU (`GraphicsAdapter.Description`), OS, .NET version; object, light, body and component counts; statistics for wall, CPU work, Present and GPU (`avg, p50, p95, p99, max, stdev`); 1 % low FPS; hitches (frames above both 2 x p50 and p50 + 4 ms); each scope's CPU and GPU `avg, p95` and calls; draws, primitives, target, texture and shader changes; bytes per frame; GC counts and total pause; working set and managed heap at start and end; dropped GPU samples.
- **CSV** beside it with one row per frame: wall, CPU, Present, GPU, bytes, draws.
- `bound`: `gpu` when GPU p50 is above CPU work p50, else `cpu`.
- Exit code 0 when written, 1 when the scene fails to load. A failed load must not leave the process running.

**Done when:** `--scene Scenes/LookDev.obsc --bench` in Release writes a complete JSON and quits, also when another window has the focus.

## Phase 2: runner and baseline

### 2.1 `Tools/Bench/bench.py`

| Command | What it does |
|---|---|
| `bench.py build` | Release build of `Engine/Engine.csproj` |
| `bench.py run [--suite core] [--reps 3] [--label x]` | Runs every scene of the suite, prints a table, saves `Tools/Bench/out/<time>-<label>/` |
| `bench.py compare A B` | Per scene: p50, p95, GPU, bytes per frame, and the 5 scopes that changed most. Exit code 1 on a regression |
| `bench.py report <run>` | Markdown: summary table plus the top 10 scopes per scene |
| `bench.py stress <scenario>`, `sweep`, `soak` | Phase 3 |

- Order runs A B C, A B C, A B C, not A A A, so heat and background load spread evenly. Use the median of the repetitions and show the spread.
- A change counts only when it is larger than both 5 % and twice the spread. Everything else prints as "same".
- Kill a run after a timeout (default 180 s) and mark it failed; a failed run is never skipped silently.
- Warn when the machine isn't idle: CPU above 15 % before the start, or another `Engine.exe`/`Anvil.exe` running. Never kill those.
- Add `Tools/Bench/out/` to `.gitignore`.

**Suite `core`** (`Tools/Bench/suites.json`), all `--play`, 1920x1080: LookDev, SceneLoadingArena (1 550 objects, 24 lights), PunchTest, DemolitionTest, VoxelTest, WaterTest, FoliageTest, NpcTest, ParticleTest, WeatherTest. Add `--camera` where the scene's own camera looks at nothing useful. Look at one PNG per scene to confirm that it shows the scene.

**Done when:** two `run`s of the same build compare as "same" for every scene. If they don't, fix the noise first (longer runs, more warm-up): no later number is worth anything without this.

### 2.2 Baseline

Run `core` and write `Docs/Research/Performance/RESULTS.md`: machine, commit, summary table, and for each scene whether it is CPU- or GPU-bound and its 5 most expensive scopes. Raw output stays in `out/`.

## Phase 3: stress

### 3.1 Scenarios

`Tools/Bench/scenes.py` writes `Tools/Bench/out/scenes/<scenario>_<n>.obsc`. Follow `Tools/Scripts/generate_demolition_scene.py` for the format, and copy component data from the sample scene named below. Fixed random seed, a fixed camera that sees the whole load, one sun.

| Scenario | n counts | Stresses | Copy from |
|---|---|---|---|
| `static_same` | cubes, one model and one material | draw calls (there is no mesh instancing) | SceneLoadingArena |
| `static_unique` | cubes, each with its own Material component | material sorting and state changes | LookDev |
| `offscreen` | cubes behind the camera | culling and shadow passes for invisible objects | SceneLoadingArena |
| `moving` | cubes that move every frame (`SpinExampleScript`) | transforms, scripts, shadow redraws | that script |
| `lights` | point lights without shadows over a 40x40 floor | deferred lights, froxel fog | SceneLoadingArena |
| `lights_shadow` | shadowed point lights, 200 cubes | shadow atlas | LookDev |
| `physics_pile` | dynamic boxes dropped in a walled pit | `PhysicsStep`, contacts | CollisionTest |
| `ragdolls` | Y Bot ragdolls dropped | ragdoll and skinning | AnimationTest |
| `animated` | Y Bots playing a clip | skinning | AnimationTest |
| `npcs` | patrolling NPCs in a 60x60 m area | navigation, senses | NpcTest |
| `particles` | fire and smoke systems | particle CPU, overdraw | ParticleTest |
| `breakables` | breakables all hit at frame 60 of measuring | fracture spikes: judge max and hitches, not p50 | BreakableTest |

Physics and breakable scenarios use `--bench-warmup 30` and 600 frames, so the action happens while measuring. The JSON's counts must match n; the runner fails a run whose scene lost objects.

### 3.2 `stress`: find the limit

Double n from the scenario's start value until p95 is over budget, then bisect to within 10 %. One repetition while searching, three at the final n. Stop at n = 65 536 or on a timeout, and say which.

Output: the largest n within budget, a table of n against p50, p95, CPU, GPU and the top scope, and the **growth** of each scope between the last two doublings (`log2(t2 / t1)`): about 1 is linear, **clearly above 1.3 is an algorithm problem and goes to the top of the fix list**.

### 3.3 `sweep`: what does each feature cost

On one scene (default LookDev), run a reference and then one run per row, and print the GPU and CPU difference:

- off: `g_ssao_draw`, `g_SSReflection`, `g_FroxelsEnabled`, `g_taa`, `g_fxaa`, `g_BloomEnable`, `g_AutoExposure`, `g_environmentmapping`, `g_forwardenable`, `g_drawdecals`, `p_physics`
- on: `g_occlusionculling`, `g_batchbymaterial`
- resolution: 1280x720, 1920x1080, 2560x1440. If GPU time follows the pixel count, the scene is limited by full-screen passes; if it barely changes, by geometry or draws.

### 3.4 `soak`: leaks and hitches

- `--bench-seconds 600` on PunchDemolition: compare working set, managed heap and p95 of the first and the last minute. More than 10 % growth is a finding.
- `--bench-reloads 20`: load the scene again 20 times through `GameFlow.LoadScene`, recording memory after each load (after `GC.Collect()`) and the load's `BuildMs`, `ActivationMs` and `LongestFrameMs`. Memory that keeps rising after the third load is a leak.

**Phase 3 is done when** `RESULTS.md` has a limits table (scenario, max n at 60 FPS, bound, top scope, growth), a sweep table and the soak result.

## Phase 4: optimise

**Checkpoint: stop after phase 3 and show the owner `RESULTS.md` with a proposed fix order.** Continue after their go-ahead.

Rules for each fix:

1. Name the scope, its cost and the scenario that shows it. No fix without a number.
2. One fix at a time, as small as possible.
3. `compare` before and after on the scenario and on `core`. Keep it only if the scenario improves beyond the noise and nothing in `core` gets worse. Otherwise revert it and write that down in `RESULTS.md`.
4. Renderer fixes: `--shot` before and after on LookDev and one more scene must look the same. TAA jitter makes tiny differences normal, so compare by eye or with a tolerance.
5. Run `Tests/Components`.

**Suspects.** Found by reading the code, **not measured**. Use them to know where to look; the order comes from phase 3.

| Suspect | Where | Confirm with | Likely fix |
|---|---|---|---|
| Every instance is its own draw call with its own shader setup, in every pass and shadow map | `MeshMaterialLibrary.Draw` | `static_same`: `GBuffer` and `Shadows` CPU grow with n | Hardware instancing for equal mesh + material. **Architecture: write a design and ask first** |
| Shadow update check scans the `Rendered` array once per instance, so n x n when nothing in a changed mesh is visible | `MeshMaterialLibrary.CheckShadowMapUpdateNeeds` | `offscreen`, `moving`: growth near 2 | The inner loop doesn't use the outer index: drop the outer loop |
| Registering an instance past the array's size grows five arrays by one, so loading n equal meshes copies n x n | `MeshLibrary.Register` (about line 1199) | `static_same` load time, `ActivationMs` | Double the capacity. First check code that loops to `Rendered.Length` instead of `Index` |
| TAA marks the view as changed every frame, so everything is culled again even with a still camera | `Renderer.UpdateViewProjection` | `offscreen`: `Culling`, against `g_taa=false` | Cull with the unjittered frustum and only when the camera really moved |
| The final image is drawn twice per frame (known, `ISSUES.md`) | `Renderer.Draw`, two `RenderMode` calls | `FinalImage` has 2 calls | Draw the first only when the ID pass needs it |
| Physics runs on one thread | `PhysicsSystem._threadDispatcher` is null | `physics_pile`: `PhysicsStep` | BEPU `ThreadDispatcher`. `ContactRecorder` already locks; check the other callbacks and event order. **Ask first** |
| LINQ `Enumerable.Range` in every mesh draw, and other allocations per frame | `MeshMaterialLibrary.Draw` | bytes per frame, GC pauses | A plain loop; keep the sorted order for water |
| The ID pass reads a pixel back and stalls the GPU (editor only) | `IdAndOutlineRenderer`, `GetData` | `IdPass` CPU in Anvil | Read it a frame later, or only when the mouse moves |
| Anvil may sleep 20 ms per frame: nothing sets `InactiveSleepTime`, and the embedded window may count as inactive | `Engine.cs`, `MonoGameHost` | Log `IsActive` and the frame time in Anvil | `InactiveSleepTime = TimeSpan.Zero` when hosted |

Finish when every `core` scene meets the target, or when what remains needs a decision from the owner (quality against speed, or architecture). List those decisions with their numbers.

## Phase 5: keep it

- `Docs/markdown/Performance.md`: how to benchmark, stress and read the results; how to add a scope and a scenario. Link it from `Docs/Agent/Repo_Map.md`, and add "check that a change didn't cost performance" to `Docs/Agent/Recipes.md`.
- Update `Engine_Wiring.md` (profiler, `--bench`), `CHANGELOG.md`, `README.md` version and `ISSUES.md` after each phase, not only at the end.
