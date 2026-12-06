using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;
using ThermoPulse.App.Rendering;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Tests;

public sealed class TrayIconRendererTests
{
    [Theory]
    [InlineData(16, 68f, ThermalZone.Warm, true, "Badge")]
    [InlineData(24, 102f, ThermalZone.Critical, true, "Badge")]
    [InlineData(32, null, ThermalZone.Unknown, false, "Badge")]
    [InlineData(16, 74f, ThermalZone.Warm, true, "Minimal")]
    [InlineData(32, 91f, ThermalZone.Critical, false, "Minimal")]
    [InlineData(16, 86f, ThermalZone.Hot, true, "Arc")]
    [InlineData(32, 52f, ThermalZone.Cool, false, "Arc")]
    [InlineData(16, 64f, ThermalZone.Cool, true, "Pill")]
    [InlineData(32, 95f, ThermalZone.Critical, false, "Pill")]
    [InlineData(16, 79f, ThermalZone.Hot, true, "Thermometer")]
    [InlineData(32, 48f, ThermalZone.Cool, false, "Thermometer")]
    public void RenderBitmap_ProducesExactSizeWithVisiblePixels(
        int size,
        float? tempC,
        ThermalZone zone,
        bool isDark,
        string style)
    {
        using Bitmap bmp = TrayIconRenderer.RenderBitmap(tempC, zone, isDark, size, style);

        Assert.Equal(size, bmp.Width);
        Assert.Equal(size, bmp.Height);

        int opaquePixels = CountOpaquePixels(bmp);
        int minExpectedPixels = style is "Minimal" or "Arc" or "Thermometer" ? size : size * size / 2;
        Assert.True(opaquePixels > minExpectedPixels, $"Style {style} @ {size}px had only {opaquePixels} opaque pixels");
    }

    [Theory]
    [InlineData("#38BDF8", true, 0x38, 0xBD, 0xF8)]
    [InlineData("10b981", true, 0x10, 0xB9, 0x81)]
    [InlineData("#F80", true, 0xFF, 0x88, 0x00)]
    [InlineData("not-a-color", false, 0, 0, 0)]
    [InlineData("", false, 0, 0, 0)]
    public void TryParseHexColor_ParsesValidSixAndThreeDigitHexCodes(
        string input,
        bool expectedOk,
        byte r,
        byte g,
        byte b)
    {
        bool ok = TrayIconRenderer.TryParseHexColor(input, out Color parsed);

        Assert.Equal(expectedOk, ok);
        if (expectedOk)
        {
            Assert.Equal(r, parsed.R);
            Assert.Equal(g, parsed.G);
            Assert.Equal(b, parsed.B);
        }
    }

    [Theory]
    [InlineData("Segoe UI", false, true)]
    [InlineData("Consolas", true, true)]
    [InlineData("Impact", true, false)]
    [InlineData("NonExistentFontXYZ_123", false, true)]
    public void RenderBitmap_WithCustomOptionsAndFonts_RendersWithoutError(
        string fontFamily,
        bool showDegree,
        bool showAccentBar)
    {
        var opts = new TrayIconRenderOptions(
            Style: "Badge",
            ColorMode: "Custom",
            CustomHexColor: "#A78BFA",
            FontFamily: fontFamily,
            ShowDegree: showDegree,
            ShowAccentBar: showAccentBar);

        using Bitmap bmp = TrayIconRenderer.RenderBitmap(72f, ThermalZone.Warm, isDarkTaskbar: true, 32, opts);
        Assert.Equal(32, bmp.Width);
        Assert.True(CountOpaquePixels(bmp) > 512);
    }

    [Fact]
    public void ResolveAccentColor_UsesCustomColorOnlyInCustomMode()
    {
        var customOpts = new TrayIconRenderOptions(Style: "Pill", ColorMode: "Custom", CustomHexColor: "#FB7185");
        var autoOpts = new TrayIconRenderOptions(Style: "Pill", ColorMode: "Auto", CustomHexColor: "#FB7185");

        Color customResolved = TrayIconRenderer.ResolveAccentColor(ThermalZone.Cool, customOpts);
        Color autoResolved = TrayIconRenderer.ResolveAccentColor(ThermalZone.Cool, autoOpts);

        Assert.Equal(Color.FromArgb(255, 0xFB, 0x71, 0x85), customResolved);
        Assert.NotEqual(customResolved, autoResolved);
    }

    [Fact]
    public void RenderPreviewBitmapSource_ReturnsFrozenWpfImageMatchingSize()
    {
        var opts = TrayIconRenderOptions.FromConfig(new ThermoPulseConfig
        {
            TrayIconStyle = "Thermometer",
            TrayColorMode = "Custom",
            TrayCustomHexColor = "#38BDF8",
            TrayShowDegree = true
        });

        BitmapSource src = TrayIconRenderer.RenderPreviewBitmapSource(68f, ThermalZone.Cool, isDarkTaskbar: true, 64, opts);

        Assert.True(src.IsFrozen);
        Assert.Equal(64, src.PixelWidth);
        Assert.Equal(64, src.PixelHeight);
    }

    [Fact]
    public void TryLoadCustomIcon_SupportsPngFilesAndRejectsMissingOrCorruptFiles()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"tp-icon-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            string pngPath = Path.Combine(tempDir, "custom.png");
            using (var srcBmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(srcBmp))
            {
                g.Clear(Color.Crimson);
                srcBmp.Save(pngPath, ImageFormat.Png);
            }

            using Icon? loaded = TrayIconRenderer.TryLoadCustomIcon(pngPath, 16);
            Assert.NotNull(loaded);
            Assert.Equal(16, loaded.Width);

            string badPath = Path.Combine(tempDir, "corrupt.ico");
            File.WriteAllText(badPath, "not-an-ico");
            Assert.Null(TrayIconRenderer.TryLoadCustomIcon(badPath, 16));
            Assert.Null(TrayIconRenderer.TryLoadCustomIcon(Path.Combine(tempDir, "missing.png"), 16));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void CreateIcon_RepeatedCreationAcrossAllStylesDoesNotLeakOrThrow()
    {
        string[] styles = ["Badge", "Minimal", "Arc", "Pill", "Thermometer"];
        for (int i = 0; i < 250; i++)
        {
            var opts = new TrayIconRenderOptions(
                Style: styles[i % styles.Length],
                ColorMode: i % 2 == 0 ? "Auto" : "Custom",
                CustomHexColor: "#10B981",
                ShowDegree: i % 3 == 0);

            using Icon icon = TrayIconRenderer.CreateIcon(45f + (i % 55), ThermalZone.Warm, isDarkTaskbar: i % 2 == 0, size: 16, opts);
            Assert.Equal(16, icon.Width);
            Assert.Equal(16, icon.Height);
        }
    }

    private static int CountOpaquePixels(Bitmap bmp)
    {
        int opaquePixels = 0;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                if (bmp.GetPixel(x, y).A > 0)
                {
                    opaquePixels++;
                }
            }
        }
        return opaquePixels;
    }
}
