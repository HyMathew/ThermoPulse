using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using ThermoPulse.App.Interop;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.App.Rendering;

/// <summary>
/// Renders crisp, DPI-scaled numeric temperature icons for the Windows 11 system tray.
/// Supports Badge (rounded card), Minimal (digits only), and Arc (240-deg gauge ring) styles.
/// </summary>
public static class TrayIconRenderer
{
    public static Bitmap RenderBitmap(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size) =>
        RenderBitmap(tempC, zone, isDarkTaskbar, size, "Badge");

    public static Bitmap RenderBitmap(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size, string style)
    {
        int clampedSize = Math.Clamp(size, 16, 128);
        if (string.Equals(style, "Arc", StringComparison.OrdinalIgnoreCase))
        {
            return RenderArcStyle(tempC, zone, isDarkTaskbar, clampedSize);
        }

        bool isMinimal = string.Equals(style, "Minimal", StringComparison.OrdinalIgnoreCase);

        var bmp = new Bitmap(clampedSize, clampedSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(zone);
        Color accentColor = Color.FromArgb(255, theme.R, theme.G, theme.B);

        float pad = Math.Max(0f, clampedSize * 0.03f);
        float w = clampedSize - pad * 2f;
        float h = clampedSize - pad * 2f;

        if (!isMinimal)
        {
            Color cardBg = isDarkTaskbar
                ? Color.FromArgb(238, 17, 24, 39)
                : Color.FromArgb(242, 248, 250, 252);

            float radius = Math.Max(2f, clampedSize * 0.18f);
            using GraphicsPath bgPath = CreateRoundedRectPath(pad, pad, w, h, radius);
            using var bgBrush = new SolidBrush(cardBg);
            g.FillPath(bgBrush, bgPath);
        }

        Color textColor = isMinimal
            ? (zone == ThermalZone.Unknown
                ? (isDarkTaskbar ? Color.FromArgb(220, 203, 213, 225) : Color.FromArgb(220, 30, 41, 59))
                : accentColor)
            : (zone is ThermalZone.Hot or ThermalZone.Critical
                ? accentColor
                : (isDarkTaskbar ? Color.FromArgb(255, 248, 250, 252) : Color.FromArgb(255, 15, 23, 42)));

        float barHeight = Math.Max(2f, clampedSize * 0.14f);
        float barWidth = w * 0.78f;
        float barX = (clampedSize - barWidth) / 2f;
        float barY = clampedSize - pad - barHeight - Math.Max(0.5f, clampedSize * 0.04f);

        using (GraphicsPath barPath = CreateRoundedRectPath(barX, barY, barWidth, barHeight, barHeight / 2f))
        using (var barBrush = new SolidBrush(accentColor))
        {
            g.FillPath(barBrush, barPath);
        }

        string text = FormatTempDigits(tempC);
        float baseFontRatio = isMinimal
            ? (text.Length >= 3 ? 0.48f : 0.62f)
            : (text.Length >= 3 ? 0.44f : 0.56f);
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

    private static Bitmap RenderArcStyle(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(zone);
        Color accentColor = Color.FromArgb(255, theme.R, theme.G, theme.B);

        float stroke = Math.Max(1.6f, size * 0.12f);
        float margin = stroke * 0.65f;
        var arcRect = new RectangleF(margin, margin, size - margin * 2f, size - margin * 2f);

        Color trackColor = isDarkTaskbar
            ? Color.FromArgb(110, 148, 163, 184)
            : Color.FromArgb(130, 100, 116, 139);

        using (var trackPen = new Pen(trackColor, stroke))
        {
            trackPen.StartCap = LineCap.Round;
            trackPen.EndCap = LineCap.Round;
            g.DrawArc(trackPen, arcRect, 145f, 250f);
        }

        float fraction = tempC.HasValue ? Math.Clamp((tempC.Value - 30f) / 70f, 0.08f, 1f) : 0f;
        if (fraction > 0f)
        {
            using var arcPen = new Pen(accentColor, stroke);
            arcPen.StartCap = LineCap.Round;
            arcPen.EndCap = LineCap.Round;
            g.DrawArc(arcPen, arcRect, 145f, 250f * fraction);
        }

        string text = FormatTempDigits(tempC);
        float fontRatio = text.Length >= 3 ? 0.36f : 0.46f;
        using var font = new Font("Segoe UI", size * fontRatio, FontStyle.Bold, GraphicsUnit.Pixel);
        Color textColor = zone is ThermalZone.Hot or ThermalZone.Critical
            ? accentColor
            : (isDarkTaskbar ? Color.FromArgb(255, 248, 250, 252) : Color.FromArgb(255, 15, 23, 42));

        using var textBrush = new SolidBrush(textColor);
        using var format = new StringFormat(StringFormatFlags.NoClip)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        g.DrawString(text, font, textBrush, new RectangleF(-1f, 0f, size + 2f, size), format);

        return bmp;
    }

    public static Icon CreateIcon(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size, string style = "Badge")
    {
        using Bitmap bmp = RenderBitmap(tempC, zone, isDarkTaskbar, size, style);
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

    private static void ConfigureGraphics(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);
    }

    private static string FormatTempDigits(float? tempC) =>
        tempC.HasValue ? Math.Clamp((int)MathF.Round(tempC.Value), 0, 199).ToString() : "--";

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
