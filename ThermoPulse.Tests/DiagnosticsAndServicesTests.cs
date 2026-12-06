using ThermoPulse.App.Services;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class DiagnosticsAndServicesTests
{
    private readonly ThermoPulseConfig _config = new()
    {
        WarmThresholdC = 60f,
        HotThresholdC = 80f,
        CriticalThresholdC = 88f
    };

    private static ThermalSnapshot MakeSnapshot(
        float? tempC,
        float? powerW = 25f,
        float? deltaTjMax = 20f,
        bool throttling = false,
        bool available = true,
        string topProc = "ffmpeg",
        double topCpu = 30.0)
    {
        return new ThermalSnapshot(
            DateTime.UtcNow,
            "Intel Core i7-12700H",
            tempC, null, null, null, null,
            deltaTjMax, throttling, powerW, 45f, 3200f,
            tempC, tempC, tempC, 0,
            ThermalZone.Hot,
            Array.Empty<CoreTempReading>(),
            new[] { new ProcessCpuUsage(999999, topProc, topCpu, 300) },
            available,
            true,
            null);
    }

    [Fact]
    public void ThermalAdvisor_DetectsThrottlingAndHotAtLowPower()
    {
        var throttle = ThermalAdvisor.Analyze(MakeSnapshot(96f, 32f, deltaTjMax: 4f), _config);
        Assert.Equal(DiagnosticCode.Throttling, throttle.Code);

        var lowPowerHot = ThermalAdvisor.Analyze(MakeSnapshot(84f, powerW: 11f, deltaTjMax: 16f), _config);
        Assert.Equal(DiagnosticCode.HotAtLowPower, lowPowerHot.Code);

        var highPower = ThermalAdvisor.Analyze(MakeSnapshot(86f, powerW: 45f, deltaTjMax: 14f), _config);
        Assert.Equal(DiagnosticCode.HighSustainedLoad, highPower.Code);

        var cool = ThermalAdvisor.Analyze(MakeSnapshot(48f, powerW: 8f, deltaTjMax: 52f), _config);
        Assert.Equal(DiagnosticCode.Optimal, cool.Code);
    }

    [Fact]
    public void ProcessControlService_BlocksProtectedProcesses()
    {
        Assert.True(ProcessControlService.IsProtectedProcess("System", 4));
        Assert.True(ProcessControlService.IsProtectedProcess("svchost", 1200));
        Assert.True(ProcessControlService.IsProtectedProcess("ThermoPulse", 5000));
        Assert.True(ProcessControlService.IsProtectedProcess("anything", Environment.ProcessId));
        Assert.False(ProcessControlService.IsProtectedProcess("ffmpeg", 12345));

        Assert.False(ProcessControlService.SetPriority(4, System.Diagnostics.ProcessPriorityClass.BelowNormal));
        Assert.False(ProcessControlService.TryTerminate(Environment.ProcessId));
    }

    [Fact]
    public void UpdateChecker_ParsesAndComparesSemVerCorrectly()
    {
        string jsonNewer = """{"tag_name":"v1.2.0","html_url":"https://github.com/HyMathew/ThermoPulse/releases/tag/v1.2.0"}""";
        var resNewer = UpdateCheckerService.ParseLatestReleaseJson(jsonNewer, "1.1.0");
        Assert.True(resNewer.UpdateAvailable);
        Assert.Equal("1.2.0", resNewer.LatestVersion);

        string jsonSame = """{"tag_name":"v1.1.0","html_url":"https://github.com/HyMathew/ThermoPulse/releases/tag/v1.1.0"}""";
        var resSame = UpdateCheckerService.ParseLatestReleaseJson(jsonSame, "1.1.0");
        Assert.False(resSame.UpdateAvailable);

        Assert.False(UpdateCheckerService.IsNewerVersion("1.1.0", "v1.0.0"));
    }

    [Fact]
    public void LocalizationService_HasExactKeyParityBetweenFrenchAndEnglish()
    {
        var fr = LocalizationService.FrenchKeys.OrderBy(k => k).ToList();
        var en = LocalizationService.EnglishKeys.OrderBy(k => k).ToList();

        Assert.Equal(fr, en);
        Assert.Equal("fr", LocalizationService.ResolveLanguage("fr"));
        Assert.Equal("en", LocalizationService.ResolveLanguage("en"));
    }

    [Fact]
    public void SelectStorageTemperature_IgnoresThresholdSensorsAndPrefersComposite()
    {
        var sensors = new (string Name, float Value)[]
        {
            ("Temperature #1", 39.85f),
            ("Temperature #2", 49.85f),
            ("Composite Temperature", 40.0f),
            ("Warning Temperature", 89.0f),
            ("Critical Temperature", 94.0f)
        };

        float? result = LibreHardwareThermalProvider.SelectStorageTemperature(sensors);
        Assert.Equal(40.0f, result);

        var thresholdsOnly = new (string Name, float Value)[]
        {
            ("Warning Temperature", 89.0f),
            ("Critical Temperature", 94.0f)
        };
        Assert.Null(LibreHardwareThermalProvider.SelectStorageTemperature(thresholdsOnly));
    }
}
