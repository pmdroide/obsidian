using System;
using System.Diagnostics;
using Microsoft.Xna.Framework.Graphics;
using SharpDX.Direct3D11;
using Device = SharpDX.Direct3D11.Device;
using DeviceContext = SharpDX.Direct3D11.DeviceContext;
using Query = SharpDX.Direct3D11.Query;

namespace Engine.Diagnostics
{
    /// <summary>One named scope of a frame. <see cref="GpuMs"/> is NaN for CPU-only scopes and dropped GPU samples.</summary>
    public struct ScopeSample
    {
        public string Name;
        public int Depth;
        public double CpuMs;
        public double GpuMs;
        public int Calls;
    }

    /// <summary>Everything measured in one frame. Instances are reused: copy what you keep.</summary>
    public sealed class FrameSample
    {
        public long Frame;
        /// <summary>Start of this frame's Update to the start of the next one.</summary>
        public double WallMs;
        /// <summary>Wall time without Present.</summary>
        public double CpuWorkMs => Math.Max(0, WallMs - PresentMs);
        /// <summary>Time in Present, mostly waiting for the GPU when GPU-bound.</summary>
        public double PresentMs;
        /// <summary>First to last GPU timestamp of the frame; NaN when the sample was dropped.</summary>
        public double GpuMs;
        public long AllocatedBytes;
        public int Gc0, Gc1, Gc2;
        public long Draws, Primitives, Targets, Textures, VertexShaders, PixelShaders;
        public readonly ScopeSample[] Scopes = new ScopeSample[FrameProfiler.MaxScopes];
        /// <summary>Entries of <see cref="Scopes"/>, in the order they first began (parents before children).</summary>
        public int ScopeCount;

        public bool TryGetScope(string name, out ScopeSample scope)
        {
            for (int i = 0; i < ScopeCount; i++)
                if (Scopes[i].Name == name) { scope = Scopes[i]; return true; }
            scope = default;
            return false;
        }
    }

    /// <summary>
    /// CPU and GPU time of named parts of a frame. Game thread only. Off by default; then a scope costs one test.
    /// <code>using (FrameProfiler.Cpu("Physics")) { ... }</code>
    /// GPU times come from D3D11 timestamp queries and arrive two or more frames later (<see cref="FrameCompleted"/>).
    /// </summary>
    public static class FrameProfiler
    {
        public const int MaxScopes = 128;
        private const int Sets = 5;
        private const int MaxGpuPairs = 64;

        private sealed class Slot
        {
            public readonly FrameSample Sample = new FrameSample();
            public bool Pending;
            public long StartTicks;
            public Query Disjoint;
            public Query[] Begin, End;
            public readonly int[] PairScope = new int[MaxGpuPairs];
            public int Pairs;
            public bool Gpu;
        }

        private static readonly Slot[] Slots = CreateSlots();
        private static Device _device;
        private static DeviceContext _context;
        private static GraphicsDevice _graphics;

        private static Slot _current;
        private static Slot _previous; // ended, waiting for the next frame's start to know its wall time
        private static int _next;
        private static long _frame;
        private static int _depth;
        private static bool _recording;
        private static long _allocatedAtStart;
        private static int _gc0, _gc1, _gc2;

        public static bool Enabled;
        /// <summary>Number of the frame being recorded (or the last one).</summary>
        public static long CurrentFrame => _frame;
        /// <summary>Frames whose GPU times were thrown away (not ready in time, or the GPU clock was disjoint).</summary>
        public static int DroppedGpuSamples { get; private set; }
        /// <summary>The latest complete frame (for the overlay); null before the first one.</summary>
        public static FrameSample Last { get; private set; }
        public static event Action<FrameSample> FrameCompleted;

        private static Slot[] CreateSlots()
        {
            var slots = new Slot[Sets];
            for (int i = 0; i < Sets; i++) slots[i] = new Slot();
            return slots;
        }

        public static void Initialize(GraphicsDevice device) => _graphics = device;

