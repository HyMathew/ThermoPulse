using System.Diagnostics;
using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ThermoPulse.App.Interop;
using ThermoPulse.App.Rendering;
using ThermoPulse.App.Services;
using ThermoPulse.App.Views;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;
using Forms = System.Windows.Forms;

namespace ThermoPulse.App;

public partial class App : System.Windows.Application
{
    private const int HotkeyFlyoutId = 0x5401;
    private const int HotkeyHudId = 0x5402;
    private const uint VkT = 0x54;
    private const uint VkH = 0x48;

    private Mutex? _singleInstanceMutex;
    private Forms.NotifyIcon? _notifyIcon;
    private Icon? _currentTrayIcon;
    private HwndSource? _hotkeySource;

    private ConfigService _configService = null!;
    private ThermoPulseConfig _config = null!;
    private ThermalHistoryBuffer _history = null!;
    private ProcessCpuSampler _processSampler = null!;
    private SpikeLogger _spikeLogger = null!;
    private PowerPlanService _powerPlanService = null!;
    private IThermalProvider _thermalProvider = null!;
    private AutoThermalGuard _thermalGuard = null!;
    private MetricsHttpServer _metricsServer = null!;

    private FlyoutWindow _flyout = null!;
    private TaskbarPillWindow _pill = null!;
    private HudOverlayWindow _hud = null!;
    private DispatcherTimer _pollTimer = null!;

    private Forms.ToolStripMenuItem _openMenuItem = null!;
    private Forms.ToolStripMenuItem _pillMenuItem = null!;
    private Forms.ToolStripMenuItem _hudMenuItem = null!;
    private Forms.ToolStripMenuItem _hudLockMenuItem = null!;
    private Forms.ToolStripMenuItem _alertMenuItem = null!;
    private Forms.ToolStripMenuItem _resetMenuItem = null!;
    private Forms.ToolStripMenuItem _logsMenuItem = null!;
    private Forms.ToolStripMenuItem _quitMenuItem = null!;

