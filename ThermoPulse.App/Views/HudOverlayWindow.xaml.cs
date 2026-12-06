using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ThermoPulse.App.Interop;
using ThermoPulse.App.Services;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace ThermoPulse.App.Views;

public partial class HudOverlayWindow : Window
{
    private readonly IntPtr _hwnd;
    private bool _locked = true;

    public event EventHandler<(double Left, double Top)>? PositionSaved;

    public HudOverlayWindow()
    {
        InitializeComponent();
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        NativeMethods.ConfigureTaskbarOverlay(_hwnd);
        NativeMethods.SetClickThrough(_hwnd, clickThrough: true);
    }

    public void ApplyConfig(ThermoPulseConfig config)
    {
        _locked = config.HudLocked;
        NativeMethods.SetClickThrough(_hwnd, _locked);
        DragGrip.Visibility = _locked ? Visibility.Collapsed : Visibility.Visible;
        Cursor = _locked ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.SizeAll;

        ThemePalette palette = ThemeService.GetPalette(config.ThemeMode);
        HudCard.Background = ThemeService.Brush(palette.ShellBg);
        HudCard.BorderBrush = ThemeService.Brush(palette.TopBorder);

        double maxLeft = Math.Max(0, SystemParameters.VirtualScreenWidth - 260);
        double maxTop = Math.Max(0, SystemParameters.VirtualScreenHeight - 60);
        Left = Math.Clamp(config.HudLeft, 0, maxLeft);
        Top = Math.Clamp(config.HudTop, 0, maxTop);

        if (config.ShowHudOverlay && !IsVisible)
        {
            Show();
            NativeMethods.AssertTopMost(_hwnd);
        }
        else if (!config.ShowHudOverlay && IsVisible)
        {
            Hide();
        }
    }

    public void UpdateTelemetry(ThermalSnapshot snapshot, string themeMode = "Dark")
    {
        ThemePalette palette = ThemeService.GetPalette(themeMode);
        HudCard.Background = ThemeService.Brush(palette.ShellBg);
        HudCard.BorderBrush = ThemeService.Brush(palette.TopBorder);

        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(snapshot.Zone, snapshot.IsThrottling);
        var accent = WpfColor.FromRgb(theme.R, theme.G, theme.B);

        StatusDot.Fill = ThemeService.Brush(accent);
        CpuTempText.Text = snapshot.PackageTempC.HasValue
            ? $"{MathF.Round(snapshot.PackageTempC.Value):0}°"
            : "--°";
        CpuTempText.Foreground = snapshot.Zone is ThermalZone.Hot or ThermalZone.Critical
            ? ThemeService.Brush(accent)
            : ThemeService.Brush(palette.TextPrimary);

        string powerPart = snapshot.PackagePowerWatts.HasValue && snapshot.SensorAvailable
            ? $"{snapshot.PackagePowerWatts.Value:0}W"
            : "";
        string loadPart = snapshot.CpuLoadPercent.HasValue
            ? $"{snapshot.CpuLoadPercent.Value:0}%"
            : "";

        if (!string.IsNullOrEmpty(powerPart) && !string.IsNullOrEmpty(loadPart))
        {
            PowerLoadText.Text = $"{powerPart} · {loadPart}";
        }
        else if (!string.IsNullOrEmpty(powerPart))
        {
            PowerLoadText.Text = powerPart;
        }
        else if (!string.IsNullOrEmpty(loadPart))
        {
            PowerLoadText.Text = loadPart;
        }
        else
        {
            PowerLoadText.Text = "--";
        }

        if (snapshot.GpuTempC.HasValue)
        {
            GpuSegment.Visibility = Visibility.Visible;
            GpuTempText.Text = $"{MathF.Round(snapshot.GpuTempC.Value):0}°";
        }
        else
        {
            GpuSegment.Visibility = Visibility.Collapsed;
        }

        if (snapshot.StorageTempC.HasValue)
        {
            SsdSegment.Visibility = Visibility.Visible;
            SsdTempText.Text = $"{MathF.Round(snapshot.StorageTempC.Value):0}°";
        }
        else
        {
            SsdSegment.Visibility = Visibility.Collapsed;
        }

        if (IsVisible)
        {
            NativeMethods.AssertTopMost(_hwnd);
        }
    }

    public void ExportShowcasePng(string filePath, ThermalSnapshot snapshot)
    {
        UpdateTelemetry(snapshot);
        DragGrip.Visibility = Visibility.Collapsed;

        HudCard.Measure(new WpfSize(double.PositiveInfinity, double.PositiveInfinity));
        HudCard.Arrange(new Rect(new WpfPoint(0, 0), HudCard.DesiredSize));
        HudCard.UpdateLayout();

        const double dpi = 240.0;
        const double scale = dpi / 96.0;
        int w = Math.Max(1, (int)Math.Ceiling(HudCard.ActualWidth * scale));
        int h = Math.Max(1, (int)Math.Ceiling(HudCard.ActualHeight * scale));

        var rtb = new RenderTargetBitmap(w, h, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(HudCard);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using FileStream fs = File.Create(filePath);
        encoder.Save(fs);
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_locked || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        DragMove();
        PositionSaved?.Invoke(this, (Left, Top));
    }
}
