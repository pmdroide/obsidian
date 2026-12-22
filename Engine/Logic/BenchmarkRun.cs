using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Engine.Diagnostics;
using Engine.Editor;
using Engine.Recources;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Win32;

namespace Engine.Logic
{
    /// <summary>The --bench options of a look-dev capture.</summary>
    public sealed class BenchmarkOptions
    {
        public string OutPath;
        public int Warmup = 300;
        public int Frames = 1200;
        public string Label = "";
        /// <summary>--bench-seconds: measure this long instead of a number of frames (soak).</summary>
        public double Seconds;
        /// <summary>--bench-reloads: load the scene again this many times, recording memory (soak).</summary>
        public int Reloads;
    }

    /// <summary>
    /// One measurement of a scene: warm up, measure <see cref="FrameProfiler"/> frames, write a JSON summary and a CSV
    /// with one row per frame. Simulated time advances 1/60 s per frame (Engine.Update), real time is only measured.
    /// Driven by <see cref="LookDevCapture"/>; see Docs/markdown/Performance.md.
    /// </summary>
    internal sealed class BenchmarkRun
    {
        private const double PendingTimeoutSeconds = 60;
        private const int MaxFramesPerSecond = 2000;
        // Per-scope times are kept for this many frames (a soak run can measure far more).
        private const int MaxScopeFrames = 20000;

        private enum Stage { Warmup, Measuring, Reloading, Done }

        private readonly BenchmarkOptions _options;
        private readonly MainSceneLogic _scene;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Stage _stage = Stage.Warmup;
        private int _frames;
        private bool _warmupTimedOut;

        private readonly int _capacity;
        private readonly double[] _time, _wall, _cpu, _present, _gpu;
        private readonly long[] _bytes, _draws, _primitives, _targets, _textures, _shaders;
        private readonly List<string> _scopeNames = new();
        private readonly Dictionary<string, int> _scopeIds = new();
        private readonly double[][] _scopeCpu = new double[FrameProfiler.MaxScopes][];
        private readonly double[][] _scopeGpu = new double[FrameProfiler.MaxScopes][];
        private readonly long[] _scopeCalls = new long[FrameProfiler.MaxScopes];
        private readonly int[] _scopeDepth = new int[FrameProfiler.MaxScopes];
        private int _count;
        private long _firstFrame;
        private long _measureStart;
        private int _gc0, _gc1, _gc2, _droppedAtStart;
        private double _pauseAtStart;
        // Taken when measuring starts: breakables replace themselves while it runs.
        private object _counts;

        private readonly List<MemoryPoint> _memory = new();
        private double _nextMemoryAt;
        private readonly List<ReloadPoint> _reloads = new();
        private SceneLoadOperation _lastLoadSeen;

        private record struct MemoryPoint(double Seconds, long WorkingSet, long ManagedHeap);
        private record struct ReloadPoint(int Reload, long WorkingSet, long ManagedHeap, double BuildMs, double ActivationMs, double LongestFrameMs);

        public BenchmarkRun(BenchmarkOptions options, MainSceneLogic scene)
        {
            _options = options;
            _scene = scene;
            _capacity = options.Seconds > 0 ? (int)Math.Min(options.Seconds * MaxFramesPerSecond, 2_000_000) : options.Frames;
            _time = new double[_capacity];
            _wall = new double[_capacity];
            _cpu = new double[_capacity];
            _present = new double[_capacity];
            _gpu = new double[_capacity];
            _bytes = new long[_capacity];
            _draws = new long[_capacity];
            _primitives = new long[_capacity];
            _targets = new long[_capacity];
            _textures = new long[_capacity];
            _shaders = new long[_capacity];
        }

        /// <summary>After each drawn frame. True when the results are written.</summary>
        public bool Update()
        {
            _frames++;
            switch (_stage)
            {
                case Stage.Warmup:
                    bool pending = GameFlow.IsLoading || _scene.Voxels?.IsGenerating == true;
                    if (pending && _clock.Elapsed.TotalSeconds > PendingTimeoutSeconds)
                    {
                        _warmupTimedOut = true;
                        pending = false;
                    }
                    if (_frames >= _options.Warmup && !pending) Start();
                    return false;

                case Stage.Measuring:
                    if (_options.Seconds > 0) SampleMemory();
                    return false;

                case Stage.Reloading:
                    UpdateReloads();
                    return false;

                default:
                    Write();
                    return true;
            }
        }

        private void Start()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            _counts = new
            {
                objects = _scene.BasicEntities.Count,
                pointLights = _scene.PointLights.Count,
                directionalLights = _scene.DirectionalLights.Count,
                decals = _scene.Decals.Count,
                dynamicBodies = _scene.BasicEntities.Count(e => e.DynamicBody != null),
                components = _scene.BasicEntities.SelectMany(e => e.Components)
                    .GroupBy(c => c.GetType().Name).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
            };
            _memory.Add(Memory(0));
            _nextMemoryAt = 10;
            _gc0 = GC.CollectionCount(0);
            _gc1 = GC.CollectionCount(1);
            _gc2 = GC.CollectionCount(2);
            _pauseAtStart = GC.GetTotalPauseDuration().TotalMilliseconds;
            _droppedAtStart = FrameProfiler.DroppedGpuSamples;
            // The frame in flight includes the collection above, so measuring starts with the next one.
            _firstFrame = FrameProfiler.CurrentFrame + 1;
            _measureStart = Stopwatch.GetTimestamp();
            _stage = Stage.Measuring;
            FrameProfiler.FrameCompleted += Collect;
        }

