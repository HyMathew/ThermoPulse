using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class TelemetryServerAndGuardTests
{
    private static ThermalSnapshot MakeSnapshot(float? tempC, bool throttling = false, bool available = true)
    {
        return new ThermalSnapshot(
            TimestampUtc: DateTime.UtcNow,
            CpuName: "Intel Core i7-12700H",
            PackageTempC: tempC,
            PCoreMaxTempC: tempC,
            PCoreAvgTempC: tempC,
            ECoreMaxTempC: tempC.HasValue ? tempC.Value - 8f : null,
            ECoreAvgTempC: tempC.HasValue ? tempC.Value - 9f : null,
            DistanceToTjMaxC: tempC.HasValue ? 100f - tempC.Value : null,
            IsThrottling: throttling,
            PackagePowerWatts: 42.5f,
            CpuLoadPercent: 54f,
            CoreClockMhz: 3850f,
            MinSessionTempC: 48f,
            MaxSessionTempC: tempC,
            AvgSessionTempC: 68.4,
            SpikeCount: 2,
            Zone: tempC is >= 88f ? ThermalZone.Critical : tempC is >= 80f ? ThermalZone.Hot : ThermalZone.Cool,
            Cores:
            [
                new CoreTempReading("Core #0 P-Core \"Main\"", 72.5f, true, false),
                new CoreTempReading("Core #1 E-Core", 64.0f, false, true)
            ],
            TopProcesses: [new ProcessCpuUsage(101, "compiler", 28.5, 420)],
            SensorAvailable: available,
            IsElevated: true,
            StatusMessage: null,
            GpuName: "NVIDIA RTX 4060",
            GpuTempC: 55f,
            GpuLoadPercent: 18f,
            StorageName: "NVMe SSD",
            StorageTempC: 39f);
    }

    [Fact]
    public void AutoThermalGuard_DisabledRemainsIdle()
    {
        var guard = new AutoThermalGuard();
        var cfg = new ThermoPulseConfig { AutoTurboGuardEnabled = false };

        for (int i = 0; i < 10; i++)
        {
            ThermalGuardDecision d = guard.Evaluate(MakeSnapshot(95f, throttling: true), cfg);
            Assert.False(d.Changed);
            Assert.Null(d.RecommendedMaxCpuPercent);
            Assert.Equal(GuardState.Idle, d.State);
        }
    }

    [Fact]
    public void AutoThermalGuard_EnforcesHysteresisThroughHotCriticalAndCooldown()
    {
        var guard = new AutoThermalGuard();
        var cfg = new ThermoPulseConfig
        {
            AutoTurboGuardEnabled = true,
            WarmThresholdC = 60f,
            HotThresholdC = 80f,
            CriticalThresholdC = 88f
        };

        // Brief spike (< 5 ticks) does not trigger cap
        for (int i = 0; i < 4; i++)
        {
            ThermalGuardDecision d = guard.Evaluate(MakeSnapshot(83f), cfg);
            Assert.False(d.Changed);
            Assert.Equal(GuardState.Idle, d.State);
        }

        // 5th consecutive hot tick engages 99% No Turbo
        ThermalGuardDecision capped = guard.Evaluate(MakeSnapshot(83f), cfg);
        Assert.True(capped.Changed);
        Assert.Equal(99, capped.RecommendedMaxCpuPercent);
        Assert.Equal(GuardState.TurboCapped, capped.State);

        // Staying in hysteresis band (57°C, above 60-5=55°C) must NOT flap back to 100%
        for (int i = 0; i < 20; i++)
        {
            ThermalGuardDecision hold = guard.Evaluate(MakeSnapshot(57f), cfg);
            Assert.False(hold.Changed);
            Assert.Equal(GuardState.TurboCapped, hold.State);
        }

        // 3 critical ticks drop to 80% Eco
        guard.Evaluate(MakeSnapshot(91f), cfg);
        guard.Evaluate(MakeSnapshot(91f), cfg);
        ThermalGuardDecision eco = guard.Evaluate(MakeSnapshot(91f), cfg);
        Assert.True(eco.Changed);
        Assert.Equal(80, eco.RecommendedMaxCpuPercent);
        Assert.Equal(GuardState.EcoCapped, eco.State);

        // 14 cool ticks <= 55°C are not enough; 15th restores 100% Turbo
        for (int i = 0; i < 14; i++)
        {
            ThermalGuardDecision wait = guard.Evaluate(MakeSnapshot(52f), cfg);
            Assert.False(wait.Changed);
        }

        ThermalGuardDecision restored = guard.Evaluate(MakeSnapshot(52f), cfg);
        Assert.True(restored.Changed);
        Assert.Equal(100, restored.RecommendedMaxCpuPercent);
        Assert.Equal(GuardState.Idle, restored.State);
    }

    [Fact]
    public void OpenMetricsFormatter_ProducesValidPrometheusExposition()
    {
        string down = OpenMetricsFormatter.Format(null, null, autoGuardActive: false);
        Assert.Contains("thermopulse_up 0", down);

        string up = OpenMetricsFormatter.Format(MakeSnapshot(72.5f), maxCpuPercent: 99, autoGuardActive: true);
        Assert.Contains("thermopulse_up 1", up);
        Assert.Contains("thermopulse_cpu_package_celsius 72.5", up);
        Assert.Contains("thermopulse_cpu_package_watts 42.5", up);
        Assert.Contains("thermopulse_gpu_celsius 55", up);
        Assert.Contains("thermopulse_nvme_celsius 39", up);
        Assert.Contains("thermopulse_auto_guard_active 1", up);
        Assert.Contains("thermopulse_max_processor_state_percent 99", up);
        Assert.Contains("thermopulse_cpu_core_celsius{core=\"Core #0 P-Core \\\"Main\\\"\",kind=\"P\"} 72.5", up);
    }

    [Fact]
    public async Task MetricsHttpServer_ServesMetricsJsonHealthzAndRejectsInvalidRequests()
    {
        using var server = new MetricsHttpServer();
        server.UpdateState(MakeSnapshot(72.5f), maxCpuPercent: 99, autoGuardActive: true);
        Assert.True(server.Start(port: 0));
        Assert.True(server.IsRunning);
        int port = server.BoundPort;
        Assert.InRange(port, 1024, 65535);

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

        HttpResponseMessage metricsResp = await http.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, metricsResp.StatusCode);
        string metricsBody = await metricsResp.Content.ReadAsStringAsync();
        Assert.Contains("thermopulse_cpu_package_celsius 72.5", metricsBody);

        HttpResponseMessage jsonResp = await http.GetAsync("/api/v1/snapshot");
        Assert.Equal(HttpStatusCode.OK, jsonResp.StatusCode);
        string jsonBody = await jsonResp.Content.ReadAsStringAsync();
        Assert.Contains("\"autoTurboGuardActive\": true", jsonBody);
        Assert.Contains("\"maxProcessorStatePercent\": 99", jsonBody);

        HttpResponseMessage healthResp = await http.GetAsync("/healthz");
        Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);

        HttpResponseMessage notFoundResp = await http.GetAsync("/missing");
        Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);

        using var headReq = new HttpRequestMessage(HttpMethod.Head, "/metrics");
        HttpResponseMessage headResp = await http.SendAsync(headReq);
        Assert.Equal(HttpStatusCode.OK, headResp.StatusCode);
        Assert.Empty(await headResp.Content.ReadAsStringAsync());

        using var postReq = new HttpRequestMessage(HttpMethod.Post, "/metrics");
        HttpResponseMessage methodResp = await http.SendAsync(postReq);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, methodResp.StatusCode);

        server.Stop();
        Assert.False(server.IsRunning);
    }

    [Fact]
    public void DiagnosticsBundleExporter_CreatesZipWithSnapshotSanitizedConfigHtmlAndCsv()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"tp-bundle-{Guid.NewGuid():N}");
        string logsDir = Path.Combine(tempRoot, "logs");
        string outDir = Path.Combine(tempRoot, "out");
        Directory.CreateDirectory(logsDir);

        try
        {
            var logger = new SpikeLogger(logsDir);
            ThermalSnapshot snap = MakeSnapshot(85f);
            var cfg = new ThermoPulseConfig
            {
                HotThresholdC = 80f,
                LogSpikesToCsv = true,
                AutoTurboGuardEnabled = true,
                MetricsServerEnabled = true,
                CustomAppIconPath = @"C:\Users\SecretUser\icon.ico"
            };
            logger.TryLogSpike(snap, cfg, force: true);

            string zipPath = DiagnosticsBundleExporter.ExportBundle(
                snap,
                [new ThermalSample(DateTime.UtcNow.AddSeconds(-5), 62f), new ThermalSample(DateTime.UtcNow, 85f)],
                cfg,
                TimeSpan.FromMinutes(12),
                logsDir,
                outDir);

            Assert.True(File.Exists(zipPath));

            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            var entryNames = archive.Entries.Select(e => e.Name).ToList();
            Assert.Contains("snapshot.json", entryNames);
            Assert.Contains("config.json", entryNames);
            Assert.Contains("thermal-report.html", entryNames);
            Assert.Contains(entryNames, n => n.StartsWith("thermo-", StringComparison.Ordinal) && n.EndsWith(".csv", StringComparison.Ordinal));

            using var cfgStream = archive.GetEntry("config.json")!.Open();
            using var reader = new StreamReader(cfgStream);
            string cfgJson = reader.ReadToEnd();
            Assert.DoesNotContain("SecretUser", cfgJson);
            Assert.Contains("\"HasCustomAppIcon\": true", cfgJson);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }
}
