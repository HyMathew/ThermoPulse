using System.Drawing;
using ThermoPulse.App.Rendering;
using ThermoPulse.App.Services;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class PowerAndReportTests
{
    [Fact]
    public void ParseThrottleMaxPercent_ParsesFrenchEnglishAndHexFallback()
    {
        string french = """
            GUID du mode de gestion de l'alimentation : 381b4222-f694-41f0-9685-ff5bb260df2e  (Utilisation normale)
              GUID du paramètre d'alimentation : bc5038f7-23e0-4960-96da-33abaf5935ec  (État maximal du processeur)
                Index actuel du paramètre de courant alternatif : 0x00000063
                Index actuel du paramètre de courant continu : 0x00000050
            """;

        Assert.Equal(99, PowerPlanService.ParseThrottleMaxPercent(french));

        string english = """
            Power Setting GUID: bc5038f7-23e0-4960-96da-33abaf5935ec  (Maximum processor state)
              Current AC Power Setting Index: 0x00000064
              Current DC Power Setting Index: 0x00000064
            """;

        Assert.Equal(100, PowerPlanService.ParseThrottleMaxPercent(english));
        Assert.Null(PowerPlanService.ParseThrottleMaxPercent(""));
    }

    [Fact]
    public void ThermalReportExporter_BuildsSafeSelfContainedHtmlWithSvg()
    {
        var cfg = new ThermoPulseConfig();
        var history = new[]
        {
            new ThermalSample(DateTime.UtcNow.AddSeconds(-2), 62f),
            new ThermalSample(DateTime.UtcNow.AddSeconds(-1), 84f),
            new ThermalSample(DateTime.UtcNow, 76f)
        };

        var snap = new ThermalSnapshot(
            DateTime.UtcNow,
            "Intel Core i7-12700H",
            76f, 75f, 72f, 76f, 71f, 24f, false, 24.5f, 40f, 3100f,
            62f, 84f, 74.0, 0, ThermalZone.Warm,
            new[] { new CoreTempReading("P-Core #1", 75f, true, false) },
            new[] { new ProcessCpuUsage(101, "<script>alert(1)</script>", 18.2, 220) },
            true, true, null,
            GpuName: "RTX 3060", GpuTempC: 58f,
            StorageName: "NVMe SSD", StorageTempC: 40f);

        string html = ThermalReportExporter.BuildHtml(snap, history, cfg, TimeSpan.FromMinutes(12));

        Assert.Contains("<!DOCTYPE html>", html);
        Assert.Contains("<svg", html);
        Assert.Contains("<polyline", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("NVMe SSD", html);
        Assert.Contains("P-Core #1", html);
    }

    [Fact]
    public void ThemeService_ProvidesDistinctDarkAndLightPalettes()
    {
        ThemePalette dark = ThemeService.GetPalette("Dark");
        ThemePalette light = ThemeService.GetPalette("Light");

        Assert.True(dark.IsDark);
        Assert.False(light.IsDark);
        Assert.NotEqual(dark.ShellBg, light.ShellBg);
        Assert.NotEqual(dark.TextPrimary, light.TextPrimary);
    }

    [Theory]
    [InlineData(16, 72f, ThermalZone.Warm, true)]
    [InlineData(32, 91f, ThermalZone.Critical, false)]
    public void TrayIconRenderer_RendersArcStyleCleanly(int size, float tempC, ThermalZone zone, bool isDark)
    {
        using Bitmap bmp = TrayIconRenderer.RenderBitmap(tempC, zone, isDark, size, "Arc");
        Assert.Equal(size, bmp.Width);
        Assert.Equal(size, bmp.Height);

        int visible = 0;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                if (bmp.GetPixel(x, y).A > 0)
                {
                    visible++;
                }
            }
        }

        Assert.True(visible > size);
    }
}
