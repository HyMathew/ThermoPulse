using System.Drawing;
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

        int minExpectedPixels = style == "Minimal" ? size : size * size / 2;
        Assert.True(opaquePixels > minExpectedPixels);
    }

    [Fact]
    public void CreateIcon_RepeatedCreationAndDisposalDoesNotLeakOrThrow()
    {
        for (int i = 0; i < 500; i++)
        {
            float temp = 45f + (i % 55);
            using Icon icon = TrayIconRenderer.CreateIcon(temp, ThermalZone.Warm, isDarkTaskbar: true, size: 16);
            Assert.Equal(16, icon.Width);
            Assert.Equal(16, icon.Height);
        }
    }
}