    private bool _isPolling;
    private bool _initialTrimDone;
    private readonly DateTime _sessionStartUtc = DateTime.UtcNow;
    private DateTime _lastAlertUtc = DateTime.MinValue;
    private DateTime _lastPowerPlanRefreshUtc = DateTime.MinValue;
    private bool _autoStartEnabled;
    private int? _maxCpuPercent;
    private ThermalSnapshot? _latestSnapshot;
    private IReadOnlyList<PowerPlanInfo> _powerPlans = Array.Empty<PowerPlanInfo>();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Length >= 1 && (e.Args[0] == "--version" || e.Args[0] == "-v"))
        {
            Console.WriteLine("ThermoPulse 1.4.0");
            Environment.Exit(0);
            return;
        }

        if (e.Args.Length >= 1 && e.Args[0] == "--json")
        {
            RunJsonStdoutAndExit();
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--probe")
        {
            RunProbeAndExit(e.Args[1]);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--export-preview")
        {
            RunExportPreviewAndExit(e.Args[1]);
            return;
        }

        _singleInstanceMutex = new Mutex(true, "ThermoPulse_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _configService = new ConfigService();
        _config = _configService.Load();
        _history = new ThermalHistoryBuffer(capacity: 300);
        _processSampler = new ProcessCpuSampler();
        _spikeLogger = new SpikeLogger();
        _powerPlanService = new PowerPlanService();
        _thermalProvider = new LibreHardwareThermalProvider();
        _thermalGuard = new AutoThermalGuard();
        _metricsServer = new MetricsHttpServer();
        if (_config.MetricsServerEnabled)
        {
            _metricsServer.Start(_config.MetricsServerPort);
        }
        _powerPlans = _powerPlanService.GetPlans();
        _maxCpuPercent = _powerPlanService.GetMaxProcessorStatePercent();
        _lastPowerPlanRefreshUtc = DateTime.UtcNow;
        _autoStartEnabled = AutoStartService.IsEnabled();
        ThemeService.ApplyToApplicationResources(ThemeService.GetPalette(_config.ThemeMode));

        InitializeWindows();
        InitializeTrayIcon();
        InitializeHotkeys();

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Clamp(_config.PollIntervalMs, 500, 5000))
        };
        _pollTimer.Tick += async (_, _) => await PollOnceAsync();
        _pollTimer.Start();

        _ = PollOnceAsync();
    }

    private static void RunJsonStdoutAndExit()
    {
        try
        {
            var cfg = new ThermoPulseConfig();
            var hist = new ThermalHistoryBuffer(10);
            var proc = new ProcessCpuSampler();
            using var provider = new LibreHardwareThermalProvider();
            proc.SampleTopProcesses(5);
            Thread.Sleep(250);
            ThermalSnapshot snap = provider.CaptureSnapshot(cfg, hist, proc);
            string json = System.Text.Json.JsonSerializer.Serialize(
                snap,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            Console.WriteLine(json);
        }
        finally
        {
            Environment.Exit(0);
        }
    }

    private static void RunProbeAndExit(string outputPath)
    {
        try
        {
            var cfg = new ThermoPulseConfig();
            var hist = new ThermalHistoryBuffer(10);
            var proc = new ProcessCpuSampler();
            using var provider = new LibreHardwareThermalProvider();
            proc.SampleTopProcesses(5);
            Thread.Sleep(250);
            ThermalSnapshot snap = provider.CaptureSnapshot(cfg, hist, proc);
            string json = System.Text.Json.JsonSerializer.Serialize(
                snap,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            System.IO.File.WriteAllText(outputPath, json);
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(outputPath, ex.ToString());
        }
        finally
        {
            Environment.Exit(0);
        }
    }

    private static void RunExportPreviewAndExit(string outputDir)
    {
        try
        {
            var cfg = new ThermoPulseConfig { Language = "en", ThemeMode = "Dark" };
            var hist = new ThermalHistoryBuffer(300);
            var proc = new ProcessCpuSampler();
            var powerSvc = new PowerPlanService();
            using var provider = new LibreHardwareThermalProvider();

            proc.SampleTopProcesses(5);
            Thread.Sleep(250);
            ThermalSnapshot snap = provider.CaptureSnapshot(cfg, hist, proc);

            for (int i = 0; i < 36; i++)
            {
                Thread.Sleep(100);
                snap = provider.CaptureSnapshot(cfg, hist, proc);
            }

            var plans = powerSvc.GetPlans();
            int? maxCpu = powerSvc.GetMaxProcessorStatePercent();
            bool autoStart = AutoStartService.IsEnabled();

            var flyout = new FlyoutWindow();
            flyout.ExportShowcasePngs(outputDir, snap, hist.GetSamples(), cfg, plans, autoStart, maxCpu);
            flyout.Close();

            var pill = new TaskbarPillWindow();
            pill.ExportShowcasePng(System.IO.Path.Combine(outputDir, "taskbar-pill.png"), snap, hist.GetSamples());
            pill.Close();

            var hud = new HudOverlayWindow();
            hud.ExportShowcasePng(System.IO.Path.Combine(outputDir, "hud-osd.png"), snap);
            hud.Close();

            ExportTrayStylesPng(System.IO.Path.Combine(outputDir, "tray-styles.png"));
            ExportSocialPreviewPng(outputDir);
        }
        finally
        {
            Environment.Exit(0);
        }
    }

    private static void ExportSocialPreviewPng(string outputDir)
    {
        string overviewPath = System.IO.Path.Combine(outputDir, "flyout-overview.png");
        string iconsPath = System.IO.Path.Combine(outputDir, "flyout-icons.png");
        string pillPath = System.IO.Path.Combine(outputDir, "taskbar-pill.png");
        string trayPath = System.IO.Path.Combine(outputDir, "tray-styles.png");
        string appIconPath = System.IO.Path.Combine(outputDir, "icon.png");

        using var canvas = new Bitmap(1280, 640, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(canvas);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(255, 11, 15, 23));

        if (System.IO.File.Exists(appIconPath))
        {
            using var iconImg = new Bitmap(appIconPath);
            g.DrawImage(iconImg, 64, 72, 72, 72);
        }

        using var titleFont = new Font("Segoe UI", 44, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        using var subFont = new Font("Segoe UI", 20, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel);
        using var metaFont = new Font("Consolas", 14, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel);
        using var whiteBrush = new SolidBrush(Color.FromArgb(255, 248, 250, 252));
        using var mutedBrush = new SolidBrush(Color.FromArgb(255, 148, 163, 184));
        using var subtleBrush = new SolidBrush(Color.FromArgb(255, 100, 116, 139));

        g.DrawString("ThermoPulse", titleFont, whiteBrush, 152, 76);
        g.DrawString("Windows 11 CPU, GPU & NVMe thermal\nmonitor in the taskbar · Powered by PawnIO", subFont, mutedBrush, 64, 174);

        if (System.IO.File.Exists(pillPath))
        {
            using var pillImg = new Bitmap(pillPath);
            int targetW = 240;
            int targetH = (int)Math.Round(targetW * (double)pillImg.Height / pillImg.Width);
            g.DrawImage(pillImg, 64, 272, targetW, targetH);
        }

        if (System.IO.File.Exists(trayPath))
        {
            using var trayImg = new Bitmap(trayPath);
            int targetW = 360;
            int targetH = (int)Math.Round(targetW * (double)trayImg.Height / trayImg.Width);
            g.DrawImage(trayImg, 64, 348, targetW, targetH);
        }

        g.DrawString("C# / .NET 10 · Auto-Guard · Prometheus · MIT", metaFont, subtleBrush, 64, 562);

        if (System.IO.File.Exists(iconsPath))
        {
            using var iconsImg = new Bitmap(iconsPath);
            int h = 470;
            int w = (int)Math.Round(h * (double)iconsImg.Width / iconsImg.Height);
            g.DrawImage(iconsImg, 932, 96, w, h);
        }

        if (System.IO.File.Exists(overviewPath))
        {
            using var overviewImg = new Bitmap(overviewPath);
            int h = 528;
            int w = (int)Math.Round(h * (double)overviewImg.Width / overviewImg.Height);
            g.DrawImage(overviewImg, 578, 56, w, h);
        }

        canvas.Save(System.IO.Path.Combine(outputDir, "social-preview.png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    private static void ExportTrayStylesPng(string filePath)
    {
        const int cell = 64;
        const int gap = 18;
        var styles = new (string Style, float Temp, ThermalZone Zone)[]
        {
            ("Badge", 54f, ThermalZone.Cool),
            ("Minimal", 74f, ThermalZone.Warm),
            ("Arc", 88f, ThermalZone.Critical),
            ("Pill", 62f, ThermalZone.Cool),
            ("Thermometer", 82f, ThermalZone.Hot)
        };

        int width = styles.Length * cell + (styles.Length - 1) * gap + 24;
        int height = cell + 24;

        using var sheet = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(255, 11, 15, 23));

        for (int i = 0; i < styles.Length; i++)
        {
            var (style, temp, zone) = styles[i];
            var opts = new TrayIconRenderOptions(Style: style);
            using Bitmap iconBmp = TrayIconRenderer.RenderBitmap(temp, zone, isDarkTaskbar: true, cell, opts);
            g.DrawImage(iconBmp, 12 + i * (cell + gap), 12, cell, cell);
        }

        sheet.Save(filePath, System.Drawing.Imaging.ImageFormat.Png);
    }

    private void InitializeWindows()
    {
        string lang = LocalizationService.ResolveLanguage(_config.Language);

        _flyout = new FlyoutWindow();
        _flyout.TogglePillRequested += (_, _) => SetPillEnabled(!_config.ShowTaskbarPill);
        _flyout.PillPlacementRequested += (_, placement) => SetPillPlacement(placement);
        _flyout.PillDensityRequested += (_, density) => SetPillDensity(density);
        _flyout.ToggleHudRequested += (_, _) => SetHudEnabled(!_config.ShowHudOverlay);
        _flyout.ToggleHudLockRequested += (_, _) => ToggleHudLock();
        _flyout.ToggleAutoStartRequested += (_, _) => ToggleAutoStart();
        _flyout.ThemeChangeRequested += (_, theme) => SetThemeMode(theme);
        _flyout.CycleLanguageRequested += (_, _) => CycleLanguage();
        _flyout.TrayStyleChangeRequested += (_, style) => SetTrayIconStyle(style);
        _flyout.TrayColorModeRequested += (_, mode) => SetTrayColorMode(mode);
        _flyout.TrayCustomHexRequested += (_, hex) => SetTrayCustomHex(hex);
        _flyout.TrayFontRequested += (_, font) => SetTrayFontFamily(font);
        _flyout.ToggleTrayDegreeRequested += (_, _) => ToggleTrayDegree();
        _flyout.ToggleTrayAccentBarRequested += (_, _) => ToggleTrayAccentBar();
        _flyout.CustomAppIconRequested += (_, path) => SetCustomAppIcon(path);
        _flyout.ResetIconStudioRequested += (_, _) => ResetIconStudio();
        _flyout.AdjustThresholdRequested += (_, delta) => AdjustAlertThreshold(delta);
        _flyout.PollIntervalRequested += (_, ms) => SetPollInterval(ms);
        _flyout.TogglePowerPlanRequested += (_, _) => TogglePowerPlan();
        _flyout.SetCpuCapRequested += (_, pct) => SetMaxCpuPercent(pct);
        _flyout.ToggleAutoGuardRequested += (_, _) => ToggleAutoGuard();
        _flyout.ApplyIconPresetRequested += (_, preset) => ApplyIconPreset(preset);
        _flyout.ToggleMetricsServerRequested += (_, _) => ToggleMetricsServer();
        _flyout.OpenMetricsRequested += (_, _) => OpenMetricsEndpoint();
        _flyout.ExportBundleRequested += (_, _) => ExportDiagnosticsBundle();
        _flyout.ResetStatsRequested += (_, _) => ResetSessionStats();
        _flyout.OpenLogsRequested += (_, _) => OpenLogsFolder();
        _flyout.ExportReportRequested += (_, _) => ExportAndOpenHtmlReport();
        _flyout.ProcessActionCompleted += async (_, _) => await PollOnceAsync();
        _flyout.QuitRequested += (_, _) => ExitApplication();

        _pill = new TaskbarPillWindow();
        _pill.PillClicked += (_, _) => ToggleFlyout();
        _pill.PlacementChangeRequested += (_, placement) => SetPillPlacement(placement);
        _pill.HidePillRequested += (_, _) => SetPillEnabled(false);
        _pill.SetEnabled(
            _config.ShowTaskbarPill,
            _config.PillPlacement,
            _latestSnapshot,
            _history.GetSamples(),
            lang,
            _config.ThemeMode,
            _config.PillDensity,
            TrayIconRenderOptions.FromConfig(_config));

        _hud = new HudOverlayWindow();
        _hud.PositionSaved += (_, pos) =>
        {
            _config.HudLeft = pos.Left;
            _config.HudTop = pos.Top;
            _configService.Save(_config);
        };
        _hud.ApplyConfig(_config);
    }

    private void InitializeTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();

        _openMenuItem = new Forms.ToolStripMenuItem();
        _openMenuItem.Click += (_, _) => ToggleFlyout(forceShow: true);
        menu.Items.Add(_openMenuItem);

        _pillMenuItem = new Forms.ToolStripMenuItem { Checked = _config.ShowTaskbarPill, CheckOnClick = false };
        _pillMenuItem.Click += (_, _) => SetPillEnabled(!_config.ShowTaskbarPill);
        menu.Items.Add(_pillMenuItem);

        _hudMenuItem = new Forms.ToolStripMenuItem { Checked = _config.ShowHudOverlay, CheckOnClick = false };
        _hudMenuItem.Click += (_, _) => SetHudEnabled(!_config.ShowHudOverlay);
        menu.Items.Add(_hudMenuItem);

        _hudLockMenuItem = new Forms.ToolStripMenuItem { Checked = _config.HudLocked, CheckOnClick = false };
        _hudLockMenuItem.Click += (_, _) => ToggleHudLock();
        menu.Items.Add(_hudLockMenuItem);

        _alertMenuItem = new Forms.ToolStripMenuItem { Checked = _config.AlertsEnabled, CheckOnClick = false };
        _alertMenuItem.Click += (_, _) =>
        {
            _config.AlertsEnabled = !_config.AlertsEnabled;
            _alertMenuItem.Checked = _config.AlertsEnabled;
            _configService.Save(_config);
        };
        menu.Items.Add(_alertMenuItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        _resetMenuItem = new Forms.ToolStripMenuItem();
        _resetMenuItem.Click += (_, _) => ResetSessionStats();
        menu.Items.Add(_resetMenuItem);

        _logsMenuItem = new Forms.ToolStripMenuItem();
        _logsMenuItem.Click += (_, _) => OpenLogsFolder();
        menu.Items.Add(_logsMenuItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        _quitMenuItem = new Forms.ToolStripMenuItem();
        _quitMenuItem.Click += (_, _) => ExitApplication();
        menu.Items.Add(_quitMenuItem);

        RefreshTrayMenuLocalization();

        int iconSize = NativeMethods.GetSmallTrayIconSize();
        bool darkTaskbar = NativeMethods.IsSystemTaskbarDark();
        _currentTrayIcon = TrayIconRenderer.TryLoadCustomIcon(_config.CustomAppIconPath, iconSize)
            ?? TrayIconRenderer.CreateIcon(null, ThermalZone.Unknown, darkTaskbar, iconSize, TrayIconRenderOptions.FromConfig(_config));

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _currentTrayIcon,
            Text = "ThermoPulse",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                ToggleFlyout();
            }
        };
    }

    private void InitializeHotkeys()
    {
        if (!_config.HotkeysEnabled)
        {
            return;
        }

        var parameters = new HwndSourceParameters("ThermoPulseHotkeyHost")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };

        _hotkeySource = new HwndSource(parameters);
        _hotkeySource.AddHook(HotkeyWndProc);

        NativeMethods.RegisterHotKey(_hotkeySource.Handle, HotkeyFlyoutId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, VkT);
        NativeMethods.RegisterHotKey(_hotkeySource.Handle, HotkeyHudId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, VkH);
    }

    private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == HotkeyFlyoutId)
            {
                ToggleFlyout();
                handled = true;
            }
            else if (id == HotkeyHudId)
            {
                SetHudEnabled(!_config.ShowHudOverlay);
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void RefreshTrayMenuLocalization()
    {
        string lang = LocalizationService.ResolveLanguage(_config.Language);
        _openMenuItem.Text = LocalizationService.Get("Tray.OpenDashboard", lang);
        _pillMenuItem.Text = LocalizationService.Get("Tray.ShowPill", lang);
        _hudMenuItem.Text = LocalizationService.Get("Tray.ShowHud", lang);
        _hudLockMenuItem.Text = LocalizationService.Get("Tray.LockHud", lang);
        _alertMenuItem.Text = LocalizationService.Format("Tray.Alerts", lang, $"{_config.CriticalThresholdC:0}");
        _resetMenuItem.Text = LocalizationService.Get("Tray.Reset", lang);
        _logsMenuItem.Text = LocalizationService.Get("Tray.OpenLogs", lang);
        _quitMenuItem.Text = LocalizationService.Get("Tray.Quit", lang);
    }

    private async Task PollOnceAsync()
    {
        if (_isPolling)
        {
            return;
        }

        _isPolling = true;
        try
        {
            ThermalSnapshot snapshot = await Task.Run(() =>
                _thermalProvider.CaptureSnapshot(_config, _history, _processSampler));

            _latestSnapshot = snapshot;
            _spikeLogger.TryLogSpike(snapshot, _config);

            if ((DateTime.UtcNow - _lastPowerPlanRefreshUtc).TotalSeconds >= 10)
            {
                _powerPlans = await Task.Run(() => _powerPlanService.GetPlans());
                _maxCpuPercent = await Task.Run(() => _powerPlanService.GetMaxProcessorStatePercent());
                _lastPowerPlanRefreshUtc = DateTime.UtcNow;
            }

            ThermalGuardDecision guardDecision = _thermalGuard.Evaluate(snapshot, _config);
            if (guardDecision.Changed && guardDecision.RecommendedMaxCpuPercent is int targetCap)
            {
                await Task.Run(() => _powerPlanService.SetMaxProcessorStatePercent(targetCap));
                _maxCpuPercent = await Task.Run(() => _powerPlanService.GetMaxProcessorStatePercent());
            }

            _metricsServer.UpdateState(snapshot, _maxCpuPercent, _thermalGuard.CurrentState != GuardState.Idle);

            if (!_initialTrimDone)
            {
                _initialTrimDone = true;
                GC.Collect(1, GCCollectionMode.Optimized);
            }

            UpdateTrayIcon(snapshot);
            MaybeSendThermalAlert(snapshot);

            string lang = LocalizationService.ResolveLanguage(_config.Language);
            IReadOnlyList<ThermalSample> samples = _history.GetSamples();
            if (_config.ShowTaskbarPill)
            {
                _pill.UpdateTelemetry(
                    snapshot,
                    samples,
                    _config.PillPlacement,
                    lang,
                    _config.ThemeMode,
                    _config.PillDensity,
                    TrayIconRenderOptions.FromConfig(_config));
            }

            if (_config.ShowHudOverlay)
            {
                _hud.UpdateTelemetry(snapshot, _config.ThemeMode);
            }

            if (_flyout.IsVisible)
            {
                _flyout.UpdateView(snapshot, samples, _config, _powerPlans, _autoStartEnabled, _maxCpuPercent);
            }
        }
        catch (Exception ex)
        {
            if (_notifyIcon is not null)
            {
                _notifyIcon.Text = TruncateTooltip($"ThermoPulse: {ex.Message}");
            }
        }
        finally
        {
            _isPolling = false;
        }
    }

    private void UpdateTrayIcon(ThermalSnapshot snapshot)
    {
        if (_notifyIcon is null)
        {
            return;
        }

        int iconSize = NativeMethods.GetSmallTrayIconSize();
        bool dark = NativeMethods.IsSystemTaskbarDark();
        TrayIconRenderOptions options = TrayIconRenderOptions.FromConfig(_config);
        Icon? customFallback = !snapshot.PackageTempC.HasValue || !snapshot.SensorAvailable
            ? TrayIconRenderer.TryLoadCustomIcon(_config.CustomAppIconPath, iconSize)
            : null;
        Icon nextIcon = customFallback
            ?? TrayIconRenderer.CreateIcon(snapshot.PackageTempC, snapshot.Zone, dark, iconSize, options);

        Icon? oldIcon = _currentTrayIcon;
        _currentTrayIcon = nextIcon;
        _notifyIcon.Icon = nextIcon;
        oldIcon?.Dispose();

        string tooltip = snapshot.PackageTempC.HasValue
            ? BuildTooltip(snapshot)
            : "ThermoPulse — Click for sensor status";
        _notifyIcon.Text = TruncateTooltip(tooltip);
    }

    private static string BuildTooltip(ThermalSnapshot s)
    {
        var parts = new List<string> { $"CPU {MathF.Round(s.PackageTempC!.Value):0}°C" };
        if (s.MaxSessionTempC.HasValue) parts.Add($"Max {MathF.Round(s.MaxSessionTempC.Value):0}°C");
        if (s.PackagePowerWatts.HasValue && s.SensorAvailable) parts.Add($"{s.PackagePowerWatts.Value:0}W");
        if (s.GpuTempC.HasValue) parts.Add($"GPU {MathF.Round(s.GpuTempC.Value):0}°C");
        return string.Join(" · ", parts);
    }

    private static string TruncateTooltip(string text) =>
        text.Length <= 63 ? text : text[..60] + "...";

    private void MaybeSendThermalAlert(ThermalSnapshot snapshot)
    {
        if (!_config.AlertsEnabled || !snapshot.PackageTempC.HasValue || _notifyIcon is null)
        {
            return;
        }

        if (snapshot.PackageTempC.Value < _config.CriticalThresholdC)
        {
            return;
        }

        if ((snapshot.TimestampUtc - _lastAlertUtc).TotalSeconds < _config.AlertCooldownSeconds)
        {
            return;
        }

        _lastAlertUtc = snapshot.TimestampUtc;
        string culprit = snapshot.TopProcesses.FirstOrDefault() is { } top
            ? $" · {top.Name} ({top.CpuPercent:0.0}%)"
            : string.Empty;

        _notifyIcon.ShowBalloonTip(
            4000,
            $"CPU {snapshot.PackageTempC.Value:0}°C",
            $"Threshold {_config.CriticalThresholdC:0}°C exceeded{culprit}",
            Forms.ToolTipIcon.Warning);
    }

    private void ToggleFlyout(bool forceShow = false)
    {
        if (_flyout.IsVisible && !forceShow)
        {
            _flyout.Hide();
            return;
        }

        _powerPlans = _powerPlanService.GetPlans();
        _maxCpuPercent = _powerPlanService.GetMaxProcessorStatePercent();
        _lastPowerPlanRefreshUtc = DateTime.UtcNow;
        _autoStartEnabled = AutoStartService.IsEnabled();
        ThemeService.ApplyToApplicationResources(ThemeService.GetPalette(_config.ThemeMode));

        if (_latestSnapshot is not null)
        {
            _flyout.UpdateView(_latestSnapshot, _history.GetSamples(), _config, _powerPlans, _autoStartEnabled, _maxCpuPercent);
        }

        _flyout.ShowNearTray();
    }

    private void SetPillEnabled(bool enabled)
    {
        if (_config.ShowTaskbarPill == enabled)
        {
            return;
        }

        _config.ShowTaskbarPill = enabled;
        _pillMenuItem.Checked = enabled;
        _configService.Save(_config);

        string lang = LocalizationService.ResolveLanguage(_config.Language);
        IReadOnlyList<ThermalSample> samples = _history.GetSamples();
        _pill.SetEnabled(
            enabled,
            _config.PillPlacement,
            _latestSnapshot,
            samples,
            lang,
            _config.ThemeMode,
            _config.PillDensity,
            TrayIconRenderOptions.FromConfig(_config));
        RefreshFlyoutIfVisible();
    }

    private void SetPillPlacement(string placement)
    {
        _config.PillPlacement = placement;
        _configService.Save(_config);

        string lang = LocalizationService.ResolveLanguage(_config.Language);
        if (_config.ShowTaskbarPill && _latestSnapshot is not null)
        {
            _pill.UpdateTelemetry(
                _latestSnapshot,
                _history.GetSamples(),
                _config.PillPlacement,
                lang,
                _config.ThemeMode,
                _config.PillDensity,
                TrayIconRenderOptions.FromConfig(_config));
        }

        RefreshFlyoutIfVisible();
    }

    private void SetPillDensity(string density)
    {
        _config.PillDensity = density;
        _configService.Save(_config);

        string lang = LocalizationService.ResolveLanguage(_config.Language);
        if (_config.ShowTaskbarPill && _latestSnapshot is not null)
        {
            _pill.UpdateTelemetry(
                _latestSnapshot,
                _history.GetSamples(),
                _config.PillPlacement,
                lang,
                _config.ThemeMode,
                _config.PillDensity,
                TrayIconRenderOptions.FromConfig(_config));
        }

        RefreshFlyoutIfVisible();
    }

    private void SetHudEnabled(bool enabled)
    {
        _config.ShowHudOverlay = enabled;
        _hudMenuItem.Checked = enabled;
        _configService.Save(_config);
        _hud.ApplyConfig(_config);
        if (enabled && _latestSnapshot is not null)
        {
            _hud.UpdateTelemetry(_latestSnapshot, _config.ThemeMode);
        }
        RefreshFlyoutIfVisible();
    }

    private void ToggleHudLock()
    {
        _config.HudLocked = !_config.HudLocked;
        _hudLockMenuItem.Checked = _config.HudLocked;
        _configService.Save(_config);
        _hud.ApplyConfig(_config);
        RefreshFlyoutIfVisible();
    }

    private void SetThemeMode(string themeMode)
    {
        _config.ThemeMode = themeMode;
        _configService.Save(_config);
        ThemeService.ApplyToApplicationResources(ThemeService.GetPalette(themeMode));

        string lang = LocalizationService.ResolveLanguage(_config.Language);
        if (_config.ShowTaskbarPill && _latestSnapshot is not null)
        {
            _pill.UpdateTelemetry(
                _latestSnapshot,
                _history.GetSamples(),
                _config.PillPlacement,
                lang,
                _config.ThemeMode,
                _config.PillDensity,
                TrayIconRenderOptions.FromConfig(_config));
        }
        if (_config.ShowHudOverlay && _latestSnapshot is not null)
        {
            _hud.UpdateTelemetry(_latestSnapshot, _config.ThemeMode);
        }
        RefreshFlyoutIfVisible();
    }

    private void CycleLanguage()
    {
        _config.Language = _config.Language switch
        {
            "Auto" => "fr",
            "fr" => "en",
            _ => "Auto"
        };
        _configService.Save(_config);
        RefreshTrayMenuLocalization();
        RefreshFlyoutIfVisible();
    }

    private void SetTrayIconStyle(string style)
    {
        _config.TrayIconStyle = style;
        ApplyIconStudioChanges();
    }

    private void SetTrayColorMode(string mode)
    {
        _config.TrayColorMode = mode;
        ApplyIconStudioChanges();
    }

    private void SetTrayCustomHex(string hex)
    {
        _config.TrayColorMode = "Custom";
        _config.TrayCustomHexColor = TrayIconRenderer.NormalizeHexOrDefault(hex);
        ApplyIconStudioChanges();
    }

    private void SetTrayFontFamily(string fontFamily)
    {
        _config.TrayFontFamily = fontFamily;
        ApplyIconStudioChanges();
    }

    private void ToggleTrayDegree()
    {
        _config.TrayShowDegree = !_config.TrayShowDegree;
        ApplyIconStudioChanges();
    }

    private void ToggleTrayAccentBar()
    {
        _config.TrayShowAccentBar = !_config.TrayShowAccentBar;
        ApplyIconStudioChanges();
    }

    private void SetCustomAppIcon(string? filePath)
    {
        _config.CustomAppIconPath = string.IsNullOrWhiteSpace(filePath) ? null : filePath;
        ApplyIconStudioChanges();
    }

    private void ResetIconStudio()
    {
        _config.TrayIconStyle = "Badge";
        _config.TrayColorMode = "Auto";
        _config.TrayCustomHexColor = "#38BDF8";
        _config.TrayFontFamily = "Segoe UI";
        _config.TrayShowDegree = false;
        _config.TrayShowAccentBar = true;
        _config.PillDensity = "Standard";
        _config.CustomAppIconPath = null;
        ApplyIconStudioChanges();
    }

    private void ApplyIconStudioChanges()
    {
        _configService.Save(_config);
        if (_latestSnapshot is not null)
        {
            UpdateTrayIcon(_latestSnapshot);
            if (_config.ShowTaskbarPill)
            {
                string lang = LocalizationService.ResolveLanguage(_config.Language);
                _pill.UpdateTelemetry(
                    _latestSnapshot,
                    _history.GetSamples(),
                    _config.PillPlacement,
                    lang,
                    _config.ThemeMode,
                    _config.PillDensity,
                    TrayIconRenderOptions.FromConfig(_config));
            }
        }
        RefreshFlyoutIfVisible();
    }

    private void ToggleAutoStart()
    {
        bool target = !_autoStartEnabled;
        if (AutoStartService.SetEnabled(target))
        {
            _autoStartEnabled = AutoStartService.IsEnabled();
            RefreshFlyoutIfVisible();
        }
    }

    private void SetPollInterval(int intervalMs)
    {
        int clamped = Math.Clamp(intervalMs, 500, 5000);
        _config.PollIntervalMs = clamped;
        _configService.Save(_config);
        _pollTimer.Interval = TimeSpan.FromMilliseconds(clamped);
        RefreshFlyoutIfVisible();
    }

    private void TogglePowerPlan()
    {
        IReadOnlyList<PowerPlanInfo> plans = _powerPlanService.GetPlans();
        if (plans.Count < 2)
        {
            return;
        }

        PowerPlanInfo? active = plans.FirstOrDefault(p => p.IsActive);
        bool isQuiet = active is not null &&
            (active.Name.Contains("Quiet", StringComparison.OrdinalIgnoreCase) ||
             active.Name.Contains("Éco", StringComparison.OrdinalIgnoreCase) ||
             active.Name.Contains("Power saver", StringComparison.OrdinalIgnoreCase));

        PowerPlanInfo? target = isQuiet
            ? plans.FirstOrDefault(p => !p.IsActive &&
                (p.Name.Contains("normale", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Contains("Balanced", StringComparison.OrdinalIgnoreCase)))
              ?? plans.FirstOrDefault(p => !p.IsActive)
            : plans.FirstOrDefault(p => !p.IsActive &&
                (p.Name.Contains("Quiet", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Contains("Éco", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Contains("Power saver", StringComparison.OrdinalIgnoreCase)))
              ?? plans.FirstOrDefault(p => !p.IsActive);

        if (target is not null && _powerPlanService.SetActivePlan(target.Guid))
        {
            _powerPlans = _powerPlanService.GetPlans();
            _maxCpuPercent = _powerPlanService.GetMaxProcessorStatePercent();
            _lastPowerPlanRefreshUtc = DateTime.UtcNow;
            RefreshFlyoutIfVisible();
        }
    }

    private void SetMaxCpuPercent(int percent)
    {
        if (_powerPlanService.SetMaxProcessorStatePercent(percent))
        {
            _maxCpuPercent = _powerPlanService.GetMaxProcessorStatePercent();
            RefreshFlyoutIfVisible();
        }
    }

    private void ExportAndOpenHtmlReport()
    {
        if (_latestSnapshot is null)
        {
            return;
        }

        string reportPath = ThermalReportExporter.ExportToFile(
            _latestSnapshot,
            _history.GetSamples(),
            _config,
            DateTime.UtcNow - _sessionStartUtc);

        Process.Start(new ProcessStartInfo
        {
            FileName = reportPath,
            UseShellExecute = true
        });
    }

    private void ToggleAutoGuard()
    {
        _config.AutoTurboGuardEnabled = !_config.AutoTurboGuardEnabled;
        if (!_config.AutoTurboGuardEnabled)
        {
            _thermalGuard.Reset();
        }
        _configService.Save(_config);
        RefreshFlyoutIfVisible();
    }

    private void ApplyIconPreset(string preset)
    {
        switch (preset)
        {
            case "Obsidian":
                _config.TrayIconStyle = "Badge";
                _config.TrayColorMode = "Auto";
                _config.TrayFontFamily = "Segoe UI";
                _config.TrayShowDegree = false;
                _config.TrayShowAccentBar = true;
                break;
            case "Cyan":
                _config.TrayIconStyle = "Arc";
                _config.TrayColorMode = "Custom";
                _config.TrayCustomHexColor = "#38BDF8";
                _config.TrayFontFamily = "Consolas";
                _config.TrayShowDegree = true;
                _config.TrayShowAccentBar = true;
                break;
            case "Flame":
                _config.TrayIconStyle = "Pill";
                _config.TrayColorMode = "Custom";
                _config.TrayCustomHexColor = "#FB7185";
                _config.TrayFontFamily = "Segoe UI";
                _config.TrayShowDegree = true;
                _config.TrayShowAccentBar = true;
                break;
            case "Thermo":
                _config.TrayIconStyle = "Thermometer";
                _config.TrayColorMode = "Auto";
                _config.TrayFontFamily = "Impact";
                _config.TrayShowDegree = false;
                _config.TrayShowAccentBar = true;
                break;
        }
        ApplyIconStudioChanges();
    }

    private void ToggleMetricsServer()
    {
        _config.MetricsServerEnabled = !_config.MetricsServerEnabled;
        if (_config.MetricsServerEnabled)
        {
            _metricsServer.Start(_config.MetricsServerPort);
            _metricsServer.UpdateState(_latestSnapshot, _maxCpuPercent, _thermalGuard.CurrentState != GuardState.Idle);
        }
        else
        {
            _metricsServer.Stop();
        }
        _configService.Save(_config);
        RefreshFlyoutIfVisible();
    }

    private void OpenMetricsEndpoint()
    {
        int port = _metricsServer.IsRunning ? _metricsServer.BoundPort : _config.MetricsServerPort;
        Process.Start(new ProcessStartInfo
        {
            FileName = $"http://127.0.0.1:{port}/metrics",
            UseShellExecute = true
        });
    }

    private void ExportDiagnosticsBundle()
    {
        if (_latestSnapshot is null)
        {
            return;
        }

        string zipPath = DiagnosticsBundleExporter.ExportBundle(
            _latestSnapshot,
            _history.GetSamples(),
            _config,
            DateTime.UtcNow - _sessionStartUtc,
            _spikeLogger.LogDirectory);

        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{zipPath}\"",
            UseShellExecute = true
        });
    }

    private void AdjustAlertThreshold(int delta)
    {
        _config.CriticalThresholdC = Math.Clamp(_config.CriticalThresholdC + delta, 70f, 98f);
        RefreshTrayMenuLocalization();
        _configService.Save(_config);
        RefreshFlyoutIfVisible();
    }

    private void ResetSessionStats()
    {
        _history.ResetStats();
        RefreshFlyoutIfVisible();
    }

    private void RefreshFlyoutIfVisible()
    {
        if (_flyout.IsVisible && _latestSnapshot is not null)
        {
            _flyout.UpdateView(_latestSnapshot, _history.GetSamples(), _config, _powerPlans, _autoStartEnabled, _maxCpuPercent);
        }
    }

    private void OpenLogsFolder()
    {
        if (_latestSnapshot is not null)
        {
            _spikeLogger.TryLogSpike(_latestSnapshot, _config, force: true);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = _spikeLogger.LogDirectory,
            UseShellExecute = true
        });
    }

    private void ExitApplication()
    {
        _pollTimer?.Stop();

        if (_hotkeySource is not null)
        {
            NativeMethods.UnregisterHotKey(_hotkeySource.Handle, HotkeyFlyoutId);
            NativeMethods.UnregisterHotKey(_hotkeySource.Handle, HotkeyHudId);
            _hotkeySource.Dispose();
            _hotkeySource = null;
        }

        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        _currentTrayIcon?.Dispose();
        _currentTrayIcon = null;

        _hud?.Close();
        _pill?.Close();
        _flyout?.Close();
        _metricsServer?.Dispose();
        _thermalProvider?.Dispose();
        _singleInstanceMutex?.Dispose();

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _metricsServer?.Dispose();
        _thermalProvider?.Dispose();
        base.OnExit(e);
    }
}
