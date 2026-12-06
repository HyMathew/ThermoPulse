using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using ThermoPulse.App.Interop;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;
using GdiFontStyle = System.Drawing.FontStyle;

namespace ThermoPulse.App.Rendering;

/// <summary>
/// Options controlling how the live numeric tray icon is rendered.
/// </summary>
public sealed record TrayIconRenderOptions(
    string Style = "Badge",
    string ColorMode = "Auto",
    string CustomHexColor = "#38BDF8",
    string FontFamily = "Segoe UI",
    bool ShowDegree = false,
    bool ShowAccentBar = true)
{
    public static TrayIconRenderOptions FromConfig(ThermoPulseConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new TrayIconRenderOptions(
            Style: string.IsNullOrWhiteSpace(config.TrayIconStyle) ? "Badge" : config.TrayIconStyle,
            ColorMode: string.IsNullOrWhiteSpace(config.TrayColorMode) ? "Auto" : config.TrayColorMode,
            CustomHexColor: string.IsNullOrWhiteSpace(config.TrayCustomHexColor) ? "#38BDF8" : config.TrayCustomHexColor,
            FontFamily: string.IsNullOrWhiteSpace(config.TrayFontFamily) ? "Segoe UI" : config.TrayFontFamily,
            ShowDegree: config.TrayShowDegree,
            ShowAccentBar: config.TrayShowAccentBar);
    }
}

/// <summary>
/// Renders crisp, DPI-scaled numeric temperature icons for the Windows 11 system tray.
/// Supports Badge, Minimal, Arc, Pill, and Thermometer styles with customizable colors and fonts.
/// </summary>
public static class TrayIconRenderer
{
    public static readonly IReadOnlyList<string> SupportedStyles =
        ["Badge", "Minimal", "Arc", "Pill", "Thermometer"];

    public static readonly IReadOnlyList<string> SupportedFonts =
        ["Segoe UI", "Consolas", "Impact"];

    public static Bitmap RenderBitmap(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size) =>
        RenderBitmap(tempC, zone, isDarkTaskbar, size, "Badge");

    public static Bitmap RenderBitmap(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size, string style) =>
        RenderBitmap(tempC, zone, isDarkTaskbar, size, new TrayIconRenderOptions(Style: style));

    public static Bitmap RenderBitmap(
        float? tempC,
        ThermalZone zone,
        bool isDarkTaskbar,
        int size,
        TrayIconRenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        int clampedSize = Math.Clamp(size, 16, 128);
        string style = options.Style?.Trim() ?? "Badge";

        if (string.Equals(style, "Arc", StringComparison.OrdinalIgnoreCase))
        {
            return RenderArcStyle(tempC, zone, isDarkTaskbar, clampedSize, options);
        }

        if (string.Equals(style, "Thermometer", StringComparison.OrdinalIgnoreCase))
        {
            return RenderThermometerStyle(tempC, zone, isDarkTaskbar, clampedSize, options);
        }

        if (string.Equals(style, "Pill", StringComparison.OrdinalIgnoreCase))
        {
            return RenderPillStyle(tempC, zone, isDarkTaskbar, clampedSize, options);
        }

        return RenderCardOrMinimalStyle(
            tempC,
            zone,
            isDarkTaskbar,
            clampedSize,
            options,
            isMinimal: string.Equals(style, "Minimal", StringComparison.OrdinalIgnoreCase));
    }