        private static void CreateQueries()
        {
            if (_context != null || _graphics == null) return;
            _device = (Device)_graphics.Handle;
            _context = _device.ImmediateContext;
            var disjoint = new QueryDescription { Type = QueryType.TimestampDisjoint };
            var stamp = new QueryDescription { Type = QueryType.Timestamp };
            foreach (Slot slot in Slots)
            {
                slot.Disjoint = new Query(_device, disjoint);
                slot.Begin = new Query[MaxGpuPairs];
                slot.End = new Query[MaxGpuPairs];
                for (int i = 0; i < MaxGpuPairs; i++)
                {
                    slot.Begin[i] = new Query(_device, stamp);
                    slot.End[i] = new Query(_device, stamp);
                }
            }
        }

        /// <summary>
        /// Top of Engine.Update. A second Update before the frame ends (fixed time step catching up) is part of
        /// the same frame.
        /// </summary>
        public static void BeginFrame()
        {
            if (_current != null) return;
            long now = Stopwatch.GetTimestamp();
            if (_previous != null)
            {
                _previous.Sample.WallMs = Milliseconds(now - _previous.StartTicks);
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                _previous.Sample.AllocatedBytes = allocated - _allocatedAtStart;
                _previous.Sample.Gc0 = GC.CollectionCount(0) - _gc0;
                _previous.Sample.Gc1 = GC.CollectionCount(1) - _gc1;
                _previous.Sample.Gc2 = GC.CollectionCount(2) - _gc2;
                _previous.Pending = true;
                _previous = null;
            }
            Resolve();
            if (!Enabled) { _recording = false; return; }

            Slot slot = Slots[_next];
            if (slot.Pending) Complete(slot, gpuReady: false);
            _next = (_next + 1) % Sets;
            CreateQueries();

            FrameSample sample = slot.Sample;
            sample.Frame = ++_frame;
            sample.ScopeCount = 0;
            sample.WallMs = sample.PresentMs = 0;
            sample.GpuMs = double.NaN;
            sample.Draws = sample.Primitives = sample.Targets = sample.Textures = sample.VertexShaders = sample.PixelShaders = 0;
            slot.StartTicks = now;
            slot.Pairs = 0;
            slot.Gpu = _context != null;
            if (slot.Gpu) _context.Begin(slot.Disjoint);

            _current = slot;
            _depth = 0;
            _recording = true;
            _gc0 = GC.CollectionCount(0);
            _gc1 = GC.CollectionCount(1);
            _gc2 = GC.CollectionCount(2);
            _allocatedAtStart = GC.GetAllocatedBytesForCurrentThread();
        }

        /// <summary>After Present.</summary>
        public static void EndFrame()
        {
            if (_current == null) return;
            if (_current.Gpu) _context.End(_current.Disjoint);
            if (_current.Sample.TryGetScope("Present", out ScopeSample present)) _current.Sample.PresentMs = present.CpuMs;
            _previous = _current;
            _current = null;
            _recording = false;
        }

        /// <summary>Just before Present, which resets the device's counters.</summary>
        public static void ReadMetrics(GraphicsDevice device)
        {
            if (!_recording) return;
            GraphicsMetrics metrics = device.Metrics;
            FrameSample sample = _current.Sample;
            sample.Draws = metrics.DrawCount;
            sample.Primitives = metrics.PrimitiveCount;
            sample.Targets = metrics.TargetCount;
            sample.Textures = metrics.TextureCount;
            sample.VertexShaders = metrics.VertexShaderCount;
            sample.PixelShaders = metrics.PixelShaderCount;
        }

        /// <summary>CPU time of a part of the frame. Names are constants: the same name twice in a frame adds up.</summary>
        public static Scope Cpu(string name) => _recording ? Open(name, gpu: false) : default;

        /// <summary>CPU and GPU time of a render pass.</summary>
        public static Scope Gpu(string name) => _recording ? Open(name, gpu: true) : default;

