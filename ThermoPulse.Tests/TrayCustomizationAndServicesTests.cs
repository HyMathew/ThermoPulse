using System.IO;
using System.Net;
using System.Net.Http;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class TrayCustomizationAndServicesTests
{
    private sealed class FakeCommandExecutor : ThermoPulse.Core.Services.ICommandExecutor
    {
        private readonly Func<string, string, (int ExitCode, string StdOut)> _handler;
        public List<(string FileName, string Args)> Invocations { get; } = [];

        public FakeCommandExecutor(Func<string, string, (int ExitCode, string StdOut)> handler)
        {
            _handler = handler;
        }

        public (int ExitCode, string StdOut) Run(string fileName, string arguments)
        {
            Invocations.Add((fileName, arguments));
            return _handler(fileName, arguments);
        }
    }

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_responder(request));
    }

    [Fact]
    public void PowerPlanService_QueriesAndSwitchesPlansAndProcessorCaps()
    {
        string listOut = """
            GUID du mode de gestion de l'alimentation : 381b4222-f694-41f0-9685-ff5bb260df2e  (Utilisation normale) *
            GUID du mode de gestion de l'alimentation : a1841308-3541-4fab-bc81-f71556f20b4a  (Quiet)
            """;
        string queryOut = """
            Index du paramètre d'alimentation en courant alternatif : 0x00000063
            Index du paramètre d'alimentation en courant continu : 0x00000050
            """;

        var fake = new FakeCommandExecutor((_, args) =>
        {
            if (args == "/list") return (0, listOut);
            if (args.StartsWith("/q ", StringComparison.Ordinal)) return (0, queryOut);
            return (0, string.Empty);
        });

        var svc = new PowerPlanService(fake);
        IReadOnlyList<PowerPlanInfo> plans = svc.GetPlans();
        int? maxPct = svc.GetMaxProcessorStatePercent();
        bool switched = svc.SetActivePlan(Guid.Parse("a1841308-3541-4fab-bc81-f71556f20b4a"));
        bool capped = svc.SetMaxProcessorStatePercent(10); // Clamped to 50

        Assert.Equal(2, plans.Count);
        Assert.Equal(99, maxPct);
        Assert.True(switched);
        Assert.True(capped);
        Assert.Contains(fake.Invocations, i => i.Args.Contains("PROCTHROTTLEMAX 50"));
    }

    [Fact]
    public void PowerPlanService_HandlesExecutorExceptionsGracefully()
    {
        var failing = new FakeCommandExecutor((_, _) => throw new InvalidOperationException("powercfg missing"));
        var svc = new PowerPlanService(failing);

        Assert.Empty(svc.GetPlans());
        Assert.Null(svc.GetMaxProcessorStatePercent());
        Assert.False(svc.SetActivePlan(Guid.NewGuid()));
        Assert.False(svc.SetMaxProcessorStatePercent(99));
    }

    [Fact]
    public async Task UpdateCheckerService_DetectsUpdatesAndHandlesHttpAndNetworkErrors()
    {
        using var newerHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"tag_name":"v1.4.0","html_url":"https://github.com/HyMathew/ThermoPulse/releases/tag/v1.4.0"}""")
        });
        UpdateCheckResult newer = await UpdateCheckerService.CheckForUpdatesAsync("1.3.0", newerHandler);
        Assert.True(newer.UpdateAvailable);
        Assert.Equal("1.4.0", newer.LatestVersion);
        Assert.Null(newer.ErrorMessage);

        using var errorHandler = new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        UpdateCheckResult httpErr = await UpdateCheckerService.CheckForUpdatesAsync("1.3.0", errorHandler);
        Assert.False(httpErr.UpdateAvailable);
        Assert.Equal("HTTP 404", httpErr.ErrorMessage);

        using var throwHandler = new FakeHttpMessageHandler(_ => throw new HttpRequestException("offline"));
        UpdateCheckResult netErr = await UpdateCheckerService.CheckForUpdatesAsync("1.3.0", throwHandler);
        Assert.False(netErr.UpdateAvailable);
        Assert.Equal("offline", netErr.ErrorMessage);
    }

    [Fact]
    public void ConfigService_FallsBackToDefaultsOnCorruptJsonAndPersistsIconStudioFields()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"tp-cfg-{Guid.NewGuid():N}");
        try
        {
            var svc = new ConfigService(dir);
            File.WriteAllText(svc.ConfigPath, "{ invalid json !!!");

            ThermoPulseConfig recovered = svc.Load();
            Assert.Equal("Badge", recovered.TrayIconStyle);
            Assert.Equal("Standard", recovered.PillDensity);

            recovered.TrayIconStyle = "Thermometer";
            recovered.TrayColorMode = "Custom";
            recovered.TrayCustomHexColor = "#F59E0B";
            recovered.TrayFontFamily = "Consolas";
            recovered.TrayShowDegree = true;
            recovered.TrayShowAccentBar = false;
            recovered.PillDensity = "Detailed";
            recovered.CustomAppIconPath = @"C:\icons\custom.ico";
            svc.Save(recovered);

            ThermoPulseConfig reloaded = svc.Load();
            Assert.Equal("Thermometer", reloaded.TrayIconStyle);
            Assert.Equal("Custom", reloaded.TrayColorMode);
            Assert.Equal("#F59E0B", reloaded.TrayCustomHexColor);
            Assert.Equal("Consolas", reloaded.TrayFontFamily);
            Assert.True(reloaded.TrayShowDegree);
            Assert.False(reloaded.TrayShowAccentBar);
            Assert.Equal("Detailed", reloaded.PillDensity);
            Assert.Equal(@"C:\icons\custom.ico", reloaded.CustomAppIconPath);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SpikeLogger_EnforcesCooldownEscapesCsvAndRespectsForceFlag()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"tp-log-{Guid.NewGuid():N}");
        try
        {
            var logger = new SpikeLogger(dir);
            var cfg = new ThermoPulseConfig { HotThresholdC = 80f, LogSpikesToCsv = true };
            DateTime t0 = DateTime.UtcNow;

            var hotSnap = new ThermalSnapshot(
                TimestampUtc: t0,
                CpuName: "Intel Core i7-12700H",
                PackageTempC: 89.2f,
                PCoreMaxTempC: 89.2f,
                PCoreAvgTempC: 85f,
                ECoreMaxTempC: 76f,
                ECoreAvgTempC: 74f,
                DistanceToTjMaxC: 11f,
                IsThrottling: false,
                PackagePowerWatts: 52f,
                CpuLoadPercent: 68f,
                CoreClockMhz: 3800f,
                MinSessionTempC: 48f,
                MaxSessionTempC: 89.2f,
                AvgSessionTempC: 72.5,
                SpikeCount: 1,
                Zone: ThermalZone.Hot,
                Cores: [],
                TopProcesses: [new ProcessCpuUsage(42, "build, \"tool\"", 44.5, 210)],
                SensorAvailable: true,
                IsElevated: true,
                StatusMessage: null);

            string? path1 = logger.TryLogSpike(hotSnap, cfg);
            Assert.NotNull(path1);
            Assert.True(File.Exists(path1));

            // Within 10s cooldown -> skipped unless forced
            string? skipped = logger.TryLogSpike(hotSnap with { TimestampUtc = t0.AddSeconds(3) }, cfg);
            Assert.Null(skipped);

            // Force write succeeds and escapes comma/quotes properly
            string? forced = logger.TryLogSpike(hotSnap with { TimestampUtc = t0.AddSeconds(4) }, cfg, force: true);
            Assert.NotNull(forced);
            string csv = File.ReadAllText(forced);
            Assert.Contains("\"build, \"\"tool\"\" (44.5%)\"", csv);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void PowerPlanService_ParseThrottleMaxPercent_SupportsLocaleAgnosticHexFallback()
    {
        string germanOutput = """
            Einstellung für maximalen Leistungszustand:
              Aktuelle Einstellung (Netzbetrieb): 0x00000050
              Aktuelle Einstellung (Akkubetrieb): 0x00000046
            """;

        int? parsed = PowerPlanService.ParseThrottleMaxPercent(germanOutput);
        Assert.Equal(80, parsed);
        Assert.Null(PowerPlanService.ParseThrottleMaxPercent("   "));
    }

    [Fact]
    public void UpdateCheckerAndLocalization_CoverPrereleaseTagsAndAllDiagnostics()
    {
        Assert.True(UpdateCheckerService.IsNewerVersion("1.3.0-rc.1", "v1.4.0"));
        Assert.False(UpdateCheckerService.IsNewerVersion("invalid", "v1.4.0"));

        foreach (DiagnosticCode code in Enum.GetValues<DiagnosticCode>())
        {
            var diag = new ThermalDiagnostic(code, "clang", 45.2, 38f, 12f);
            string fr = ThermoPulse.App.Services.LocalizationService.FormatDiagnostic(diag, "fr");
            string en = ThermoPulse.App.Services.LocalizationService.FormatDiagnostic(diag, "en");
            Assert.False(string.IsNullOrWhiteSpace(fr));
            Assert.False(string.IsNullOrWhiteSpace(en));
        }

        string? icoPath = Path.Combine(Path.GetTempPath(), $"tp-test-{Guid.NewGuid():N}.ico");
        try
        {
            using (System.Drawing.Icon baseIcon = ThermoPulse.App.Rendering.TrayIconRenderer.CreateIcon(62f, ThermalZone.Cool, true, 16))
            using (FileStream fs = File.Create(icoPath))
            {
                baseIcon.Save(fs);
            }

            using System.Drawing.Icon? loaded = ThermoPulse.App.Rendering.TrayIconRenderer.TryLoadCustomIcon(icoPath, 16);
            Assert.NotNull(loaded);
            Assert.Equal(16, loaded.Width);
        }
        finally
        {
            if (File.Exists(icoPath)) File.Delete(icoPath);
        }
    }

    [Fact]
    public void LiveProcessSamplerAndAutoStartQuery_ExecuteWithoutThrowing()
    {
        var sampler = new ProcessCpuSampler();
        _ = sampler.SampleTopProcesses(3);
        Thread.Sleep(40);
        IReadOnlyList<ProcessCpuUsage> secondPass = sampler.SampleTopProcesses(3);
        Assert.True(secondPass.Count <= 3);

        bool autoStartState = AutoStartService.IsEnabled();
        Assert.IsType<bool>(autoStartState);
    }
}
