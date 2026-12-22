# Performance: benchmark, stress test, profile

Target: p95 frame time at or under 16.7 ms (60 FPS) at 1920x1080, Release, on the development PC
(`TARGET_MS` in `Tools/Bench/bench.py`).

## Commands

```powershell
python Tools/Bench/bench.py build                        # Release build of the engine
python Tools/Bench/bench.py run --label before           # the "core" scenes, 3 runs each
python Tools/Bench/bench.py compare <run A> <run B>      # exit code 1 on a regression
python Tools/Bench/bench.py report <run>                 # Markdown with the top scopes per scene
python Tools/Bench/bench.py stress static_same           # how many before 60 FPS breaks (or a,b,c or all)
python Tools/Bench/bench.py sweep                        # what each renderer feature costs on LookDev
python Tools/Bench/bench.py soak                         # leaks: 10 minutes and 20 reloads of PunchDemolition
```

Results go to `Tools/Bench/out/<time>-<label>/` (git-ignored); `<run>` is that folder's name. Close other
engines, Anvil and heavy programs first: the runner warns when the CPU is above 15 % busy.

## Reading the results

- **wall**: the whole frame. **cpuWork**: wall without Present. **present**: mostly waiting for the GPU, so never
  CPU work. **gpu**: first to last GPU timestamp. `bound` is `gpu` when GPU p50 is above CPU work p50.
- **hitches**: frames above both 2 x p50 and p50 + 4 ms. **low1PercentFps**: from the slowest 1 % of frames.
- A change counts only when it is larger than 5 % and twice the spread between repetitions; the rest is "same".
- Each run has a `.json` (summary, per-scope times, counts, machine) and a `.csv` with one row per frame.

Simulated time advances 1/60 s per frame whatever the frame really takes, so two builds simulate the same physics
and AI. It also means that something done "every 0.5 s" happens every 30 frames, however fast they are drawn.

## In the engine

`Engine.exe --scene <path> --bench <out.json> [--bench-warmup 300] [--bench-frames 1200] [--bench-label text]
[--bench-seconds s] [--bench-reloads n] [--shot <png>]`, plus the options of `LookDevCapture` (`--play`, `--size`,
`--camera`, `--set name=value`). A bench run turns off VSync and the frame cap, doesn't sleep while unfocused,
ignores the mouse, keyboard and gamepads, and seeds `ScriptRandom`. Warm-up lasts until the frame count is reached
and scene loads and voxel generation are done (at most 60 s more).

In the game, the console setting `d_profiler true` lists every scope with CPU and GPU milliseconds (averaged over
30 frames) under the stats.

## Adding a scope

```csharp
using (FrameProfiler.Cpu("MyThing")) { ... }   // CPU only
using (FrameProfiler.Gpu("MyPass")) { ... }    // render pass: CPU and GPU
```

Use a constant name (no string building per frame). The same name twice in a frame adds up. Game thread only.
There are at most 128 names and 64 GPU scope uses in a frame. A disabled profiler costs one test.

## Adding a benchmark scene or a stress scenario

- A benchmark scene: a line in `Tools/Bench/suites.json` (`name`, `scene`, optional `args`). Look at its picture in
  the run folder to check that the camera sees something.
- A scenario: a function in `Tools/Bench/scenes.py` that fills a `Scene` with `n` of the load and returns
  `(half_size, camera or None, expected counts)`, and a line in `SCENARIOS` (first `n`, warm-up and measured frames,
  whether the slowest frame counts). The expected counts are checked against the JSON, so a scene that lost
  objects fails the run. `python Tools/Bench/scenes.py <scenario> <n>` writes one to open in Anvil.
