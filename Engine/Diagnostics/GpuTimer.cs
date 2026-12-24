using Microsoft.Xna.Framework.Graphics;

namespace Engine.Diagnostics
{
    /// <summary>
    /// GPU timestamps for <see cref="FrameProfiler"/>. A "set" is one frame's queries and a "pair" one timed
    /// scope; sets are reused. MonoGame has no API for this, so each backend needs its own.
    /// </summary>
    internal interface IGpuTimer
    {
        void BeginFrame(int set);
        void EndFrame(int set);
        void Begin(int set, int pair);
        void End(int set, int pair);
        /// <summary>Whether the GPU is done with the set. Never waits.</summary>
        bool IsReady(int set);
        /// <summary>Start and end of the first <paramref name="pairs"/> pairs, in ms. False when they are unusable.</summary>
        bool TryRead(int set, int pairs, double[] startMs, double[] endMs);
    }

    internal static class GpuTimer
    {
        /// <summary>Null where GPU times are not available (every backend but DirectX 11).</summary>
        public static IGpuTimer Create(GraphicsDevice device, int sets, int pairs) =>
#if VULKAN || DX12
            null;
#else
            device == null ? null : new D3D11GpuTimer(device, sets, pairs);
#endif
    }
}