    public static BitmapSource RenderPreviewBitmapSource(
        float? tempC,
        ThermalZone zone,
        bool isDarkTaskbar,
        int size,
        TrayIconRenderOptions options)
    {
        using Bitmap bmp = RenderBitmap(tempC, zone, isDarkTaskbar, size, options);
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Position = 0;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static bool TryParseHexColor(string? hex, out Color color)
    {
        color = Color.Empty;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        string cleaned = hex.Trim();
        if (cleaned.StartsWith('#'))
        {
            cleaned = cleaned[1..];
        }

        if (cleaned.Length == 3)
        {
            cleaned = string.Create(6, cleaned, static (span, src) =>
            {
                span[0] = src[0];
                span[1] = src[0];
                span[2] = src[1];
                span[3] = src[1];
                span[4] = src[2];
                span[5] = src[2];
            });
        }

        if (cleaned.Length != 6 || !uint.TryParse(cleaned, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
        {
            return false;
        }

        byte r = (byte)((rgb >> 16) & 0xFF);
        byte g = (byte)((rgb >> 8) & 0xFF);
        byte b = (byte)(rgb & 0xFF);
        color = Color.FromArgb(255, r, g, b);
        return true;
    }

    public static string NormalizeHexOrDefault(string? hex, string fallback = "#38BDF8") =>
        TryParseHexColor(hex, out Color parsed)
            ? $"#{parsed.R:X2}{parsed.G:X2}{parsed.B:X2}"
            : fallback;

    public static Color ResolveAccentColor(ThermalZone zone, TrayIconRenderOptions options)
    {
        if (string.Equals(options.ColorMode, "Custom", StringComparison.OrdinalIgnoreCase)
            && TryParseHexColor(options.CustomHexColor, out Color custom))
        {
            return custom;
        }

        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(zone);
        return Color.FromArgb(255, theme.R, theme.G, theme.B);
    }

    public static Icon CreateIcon(float? tempC, ThermalZone zone, bool isDarkTaskbar, int size, string style = "Badge") =>
        CreateIcon(tempC, zone, isDarkTaskbar, size, new TrayIconRenderOptions(Style: style));

    public static Icon CreateIcon(
        float? tempC,
        ThermalZone zone,
        bool isDarkTaskbar,
        int size,
        TrayIconRenderOptions options)
    {
        using Bitmap bmp = RenderBitmap(tempC, zone, isDarkTaskbar, size, options);
        return ConvertBitmapToIcon(bmp);
    }

    public static Icon? TryLoadCustomIcon(string? filePath, int size)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        try
        {
            string ext = Path.GetExtension(filePath);
            if (string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase))
            {
                using var loaded = new Icon(filePath, size, size);
                return (Icon)loaded.Clone();
            }

            using var rawImg = new Bitmap(filePath);
            int clamped = Math.Clamp(size, 16, 128);
            using var resized = new Bitmap(clamped, clamped, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(resized))
            {
                ConfigureGraphics(g);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(rawImg, 0, 0, clamped, clamped);
            }

            return ConvertBitmapToIcon(resized);
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap RenderCardOrMinimalStyle(
        float? tempC,
        ThermalZone zone,
        bool isDarkTaskbar,
        int size,
        TrayIconRenderOptions options,
        bool isMinimal)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        Color accentColor = ResolveAccentColor(zone, options);

        float pad = Math.Max(0f, size * 0.03f);
        float w = size - pad * 2f;
        float h = size - pad * 2f;

        if (!isMinimal)
        {
            Color cardBg = isDarkTaskbar
                ? Color.FromArgb(240, 17, 24, 39)
                : Color.FromArgb(245, 248, 250, 252);

            float radius = Math.Max(2f, size * 0.18f);
            using GraphicsPath bgPath = CreateRoundedRectPath(pad, pad, w, h, radius);
            using var bgBrush = new SolidBrush(cardBg);
            g.FillPath(bgBrush, bgPath);

            Color borderCol = isDarkTaskbar
                ? Color.FromArgb(75, 255, 255, 255)
                : Color.FromArgb(55, 15, 23, 42);
            using var borderPen = new Pen(borderCol, Math.Max(0.8f, size * 0.03f));
            g.DrawPath(borderPen, bgPath);
        }

        Color textColor = ResolveTextColor(zone, isDarkTaskbar, accentColor, isMinimal);

        float barHeight = options.ShowAccentBar ? Math.Max(2f, size * 0.14f) : 0f;
        float barY = size - pad - barHeight - Math.Max(0.5f, size * 0.04f);

        if (options.ShowAccentBar)
        {
            float barWidth = w * 0.78f;
            float barX = (size - barWidth) / 2f;
            using GraphicsPath barPath = CreateRoundedRectPath(barX, barY, barWidth, barHeight, barHeight / 2f);
            using var barBrush = new SolidBrush(accentColor);
            g.FillPath(barBrush, barPath);
        }

        string text = FormatTempDisplay(tempC, options.ShowDegree);
        float ratio = ComputeFontRatio(text.Length, isMinimal ? 0.62f : 0.56f, options.FontFamily);
        using Font font = CreateSafeFont(options.FontFamily, size * ratio);
        using var textBrush = new SolidBrush(textColor);
        using var format = CenteredFormat();

        float textHeight = options.ShowAccentBar ? (barY - pad) : h;
        var textRect = new RectangleF(-1f, pad - 0.5f, size + 2f, textHeight + 1f);
        g.DrawString(text, font, textBrush, textRect, format);

        return bmp;
    }

    private static Bitmap RenderPillStyle(
        float? tempC,
        ThermalZone zone,
        bool isDarkTaskbar,
        int size,
        TrayIconRenderOptions options)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        Color accentColor = ResolveAccentColor(zone, options);

        float padX = Math.Max(0.5f, size * 0.02f);
        float padY = Math.Max(2f, size * 0.13f);
        float w = size - padX * 2f;
        float h = size - padY * 2f;
        float radius = h / 2f;

        Color pillBg = isDarkTaskbar
            ? Color.FromArgb(245, 22, 30, 46)
            : Color.FromArgb(248, 255, 255, 255);

        using GraphicsPath pillPath = CreateRoundedRectPath(padX, padY, w, h, radius);
        using (var bgBrush = new SolidBrush(pillBg))
        {
            g.FillPath(bgBrush, pillPath);
        }

        Color rimColor = options.ShowAccentBar
            ? Color.FromArgb(215, accentColor.R, accentColor.G, accentColor.B)
            : (isDarkTaskbar ? Color.FromArgb(95, 148, 163, 184) : Color.FromArgb(95, 100, 116, 139));
        using (var rimPen = new Pen(rimColor, Math.Max(1.1f, size * 0.065f)))
        {
            g.DrawPath(rimPen, pillPath);
        }

        // Small status dot on the left inside the capsule
        float dotSize = Math.Max(2.2f, size * 0.15f);
        float dotX = padX + Math.Max(2.5f, size * 0.12f);
        float dotY = (size - dotSize) / 2f;
        using (var dotBrush = new SolidBrush(accentColor))
        {
            g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
        }

        string text = FormatTempDisplay(tempC, options.ShowDegree);
        float baseRatio = text.Length >= 3 ? 0.36f : 0.44f;
        using Font font = CreateSafeFont(options.FontFamily, size * baseRatio);
        Color textColor = ResolveTextColor(zone, isDarkTaskbar, accentColor, isMinimal: false);
        using var textBrush = new SolidBrush(textColor);
        using var format = CenteredFormat();

        float leftStart = dotX + dotSize + Math.Max(0.5f, size * 0.02f);
        var textRect = new RectangleF(leftStart - 1f, padY - 0.5f, size - leftStart - padX + 2f, h + 1f);
        g.DrawString(text, font, textBrush, textRect, format);

        return bmp;
    }

    private static Bitmap RenderArcStyle(
        float? tempC,
        ThermalZone zone,
        bool isDarkTaskbar,
        int size,
        TrayIconRenderOptions options)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        Color accentColor = ResolveAccentColor(zone, options);

        float stroke = Math.Max(1.6f, size * 0.12f);
        float margin = stroke * 0.65f;
        var arcRect = new RectangleF(margin, margin, size - margin * 2f, size - margin * 2f);

        if (options.ShowAccentBar)
        {
            Color trackColor = isDarkTaskbar
                ? Color.FromArgb(110, 148, 163, 184)
                : Color.FromArgb(130, 100, 116, 139);

            using var trackPen = new Pen(trackColor, stroke)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawArc(trackPen, arcRect, 145f, 250f);
        }

        float fraction = tempC.HasValue ? Math.Clamp((tempC.Value - 30f) / 70f, 0.08f, 1f) : 0f;
        if (fraction > 0f)
        {
            using var arcPen = new Pen(accentColor, stroke)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawArc(arcPen, arcRect, 145f, 250f * fraction);
        }

        string text = FormatTempDisplay(tempC, options.ShowDegree);
        float fontRatio = text.Length >= 3 ? 0.35f : 0.45f;
        using Font font = CreateSafeFont(options.FontFamily, size * fontRatio);
        Color textColor = ResolveTextColor(zone, isDarkTaskbar, accentColor, isMinimal: false);

        using var textBrush = new SolidBrush(textColor);
        using var format = CenteredFormat();
        g.DrawString(text, font, textBrush, new RectangleF(-1f, 0f, size + 2f, size), format);

        return bmp;
    }

