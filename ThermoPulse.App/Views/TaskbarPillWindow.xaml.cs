using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ThermoPulse.App.Interop;
using ThermoPulse.App.Rendering;
using ThermoPulse.App.Services;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;
using Forms = System.Windows.Forms;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace ThermoPulse.App.Views;

public partial class TaskbarPillWindow : Window
{
    private const int CompactPillWidth = 76;
    private const int StandardPillWidth = 148;
    private const int DetailedPillWidth = 190;
    private const int PillDipHeight = 30;

    private IntPtr _hwnd;
    private IntPtr _foregroundHook = IntPtr.Zero;
    private NativeMethods.WinEventDelegate? _winEventDelegate;
    private uint _taskbarCreatedMsg;
    private Forms.ContextMenuStrip? _contextMenu;
    private Forms.ToolStripMenuItem? _openItem;
    private Forms.ToolStripMenuItem? _nearTrayItem;
    private Forms.ToolStripMenuItem? _leftItem;
    private Forms.ToolStripMenuItem? _hideItem;

    private bool _userEnabled;
    private string _currentPlacement = "NearTray";
    private string _currentDensity = "Standard";
    private string _currentLang = "fr";
    private int _currentDipWidth = StandardPillWidth;
    private bool _isPulsing;

    public event EventHandler? PillClicked;
    public event EventHandler<string>? PlacementChangeRequested;
    public event EventHandler? HidePillRequested;

