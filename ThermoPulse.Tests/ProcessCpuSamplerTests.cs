using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class ProcessCpuSamplerTests
{
    [Fact]
    public void ComputeCpuPercent_CalculatesNormalizedMultiCorePercentage()
    {
        DateTime t0 = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        DateTime t1 = t0.AddSeconds(1);

        // 2000ms CPU time over 1000ms wall time on 8 logical cores = 25%
        double pct = ProcessCpuSampler.ComputeCpuPercent(
            TimeSpan.FromSeconds(10),
            t0,
            TimeSpan.FromSeconds(12),
            t1,
            logicalProcessors: 8);

        Assert.Equal(25.0, pct, 2);
    }

    [Fact]
    public void ComputeCpuPercent_ClampsAndHandlesInvalidDeltas()
    {
        DateTime t0 = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(0.0, ProcessCpuSampler.ComputeCpuPercent(
            TimeSpan.FromSeconds(5), t0, TimeSpan.FromSeconds(6), t0, 4));

        Assert.Equal(100.0, ProcessCpuSampler.ComputeCpuPercent(
            TimeSpan.Zero, t0, TimeSpan.FromSeconds(20), t0.AddSeconds(1), 4));
    }
}
