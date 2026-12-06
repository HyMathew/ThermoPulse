using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class ThermalHistoryBufferTests
{
    [Fact]
    public void Record_EnforcesRingBufferCapacityAndComputesStats()
    {
        var buffer = new ThermalHistoryBuffer(capacity: 3);
        DateTime t0 = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

        buffer.Record(t0, 50f, 88f);
        buffer.Record(t0.AddSeconds(1), 70f, 88f);
        buffer.Record(t0.AddSeconds(2), 90f, 88f);
        buffer.Record(t0.AddSeconds(3), 60f, 88f);

        var samples = buffer.GetSamples();
        Assert.Equal(3, samples.Count);
        Assert.Equal(70f, samples[0].TempC);
        Assert.Equal(90f, samples[1].TempC);
        Assert.Equal(60f, samples[2].TempC);

        var stats = buffer.GetStats();
        Assert.Equal(50f, stats.Min);
        Assert.Equal(90f, stats.Max);
        Assert.NotNull(stats.Avg);
        Assert.Equal(67.5, stats.Avg!.Value, 2);
        Assert.Equal(1, stats.SpikeCount);
    }

    [Fact]
    public void Record_AppliesHysteresisToPreventDoubleCountingSpikes()
    {
        var buffer = new ThermalHistoryBuffer(capacity: 20);
        DateTime t0 = DateTime.UtcNow;

        buffer.Record(t0, 88f, 88f, hysteresisC: 3f);
        buffer.Record(t0.AddSeconds(1), 86f, 88f, hysteresisC: 3f); // still within hysteresis band (> 85)
        buffer.Record(t0.AddSeconds(2), 91f, 88f, hysteresisC: 3f); // should NOT count as a second spike
        buffer.Record(t0.AddSeconds(3), 84f, 88f, hysteresisC: 3f); // exits spike state (<= 85)
        buffer.Record(t0.AddSeconds(4), 89f, 88f, hysteresisC: 3f); // new spike!

        Assert.Equal(2, buffer.GetStats().SpikeCount);
    }

    [Fact]
    public void ResetStats_ClearsSamplesAndAggregates()
    {
        var buffer = new ThermalHistoryBuffer(capacity: 10);
        buffer.Record(DateTime.UtcNow, 92f, 88f);
        buffer.ResetStats();

        Assert.Empty(buffer.GetSamples());
        var stats = buffer.GetStats();
        Assert.Null(stats.Min);
        Assert.Null(stats.Max);
        Assert.Null(stats.Avg);
        Assert.Equal(0, stats.SpikeCount);
    }
}
