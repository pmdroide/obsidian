using Engine.Diagnostics;

/// <summary>FrameProfiler's CPU side (no graphics device, so no GPU queries).</summary>
internal static class FrameProfilerChecks
{
    public static void Run()
    {
        FrameProfiler.Reset();

        // Disabled: nothing is recorded and nothing is allocated.
        Frames(1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Frames(100);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "a disabled profiler allocates nothing");
        Check(FrameProfiler.Last == null, "a disabled profiler records nothing");

        FrameProfiler.Enabled = true;
        int completed = 0;
        Action<FrameSample> count = _ => completed++;
        FrameProfiler.FrameCompleted += count;

        Frames(8); // every slot used once
        before = GC.GetAllocatedBytesForCurrentThread();
        Frames(100);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "recording allocates nothing");
        Check(completed >= 100, "every frame completes once the next one begins");

        FrameSample sample = FrameProfiler.Last;
        Check(sample != null && sample.ScopeCount == 3, "a scope used twice in a frame is one entry");
        Check(sample.TryGetScope("Outer", out ScopeSample outer) && outer.Depth == 0 && outer.Calls == 1, "the outer scope is at depth 0");
        Check(sample.TryGetScope("Inner", out ScopeSample inner) && inner.Depth == 1 && inner.Calls == 2, "the same name twice adds up");
        Check(sample.TryGetScope("Pass", out ScopeSample pass) && pass.Depth == 1 && double.IsNaN(pass.GpuMs),
            "a GPU scope without a device is timed on the CPU only");
        Check(outer.CpuMs >= inner.CpuMs + pass.CpuMs && inner.CpuMs > 0, "children fit inside their parent");
        Check(sample.WallMs >= outer.CpuMs, "the frame is at least as long as its scopes");

        FrameProfiler.FrameCompleted -= count;
        FrameProfiler.Reset();
        Console.WriteLine("Frame profiler checks passed.");
    }

    private static void Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            FrameProfiler.BeginFrame();
            using (FrameProfiler.Cpu("Outer"))
            {
                using (FrameProfiler.Cpu("Inner")) Spin();
                using (FrameProfiler.Cpu("Inner")) Spin();
                using (FrameProfiler.Gpu("Pass")) Spin();
            }
            FrameProfiler.EndFrame();
        }
    }

    private static void Spin()
    {
        for (int i = 0; i < 200; i++) Thread.SpinWait(1);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Check failed: " + message);
    }
}
