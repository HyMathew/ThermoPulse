using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using ThermoPulse.App.Interop;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.App.Rendering;

/// <summary>
/// Renders crisp, DPI-scaled numeric temperature icons for the Windows 11 system tray.
/// </summary>
public static class TrayIconRenderer
{
    public static Bitmap RenderBitmap(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size)
    {
        int clampedSize = Math.Clamp(size, 16, 128);
        var bmp = new Bitmap(clampedSize, clampedSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(zone);
        Color accentColor = Color.FromArgb(255, theme.R, theme.G, theme.B);

        Color cardBg = isDarkTaskbar
            ? Color.FromArgb(238, 17, 24, 39)
            : Color.FromArgb(242, 248, 250, 252);

        Color textColor = zone is ThermalZone.Hot or ThermalZone.Critical
            ? accentColor
            : (isDarkTaskbar ? Color.FromArgb(255, 248, 250, 252) : Color.FromArgb(255, 15, 23, 42));

        float pad = Math.Max(0f, clampedSize * 0.03f);
        float w = clampedSize - pad * 2f;
        float h = clampedSize - pad * 2f;
        float radius = Math.Max(2f, clampedSize * 0.18f);

        using (GraphicsPath bgPath = CreateRoundedRectPath(pad, pad, w, h, radius))
        using (var bgBrush = new SolidBrush(cardBg))
        {
            g.FillPath(bgBrush, bgPath);
        }

        // Bottom thermal accent strip for instant peripheral color cue.
        float barHeight = Math.Max(2f, clampedSize * 0.14f);
        float barWidth = w * 0.78f;
        float barX = (clampedSize - barWidth) / 2f;
        float barY = clampedSize - pad - barHeight - Math.Max(0.5f, clampedSize * 0.04f);

        using (GraphicsPath barPath = CreateRoundedRectPath(barX, barY, barWidth, barHeight, barHeight / 2f))
        using (var barBrush = new SolidBrush(accentColor))
        {
            g.FillPath(barBrush, barPath);
        }

        string text = tempC.HasValue
            ? Math.Clamp((int)MathF.Round(tempC.Value), 0, 199).ToString()
            : "--";

        float baseFontRatio = text.Length >= 3 ? 0.44f : 0.56f;
        float fontSizePx = clampedSize * baseFontRatio;

        using var font = new Font("Segoe UI", fontSizePx, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(textColor);
        using var format = new StringFormat(StringFormatFlags.NoClip)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };

        float textHeight = barY - pad;
        var textRect = new RectangleF(-1f, pad - 0.5f, clampedSize + 2f, textHeight + 1f);
        g.DrawString(text, font, textBrush, textRect, format);

        return bmp;
    }

    public static Icon CreateIcon(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size)
    {
        using Bitmap bmp = RenderBitmap(tempC, zone, isDarkTaskbar, size);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using Icon tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRectPath(float x, float y, float width, float height, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(width, height));
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