    public TaskbarPillWindow()
    {
        InitializeComponent();

        // Ensure HWND exists before first Show() so Win32 styles apply before any frame renders.
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        NativeMethods.ConfigureTaskbarOverlay(_hwnd);

        _taskbarCreatedMsg = NativeMethods.RegisterWindowMessage("TaskbarCreated");
        if (HwndSource.FromHwnd(_hwnd) is { } source)
        {
            source.AddHook(WndProc);
        }

        _winEventDelegate = OnWinEvent;
        _foregroundHook = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _winEventDelegate,
            0,
            0,
            NativeMethods.WINEVENT_OUTOFCONTEXT);

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Closed += OnWindowClosed;
    }

    public void SetEnabled(
        bool enabled,
        string placement,
        ThermalSnapshot? latestSnapshot,
        IReadOnlyList<ThermalSample> history,
        string lang = "fr",
        string themeMode = "Dark",
        string density = "Standard",
        TrayIconRenderOptions? iconOptions = null)
    {
        _userEnabled = enabled;
        _currentPlacement = placement;
        _currentLang = lang;
        ApplyDensityLayout(density);

        if (!enabled)
        {
            FadeOutAndHide();
            return;
        }

        if (latestSnapshot is not null)
        {
            ApplyTelemetryVisuals(latestSnapshot, history, themeMode, iconOptions);
        }

        if (NativeMethods.IsFullscreenAppActive())
        {
            if (IsVisible)
            {
                Hide();
            }
            return;
        }

        ShowAtExactTaskbarPosition();
    }

    public void UpdateTelemetry(
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        string placement,
        string lang = "fr",
        string themeMode = "Dark",
        string density = "Standard",
        TrayIconRenderOptions? iconOptions = null)
    {
        _currentPlacement = placement;
        _currentLang = lang;
        ApplyDensityLayout(density);

        if (!_userEnabled)
        {
            if (IsVisible)
            {
                Hide();
            }
            return;
        }

        if (NativeMethods.IsFullscreenAppActive())
        {
            if (IsVisible)
            {
                Hide();
            }
            return;
        }

        ApplyTelemetryVisuals(snapshot, history, themeMode, iconOptions);

        if (!IsVisible)
        {
            ShowAtExactTaskbarPosition();
        }
        else
        {
            PositionAtomically();
        }
    }

    private void ShowAtExactTaskbarPosition()
    {
        // Clear any pending fade-out animation and position BEFORE showing.
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;

        PositionAtomically();
        Show();
        PositionAtomically();

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        BeginAnimation(OpacityProperty, fadeIn);
    }

    private void FadeOutAndHide()
    {
        if (!IsVisible)
        {
            return;
        }

        var fadeOut = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(120))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (!_userEnabled)
            {
                Hide();
            }
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }

    private void ApplyDensityLayout(string? density)
    {
        string resolved = string.Equals(density, "Compact", StringComparison.OrdinalIgnoreCase)
            ? "Compact"
            : string.Equals(density, "Detailed", StringComparison.OrdinalIgnoreCase)
                ? "Detailed"
                : "Standard";

        _currentDensity = resolved;
        _currentDipWidth = resolved switch
        {
            "Compact" => CompactPillWidth,
            "Detailed" => DetailedPillWidth,
            _ => StandardPillWidth
        };

        Width = _currentDipWidth;
        PillBorder.Width = _currentDipWidth;

        if (resolved == "Compact")
        {
            SparkCol.Width = new GridLength(0);
            PowerCol.Width = new GridLength(0);
            MiniSparkCanvas.Visibility = Visibility.Collapsed;
            PowerText.Visibility = Visibility.Collapsed;
            LoadText.Visibility = Visibility.Collapsed;
        }
        else if (resolved == "Detailed")
        {
            SparkCol.Width = new GridLength(32);
            PowerCol.Width = new GridLength(1, GridUnitType.Star);
            MiniSparkCanvas.Visibility = Visibility.Visible;
            PowerText.Visibility = Visibility.Visible;
            LoadText.Visibility = Visibility.Visible;
        }
        else
        {
            SparkCol.Width = new GridLength(32);
            PowerCol.Width = new GridLength(1, GridUnitType.Star);
            MiniSparkCanvas.Visibility = Visibility.Visible;
            PowerText.Visibility = Visibility.Visible;
            LoadText.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyTelemetryVisuals(
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        string themeMode = "Dark",
        TrayIconRenderOptions? iconOptions = null)
    {
        ThemePalette palette = ThemeService.GetPalette(themeMode);
        PillBorder.Background = ThemeService.Brush(palette.ShellBg);
        PowerText.Foreground = ThemeService.Brush(palette.TextMuted);
        LoadText.Foreground = ThemeService.Brush(palette.TextMuted);

        System.Drawing.Color gdiAccent = iconOptions is not null
            ? TrayIconRenderer.ResolveAccentColor(snapshot.Zone, iconOptions)
            : System.Drawing.Color.Empty;

        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(snapshot.Zone, snapshot.IsThrottling);
        WpfColor accent = iconOptions is not null && string.Equals(iconOptions.ColorMode, "Custom", StringComparison.OrdinalIgnoreCase)
            ? WpfColor.FromRgb(gdiAccent.R, gdiAccent.G, gdiAccent.B)
            : WpfColor.FromRgb(theme.R, theme.G, theme.B);

        StatusDot.Fill = new SolidColorBrush(accent);
        PulseHalo.Fill = new SolidColorBrush(WpfColor.FromArgb(110, accent.R, accent.G, accent.B));
        UpdatePulseAnimation(snapshot.Zone == ThermalZone.Critical);

        if (snapshot.Zone is ThermalZone.Hot or ThermalZone.Critical)
        {
            BorderTopStop.Color = WpfColor.FromArgb(120, accent.R, accent.G, accent.B);
            BorderBottomStop.Color = WpfColor.FromArgb(40, accent.R, accent.G, accent.B);
        }
        else
        {
            BorderTopStop.Color = palette.TopBorder;
            BorderBottomStop.Color = palette.BottomBorder;
        }

        TempText.Text = snapshot.PackageTempC.HasValue
            ? $"{MathF.Round(snapshot.PackageTempC.Value):0}°"
            : "--°";

        TempText.Foreground = snapshot.Zone is ThermalZone.Hot or ThermalZone.Critical
            ? new SolidColorBrush(accent)
            : ThemeService.Brush(palette.TextPrimary);

        if (snapshot.PackagePowerWatts.HasValue && snapshot.SensorAvailable)
        {
            PowerText.Text = $"{snapshot.PackagePowerWatts.Value:0}W";
        }
        else if (snapshot.CpuLoadPercent.HasValue)
        {
            PowerText.Text = $"{snapshot.CpuLoadPercent.Value:0}%";
        }
        else
        {
            PowerText.Text = "--";
        }

        LoadText.Text = _currentDensity == "Detailed" && snapshot.CpuLoadPercent.HasValue
            ? $"· {snapshot.CpuLoadPercent.Value:0}%"
            : string.Empty;

        RenderMiniSparkline(history, accent);
    }

    public void ExportShowcasePng(string filePath, ThermalSnapshot snapshot, IReadOnlyList<ThermalSample> history)
    {
        ApplyTelemetryVisuals(snapshot, history);
        UpdatePulseAnimation(false);

        PillBorder.Measure(new WpfSize(double.PositiveInfinity, double.PositiveInfinity));
        PillBorder.Arrange(new Rect(new WpfPoint(0, 0), PillBorder.DesiredSize));
        PillBorder.UpdateLayout();

        const double dpi = 288.0; // 3x crisp preview for README
        const double scale = dpi / 96.0;
        int w = Math.Max(1, (int)Math.Ceiling(PillBorder.ActualWidth * scale));
        int h = Math.Max(1, (int)Math.Ceiling(PillBorder.ActualHeight * scale));

        var rtb = new RenderTargetBitmap(w, h, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(PillBorder);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using FileStream fs = File.Create(filePath);
        encoder.Save(fs);
    }

    private void RenderMiniSparkline(IReadOnlyList<ThermalSample> history, WpfColor accent)
    {
        const int maxPoints = 24;
        if (history.Count < 2)
        {
            MiniSparkLine.Points.Clear();
            return;
        }

        int start = Math.Max(0, history.Count - maxPoints);
        int count = history.Count - start;
        double w = MiniSparkCanvas.Width;
        double h = MiniSparkCanvas.Height;

        const float minScale = 35f;
        const float maxScale = 100f;

        var pts = new PointCollection(count);
        double stepX = w / Math.Max(1, count - 1);

        for (int i = 0; i < count; i++)
        {
            float clamped = Math.Clamp(history[start + i].TempC, minScale, maxScale);
            double x = i * stepX;
            double y = h - 1.5 - ((clamped - minScale) / (maxScale - minScale)) * (h - 3.0);
            pts.Add(new WpfPoint(x, y));
        }

        MiniSparkLine.Points = pts;
        MiniSparkLine.Stroke = new SolidColorBrush(accent);
    }

    private void UpdatePulseAnimation(bool active)
    {
        if (active == _isPulsing)
        {
            return;
        }

        _isPulsing = active;
        if (active)
        {
            var anim = new DoubleAnimation(0.15, 0.85, TimeSpan.FromMilliseconds(750))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            PulseHalo.BeginAnimation(OpacityProperty, anim);
        }
        else
        {
            PulseHalo.BeginAnimation(OpacityProperty, null);
            PulseHalo.Opacity = 0;
        }
    }

    private void PositionAtomically()
    {
        var (tbRectOpt, tnRectOpt, _) = NativeMethods.GetTaskbarBounds();
        if (tbRectOpt is not { } tbRect)
        {
            return;
        }

        PresentationSource? source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        int widthPx = (int)Math.Round(_currentDipWidth * dpiX);
        int heightPx = (int)Math.Round(PillDipHeight * dpiY);

        var (xPx, yPx) = PillLayoutCalculator.ComputePosition(
            tbRect,
            tnRectOpt,
            widthPx,
            heightPx,
            _currentPlacement,
            dpiX);

        Left = xPx / dpiX;
        Top = yPx / dpiY;

        NativeMethods.MoveTopMostNoActivate(_hwnd, xPx, yPx, widthPx, heightPx);
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (!_userEnabled || !IsVisible)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            if (_userEnabled && IsVisible)
            {
                NativeMethods.AssertTopMost(_hwnd);
            }
        });
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_taskbarCreatedMsg != 0 && msg == (int)_taskbarCreatedMsg)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_userEnabled)
                {
                    PositionAtomically();
                }
            });
        }

        return IntPtr.Zero;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_userEnabled && IsVisible)
            {
                PositionAtomically();
            }
        });
    }

    private void OnPillLeftClick(object sender, MouseButtonEventArgs e)
    {
        PillClicked?.Invoke(this, EventArgs.Empty);
    }

    private void OnPillRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_contextMenu is null)
        {
            _contextMenu = new Forms.ContextMenuStrip();

            _openItem = new Forms.ToolStripMenuItem();
            _openItem.Click += (_, _) => PillClicked?.Invoke(this, EventArgs.Empty);
            _contextMenu.Items.Add(_openItem);

            _nearTrayItem = new Forms.ToolStripMenuItem();
            _nearTrayItem.Click += (_, _) => PlacementChangeRequested?.Invoke(this, "NearTray");
            _contextMenu.Items.Add(_nearTrayItem);

            _leftItem = new Forms.ToolStripMenuItem();
            _leftItem.Click += (_, _) => PlacementChangeRequested?.Invoke(this, "LeftTaskbar");
            _contextMenu.Items.Add(_leftItem);

            _contextMenu.Items.Add(new Forms.ToolStripSeparator());

            _hideItem = new Forms.ToolStripMenuItem();
            _hideItem.Click += (_, _) => HidePillRequested?.Invoke(this, EventArgs.Empty);
            _contextMenu.Items.Add(_hideItem);
        }

        if (_openItem is not null) _openItem.Text = LocalizationService.Get("Tray.OpenDashboard", _currentLang);
        if (_nearTrayItem is not null) _nearTrayItem.Text = LocalizationService.Get("Pill.PosNearTray", _currentLang);
        if (_leftItem is not null) _leftItem.Text = LocalizationService.Get("Pill.PosLeft", _currentLang);
        if (_hideItem is not null) _hideItem.Text = LocalizationService.Get("Pill.Hide", _currentLang);

        bool isLeft = string.Equals(_currentPlacement, "LeftTaskbar", StringComparison.OrdinalIgnoreCase);
        if (_nearTrayItem is not null) _nearTrayItem.Checked = !isLeft;
        if (_leftItem is not null) _leftItem.Checked = isLeft;

        _contextMenu.Show(Forms.Cursor.Position);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        if (_foregroundHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }
        _contextMenu?.Dispose();
        _contextMenu = null;
    }
}