        public readonly struct Scope : IDisposable
        {
            private readonly int _scope; // index + 1
            private readonly int _pair;  // query pair + 1
            private readonly long _start;

            internal Scope(int scope, int pair, long start)
            {
                _scope = scope;
                _pair = pair;
                _start = start;
            }

            public void Dispose()
            {
                if (_scope == 0 || _current == null) return;
                _current.Sample.Scopes[_scope - 1].CpuMs += Milliseconds(Stopwatch.GetTimestamp() - _start);
                if (_pair != 0) _context.End(_current.End[_pair - 1]);
                _depth--;
            }
        }

        private static Scope Open(string name, bool gpu)
        {
            FrameSample sample = _current.Sample;
            int index = 0;
            while (index < sample.ScopeCount && !ReferenceEquals(sample.Scopes[index].Name, name) &&
                   sample.Scopes[index].Name != name)
                index++;
            if (index == sample.ScopeCount)
            {
                if (index == MaxScopes) return default;
                sample.Scopes[index] = new ScopeSample { Name = name, Depth = _depth, GpuMs = double.NaN };
                sample.ScopeCount++;
            }
            sample.Scopes[index].Calls++;
            _depth++;

            int pair = 0;
            if (gpu && _current.Gpu && _current.Pairs < MaxGpuPairs)
            {
                pair = ++_current.Pairs;
                _current.PairScope[pair - 1] = index;
                _context.End(_current.Begin[pair - 1]);
            }
            return new Scope(index + 1, pair, Stopwatch.GetTimestamp());
        }

        // Completes finished frames, oldest first, without ever waiting for the GPU.
        private static void Resolve()
        {
            for (int i = 0; i < Sets; i++)
            {
                Slot slot = Slots[(_next + i) % Sets];
                if (!slot.Pending) continue;
                if (slot.Gpu && !_context.GetData(slot.Disjoint, AsynchronousFlags.DoNotFlush, out QueryDataTimestampDisjoint _)) return;
                Complete(slot, gpuReady: slot.Gpu);
            }
        }

        private static void Complete(Slot slot, bool gpuReady)
        {
            slot.Pending = false;
            if (slot.Gpu && !(gpuReady && ReadGpu(slot))) DroppedGpuSamples++;
            Last = slot.Sample;
            FrameCompleted?.Invoke(slot.Sample);
        }

        private static bool ReadGpu(Slot slot)
        {
            if (!_context.GetData(slot.Disjoint, AsynchronousFlags.DoNotFlush, out QueryDataTimestampDisjoint clock) || clock.Disjoint)
                return false;
            FrameSample sample = slot.Sample;
            long first = long.MaxValue, last = long.MinValue;
            for (int i = 0; i < slot.Pairs; i++)
            {
                if (!_context.GetData(slot.Begin[i], AsynchronousFlags.DoNotFlush, out long a) ||
                    !_context.GetData(slot.End[i], AsynchronousFlags.DoNotFlush, out long b))
                {
                    for (int s = 0; s < sample.ScopeCount; s++) sample.Scopes[s].GpuMs = double.NaN;
                    return false;
                }
                ref ScopeSample scope = ref sample.Scopes[slot.PairScope[i]];
                double ms = (b - a) * 1000.0 / clock.Frequency;
                scope.GpuMs = double.IsNaN(scope.GpuMs) ? ms : scope.GpuMs + ms;
                first = Math.Min(first, a);
                last = Math.Max(last, b);
            }
            sample.GpuMs = slot.Pairs == 0 ? 0 : (last - first) * 1000.0 / clock.Frequency;
            return true;
        }

        private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        /// <summary>Checks: forgets every frame in flight (no GPU queries are created without a device).</summary>
        internal static void Reset()
        {
            foreach (Slot slot in Slots) slot.Pending = false;
            _current = _previous = null;
            _recording = false;
            Enabled = false;
            Last = null;
            DroppedGpuSamples = 0;
        }
    }
}