    private static Bitmap RenderThermometerStyle(
        float? tempC,
        ThermalZone zone,
        bool isDarkTaskbar,
        int size,
        TrayIconRenderOptions options)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        ConfigureGraphics(g);

        Color accentColor = ResolveAccentColor(zone, options);

        // Draw crisp vector thermometer on the left 32% of canvas
        float stemW = Math.Max(2.4f, size * 0.14f);
        float bulbD = Math.Max(4.8f, size * 0.27f);
        float centerX = size * 0.22f;
        float topY = size * 0.11f;
        float bulbY = size - size * 0.11f - bulbD;
        float stemH = Math.Max(4f, bulbY - topY + bulbD * 0.35f);

        Color outlineCol = isDarkTaskbar
            ? Color.FromArgb(225, 226, 232, 240)
            : Color.FromArgb(225, 30, 41, 59);
        using var outlinePen = new Pen(outlineCol, Math.Max(1.0f, size * 0.055f));

        // Stem outline & inner track
        using GraphicsPath stemPath = CreateRoundedRectPath(centerX - stemW / 2f, topY, stemW, stemH, stemW / 2f);
        Color trackBg = isDarkTaskbar
            ? Color.FromArgb(140, 30, 41, 59)
            : Color.FromArgb(140, 226, 232, 240);
        using (var trackBrush = new SolidBrush(trackBg))
        {
            g.FillPath(trackBrush, stemPath);
        }

