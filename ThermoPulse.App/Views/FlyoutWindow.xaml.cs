using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ThermoPulse.App.Interop;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;
using Forms = System.Windows.Forms;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace ThermoPulse.App.Views;

public partial class FlyoutWindow : Window
{
    public sealed record CoreTileItem(
        string ShortName,
        string TempDisplay,
        double TempValue,
        WpfBrush AccentBrush,
        WpfBrush BorderBrush);

    private enum FlyoutTab
    {
        Overview,
        Cores,
        Settings
    }

    private FlyoutTab _activeTab = FlyoutTab.Overview;
    private bool _isPinned;
    private IReadOnlyList<ThermalSample> _latestHistory = Array.Empty<ThermalSample>();
    private float? _latestClockMhz;

    public event EventHandler? TogglePillRequested;
    public event EventHandler<string>? PillPlacementRequested;
    public event EventHandler? ToggleAutoStartRequested;
    public event EventHandler<int>? AdjustThresholdRequested;
    public event EventHandler<int>? PollIntervalRequested;
    public event EventHandler? TogglePowerPlanRequested;
    public event EventHandler? ResetStatsRequested;
    public event EventHandler? OpenLogsRequested;
    public event EventHandler? QuitRequested;

    public FlyoutWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.ApplyWindows11Acrylic(hwnd);
        };
        SelectTab(FlyoutTab.Overview);
    }

    public void UpdateView(
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        ThermoPulseConfig config,
        IReadOnlyList<PowerPlanInfo> powerPlans,
        bool autoStartEnabled = false)
    {
        _latestHistory = history;
        _latestClockMhz = snapshot.CoreClockMhz;

        CpuNameText.Text = snapshot.CpuName;

        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(snapshot.Zone, snapshot.IsThrottling);
        var accentColor = WpfColor.FromRgb(theme.R, theme.G, theme.B);
        var accentBg = WpfColor.FromArgb(42, theme.R, theme.G, theme.B);

        ZoneLabel.Text = theme.Label;
        ZoneLabel.Foreground = new SolidColorBrush(accentColor);
        ZoneBadge.Background = new SolidColorBrush(accentBg);

        if (!snapshot.SensorAvailable && !string.IsNullOrWhiteSpace(snapshot.StatusMessage))
        {
            DiagnosticBanner.Visibility = Visibility.Visible;
            DiagnosticText.Text = snapshot.StatusMessage;
        }
        else
        {
            DiagnosticBanner.Visibility = Visibility.Collapsed;
        }

        HeroArcGauge.UpdateValue(snapshot.PackageTempC, accentColor);
        HeroTempText.Text = snapshot.PackageTempC.HasValue
            ? $"{MathF.Round(snapshot.PackageTempC.Value):0}"
            : "--";
        HeroTempText.Foreground = snapshot.Zone is ThermalZone.Hot or ThermalZone.Critical
            ? new SolidColorBrush(accentColor)
            : new SolidColorBrush(WpfColor.FromRgb(248, 250, 252));

        TjMaxText.Text = snapshot.DistanceToTjMaxC.HasValue
            ? $"ΔTjMax {snapshot.DistanceToTjMaxC.Value:0}°"
            : "ΔTjMax --";

        MinTempText.Text = snapshot.MinSessionTempC.HasValue ? $"{snapshot.MinSessionTempC.Value:0}°" : "--°";
        MaxTempText.Text = snapshot.MaxSessionTempC.HasValue ? $"{snapshot.MaxSessionTempC.Value:0}°" : "--°";
        AvgTempText.Text = snapshot.AvgSessionTempC.HasValue ? $"{snapshot.AvgSessionTempC.Value:0.0}°" : "--°";
        SpikeCountText.Text = snapshot.SpikeCount.ToString();

        PowerValueText.Text = snapshot.PackagePowerWatts.HasValue && snapshot.SensorAvailable
            ? $"{snapshot.PackagePowerWatts.Value:0.0} W"
            : "-- W";
        LoadValueText.Text = snapshot.CpuLoadPercent.HasValue
            ? $"{snapshot.CpuLoadPercent.Value:0}%"
            : "--%";

        if (HoverCrosshair.Visibility != Visibility.Visible)
        {
            ChartHoverText.Text = snapshot.CoreClockMhz.HasValue
                ? $"{snapshot.CoreClockMhz.Value / 1000f:0.00} GHz"
                : "-- GHz";
        }

        TopProcessesList.ItemsSource = snapshot.TopProcesses.Take(4).ToList();

        UpdatePowerPlanBar(powerPlans);
        UpdateCoreMatrix(snapshot, config);
        UpdateSettingsTab(config, autoStartEnabled);

        int coreCount = snapshot.Cores.Count;
        TabCoresBtn.Content = coreCount > 0 ? $"Cœurs ({coreCount})" : "Cœurs";

        RenderSparkline(history, config, accentColor);
    }

    public void ShowNearTray()
    {
        UpdateLayout();

        var workArea = SystemParameters.WorkArea;
        double targetLeft = workArea.Right - ActualWidth - 12;
        double targetTop = workArea.Bottom - ActualHeight - 12;

        Left = Math.Max(workArea.Left + 8, targetLeft);
        Top = Math.Max(workArea.Top + 8, targetTop);

        Show();
        Activate();
    }

    private void UpdatePowerPlanBar(IReadOnlyList<PowerPlanInfo> plans)
    {
        PowerPlanInfo? active = plans.FirstOrDefault(p => p.IsActive);
        ActivePowerPlanText.Text = active?.Name ?? "Profil système";

        if (plans.Count < 2)
        {
            PowerPlanToggleButton.IsEnabled = false;
            PowerPlanToggleButton.Content = "Profil unique";
            return;
        }

        PowerPlanToggleButton.IsEnabled = true;
        bool isCurrentlyQuiet = active is not null &&
            (active.Name.Contains("Quiet", StringComparison.OrdinalIgnoreCase) ||
             active.Name.Contains("Éco", StringComparison.OrdinalIgnoreCase) ||
             active.Name.Contains("Power saver", StringComparison.OrdinalIgnoreCase));

        PowerPlanToggleButton.Content = isCurrentlyQuiet ? "Mode Normal" : "Passer en Quiet";
    }

    private void UpdateCoreMatrix(ThermalSnapshot snapshot, ThermoPulseConfig config)
    {
        CoreClockSummaryText.Text = snapshot.CoreClockMhz.HasValue
            ? $"{snapshot.CoreClockMhz.Value / 1000f:0.00} GHz"
            : "-- GHz";

        var pCores = snapshot.Cores.Where(c => c.IsPCore).ToList();
        var eCores = snapshot.Cores.Where(c => c.IsECore).ToList();

        if (pCores.Count == 0 && eCores.Count == 0)
        {
            PCoreHeaderText.Text = "CŒURS CPU";
            PCoreSummaryText.Text = snapshot.Cores.Count > 0 ? $"Max {snapshot.Cores.Max(c => c.TempC):0}°C" : "";
            PCoreMatrix.ItemsSource = BuildCoreTiles(snapshot.Cores, "C", config);
            ECoreSection.Visibility = Visibility.Collapsed;
            return;
        }

        PCoreHeaderText.Text = "P-CORES";
        PCoreSummaryText.Text = pCores.Count > 0
            ? $"Max {pCores.Max(c => c.TempC):0}° · Moy {pCores.Average(c => c.TempC):0}°"
            : "";
        PCoreMatrix.ItemsSource = BuildCoreTiles(pCores, "P", config);

        if (eCores.Count > 0)
        {
            ECoreSection.Visibility = Visibility.Visible;
            ECoreSummaryText.Text = $"Max {eCores.Max(c => c.TempC):0}° · Moy {eCores.Average(c => c.TempC):0}°";
            ECoreMatrix.ItemsSource = BuildCoreTiles(eCores, "E", config);
        }
        else
        {
            ECoreSection.Visibility = Visibility.Collapsed;
        }
    }

    private static List<CoreTileItem> BuildCoreTiles(
        IReadOnlyList<CoreTempReading> cores,
        string prefix,
        ThermoPulseConfig config)
    {
        if (cores.Count == 0)
        {
            return new List<CoreTileItem>();
        }

        float hottest = cores.Max(c => c.TempC);
        var list = new List<CoreTileItem>(cores.Count);

        for (int i = 0; i < cores.Count; i++)
        {
            CoreTempReading core = cores[i];
            ThermalZone zone = ThermalClassifier.Classify(core.TempC, config);
            ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(zone);
            var accent = new SolidColorBrush(WpfColor.FromRgb(theme.R, theme.G, theme.B));
            bool isHottest = MathF.Abs(core.TempC - hottest) < 0.1f && core.TempC >= config.WarmThresholdC;
            var border = isHottest
                ? new SolidColorBrush(WpfColor.FromArgb(140, theme.R, theme.G, theme.B))
                : new SolidColorBrush(WpfColor.FromArgb(26, 255, 255, 255));

            list.Add(new CoreTileItem(
                $"{prefix}{i + 1}",
                $"{core.TempC:0}°",
                Math.Clamp(core.TempC, 30, 100),
                accent,
                border));
        }

        return list;
    }

    private void UpdateSettingsTab(ThermoPulseConfig config, bool autoStartEnabled)
    {
        PillToggleButton.Content = config.ShowTaskbarPill ? "Activée" : "Masquée";
        SetActiveChip(PillToggleButton, config.ShowTaskbarPill);
        AutoStartButton.Content = autoStartEnabled ? "Activé" : "Désactivé";
        SetActiveChip(AutoStartButton, autoStartEnabled);
        AlertThresholdText.Text = $"{config.CriticalThresholdC:0}°C";

        bool isLeft = string.Equals(config.PillPlacement, "LeftTaskbar", StringComparison.OrdinalIgnoreCase);
        SetActiveChip(PlaceNearTrayBtn, !isLeft);
        SetActiveChip(PlaceLeftBtn, isLeft);

        SetActiveChip(Poll500Btn, config.PollIntervalMs <= 600);
        SetActiveChip(Poll1000Btn, config.PollIntervalMs is > 600 and <= 1500);
        SetActiveChip(Poll2000Btn, config.PollIntervalMs > 1500);
    }

    private static void SetActiveChip(System.Windows.Controls.Button btn, bool active)
    {
        btn.Background = active
            ? new SolidColorBrush(WpfColor.FromArgb(64, 56, 189, 248))
            : new SolidColorBrush(WpfColor.FromArgb(20, 255, 255, 255));
        btn.Foreground = active
            ? new SolidColorBrush(WpfColor.FromRgb(56, 189, 248))
            : new SolidColorBrush(WpfColor.FromRgb(203, 213, 225));
    }

    private void SelectTab(FlyoutTab tab)
    {
        _activeTab = tab;
        OverviewPanel.Visibility = tab == FlyoutTab.Overview ? Visibility.Visible : Visibility.Collapsed;
        CoresPanel.Visibility = tab == FlyoutTab.Cores ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = tab == FlyoutTab.Settings ? Visibility.Visible : Visibility.Collapsed;

        StyleTabButton(TabOverviewBtn, tab == FlyoutTab.Overview);
        StyleTabButton(TabCoresBtn, tab == FlyoutTab.Cores);
        StyleTabButton(TabSettingsBtn, tab == FlyoutTab.Settings);
    }

    private static void StyleTabButton(System.Windows.Controls.Button btn, bool active)
    {
        btn.Background = active
            ? new SolidColorBrush(WpfColor.FromRgb(30, 41, 59))
            : System.Windows.Media.Brushes.Transparent;
        btn.Foreground = active
            ? new SolidColorBrush(WpfColor.FromRgb(248, 250, 252))
            : new SolidColorBrush(WpfColor.FromRgb(148, 163, 184));
    }

    private void RenderSparkline(IReadOnlyList<ThermalSample> history, ThermoPulseConfig config, WpfColor accent)
    {
        double w = SparklineCanvas.Width;
        double h = SparklineCanvas.Height;
        const float minScale = 30f;
        const float maxScale = 105f;

        double hotY = h - ((Math.Clamp(config.HotThresholdC, minScale, maxScale) - minScale) / (maxScale - minScale)) * h;
        HotThresholdLine.Y1 = hotY;
        HotThresholdLine.Y2 = hotY;
        HotThresholdLabel.Text = $"{config.HotThresholdC:0}°";
        Canvas.SetTop(HotThresholdLabel, Math.Max(0, hotY - 12));

        double critY = h - ((Math.Clamp(config.CriticalThresholdC, minScale, maxScale) - minScale) / (maxScale - minScale)) * h;
        CriticalThresholdLine.Y1 = critY;
        CriticalThresholdLine.Y2 = critY;

        if (history.Count < 2)
        {
            SparklineLine.Points.Clear();
            SparklineFill.Points.Clear();
            return;
        }

        var linePts = new PointCollection(history.Count);
        var fillPts = new PointCollection(history.Count + 2);

        double stepX = w / Math.Max(1, history.Count - 1);
        for (int i = 0; i < history.Count; i++)
        {
            double x = i * stepX;
            float clamped = Math.Clamp(history[i].TempC, minScale, maxScale);
            double y = h - ((clamped - minScale) / (maxScale - minScale)) * h;
            var pt = new WpfPoint(x, y);
            linePts.Add(pt);
            fillPts.Add(pt);
        }

        fillPts.Add(new WpfPoint((history.Count - 1) * stepX, h));
        fillPts.Add(new WpfPoint(0, h));

        SparklineLine.Points = linePts;
        SparklineLine.Stroke = new SolidColorBrush(accent);
        SparklineFill.Points = fillPts;

        if (SparklineFill.Fill is LinearGradientBrush grad && grad.GradientStops.Count >= 2)
        {
            grad.GradientStops[0].Color = WpfColor.FromArgb(95, accent.R, accent.G, accent.B);
            grad.GradientStops[1].Color = WpfColor.FromArgb(6, accent.R, accent.G, accent.B);
        }
    }

    private void OnChartMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (_latestHistory.Count < 2)
        {
            return;
        }

        WpfPoint pos = e.GetPosition(SparklineCanvas);
        double w = SparklineCanvas.Width;
        double h = SparklineCanvas.Height;
        double ratio = Math.Clamp(pos.X / w, 0.0, 1.0);
        int idx = (int)Math.Round(ratio * (_latestHistory.Count - 1));
        ThermalSample sample = _latestHistory[idx];

        double x = idx * (w / Math.Max(1, _latestHistory.Count - 1));
        double y = h - ((Math.Clamp(sample.TempC, 30f, 105f) - 30f) / 75f) * h;

        HoverCrosshair.X1 = x;
        HoverCrosshair.X2 = x;
        HoverCrosshair.Visibility = Visibility.Visible;

        Canvas.SetLeft(HoverDot, x - HoverDot.Width / 2.0);
        Canvas.SetTop(HoverDot, y - HoverDot.Height / 2.0);
        HoverDot.Visibility = Visibility.Visible;

        ChartHoverText.Text = $"{sample.TimestampUtc.ToLocalTime():HH:mm:ss} · {sample.TempC:0.0}°C";
    }

    private void OnChartMouseLeave(object sender, WpfMouseEventArgs e)
    {
        HoverCrosshair.Visibility = Visibility.Collapsed;
        HoverDot.Visibility = Visibility.Collapsed;
        ChartHoverText.Text = _latestClockMhz.HasValue ? $"{_latestClockMhz.Value / 1000f:0.00} GHz" : "-- GHz";
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_isPinned)
        {
            Hide();
        }
    }

    private void OnTabOverviewClicked(object sender, RoutedEventArgs e) => SelectTab(FlyoutTab.Overview);
    private void OnTabCoresClicked(object sender, RoutedEventArgs e) => SelectTab(FlyoutTab.Cores);
    private void OnTabSettingsClicked(object sender, RoutedEventArgs e) => SelectTab(FlyoutTab.Settings);

    public void ExportShowcasePngs(
        string outputDir,
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        ThermoPulseConfig config,
        IReadOnlyList<PowerPlanInfo> powerPlans,
        bool autoStartEnabled)
    {
        Directory.CreateDirectory(outputDir);
        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(snapshot.Zone, snapshot.IsThrottling);
        var accentColor = WpfColor.FromRgb(theme.R, theme.G, theme.B);

        SelectTab(FlyoutTab.Overview);
        UpdateView(snapshot, history, config, powerPlans, autoStartEnabled);
        HeroArcGauge.SetImmediateValue(snapshot.PackageTempC, accentColor);
        RenderElementToPng(RootCard, Path.Combine(outputDir, "flyout-overview.png"));

        SelectTab(FlyoutTab.Cores);
        UpdateView(snapshot, history, config, powerPlans, autoStartEnabled);
        RenderElementToPng(RootCard, Path.Combine(outputDir, "flyout-cores.png"));
    }

    private static void RenderElementToPng(FrameworkElement element, string filePath)
    {
        element.Measure(new WpfSize(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(new WpfPoint(0, 0), element.DesiredSize));
        element.UpdateLayout();

        const double dpi = 192.0;
        const double scale = dpi / 96.0;
        int pixelW = Math.Max(1, (int)Math.Ceiling(element.ActualWidth * scale));
        int pixelH = Math.Max(1, (int)Math.Ceiling(element.ActualHeight * scale));

        var rtb = new RenderTargetBitmap(pixelW, pixelH, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using FileStream fs = File.Create(filePath);
        encoder.Save(fs);
    }

    private void OnProcessRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not ProcessCpuUsage proc)
        {
            return;
        }

        var menu = new Forms.ContextMenuStrip();
        string? exePath = ProcessCpuSampler.TryGetExecutablePath(proc.Pid);

        if (!string.IsNullOrEmpty(exePath))
        {
            var openLoc = new Forms.ToolStripMenuItem("Ouvrir l'emplacement du fichier");
            openLoc.Click += (_, _) =>
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{exePath}\"",
                    UseShellExecute = true
                });
            };
            menu.Items.Add(openLoc);
        }

        var copyName = new Forms.ToolStripMenuItem($"Copier \"{proc.Name}\"");
        copyName.Click += (_, _) => System.Windows.Clipboard.SetText(proc.Name);
        menu.Items.Add(copyName);

        menu.Show(Forms.Cursor.Position);
    }

    private void OnPinClicked(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        PinButton.Content = _isPinned ? "Épinglé" : "Épingler";
        SetActiveChip(PinButton, _isPinned);
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) => Hide();
    private void OnTogglePillClicked(object sender, RoutedEventArgs e) => TogglePillRequested?.Invoke(this, EventArgs.Empty);
    private void OnPlaceNearTrayClicked(object sender, RoutedEventArgs e) => PillPlacementRequested?.Invoke(this, "NearTray");
    private void OnPlaceLeftClicked(object sender, RoutedEventArgs e) => PillPlacementRequested?.Invoke(this, "LeftTaskbar");
    private void OnToggleAutoStartClicked(object sender, RoutedEventArgs e) => ToggleAutoStartRequested?.Invoke(this, EventArgs.Empty);
    private void OnDecreaseAlertClicked(object sender, RoutedEventArgs e) => AdjustThresholdRequested?.Invoke(this, -2);
    private void OnIncreaseAlertClicked(object sender, RoutedEventArgs e) => AdjustThresholdRequested?.Invoke(this, 2);
    private void OnPoll500Clicked(object sender, RoutedEventArgs e) => PollIntervalRequested?.Invoke(this, 500);
    private void OnPoll1000Clicked(object sender, RoutedEventArgs e) => PollIntervalRequested?.Invoke(this, 1000);
    private void OnPoll2000Clicked(object sender, RoutedEventArgs e) => PollIntervalRequested?.Invoke(this, 2000);
    private void OnTogglePowerPlanClicked(object sender, RoutedEventArgs e) => TogglePowerPlanRequested?.Invoke(this, EventArgs.Empty);
    private void OnResetStatsClicked(object sender, RoutedEventArgs e) => ResetStatsRequested?.Invoke(this, EventArgs.Empty);
    private void OnOpenLogsClicked(object sender, RoutedEventArgs e) => OpenLogsRequested?.Invoke(this, EventArgs.Empty);
    private void OnQuitClicked(object sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, EventArgs.Empty);
}