        private void Collect(FrameSample frame)
        {
            if (_stage != Stage.Measuring || frame.Frame < _firstFrame) return;
            double elapsed = Stopwatch.GetElapsedTime(_measureStart).TotalSeconds;
            int i = _count;
            _time[i] = elapsed;
            _wall[i] = frame.WallMs;
            _cpu[i] = frame.CpuWorkMs;
            _present[i] = frame.PresentMs;
            _gpu[i] = frame.GpuMs;
            _bytes[i] = frame.AllocatedBytes;
            _draws[i] = frame.Draws;
            _primitives[i] = frame.Primitives;
            _targets[i] = frame.Targets;
            _textures[i] = frame.Textures;
            _shaders[i] = frame.VertexShaders + frame.PixelShaders;

            if (i < MaxScopeFrames)
                for (int s = 0; s < frame.ScopeCount; s++)
                {
                    ScopeSample scope = frame.Scopes[s];
                    if (!_scopeIds.TryGetValue(scope.Name, out int id))
                    {
                        if (_scopeNames.Count == FrameProfiler.MaxScopes) continue;
                        id = _scopeNames.Count;
                        _scopeIds[scope.Name] = id;
                        _scopeNames.Add(scope.Name);
                        _scopeDepth[id] = scope.Depth;
                        // Frames without the scope count as zero.
                        _scopeCpu[id] = new double[Math.Min(_capacity, MaxScopeFrames)];
                        _scopeGpu[id] = new double[Math.Min(_capacity, MaxScopeFrames)];
                    }
                    _scopeCpu[id][i] = scope.CpuMs;
                    _scopeGpu[id][i] = scope.GpuMs;
                    _scopeCalls[id] += scope.Calls;
                }

            _count++;
            bool enough = _options.Seconds > 0 ? elapsed >= _options.Seconds || _count == _capacity : _count == _capacity;
            if (!enough) return;
            FrameProfiler.FrameCompleted -= Collect;
            _memory.Add(Memory(elapsed));
            _stage = _options.Reloads > 0 ? Stage.Reloading : Stage.Done;
        }

        private void SampleMemory()
        {
            double elapsed = Stopwatch.GetElapsedTime(_measureStart).TotalSeconds;
            if (elapsed < _nextMemoryAt) return;
            _nextMemoryAt += 10;
            _memory.Add(Memory(elapsed));
        }

        private static MemoryPoint Memory(double seconds)
        {
            using var process = Process.GetCurrentProcess();
            return new MemoryPoint(seconds, process.WorkingSet64, GC.GetTotalMemory(false));
        }