        // Mercury fill inside stem scaled by temperature (25°C -> 100°C)
        float fillFrac = tempC.HasValue ? Math.Clamp((tempC.Value - 25f) / 75f, 0.15f, 1f) : 0.15f;
        float fillH = Math.Max(2f, (stemH - bulbD * 0.25f) * fillFrac);
        float fillY = topY + (stemH - bulbD * 0.25f - fillH);
        using (var mercuryBrush = new SolidBrush(accentColor))
        {
            g.FillRectangle(mercuryBrush, centerX - stemW * 0.34f, fillY, stemW * 0.68f, fillH + bulbD * 0.25f);
            g.FillEllipse(mercuryBrush, centerX - bulbD / 2f, bulbY, bulbD, bulbD);
        }

        if (options.ShowAccentBar)
        {
            g.DrawPath(outlinePen, stemPath);
            g.DrawEllipse(outlinePen, centerX - bulbD / 2f, bulbY, bulbD, bulbD);
        }

        // Draw temperature digits cleanly in the right ~64%
        string text = FormatTempDisplay(tempC, options.ShowDegree);
        float ratio = text.Length >= 3 ? 0.32f : 0.42f;
        using Font font = CreateSafeFont(options.FontFamily, size * ratio);
        Color textColor = ResolveTextColor(zone, isDarkTaskbar, accentColor, isMinimal: false);
        using var textBrush = new SolidBrush(textColor);
        using var format = CenteredFormat();

        float textLeft = centerX + bulbD * 0.50f;
        var textRect = new RectangleF(textLeft, 0f, size - textLeft, size);
        g.DrawString(text, font, textBrush, textRect, format);

        return bmp;
    }

    private static Color ResolveTextColor(ThermalZone zone, bool isDarkTaskbar, Color accentColor, bool isMinimal)
    {
        if (isMinimal)
        {
            return zone == ThermalZone.Unknown
                ? (isDarkTaskbar ? Color.FromArgb(220, 203, 213, 225) : Color.FromArgb(220, 30, 41, 59))
                : accentColor;
        }

        return zone is ThermalZone.Hot or ThermalZone.Critical
            ? accentColor
            : (isDarkTaskbar ? Color.FromArgb(255, 248, 250, 252) : Color.FromArgb(255, 15, 23, 42));
    }

    private static float ComputeFontRatio(int textLength, float defaultRatio, string? fontFamily)
    {
        float baseRatio = textLength switch
        {
            <= 2 => defaultRatio,
            3 => defaultRatio * 0.78f,
            _ => defaultRatio * 0.64f
        };

        if (string.Equals(fontFamily, "Consolas", StringComparison.OrdinalIgnoreCase))
        {
            return baseRatio * 0.90f;
        }

        return baseRatio;
    }

    private static Font CreateSafeFont(string? fontFamily, float fontSizePx)
    {
        string requested = string.IsNullOrWhiteSpace(fontFamily) ? "Segoe UI" : fontFamily.Trim();
        try
        {
            return new Font(requested, Math.Max(6f, fontSizePx), GdiFontStyle.Bold, GraphicsUnit.Pixel);
        }
        catch
        {
            return new Font("Segoe UI", Math.Max(6f, fontSizePx), GdiFontStyle.Bold, GraphicsUnit.Pixel);
        }
    }

    private static StringFormat CenteredFormat() =>
        new(StringFormatFlags.NoClip | StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };

    private static Icon ConvertBitmapToIcon(Bitmap bmp)
    {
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

    private static string FormatTempDisplay(float? tempC, bool showDegree)
    {
        string digits = tempC.HasValue ? Math.Clamp((int)MathF.Round(tempC.Value), 0, 199).ToString() : "--";
        return showDegree ? digits + "°" : digits;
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
