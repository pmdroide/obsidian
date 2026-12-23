# Performance: progress

Plan: [PLAN.md](PLAN.md). Results: `RESULTS.md` (written in task 2.2).

## Phase 1: measure
- [x] 1.1 `FrameProfiler` (`Engine/Diagnostics/FrameProfiler.cs`, `Tests/Components/FrameProfilerChecks.cs`)
- [x] 1.2 Scopes in the engine. In LookDev the direct children of `Render` add up to 96 % (CPU) and 99.7 % (GPU) of it. Before and after capture of LookDev look the same.
- [x] 1.3 `--bench` (`Engine/Logic/BenchmarkRun.cs`)

## Phase 2: runner and baseline
- [x] 2.1 `Tools/Bench/bench.py`
- [x] 2.2 Baseline

## Phase 3: stress
- [x] 3.1 Scenarios
- [x] 3.2 `stress`
- [x] 3.3 `sweep`
- [x] 3.4 `soak`

## Phase 4: optimise
Fixes 1 and 2 of [RESULTS.md](RESULTS.md) are in, 3 was measured and reverted. 4 to 8 are not started. To do: repeat the stress limits.

## Phase 5: keep it
- [x] Docs, CHANGELOG, README version, ISSUES

## Notes and deviations
- `PlayModeController.UpdateScripts` has a scope per component type and per script type (the runtime caches `Type.Name`, so it doesn't allocate).
- Extra scopes beyond the plan's list: `Prepare`, `SdfUpdate`, `ParticlePreview`, `PhysicsSync/Step/Events`.
- `--set` values are applied again after the scene's post processing, which otherwise overwrote `g_BloomEnable` and `g_AutoExposure` every frame.
- A `--bench` run also disconnects gamepads.
- Object, light and component counts in the JSON are taken when measuring starts, not at the end (breakables replace themselves).
- `--set` of a shader setting crashed at start (older bug); `Engine.Initialize` now sets `Globals.content` first.
- The `g_ssao_draw` sweep row was measured in a second run after that fix.
