using System.Windows.Media;
using ThermoPulse.App.Interop;
using WpfApplication = System.Windows.Application;
using WpfColor = System.Windows.Media.Color;

namespace ThermoPulse.App.Services;

public sealed record ThemePalette(
    bool IsDark,
    WpfColor ShellBg,
    WpfColor CardBg,
    WpfColor SubtleBorder,
    WpfColor TopBorder,
    WpfColor BottomBorder,
    WpfColor Divider,
    WpfColor TextPrimary,
    WpfColor TextSecondary,
    WpfColor TextMuted,
    WpfColor TabActiveBg,
    WpfColor TrackBg);

/// <summary>
/// Provides Dark Obsidian and Frosted Light color palettes matched to Windows 11.
/// </summary>
public static class ThemeService
{
    private static readonly ThemePalette DarkPalette = new(
        IsDark: true,
        ShellBg: WpfColor.FromArgb(235, 11, 15, 23),
        CardBg: WpfColor.FromRgb(17, 24, 39),
        SubtleBorder: WpfColor.FromArgb(26, 255, 255, 255),
        TopBorder: WpfColor.FromArgb(58, 255, 255, 255),
        BottomBorder: WpfColor.FromArgb(20, 255, 255, 255),
        Divider: WpfColor.FromArgb(22, 255, 255, 255),
        TextPrimary: WpfColor.FromRgb(248, 250, 252),
        TextSecondary: WpfColor.FromRgb(203, 213, 225),
        TextMuted: WpfColor.FromRgb(124, 139, 161),
        TabActiveBg: WpfColor.FromRgb(30, 41, 59),
        TrackBg: WpfColor.FromRgb(30, 41, 59));

    private static readonly ThemePalette LightPalette = new(
        IsDark: false,
        ShellBg: WpfColor.FromArgb(245, 248, 250, 252),
        CardBg: WpfColor.FromRgb(238, 242, 247),
        SubtleBorder: WpfColor.FromArgb(32, 15, 23, 42),
        TopBorder: WpfColor.FromArgb(44, 15, 23, 42),
        BottomBorder: WpfColor.FromArgb(20, 15, 23, 42),
        Divider: WpfColor.FromArgb(26, 15, 23, 42),
        TextPrimary: WpfColor.FromRgb(15, 23, 42),
        TextSecondary: WpfColor.FromRgb(51, 65, 85),
        TextMuted: WpfColor.FromRgb(71, 85, 105),
        TabActiveBg: WpfColor.FromRgb(255, 255, 255),
        TrackBg: WpfColor.FromRgb(203, 213, 225));

    public static bool ResolveIsDark(string? themeMode)
    {
        if (string.Equals(themeMode, "Light", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.Equals(themeMode, "Dark", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return NativeMethods.IsSystemTaskbarDark();
    }

    public static ThemePalette GetPalette(string? themeMode) =>
        ResolveIsDark(themeMode) ? DarkPalette : LightPalette;

    public static SolidColorBrush Brush(WpfColor color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    public static void ApplyToApplicationResources(ThemePalette palette)
    {
        var res = WpfApplication.Current?.Resources;
        if (res is null)
        {
            return;
        }

        res["ThemeTextPrimaryBrush"] = Brush(palette.TextPrimary);
        res["ThemeTextSecondaryBrush"] = Brush(palette.TextSecondary);
        res["ThemeTextMutedBrush"] = Brush(palette.TextMuted);
        res["ThemeCardBrush"] = Brush(palette.CardBg);
        res["ThemeTrackBrush"] = Brush(palette.TrackBg);
        res["ThemeSubtleBorderBrush"] = Brush(palette.SubtleBorder);
        res["ThemeTooltipBgBrush"] = Brush(palette.CardBg);
        res["ThemeGhostBgBrush"] = Brush(palette.IsDark
            ? WpfColor.FromArgb(20, 255, 255, 255)
            : WpfColor.FromArgb(16, 15, 23, 42));
        res["ThemeGhostHoverBrush"] = Brush(palette.IsDark
            ? WpfColor.FromArgb(36, 255, 255, 255)
            : WpfColor.FromArgb(28, 15, 23, 42));
        res["ThemeGhostBorderBrush"] = Brush(palette.IsDark
            ? WpfColor.FromArgb(32, 255, 255, 255)
            : WpfColor.FromArgb(34, 15, 23, 42));
    }
}
