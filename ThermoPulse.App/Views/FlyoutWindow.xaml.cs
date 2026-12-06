using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ThermoPulse.App.Interop;
using ThermoPulse.App.Rendering;
using ThermoPulse.App.Services;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;
using Forms = System.Windows.Forms;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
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
        WpfBrush BorderBrush,
        WpfBrush CardBrush);

    private enum FlyoutTab
    {
        Overview,
        Cores,
        Icons,
        Settings
    }

    private FlyoutTab _activeTab = FlyoutTab.Overview;
    private bool _isPinned;
    private bool _suppressHexChange;
    private string _currentLang = "fr";
    private IReadOnlyList<ThermalSample> _latestHistory = Array.Empty<ThermalSample>();
    private float? _latestClockMhz;
    private string? _updateCheckUrl;

    public event EventHandler? TogglePillRequested;
    public event EventHandler<string>? PillPlacementRequested;
    public event EventHandler<string>? PillDensityRequested;
    public event EventHandler? ToggleHudRequested;
    public event EventHandler? ToggleHudLockRequested;
    public event EventHandler? ToggleAutoStartRequested;
    public event EventHandler<string>? ThemeChangeRequested;
    public event EventHandler? CycleLanguageRequested;
    public event EventHandler<string>? TrayStyleChangeRequested;
    public event EventHandler<string>? TrayColorModeRequested;
    public event EventHandler<string>? TrayCustomHexRequested;
    public event EventHandler<string>? TrayFontRequested;
    public event EventHandler? ToggleTrayDegreeRequested;
    public event EventHandler? ToggleTrayAccentBarRequested;
    public event EventHandler<string?>? CustomAppIconRequested;
    public event EventHandler? ResetIconStudioRequested;
    public event EventHandler<int>? AdjustThresholdRequested;
    public event EventHandler<int>? PollIntervalRequested;
    public event EventHandler? TogglePowerPlanRequested;
    public event EventHandler<int>? SetCpuCapRequested;
    public event EventHandler? ToggleAutoGuardRequested;
    public event EventHandler<string>? ApplyIconPresetRequested;
    public event EventHandler? ToggleMetricsServerRequested;
    public event EventHandler? OpenMetricsRequested;
    public event EventHandler? ExportBundleRequested;
    public event EventHandler? ResetStatsRequested;
    public event EventHandler? OpenLogsRequested;
    public event EventHandler? ExportReportRequested;
    public event EventHandler? ProcessActionCompleted;
    public event EventHandler? QuitRequested;

    public FlyoutWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.ApplyWindows11Acrylic(hwnd, isDark: true);
        };
        SelectTab(FlyoutTab.Overview);
    }

    public void UpdateView(
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        ThermoPulseConfig config,
        IReadOnlyList<PowerPlanInfo> powerPlans,
        bool autoStartEnabled = false,
        int? maxCpuPercent = null)
    {
        _latestHistory = history;
        _latestClockMhz = snapshot.CoreClockMhz;
        _currentLang = LocalizationService.ResolveLanguage(config.Language);

        ThemePalette palette = ThemeService.GetPalette(config.ThemeMode);
        ThemeService.ApplyToApplicationResources(palette);
        ApplyThemePalette(palette);
        ApplyLocalization(config);

        CpuNameText.Text = snapshot.CpuName;

        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(snapshot.Zone, snapshot.IsThrottling);
        var accentColor = WpfColor.FromRgb(theme.R, theme.G, theme.B);
        var accentBg = WpfColor.FromArgb(42, theme.R, theme.G, theme.B);

        ZoneLabel.Text = LocalizationService.FormatZone(snapshot.Zone, snapshot.IsThrottling, _currentLang);
        ZoneLabel.Foreground = new SolidColorBrush(accentColor);
        ZoneBadge.Background = new SolidColorBrush(accentBg);

        if (!snapshot.SensorAvailable && !string.IsNullOrWhiteSpace(snapshot.StatusMessage))
        {
            DiagnosticBanner.Visibility = Visibility.Visible;
            DiagnosticText.Text = LocalizationService.FormatStatusMessage(snapshot.StatusMessage, _currentLang);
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
            : ThemeService.Brush(palette.TextPrimary);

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

        UpdateSecondaryHardwareChips(snapshot);
        UpdateAdvisorBanner(snapshot, config, accentColor);

        TopProcessesList.ItemsSource = snapshot.TopProcesses.Take(4).ToList();

        UpdatePowerPlanBar(powerPlans, maxCpuPercent, config.AutoTurboGuardEnabled, palette);
        UpdateCoreMatrix(snapshot, config, palette);
        UpdateIconsTab(snapshot, config, palette);
        UpdateSettingsTab(config, autoStartEnabled, palette);

        int coreCount = snapshot.Cores.Count;
        string coresLabel = LocalizationService.Get("Tab.Cores", _currentLang);
        TabCoresBtn.Content = coreCount > 0 ? $"{coresLabel} ({coreCount})" : coresLabel;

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

    public void ExportShowcasePngs(
        string outputDir,
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        ThermoPulseConfig config,
        IReadOnlyList<PowerPlanInfo> powerPlans,
        bool autoStartEnabled,
        int? maxCpuPercent)
    {
        Directory.CreateDirectory(outputDir);
        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(snapshot.Zone, snapshot.IsThrottling);
        var accentColor = WpfColor.FromRgb(theme.R, theme.G, theme.B);

        SelectTab(FlyoutTab.Overview);
        UpdateView(snapshot, history, config, powerPlans, autoStartEnabled, maxCpuPercent);
        HeroArcGauge.SetImmediateValue(snapshot.PackageTempC, accentColor);
        RenderElementToPng(RootCard, Path.Combine(outputDir, "flyout-overview.png"));

        string savedTheme = config.ThemeMode;
        config.ThemeMode = "Light";
        UpdateView(snapshot, history, config, powerPlans, autoStartEnabled, maxCpuPercent);
        HeroArcGauge.SetImmediateValue(snapshot.PackageTempC, accentColor);
        RenderElementToPng(RootCard, Path.Combine(outputDir, "flyout-light.png"));
        config.ThemeMode = savedTheme;

        SelectTab(FlyoutTab.Cores);
        UpdateView(snapshot, history, config, powerPlans, autoStartEnabled, maxCpuPercent);
        RenderElementToPng(RootCard, Path.Combine(outputDir, "flyout-cores.png"));

        SelectTab(FlyoutTab.Icons);
        UpdateView(snapshot, history, config, powerPlans, autoStartEnabled, maxCpuPercent);
        RenderElementToPng(RootCard, Path.Combine(outputDir, "flyout-icons.png"));

        SelectTab(FlyoutTab.Settings);
        UpdateView(snapshot, history, config, powerPlans, autoStartEnabled, maxCpuPercent);
        RenderElementToPng(RootCard, Path.Combine(outputDir, "flyout-settings.png"));
    }

    private void ApplyThemePalette(ThemePalette palette)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.ApplyWindows11Acrylic(hwnd, palette.IsDark);
        }

        RootCard.Background = ThemeService.Brush(palette.ShellBg);
        RootBorderTop.Color = palette.TopBorder;
        RootBorderBottom.Color = palette.BottomBorder;

        BrandTitleText.Foreground = ThemeService.Brush(palette.TextPrimary);
        CpuNameText.Foreground = ThemeService.Brush(palette.TextMuted);
        AvgTempText.Foreground = ThemeService.Brush(palette.TextPrimary);
        PowerValueText.Foreground = ThemeService.Brush(palette.TextPrimary);
        LoadValueText.Foreground = ThemeService.Brush(palette.TextPrimary);
        ActivePowerPlanText.Foreground = ThemeService.Brush(palette.TextPrimary);
        KpiDivider.Background = ThemeService.Brush(palette.Divider);

        var cardBrush = ThemeService.Brush(palette.CardBg);
        var borderBrush = ThemeService.Brush(palette.SubtleBorder);
        foreach (Border b in new[]
        {
            TabBarBorder, ChartCard, PowerCard, GpuChip, SsdChip,
            IconsCard1, IconsCard2, IconsCard3,
            SettingsCard1, SettingsCard2, SettingsCard3
        })
        {
            b.Background = cardBrush;
            b.BorderBrush = borderBrush;
        }

        var secBrush = ThemeService.Brush(palette.TextSecondary);
        foreach (TextBlock tb in new[]
        {
            IconsStyleLabel, IconsColorLabel, IconsTypoLabel, IconsDensityLabel, IconsCustomFileTitle,
            SetPlacementLabel, SetHudLockLabel, SetAppearanceLabel, SetTrayStyleLabel, SetPollRateLabel, SetAutoStartTitle, SetMetricsTitle
        })
        {
            tb.Foreground = secBrush;
        }

        CustomHexBox.Background = ThemeService.Brush(palette.IsDark
            ? WpfColor.FromRgb(30, 41, 59)
            : WpfColor.FromRgb(226, 232, 240));
        CustomHexBox.Foreground = ThemeService.Brush(palette.TextPrimary);
        CustomHexBox.BorderBrush = borderBrush;

        var primBrush = ThemeService.Brush(palette.TextPrimary);
        foreach (TextBlock tb in new[] { SetPillTitle, SetHudTitle, SetAlertTitle, AlertThresholdText })
        {
            tb.Foreground = primBrush;
        }

        PowerPlanToggleButton.Foreground = ThemeService.Brush(palette.TextSecondary);
        PowerPlanToggleButton.Background = ThemeService.Brush(palette.IsDark
            ? WpfColor.FromArgb(20, 255, 255, 255)
            : WpfColor.FromArgb(16, 15, 23, 42));
        PinButton.Foreground = ThemeService.Brush(palette.TextSecondary);
        CloseButton.Foreground = ThemeService.Brush(palette.TextSecondary);

        StyleTabButton(TabOverviewBtn, _activeTab == FlyoutTab.Overview, palette);
        StyleTabButton(TabCoresBtn, _activeTab == FlyoutTab.Cores, palette);
        StyleTabButton(TabIconsBtn, _activeTab == FlyoutTab.Icons, palette);
        StyleTabButton(TabSettingsBtn, _activeTab == FlyoutTab.Settings, palette);
    }

    private void ApplyLocalization(ThermoPulseConfig config)
    {
        TabOverviewBtn.Content = LocalizationService.Get("Tab.Overview", _currentLang);
        TabIconsBtn.Content = LocalizationService.Get("Tab.Icons", _currentLang);
        TabSettingsBtn.Content = LocalizationService.Get("Tab.Settings", _currentLang);
        PinButton.Content = LocalizationService.Get(_isPinned ? "Btn.Pinned" : "Btn.Pin", _currentLang);

        KpiMinLabel.Text = LocalizationService.Get("Kpi.Min", _currentLang);
        KpiAvgLabel.Text = LocalizationService.Get("Kpi.Avg", _currentLang);
        KpiMaxLabel.Text = LocalizationService.Get("Kpi.Max", _currentLang);
        KpiPowerLabel.Text = LocalizationService.Get("Kpi.Power", _currentLang);
        KpiLoadLabel.Text = LocalizationService.Get("Kpi.Load", _currentLang);
        KpiSpikesLabel.Text = LocalizationService.Get("Kpi.Spikes", _currentLang);

        ChartTitleText.Text = LocalizationService.Get("Chart.Title", _currentLang);
        ProcsTitleText.Text = LocalizationService.Get("Procs.Title", _currentLang);
        PowerTitleText.Text = LocalizationService.Get("Power.Title", _currentLang);
        Cap100Btn.Content = LocalizationService.Get("Power.Turbo", _currentLang);
        Cap99Btn.Content = LocalizationService.Get("Power.NoTurbo", _currentLang);
        Cap80Btn.Content = LocalizationService.Get("Power.Eco", _currentLang);
        AutoGuardBtn.Content = LocalizationService.Get("Power.AutoGuard", _currentLang);

        SetPillTitle.Text = LocalizationService.Get("Settings.PillTitle", _currentLang);
        SetPillDesc.Text = LocalizationService.Get("Settings.PillDesc", _currentLang);
        SetPlacementLabel.Text = LocalizationService.Get("Settings.Placement", _currentLang);
        PlaceNearTrayBtn.Content = LocalizationService.Get("Settings.NearTray", _currentLang);
        PlaceLeftBtn.Content = LocalizationService.Get("Settings.Left", _currentLang);
        SetHudTitle.Text = LocalizationService.Get("Settings.HudTitle", _currentLang);
        SetHudDesc.Text = LocalizationService.Get("Settings.HudDesc", _currentLang);
        SetHudLockLabel.Text = LocalizationService.Get("Settings.HudLock", _currentLang);
        SetAppearanceLabel.Text = LocalizationService.Get("Settings.Appearance", _currentLang);
        ThemeDarkBtn.Content = LocalizationService.Get("Settings.ThemeDark", _currentLang);
        ThemeLightBtn.Content = LocalizationService.Get("Settings.ThemeLight", _currentLang);
        ThemeAutoBtn.Content = LocalizationService.Get("Settings.ThemeAuto", _currentLang);
        SetTrayStyleLabel.Text = LocalizationService.Get("Settings.TrayStyle", _currentLang);
        OpenIconStudioBtn.Content = $"{config.TrayIconStyle} →";

        IconsPreviewTitle.Text = LocalizationService.Get("Icons.PreviewTitle", _currentLang);
        ResetIconStudioBtn.Content = LocalizationService.Get("Icons.ResetStudio", _currentLang);
        PresetObsidianBtn.Content = LocalizationService.Get("Icons.PresetObsidian", _currentLang);
        PresetCyanBtn.Content = LocalizationService.Get("Icons.PresetCyan", _currentLang);
        PresetFlameBtn.Content = LocalizationService.Get("Icons.PresetFlame", _currentLang);
        PresetThermoBtn.Content = LocalizationService.Get("Icons.PresetThermo", _currentLang);
        IconsStyleLabel.Text = LocalizationService.Get("Icons.StyleTitle", _currentLang);
        StyleBadgeBtn.Content = LocalizationService.Get("Settings.TrayBadge", _currentLang);
        StyleMinimalBtn.Content = LocalizationService.Get("Settings.TrayMinimal", _currentLang);
        StyleArcBtn.Content = LocalizationService.Get("Settings.TrayArc", _currentLang);
        StylePillBtn.Content = LocalizationService.Get("Settings.TrayPill", _currentLang);
        StyleThermoBtn.Content = LocalizationService.Get("Settings.TrayThermo", _currentLang);
        IconsColorLabel.Text = LocalizationService.Get("Icons.ColorTitle", _currentLang);
        ColorAutoBtn.Content = LocalizationService.Get("Icons.ColorAuto", _currentLang);
        IconsTypoLabel.Text = LocalizationService.Get("Icons.TypographyTitle", _currentLang);
        ShowDegreeBtn.Content = LocalizationService.Get("Icons.ShowDegree", _currentLang);
        ShowBarBtn.Content = LocalizationService.Get("Icons.ShowAccentBar", _currentLang);
        IconsDensityLabel.Text = LocalizationService.Get("Icons.PillDensityTitle", _currentLang);
        DensityCompactBtn.Content = LocalizationService.Get("Icons.DensityCompact", _currentLang);
        DensityStandardBtn.Content = LocalizationService.Get("Icons.DensityStandard", _currentLang);
        DensityDetailedBtn.Content = LocalizationService.Get("Icons.DensityDetailed", _currentLang);
        IconsCustomFileTitle.Text = LocalizationService.Get("Icons.CustomFileTitle", _currentLang);
        IconsCustomFileHint.Text = !string.IsNullOrWhiteSpace(config.CustomAppIconPath)
            ? Path.GetFileName(config.CustomAppIconPath)
            : LocalizationService.Get("Icons.CustomFileHint", _currentLang);
        ImportIconBtn.Content = LocalizationService.Get("Icons.Import", _currentLang);
        ClearCustomIconBtn.Content = LocalizationService.Get("Icons.ClearCustom", _currentLang);
        SetAlertTitle.Text = LocalizationService.Get("Settings.AlertTitle", _currentLang);
        SetAlertDesc.Text = LocalizationService.Get("Settings.AlertDesc", _currentLang);
        SetPollRateLabel.Text = LocalizationService.Get("Settings.PollRate", _currentLang);
        SetAutoStartTitle.Text = LocalizationService.Get("Settings.AutoStartTitle", _currentLang);
        SetAutoStartDesc.Text = LocalizationService.Get("Settings.AutoStartDesc", _currentLang);
        SetMetricsTitle.Text = LocalizationService.Get("Settings.MetricsTitle", _currentLang);
        SetMetricsDesc.Text = LocalizationService.Get("Settings.MetricsDesc", _currentLang);
        MetricsOpenBtn.Content = LocalizationService.Get("Settings.MetricsOpen", _currentLang);

        LogsBtn.Content = LocalizationService.Get("Btn.Logs", _currentLang);
        ReportBtn.Content = LocalizationService.Get("Btn.ReportHtml", _currentLang);
        BundleBtn.Content = LocalizationService.Get("Btn.BundleZip", _currentLang);
        ResetBtn.Content = LocalizationService.Get("Btn.Reset", _currentLang);
        QuitBtn.Content = LocalizationService.Get("Btn.Quit", _currentLang);
        LangBtn.Content = config.Language.Equals("Auto", StringComparison.OrdinalIgnoreCase)
            ? $"Auto ({_currentLang.ToUpperInvariant()})"
            : _currentLang.ToUpperInvariant();
    }

    private void UpdateSecondaryHardwareChips(ThermalSnapshot snapshot)
    {
        bool hasGpu = snapshot.GpuTempC.HasValue;
        bool hasSsd = snapshot.StorageTempC.HasValue;

        if (!hasGpu && !hasSsd)
        {
            SecondarySensorsGrid.Visibility = Visibility.Collapsed;
            return;
        }

        SecondarySensorsGrid.Visibility = Visibility.Visible;

        if (hasGpu)
        {
            GpuChip.Visibility = Visibility.Visible;
            Grid.SetColumn(GpuChip, 0);
            Grid.SetColumnSpan(GpuChip, hasSsd ? 1 : 3);
            GpuChipLabel.Text = string.IsNullOrWhiteSpace(snapshot.GpuName) ? "GPU" : snapshot.GpuName;
            GpuChipValue.Text = $"{snapshot.GpuTempC!.Value:0}°C";
        }
        else
        {
            GpuChip.Visibility = Visibility.Collapsed;
        }

        if (hasSsd)
        {
            SsdChip.Visibility = Visibility.Visible;
            Grid.SetColumn(SsdChip, hasGpu ? 2 : 0);
            Grid.SetColumnSpan(SsdChip, hasGpu ? 1 : 3);
            SsdChipLabel.Text = string.IsNullOrWhiteSpace(snapshot.StorageName) ? "NVMe SSD" : snapshot.StorageName;
            SsdChipValue.Text = $"{snapshot.StorageTempC!.Value:0}°C";
        }
        else
        {
            SsdChip.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateAdvisorBanner(ThermalSnapshot snapshot, ThermoPulseConfig config, WpfColor accentColor)
    {
        ThermalDiagnostic diag = ThermalAdvisor.Analyze(snapshot, config);
        AdvisorText.Text = LocalizationService.FormatDiagnostic(diag, _currentLang);
        AdvisorText.Foreground = new SolidColorBrush(accentColor);
        AdvisorBanner.Background = new SolidColorBrush(WpfColor.FromArgb(24, accentColor.R, accentColor.G, accentColor.B));
        AdvisorBanner.BorderBrush = new SolidColorBrush(WpfColor.FromArgb(65, accentColor.R, accentColor.G, accentColor.B));
    }

    private void UpdatePowerPlanBar(IReadOnlyList<PowerPlanInfo> plans, int? maxCpuPercent, bool autoGuardEnabled, ThemePalette palette)
    {
        PowerPlanInfo? active = plans.FirstOrDefault(p => p.IsActive);
        ActivePowerPlanText.Text = active?.Name ?? "Windows";

        SetActiveChip(Cap100Btn, maxCpuPercent == 100, palette);
        SetActiveChip(Cap99Btn, maxCpuPercent == 99, palette);
        SetActiveChip(Cap80Btn, maxCpuPercent is <= 85, palette);
        SetActiveChip(AutoGuardBtn, autoGuardEnabled, palette);

        if (plans.Count < 2)
        {
            PowerPlanToggleButton.IsEnabled = false;
            PowerPlanToggleButton.Content = LocalizationService.Get("Power.Single", _currentLang);
            return;
        }

        PowerPlanToggleButton.IsEnabled = true;
        bool isCurrentlyQuiet = active is not null &&
            (active.Name.Contains("Quiet", StringComparison.OrdinalIgnoreCase) ||
             active.Name.Contains("Éco", StringComparison.OrdinalIgnoreCase) ||
             active.Name.Contains("Power saver", StringComparison.OrdinalIgnoreCase));

        PowerPlanToggleButton.Content = LocalizationService.Get(
            isCurrentlyQuiet ? "Power.ToNormal" : "Power.ToQuiet",
            _currentLang);
    }

    private void UpdateCoreMatrix(ThermalSnapshot snapshot, ThermoPulseConfig config, ThemePalette palette)
    {
        CoreClockSummaryText.Text = snapshot.CoreClockMhz.HasValue
            ? $"{snapshot.CoreClockMhz.Value / 1000f:0.00} GHz"
            : "-- GHz";

        var cardBrush = ThemeService.Brush(palette.CardBg);
        var pCores = snapshot.Cores.Where(c => c.IsPCore).ToList();
        var eCores = snapshot.Cores.Where(c => c.IsECore).ToList();

        if (pCores.Count == 0 && eCores.Count == 0)
        {
            PCoreHeaderText.Text = LocalizationService.Get("Cores.Cpu", _currentLang);
            PCoreSummaryText.Text = snapshot.Cores.Count > 0 ? $"Max {snapshot.Cores.Max(c => c.TempC):0}°C" : "";
            PCoreMatrix.ItemsSource = BuildCoreTiles(snapshot.Cores, "C", config, cardBrush, palette);
            ECoreSection.Visibility = Visibility.Collapsed;
            return;
        }

        PCoreHeaderText.Text = "P-CORES";
        PCoreSummaryText.Text = pCores.Count > 0
            ? $"Max {pCores.Max(c => c.TempC):0}° · {LocalizationService.Get("Kpi.Avg", _currentLang)} {pCores.Average(c => c.TempC):0}°"
            : "";
        PCoreMatrix.ItemsSource = BuildCoreTiles(pCores, "P", config, cardBrush, palette);

        if (eCores.Count > 0)
        {
            ECoreSection.Visibility = Visibility.Visible;
            ECoreSummaryText.Text = $"Max {eCores.Max(c => c.TempC):0}° · {LocalizationService.Get("Kpi.Avg", _currentLang)} {eCores.Average(c => c.TempC):0}°";
            ECoreMatrix.ItemsSource = BuildCoreTiles(eCores, "E", config, cardBrush, palette);
        }
        else
        {
            ECoreSection.Visibility = Visibility.Collapsed;
        }
    }

    private static List<CoreTileItem> BuildCoreTiles(
        IReadOnlyList<CoreTempReading> cores,
        string prefix,
        ThermoPulseConfig config,
        WpfBrush cardBrush,
        ThemePalette palette)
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
            var accent = ThemeService.Brush(WpfColor.FromRgb(theme.R, theme.G, theme.B));
            bool isHottest = MathF.Abs(core.TempC - hottest) < 0.1f && core.TempC >= config.WarmThresholdC;
            var border = isHottest
                ? ThemeService.Brush(WpfColor.FromArgb(145, theme.R, theme.G, theme.B))
                : ThemeService.Brush(palette.SubtleBorder);

            list.Add(new CoreTileItem(
                $"{prefix}{i + 1}",
                $"{core.TempC:0}°",
                Math.Clamp(core.TempC, 30, 100),
                accent,
                border,
                cardBrush));
        }

        return list;
    }

    private void UpdateIconsTab(ThermalSnapshot snapshot, ThermoPulseConfig config, ThemePalette palette)
    {
        TrayIconRenderOptions opts = TrayIconRenderOptions.FromConfig(config);
        float previewTemp = snapshot.PackageTempC ?? 64f;
        ThermalZone previewZone = snapshot.PackageTempC.HasValue ? snapshot.Zone : ThermalZone.Warm;

        PreviewDark64.Source = TrayIconRenderer.RenderPreviewBitmapSource(previewTemp, previewZone, true, 64, opts);
        PreviewDark32.Source = TrayIconRenderer.RenderPreviewBitmapSource(previewTemp, previewZone, true, 32, opts);
        PreviewDark16.Source = TrayIconRenderer.RenderPreviewBitmapSource(previewTemp, previewZone, true, 16, opts);

        PreviewLight64.Source = TrayIconRenderer.RenderPreviewBitmapSource(previewTemp, previewZone, false, 64, opts);
        PreviewLight32.Source = TrayIconRenderer.RenderPreviewBitmapSource(previewTemp, previewZone, false, 32, opts);
        PreviewLight16.Source = TrayIconRenderer.RenderPreviewBitmapSource(previewTemp, previewZone, false, 16, opts);

        SetActiveChip(StyleBadgeBtn, string.Equals(opts.Style, "Badge", StringComparison.OrdinalIgnoreCase), palette);
        SetActiveChip(StyleMinimalBtn, string.Equals(opts.Style, "Minimal", StringComparison.OrdinalIgnoreCase), palette);
        SetActiveChip(StyleArcBtn, string.Equals(opts.Style, "Arc", StringComparison.OrdinalIgnoreCase), palette);
        SetActiveChip(StylePillBtn, string.Equals(opts.Style, "Pill", StringComparison.OrdinalIgnoreCase), palette);
        SetActiveChip(StyleThermoBtn, string.Equals(opts.Style, "Thermometer", StringComparison.OrdinalIgnoreCase), palette);

        bool isCustomColor = string.Equals(opts.ColorMode, "Custom", StringComparison.OrdinalIgnoreCase);
        SetActiveChip(ColorAutoBtn, !isCustomColor, palette);

        string normalizedHex = TrayIconRenderer.NormalizeHexOrDefault(opts.CustomHexColor);
        if (!CustomHexBox.IsKeyboardFocusWithin && !string.Equals(CustomHexBox.Text, normalizedHex, StringComparison.OrdinalIgnoreCase))
        {
            _suppressHexChange = true;
            CustomHexBox.Text = normalizedHex;
            _suppressHexChange = false;
        }

        foreach (System.Windows.Controls.Button swatch in new[]
        {
            SwatchCyanBtn, SwatchEmeraldBtn, SwatchAmberBtn, SwatchCoralBtn, SwatchVioletBtn, SwatchWhiteBtn
        })
        {
            bool selected = isCustomColor && string.Equals(swatch.Tag as string, normalizedHex, StringComparison.OrdinalIgnoreCase);
            swatch.BorderThickness = new Thickness(selected ? 2 : 1);
            swatch.BorderBrush = selected
                ? ThemeService.Brush(WpfColor.FromRgb(255, 255, 255))
                : ThemeService.Brush(WpfColor.FromArgb(80, 148, 163, 184));
        }

        SetActiveChip(FontSegoeBtn, string.Equals(opts.FontFamily, "Segoe UI", StringComparison.OrdinalIgnoreCase), palette);
        SetActiveChip(FontConsolasBtn, string.Equals(opts.FontFamily, "Consolas", StringComparison.OrdinalIgnoreCase), palette);
        SetActiveChip(FontImpactBtn, string.Equals(opts.FontFamily, "Impact", StringComparison.OrdinalIgnoreCase), palette);

        SetActiveChip(ShowDegreeBtn, opts.ShowDegree, palette);
        SetActiveChip(ShowBarBtn, opts.ShowAccentBar, palette);

        bool isCompact = string.Equals(config.PillDensity, "Compact", StringComparison.OrdinalIgnoreCase);
        bool isDetailed = string.Equals(config.PillDensity, "Detailed", StringComparison.OrdinalIgnoreCase);
        SetActiveChip(DensityCompactBtn, isCompact, palette);
        SetActiveChip(DensityStandardBtn, !isCompact && !isDetailed, palette);
        SetActiveChip(DensityDetailedBtn, isDetailed, palette);

        ClearCustomIconBtn.IsEnabled = !string.IsNullOrWhiteSpace(config.CustomAppIconPath);
    }

    private void UpdateSettingsTab(ThermoPulseConfig config, bool autoStartEnabled, ThemePalette palette)
    {
        PillToggleButton.Content = LocalizationService.Get(config.ShowTaskbarPill ? "Btn.EnabledFem" : "Btn.Hidden", _currentLang);
        SetActiveChip(PillToggleButton, config.ShowTaskbarPill, palette);

        HudToggleButton.Content = LocalizationService.Get(config.ShowHudOverlay ? "Btn.Enabled" : "Btn.Disabled", _currentLang);
        SetActiveChip(HudToggleButton, config.ShowHudOverlay, palette);

        HudLockButton.Content = LocalizationService.Get(config.HudLocked ? "Settings.HudLocked" : "Settings.HudUnlocked", _currentLang);
        SetActiveChip(HudLockButton, !config.HudLocked, palette);

        AutoStartButton.Content = LocalizationService.Get(autoStartEnabled ? "Btn.Enabled" : "Btn.Disabled", _currentLang);
        SetActiveChip(AutoStartButton, autoStartEnabled, palette);

        MetricsToggleBtn.Content = LocalizationService.Get(config.MetricsServerEnabled ? "Btn.Enabled" : "Btn.Disabled", _currentLang);
        SetActiveChip(MetricsToggleBtn, config.MetricsServerEnabled, palette);
        MetricsOpenBtn.IsEnabled = config.MetricsServerEnabled;

        AlertThresholdText.Text = $"{config.CriticalThresholdC:0}°C";

        bool isLeft = string.Equals(config.PillPlacement, "LeftTaskbar", StringComparison.OrdinalIgnoreCase);
        SetActiveChip(PlaceNearTrayBtn, !isLeft, palette);
        SetActiveChip(PlaceLeftBtn, isLeft, palette);

        SetActiveChip(ThemeDarkBtn, string.Equals(config.ThemeMode, "Dark", StringComparison.OrdinalIgnoreCase), palette);
        SetActiveChip(ThemeLightBtn, string.Equals(config.ThemeMode, "Light", StringComparison.OrdinalIgnoreCase), palette);
        SetActiveChip(ThemeAutoBtn, string.Equals(config.ThemeMode, "Auto", StringComparison.OrdinalIgnoreCase), palette);

        SetActiveChip(Poll500Btn, config.PollIntervalMs <= 600, palette);
        SetActiveChip(Poll1000Btn, config.PollIntervalMs is > 600 and <= 1500, palette);
        SetActiveChip(Poll2000Btn, config.PollIntervalMs > 1500, palette);

        if (_updateCheckUrl is null)
        {
            UpdateBtn.Content = LocalizationService.Get("Btn.CheckUpdates", _currentLang);
        }
    }

    private static void SetActiveChip(System.Windows.Controls.Button btn, bool active, ThemePalette palette)
    {
        btn.Background = active
            ? ThemeService.Brush(WpfColor.FromArgb(64, 14, 165, 233))
            : ThemeService.Brush(palette.IsDark ? WpfColor.FromArgb(20, 255, 255, 255) : WpfColor.FromArgb(18, 15, 23, 42));
        btn.Foreground = active
            ? ThemeService.Brush(palette.IsDark ? WpfColor.FromRgb(56, 189, 248) : WpfColor.FromRgb(2, 132, 199))
            : ThemeService.Brush(palette.TextSecondary);
    }

    private void SelectTab(FlyoutTab tab)
    {
        _activeTab = tab;
        OverviewPanel.Visibility = tab == FlyoutTab.Overview ? Visibility.Visible : Visibility.Collapsed;
        CoresPanel.Visibility = tab == FlyoutTab.Cores ? Visibility.Visible : Visibility.Collapsed;
        IconsPanel.Visibility = tab == FlyoutTab.Icons ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = tab == FlyoutTab.Settings ? Visibility.Visible : Visibility.Collapsed;

        ThemePalette palette = ThemeService.GetPalette(null);
        StyleTabButton(TabOverviewBtn, tab == FlyoutTab.Overview, palette);
        StyleTabButton(TabCoresBtn, tab == FlyoutTab.Cores, palette);
        StyleTabButton(TabIconsBtn, tab == FlyoutTab.Icons, palette);
        StyleTabButton(TabSettingsBtn, tab == FlyoutTab.Settings, palette);
    }

    private static void StyleTabButton(System.Windows.Controls.Button btn, bool active, ThemePalette palette)
    {
        btn.Background = active
            ? ThemeService.Brush(palette.TabActiveBg)
            : System.Windows.Media.Brushes.Transparent;
        btn.Foreground = active
            ? ThemeService.Brush(palette.TextPrimary)
            : ThemeService.Brush(palette.TextMuted);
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

    private void RenderElementToPng(FrameworkElement element, string filePath)
    {
        double targetWidth = Width > 0 ? Width : 432.0;
        element.InvalidateMeasure();
        element.Measure(new WpfSize(targetWidth, double.PositiveInfinity));
        double targetHeight = element.DesiredSize.Height;
        element.Arrange(new Rect(0, 0, targetWidth, targetHeight));
        element.UpdateLayout();

        const double dpi = 192.0;
        const double scale = dpi / 96.0;
        int pixelW = Math.Max(1, (int)Math.Ceiling(targetWidth * scale));
        int pixelH = Math.Max(1, (int)Math.Ceiling(targetHeight * scale));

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
        bool isProtected = ProcessControlService.IsProtectedProcess(proc.Name, proc.Pid);

        if (!isProtected)
        {
            var lowerItem = new Forms.ToolStripMenuItem(LocalizationService.Get("Proc.LowerPriority", _currentLang));
            lowerItem.Click += (_, _) =>
            {
                ProcessControlService.SetPriority(proc.Pid, ProcessPriorityClass.BelowNormal);
                ProcessActionCompleted?.Invoke(this, EventArgs.Empty);
            };
            menu.Items.Add(lowerItem);

            var normalItem = new Forms.ToolStripMenuItem(LocalizationService.Get("Proc.NormalPriority", _currentLang));
            normalItem.Click += (_, _) =>
            {
                ProcessControlService.SetPriority(proc.Pid, ProcessPriorityClass.Normal);
                ProcessActionCompleted?.Invoke(this, EventArgs.Empty);
            };
            menu.Items.Add(normalItem);
        }

        string? exePath = ProcessCpuSampler.TryGetExecutablePath(proc.Pid);
        if (!string.IsNullOrEmpty(exePath))
        {
            var openLoc = new Forms.ToolStripMenuItem(LocalizationService.Get("Proc.OpenLocation", _currentLang));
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

        var copyName = new Forms.ToolStripMenuItem(LocalizationService.Format("Proc.CopyName", _currentLang, proc.Name));
        copyName.Click += (_, _) => System.Windows.Clipboard.SetText(proc.Name);
        menu.Items.Add(copyName);

        if (!isProtected)
        {
            menu.Items.Add(new Forms.ToolStripSeparator());
            var killItem = new Forms.ToolStripMenuItem(LocalizationService.Get("Proc.Terminate", _currentLang));
            killItem.Click += (_, _) =>
            {
                ProcessControlService.TryTerminate(proc.Pid);
                ProcessActionCompleted?.Invoke(this, EventArgs.Empty);
            };
            menu.Items.Add(killItem);
        }

        menu.Show(Forms.Cursor.Position);
    }

    private async void OnCheckUpdatesClicked(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_updateCheckUrl))
        {
            Process.Start(new ProcessStartInfo { FileName = _updateCheckUrl, UseShellExecute = true });
            return;
        }

        UpdateBtn.IsEnabled = false;
        UpdateBtn.Content = LocalizationService.Get("Btn.CheckingUpdates", _currentLang);

        UpdateCheckResult result = await UpdateCheckerService.CheckForUpdatesAsync("1.4.0");
        UpdateBtn.IsEnabled = true;

        if (!string.IsNullOrEmpty(result.ErrorMessage))
        {
            UpdateBtn.Content = LocalizationService.Get("Btn.UpdateError", _currentLang);
        }
        else if (result.UpdateAvailable && !string.IsNullOrEmpty(result.ReleaseUrl))
        {
            _updateCheckUrl = result.ReleaseUrl;
            UpdateBtn.Content = LocalizationService.Format("Btn.UpdateAvailable", _currentLang, result.LatestVersion);
        }
        else
        {
            UpdateBtn.Content = LocalizationService.Get("Btn.UpToDate", _currentLang);
        }
    }

    private void OnWindowPreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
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
    private void OnTabIconsClicked(object sender, RoutedEventArgs e) => SelectTab(FlyoutTab.Icons);
    private void OnTabSettingsClicked(object sender, RoutedEventArgs e) => SelectTab(FlyoutTab.Settings);

    private void OnPinClicked(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        PinButton.Content = LocalizationService.Get(_isPinned ? "Btn.Pinned" : "Btn.Pin", _currentLang);
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) => Hide();
    private void OnTogglePillClicked(object sender, RoutedEventArgs e) => TogglePillRequested?.Invoke(this, EventArgs.Empty);
    private void OnPlaceNearTrayClicked(object sender, RoutedEventArgs e) => PillPlacementRequested?.Invoke(this, "NearTray");
    private void OnPlaceLeftClicked(object sender, RoutedEventArgs e) => PillPlacementRequested?.Invoke(this, "LeftTaskbar");
    private void OnToggleHudClicked(object sender, RoutedEventArgs e) => ToggleHudRequested?.Invoke(this, EventArgs.Empty);
    private void OnToggleHudLockClicked(object sender, RoutedEventArgs e) => ToggleHudLockRequested?.Invoke(this, EventArgs.Empty);
    private void OnToggleAutoStartClicked(object sender, RoutedEventArgs e) => ToggleAutoStartRequested?.Invoke(this, EventArgs.Empty);
    private void OnThemeDarkClicked(object sender, RoutedEventArgs e) => ThemeChangeRequested?.Invoke(this, "Dark");
    private void OnThemeLightClicked(object sender, RoutedEventArgs e) => ThemeChangeRequested?.Invoke(this, "Light");
    private void OnThemeAutoClicked(object sender, RoutedEventArgs e) => ThemeChangeRequested?.Invoke(this, "Auto");
    private void OnCycleLanguageClicked(object sender, RoutedEventArgs e) => CycleLanguageRequested?.Invoke(this, EventArgs.Empty);
    private void OnTrayBadgeClicked(object sender, RoutedEventArgs e) => TrayStyleChangeRequested?.Invoke(this, "Badge");
    private void OnTrayMinimalClicked(object sender, RoutedEventArgs e) => TrayStyleChangeRequested?.Invoke(this, "Minimal");
    private void OnTrayArcClicked(object sender, RoutedEventArgs e) => TrayStyleChangeRequested?.Invoke(this, "Arc");
    private void OnTrayPillClicked(object sender, RoutedEventArgs e) => TrayStyleChangeRequested?.Invoke(this, "Pill");
    private void OnTrayThermoClicked(object sender, RoutedEventArgs e) => TrayStyleChangeRequested?.Invoke(this, "Thermometer");
    private void OnColorAutoClicked(object sender, RoutedEventArgs e) => TrayColorModeRequested?.Invoke(this, "Auto");

    private void OnSwatchClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string hex })
        {
            TrayCustomHexRequested?.Invoke(this, hex);
        }
    }

    private void OnCustomHexChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressHexChange)
        {
            return;
        }

        string candidate = CustomHexBox.Text.Trim();
        if (TrayIconRenderer.TryParseHexColor(candidate, out _))
        {
            TrayCustomHexRequested?.Invoke(this, TrayIconRenderer.NormalizeHexOrDefault(candidate));
        }
    }

    private void OnFontSegoeClicked(object sender, RoutedEventArgs e) => TrayFontRequested?.Invoke(this, "Segoe UI");
    private void OnFontConsolasClicked(object sender, RoutedEventArgs e) => TrayFontRequested?.Invoke(this, "Consolas");
    private void OnFontImpactClicked(object sender, RoutedEventArgs e) => TrayFontRequested?.Invoke(this, "Impact");
    private void OnToggleDegreeClicked(object sender, RoutedEventArgs e) => ToggleTrayDegreeRequested?.Invoke(this, EventArgs.Empty);
    private void OnToggleAccentBarClicked(object sender, RoutedEventArgs e) => ToggleTrayAccentBarRequested?.Invoke(this, EventArgs.Empty);
    private void OnDensityCompactClicked(object sender, RoutedEventArgs e) => PillDensityRequested?.Invoke(this, "Compact");
    private void OnDensityStandardClicked(object sender, RoutedEventArgs e) => PillDensityRequested?.Invoke(this, "Standard");
    private void OnDensityDetailedClicked(object sender, RoutedEventArgs e) => PillDensityRequested?.Invoke(this, "Detailed");

    private void OnImportCustomIconClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = LocalizationService.Get("Icons.CustomFileTitle", _currentLang),
            Filter = "Icons & Images (*.ico;*.png)|*.ico;*.png"
        };

        if (dialog.ShowDialog(this) == true)
        {
            CustomAppIconRequested?.Invoke(this, dialog.FileName);
        }
    }

    private void OnClearCustomIconClicked(object sender, RoutedEventArgs e) => CustomAppIconRequested?.Invoke(this, null);
    private void OnResetIconStudioClicked(object sender, RoutedEventArgs e) => ResetIconStudioRequested?.Invoke(this, EventArgs.Empty);
    private void OnPresetObsidianClicked(object sender, RoutedEventArgs e) => ApplyIconPresetRequested?.Invoke(this, "Obsidian");
    private void OnPresetCyanClicked(object sender, RoutedEventArgs e) => ApplyIconPresetRequested?.Invoke(this, "Cyan");
    private void OnPresetFlameClicked(object sender, RoutedEventArgs e) => ApplyIconPresetRequested?.Invoke(this, "Flame");
    private void OnPresetThermoClicked(object sender, RoutedEventArgs e) => ApplyIconPresetRequested?.Invoke(this, "Thermo");
    private void OnToggleAutoGuardClicked(object sender, RoutedEventArgs e) => ToggleAutoGuardRequested?.Invoke(this, EventArgs.Empty);
    private void OnToggleMetricsServerClicked(object sender, RoutedEventArgs e) => ToggleMetricsServerRequested?.Invoke(this, EventArgs.Empty);
    private void OnOpenMetricsClicked(object sender, RoutedEventArgs e) => OpenMetricsRequested?.Invoke(this, EventArgs.Empty);
    private void OnExportBundleClicked(object sender, RoutedEventArgs e) => ExportBundleRequested?.Invoke(this, EventArgs.Empty);
    private void OnDecreaseAlertClicked(object sender, RoutedEventArgs e) => AdjustThresholdRequested?.Invoke(this, -2);
    private void OnIncreaseAlertClicked(object sender, RoutedEventArgs e) => AdjustThresholdRequested?.Invoke(this, 2);
    private void OnPoll500Clicked(object sender, RoutedEventArgs e) => PollIntervalRequested?.Invoke(this, 500);
    private void OnPoll1000Clicked(object sender, RoutedEventArgs e) => PollIntervalRequested?.Invoke(this, 1000);
    private void OnPoll2000Clicked(object sender, RoutedEventArgs e) => PollIntervalRequested?.Invoke(this, 2000);
    private void OnTogglePowerPlanClicked(object sender, RoutedEventArgs e) => TogglePowerPlanRequested?.Invoke(this, EventArgs.Empty);
    private void OnCap100Clicked(object sender, RoutedEventArgs e) => SetCpuCapRequested?.Invoke(this, 100);
    private void OnCap99Clicked(object sender, RoutedEventArgs e) => SetCpuCapRequested?.Invoke(this, 99);
    private void OnCap80Clicked(object sender, RoutedEventArgs e) => SetCpuCapRequested?.Invoke(this, 80);
    private void OnResetStatsClicked(object sender, RoutedEventArgs e) => ResetStatsRequested?.Invoke(this, EventArgs.Empty);
    private void OnOpenLogsClicked(object sender, RoutedEventArgs e) => OpenLogsRequested?.Invoke(this, EventArgs.Empty);
    private void OnExportReportClicked(object sender, RoutedEventArgs e) => ExportReportRequested?.Invoke(this, EventArgs.Empty);
    private void OnQuitClicked(object sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, EventArgs.Empty);
}