        // Loads the scene again and again through GameFlow, one load at a time.
        private void UpdateReloads()
        {
            if (GameFlow.IsLoading) return;
            SceneLoadOperation load = GameFlow.LastLoad;
            if (load != null && load != _lastLoadSeen)
            {
                _lastLoadSeen = load;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                MemoryPoint memory = Memory(0);
                _reloads.Add(new ReloadPoint(_reloads.Count + 1, memory.WorkingSet, memory.ManagedHeap,
                    load.BuildMs, load.ActivationMs, load.LongestFrameMs));
            }
            if (_reloads.Count >= _options.Reloads ||
                !GameFlow.LoadScene(LookDevCapture.FullScenePath, carryPersistent: false))
                _stage = Stage.Done;
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  OUTPUT
        ////////////////////////////////////////////////////////////////////////////////

        private void Write()
        {
            var scopes = new List<object>();
            int scopeFrames = Math.Min(_count, MaxScopeFrames);
            for (int id = 0; id < _scopeNames.Count; id++)
            {
                Stats cpu = Statistics(_scopeCpu[id], 0, scopeFrames);
                Stats gpu = Statistics(_scopeGpu[id], 0, scopeFrames);
                scopes.Add(new
                {
                    name = _scopeNames[id],
                    depth = _scopeDepth[id],
                    cpu = new { avg = cpu.Avg, p95 = cpu.P95 },
                    gpu = gpu.Count == 0 ? null : new { avg = gpu.Avg, p95 = gpu.P95 },
                    calls = (double)_scopeCalls[id] / Math.Max(1, scopeFrames),
                });
            }

            Stats wall = Statistics(_wall, 0, _count);
            Stats cpuWork = Statistics(_cpu, 0, _count);
            Stats gpuTime = Statistics(_gpu, 0, _count);
            double hitchAbove = Math.Max(2 * wall.P50, wall.P50 + 4);
            double[] sorted = Sorted(_wall, 0, _count);
            int slowest = Math.Max(1, _count / 100);
            double slowestAverage = sorted.Skip(sorted.Length - slowest).DefaultIfEmpty(0).Average();

            var result = new
            {
                schema = 1,
                label = _options.Label,
                configuration =
#if DEBUG
                    "Debug",
#else
                    "Release",
#endif
                scene = LookDevCapture.ScenePath,
                arguments = Environment.GetCommandLineArgs().Skip(1).ToArray(),
                width = GameSettings.g_screenwidth,
                height = GameSettings.g_screenheight,
                machine = new
                {
                    cpu = CpuName(),
                    threads = Environment.ProcessorCount,
                    gpu = GraphicsAdapter.DefaultAdapter.Description,
                    os = RuntimeInformation.OSDescription,
                    dotnet = RuntimeInformation.FrameworkDescription,
                },
                counts = _counts,
                frames = _count,
                seconds = _count > 0 ? _time[_count - 1] : 0,
                warmupTimedOut = _warmupTimedOut,
                bound = gpuTime.P50 > cpuWork.P50 ? "gpu" : "cpu",
                wall = wall.Json(),
                cpuWork = cpuWork.Json(),
                present = Statistics(_present, 0, _count).Json(),
                gpu = gpuTime.Count == 0 ? null : gpuTime.Json(),
                low1PercentFps = slowestAverage > 0 ? 1000 / slowestAverage : 0,
                hitches = sorted.Count(ms => ms > hitchAbove),
                scopes,
                draws = Average(_draws),
                primitives = Average(_primitives),
                targetChanges = Average(_targets),
                textureChanges = Average(_textures),
                shaderChanges = Average(_shaders),
                bytesPerFrame = Average(_bytes),
                gc = new
                {
                    gen0 = GC.CollectionCount(0) - _gc0,
                    gen1 = GC.CollectionCount(1) - _gc1,
                    gen2 = GC.CollectionCount(2) - _gc2,
                    totalPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds - _pauseAtStart,
                },
                memory = new
                {
                    workingSetStart = _memory[0].WorkingSet,
                    workingSetEnd = _memory[^1].WorkingSet,
                    heapStart = _memory[0].ManagedHeap,
                    heapEnd = _memory[^1].ManagedHeap,
                },
                droppedGpuSamples = FrameProfiler.DroppedGpuSamples - _droppedAtStart,
                soak = _options.Seconds > 0 ? Soak() : null,
                reloads = _options.Reloads > 0 ? _reloads : null,
            };

            string path = Path.GetFullPath(_options.OutPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            WriteCsv(Path.ChangeExtension(path, ".csv"));
            EditorBridge.Log("Benchmark: wrote " + path);
        }

        // First and last minute of a long run, and memory every ten seconds.
        private object Soak()
        {
            double end = _count > 0 ? _time[_count - 1] : 0;
            int firstEnd = 0;
            while (firstEnd < _count && _time[firstEnd] <= 60) firstEnd++;
            int lastStart = _count;
            while (lastStart > 0 && _time[lastStart - 1] >= end - 60) lastStart--;
            return new
            {
                firstMinuteP95 = Statistics(_wall, 0, firstEnd).P95,
                lastMinuteP95 = Statistics(_wall, lastStart, _count - lastStart).P95,
                memory = _memory,
            };
        }

        private void WriteCsv(string path)
        {
            var text = new StringBuilder("seconds,wall,cpu,present,gpu,bytes,draws\n");
            for (int i = 0; i < _count; i++)
                text.Append(CultureInfo.InvariantCulture,
                    $"{_time[i]:0.000},{_wall[i]:0.000},{_cpu[i]:0.000},{_present[i]:0.000},{_gpu[i]:0.000},{_bytes[i]},{_draws[i]}\n");
            File.WriteAllText(path, text.ToString());
        }

        private double Average(long[] values) => _count == 0 ? 0 : values.Take(_count).Average();

        private struct Stats
        {
            public int Count;
            public double Avg, P50, P95, P99, Max, StdDev;
            public object Json() => new { avg = Avg, p50 = P50, p95 = P95, p99 = P99, max = Max, stdev = StdDev };
        }

        // NaN (a dropped GPU sample, or a CPU-only scope) is left out.
        private static double[] Sorted(double[] values, int start, int count)
        {
            double[] sorted = values.Skip(start).Take(count).Where(v => !double.IsNaN(v)).ToArray();
            Array.Sort(sorted);
            return sorted;
        }

        private static Stats Statistics(double[] values, int start, int count)
        {
            double[] sorted = Sorted(values, start, count);
            if (sorted.Length == 0) return default;
            double average = sorted.Average();
            double At(double q) => sorted[(int)Math.Clamp(Math.Ceiling(q * sorted.Length) - 1, 0, sorted.Length - 1)];
            return new Stats
            {
                Count = sorted.Length,
                Avg = average,
                P50 = At(0.50),
                P95 = At(0.95),
                P99 = At(0.99),
                Max = sorted[^1],
                StdDev = Math.Sqrt(sorted.Sum(v => (v - average) * (v - average)) / sorted.Length),
            };
        }

        private static string CpuName()
        {
            using RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "unknown";
        }
    }
}
