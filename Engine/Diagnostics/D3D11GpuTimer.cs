#if !VULKAN && !DX12
using Microsoft.Xna.Framework.Graphics;
using SharpDX.Direct3D11;
using Device = SharpDX.Direct3D11.Device;
using DeviceContext = SharpDX.Direct3D11.DeviceContext;
using Query = SharpDX.Direct3D11.Query;

namespace Engine.Diagnostics
{
    /// <summary><see cref="IGpuTimer"/> with D3D11 timestamp queries.</summary>
    internal sealed class D3D11GpuTimer : IGpuTimer
    {
        private readonly DeviceContext _context;
        private readonly Query[] _disjoint;
        private readonly Query[][] _begin, _end;

        public D3D11GpuTimer(GraphicsDevice graphics, int sets, int pairs)
        {
            var device = (Device)graphics.Handle;
            _context = device.ImmediateContext;
            var disjoint = new QueryDescription { Type = QueryType.TimestampDisjoint };
            var stamp = new QueryDescription { Type = QueryType.Timestamp };
            _disjoint = new Query[sets];
            _begin = new Query[sets][];
            _end = new Query[sets][];
            for (int set = 0; set < sets; set++)
            {
                _disjoint[set] = new Query(device, disjoint);
                _begin[set] = new Query[pairs];
                _end[set] = new Query[pairs];
                for (int i = 0; i < pairs; i++)
                {
                    _begin[set][i] = new Query(device, stamp);
                    _end[set][i] = new Query(device, stamp);
                }
            }
        }

        public void BeginFrame(int set) => _context.Begin(_disjoint[set]);
        public void EndFrame(int set) => _context.End(_disjoint[set]);
        // A timestamp query only has an end.
        public void Begin(int set, int pair) => _context.End(_begin[set][pair]);
        public void End(int set, int pair) => _context.End(_end[set][pair]);

        public bool IsReady(int set) =>
            _context.GetData(_disjoint[set], AsynchronousFlags.DoNotFlush, out QueryDataTimestampDisjoint _);

        public bool TryRead(int set, int pairs, double[] startMs, double[] endMs)
        {
            if (!_context.GetData(_disjoint[set], AsynchronousFlags.DoNotFlush, out QueryDataTimestampDisjoint clock) || clock.Disjoint)
                return false;
            for (int i = 0; i < pairs; i++)
            {
                if (!_context.GetData(_begin[set][i], AsynchronousFlags.DoNotFlush, out long a) ||
                    !_context.GetData(_end[set][i], AsynchronousFlags.DoNotFlush, out long b))
                    return false;
                startMs[i] = a * 1000.0 / clock.Frequency;
                endMs[i] = b * 1000.0 / clock.Frequency;
            }
            return true;
        }
    }
}
#endif
