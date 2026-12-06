using System.IO;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class ConfigAndSpikeLoggerTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"ThermoPulseTests_{Guid.NewGuid():N}");

    [Fact]
    public void ConfigService_RoundTripsModifiedSettings()
    {
        var service = new ConfigService(_tempDir);
        var config = service.Load();
        config.CriticalThresholdC = 91f;
        config.ShowTaskbarPill = false;
        service.Save(config);

        var reloaded = service.Load();
        Assert.Equal(91f, reloaded.CriticalThresholdC);
        Assert.False(reloaded.ShowTaskbarPill);
    }

    [Fact]
    public void SpikeLogger_WritesCsvOnlyWhenHotOrForced()
    {
        var logger = new SpikeLogger(_tempDir);
        var config = new ThermoPulseConfig { HotThresholdC = 80f, LogSpikesToCsv = true };

        var coolSnap = new ThermalSnapshot(
            DateTime.UtcNow, "Test CPU", 55f, null, null, null, null, 45f, false,
            15f, 10f, 2400f, 55f, 55f, 55f, 0, ThermalZone.Cool,
            Array.Empty<CoreTempReading>(),
            new[] { new ProcessCpuUsage(123, "chrome, helper", 12.3, 400) },
            true, true, null);

        Assert.Null(logger.TryLogSpike(coolSnap, config));

        var hotSnap = coolSnap with { PackageTempC = 85.4f, Zone = ThermalZone.Hot };
        string? file = logger.TryLogSpike(hotSnap, config);

        Assert.NotNull(file);
        Assert.True(File.Exists(file));

        string[] lines = File.ReadAllLines(file!);
        Assert.Equal(2, lines.Length);
        Assert.Contains("PackageTempC", lines[0]);
        Assert.Contains("85.4", lines[1]);
        Assert.Contains("\"chrome, helper (12.3%)\"", lines[1]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
