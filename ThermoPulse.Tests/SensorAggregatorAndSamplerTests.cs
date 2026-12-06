using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class SensorAggregatorAndSamplerTests
{
    [Fact]
    public void AggregateCpu_ComputesHybridPCoresECoresClocksPowerLoadAndTjMax()
    {
        var readings = new RawSensorReading[]
        {
            new(SensorKind.Temperature, "CPU Package", 84.5f),
            new(SensorKind.Temperature, "CPU Core Max", 86.0f),
            new(SensorKind.Temperature, "Core #0 P-Core", 86.0f),
            new(SensorKind.Temperature, "Core #1 P-Core", 80.0f),
            new(SensorKind.Temperature, "Core #2 E-Core", 71.0f),
            new(SensorKind.Temperature, "Core #3 E-Core", 69.0f),
            new(SensorKind.Temperature, "CPU Core Average", 77.0f),
            new(SensorKind.Temperature, "Core #0 Distance to TjMax", 14.0f),
            new(SensorKind.Temperature, "Core #1 Distance to TjMax", 2.5f),
            new(SensorKind.Power, "CPU Package", 48.2f),
            new(SensorKind.Load, "CPU Total", 63.0f),
            new(SensorKind.Clock, "P-Core #0", 4200f),
            new(SensorKind.Clock, "P-Core #1", 4000f),
            new(SensorKind.Temperature, "Corrupt Sensor", float.NaN),
            new(SensorKind.Temperature, "Infinity Sensor", float.PositiveInfinity)
        };

        CpuAggregateResult res = SensorAggregator.AggregateCpu(readings);

        Assert.Equal(84.5f, res.PrimaryTempC);
        Assert.Equal(86.0f, res.PCoreMaxTempC);
        Assert.Equal(83.0f, res.PCoreAvgTempC);
        Assert.Equal(71.0f, res.ECoreMaxTempC);
        Assert.Equal(70.0f, res.ECoreAvgTempC);
        Assert.Equal(2.5f, res.DistanceToTjMaxC);
        Assert.True(res.IsThrottling);
        Assert.Equal(48.2f, res.PackagePowerWatts);
        Assert.Equal(63.0f, res.CpuLoadPercent);
        Assert.Equal(4100f, res.AvgCoreClockMhz);
        Assert.Equal(4, res.Cores.Count);
    }

    [Fact]
    public void AggregateCpu_FallsBackToCoreMaxWhenPackageMissingAndDetectsThrottleFlag()
    {
        var readings = new RawSensorReading[]
        {
            new(SensorKind.Temperature, "Core #0", 66.0f),
            new(SensorKind.Temperature, "Core #1", 72.0f),
            new(SensorKind.Temperature, "Core #0 Distance to TjMax", 28.0f),
            new(SensorKind.Throttle, "Thermal Throttling", 1.0f)
        };

        CpuAggregateResult res = SensorAggregator.AggregateCpu(readings);

        Assert.Equal(72.0f, res.PrimaryTempC);
        Assert.Null(res.PCoreMaxTempC);
        Assert.Null(res.ECoreMaxTempC);
        Assert.True(res.IsThrottling);
        Assert.Equal(2, res.Cores.Count);
    }

    [Fact]
    public void AggregateGpu_SelectsHottestGpuAndFallsBackForIntegratedLoadOnlyGpu()
    {
        string? name = null;
        float? temp = null;
        float? load = null;

        SensorAggregator.AggregateGpu("Intel Iris Xe", new RawSensorReading[]
        {
            new(SensorKind.Temperature, "GPU Core", float.NaN),
            new(SensorKind.Load, "GPU Core", 12.5f)
        }, ref name, ref temp, ref load);

        Assert.Equal("Intel Iris Xe", name);
        Assert.Null(temp);
        Assert.Equal(12.5f, load);

        SensorAggregator.AggregateGpu("NVIDIA RTX 4060", new RawSensorReading[]
        {
            new(SensorKind.Temperature, "GPU Core", 64.0f),
            new(SensorKind.Load, "GPU Core", 88.0f)
        }, ref name, ref temp, ref load);

        Assert.Equal("NVIDIA RTX 4060", name);
        Assert.Equal(64.0f, temp);
        Assert.Equal(88.0f, load);

        SensorAggregator.AggregateGpu("Cooler Secondary GPU", new RawSensorReading[]
        {
            new(SensorKind.Temperature, "GPU Core", 45.0f),
            new(SensorKind.Load, "GPU Core", 5.0f)
        }, ref name, ref temp, ref load);

        Assert.Equal("NVIDIA RTX 4060", name);
        Assert.Equal(64.0f, temp);
    }

    [Fact]
    public void SelectStorageTemperature_IgnoresWarningCriticalAndPrefersComposite()
    {
        float? temp = SensorAggregator.SelectStorageTemperature([
            ("Warning Temperature", 84f),
            ("Critical Temperature Threshold", 90f),
            ("Drive Limit", 95f),
            ("Temperature 2", 52f),
            ("Composite Temperature", 41f),
            ("Broken Sensor", 0f),
            ("Bogus Sensor", 180f)
        ]);

        Assert.Equal(41f, temp);

        float? fallbackOnly = SensorAggregator.SelectStorageTemperature([
            ("Warning Temperature", 84f),
            ("Sensor A", 39f),
            ("Sensor B", 44f)
        ]);

        Assert.Equal(44f, fallbackOnly);
    }

    [Fact]
    public void ComputeTopFromSamples_SortsByCpuAndPrunesExitedProcesses()
    {
        var t0 = new DateTime(2026, 5, 1, 10, 0, 0, DateTimeKind.Utc);
        var t1 = t0.AddSeconds(1);

        var previous = new Dictionary<int, (TimeSpan CpuTime, DateTime TimestampUtc)>
        {
            [101] = (TimeSpan.FromMilliseconds(1000), t0),
            [102] = (TimeSpan.FromMilliseconds(1000), t0),
            [999] = (TimeSpan.FromMilliseconds(500), t0) // Exited before t1
        };

        var current = new RawProcessSample[]
        {
            new(0, "Idle", TimeSpan.FromMinutes(10), 1024),
            new(101, "lightweight", TimeSpan.FromMilliseconds(1200), 128L * 1024 * 1024), // 200ms / 2000ms = 10%
            new(102, "compiler", TimeSpan.FromMilliseconds(1800), 512L * 1024 * 1024),    // 800ms / 2000ms = 40%
            new(103, "brandnew", TimeSpan.FromMilliseconds(300), 64L * 1024 * 1024)       // No previous sample
        };

        IReadOnlyList<ProcessCpuUsage> top = ProcessCpuSampler.ComputeTopFromSamples(
            previous,
            current,
            t1,
            logicalProcessors: 2,
            count: 5);

        Assert.Equal(2, top.Count);
        Assert.Equal("compiler", top[0].Name);
        Assert.Equal(40.0, top[0].CpuPercent);
        Assert.Equal("lightweight", top[1].Name);
        Assert.Equal(10.0, top[1].CpuPercent);

        Assert.False(previous.ContainsKey(999));
        Assert.False(previous.ContainsKey(0));
        Assert.True(previous.ContainsKey(103));
    }
}
