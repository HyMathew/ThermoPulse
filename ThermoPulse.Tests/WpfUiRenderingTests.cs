using System.IO;
using System.Windows;
using ThermoPulse.App.Controls;
using ThermoPulse.App.Rendering;
using ThermoPulse.App.Views;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class WpfUiRenderingTests
{
    [Fact]
    public void FlyoutWindow_RendersAllFourTabsInDarkAndLightThemes()
    {
        string outDir = Path.Combine(Path.GetTempPath(), $"tp-ui-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outDir);

        try
        {
            RunOnStaThread(() =>
            {
                var snap = CreateSampleSnapshot();
                IReadOnlyList<ThermalSample> history = CreateSampleHistory();
                var cfg = new ThermoPulseConfig
                {
                    Language = "en",
                    ThemeMode = "Dark",
                    TrayIconStyle = "Thermometer",
                    TrayColorMode = "Custom",
                    TrayCustomHexColor = "#38BDF8",
                    TrayShowDegree = true,
                    PillDensity = "Detailed",
                    AutoTurboGuardEnabled = true,
                    MetricsServerEnabled = true
                };

                var plans = new PowerPlanInfo[]
                {
                    new(Guid.NewGuid(), "Balanced", true),
                    new(Guid.NewGuid(), "Quiet", false)
                };

                var flyout = new FlyoutWindow();
                flyout.ExportShowcasePngs(outDir, snap, history, cfg, plans, autoStartEnabled: true, maxCpuPercent: 99);
                flyout.Close();
            });

            string[] expectedFiles =
            [
                "flyout-overview.png",
                "flyout-light.png",
                "flyout-cores.png",
                "flyout-icons.png",
                "flyout-settings.png"
            ];

            foreach (string file in expectedFiles)
            {
                string full = Path.Combine(outDir, file);
                Assert.True(File.Exists(full), $"Expected rendered showcase PNG '{file}'");
                Assert.True(new FileInfo(full).Length > 1024, $"Rendered PNG '{file}' unexpectedly small");
            }
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("Compact", "Dark")]
    [InlineData("Standard", "Dark")]
    [InlineData("Detailed", "Light")]
    public void TaskbarPillWindow_SupportsAllDensitiesAndExportsPng(string density, string theme)
    {
        string outDir = Path.Combine(Path.GetTempPath(), $"tp-pill-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outDir);

        try
        {
            string pngPath = Path.Combine(outDir, $"pill-{density}-{theme}.png");
            RunOnStaThread(() =>
            {
                var pill = new TaskbarPillWindow();
                var opts = new TrayIconRenderOptions(Style: "Pill", ColorMode: "Custom", CustomHexColor: "#10B981");
                ThermalSnapshot snap = CreateSampleSnapshot();
                IReadOnlyList<ThermalSample> hist = CreateSampleHistory();

                pill.SetEnabled(false, "NearTray", snap, hist, "fr", theme, density, opts);
                pill.UpdateTelemetry(snap, hist, "LeftTaskbar", "fr", theme, density, opts);
                pill.ExportShowcasePng(pngPath, snap, hist);
                pill.Close();
            });

            Assert.True(File.Exists(pngPath));
            Assert.True(new FileInfo(pngPath).Length > 512);
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public void HudOverlayWindow_AndThermalArcGauge_UpdateAndExportWithoutThrowing()
    {
        string outDir = Path.Combine(Path.GetTempPath(), $"tp-hud-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outDir);

        try
        {
            string hudPath = Path.Combine(outDir, "hud.png");
            RunOnStaThread(() =>
            {
                var gauge = new ThermalArcGauge();
                gauge.SetImmediateValue(74f, System.Windows.Media.Color.FromRgb(245, 158, 11));
                gauge.UpdateValue(88f, System.Windows.Media.Color.FromRgb(239, 68, 68));
                gauge.Measure(new System.Windows.Size(140, 140));
                gauge.Arrange(new Rect(0, 0, 140, 140));

                var hud = new HudOverlayWindow();
                hud.ApplyConfig(new ThermoPulseConfig { ShowHudOverlay = false, HudLocked = true, ThemeMode = "Dark" });
                hud.UpdateTelemetry(CreateSampleSnapshot(), "Light");
                hud.ExportShowcasePng(hudPath, CreateSampleSnapshot());
                hud.Close();
            });

            Assert.True(File.Exists(hudPath));
            Assert.True(new FileInfo(hudPath).Length > 512);
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured is not null)
        {
            throw new Xunit.Sdk.XunitException($"STA WPF execution failed: {captured}");
        }
    }

    private static ThermalSnapshot CreateSampleSnapshot()
    {
        var cores = new CoreTempReading[]
        {
            new("Core #0 P-Core", 74f, true, false),
            new("Core #1 P-Core", 78f, true, false),
            new("Core #2 E-Core", 65f, false, true),
            new("Core #3 E-Core", 63f, false, true)
        };

        return new ThermalSnapshot(
            TimestampUtc: DateTime.UtcNow,
            CpuName: "Intel Core i7-12700H",
            PackageTempC: 78f,
            PCoreMaxTempC: 78f,
            PCoreAvgTempC: 76f,
            ECoreMaxTempC: 65f,
            ECoreAvgTempC: 64f,
            DistanceToTjMaxC: 22f,
            IsThrottling: false,
            PackagePowerWatts: 42.5f,
            CpuLoadPercent: 37f,
            CoreClockMhz: 3950f,
            MinSessionTempC: 48f,
            MaxSessionTempC: 78f,
            AvgSessionTempC: 64.2,
            SpikeCount: 1,
            Zone: ThermalZone.Warm,
            Cores: cores,
            TopProcesses: [new ProcessCpuUsage(1234, "dotnet", 14.2, 310)],
            SensorAvailable: true,
            IsElevated: true,
            StatusMessage: null,
            GpuName: "NVIDIA RTX 4060",
            GpuTempC: 56f,
            GpuLoadPercent: 32f,
            StorageName: "NVMe SSD",
            StorageTempC: 41f);
    }

    private static IReadOnlyList<ThermalSample> CreateSampleHistory()
    {
        DateTime start = DateTime.UtcNow.AddSeconds(-30);
        var list = new List<ThermalSample>(10);
        for (int i = 0; i < 10; i++)
        {
            list.Add(new ThermalSample(start.AddSeconds(i * 3), 56f + i * 2.2f));
        }
        return list;
    }
}
