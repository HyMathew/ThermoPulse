using System.Diagnostics;
using System.Drawing;
using System.Windows;
using System.Windows.Threading;
using ThermoPulse.App.Interop;
using ThermoPulse.App.Rendering;
using ThermoPulse.App.Views;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;
using Forms = System.Windows.Forms;

namespace ThermoPulse.App;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private Forms.NotifyIcon? _notifyIcon;
    private Icon? _currentTrayIcon;

    private ConfigService _configService = null!;
    private ThermoPulseConfig _config = null!;
    private ThermalHistoryBuffer _history = null!;
    private ProcessCpuSampler _processSampler = null!;
    private SpikeLogger _spikeLogger = null!;
    private PowerPlanService _powerPlanService = null!;
    private IThermalProvider _thermalProvider = null!;

    private FlyoutWindow _flyout = null!;
    private TaskbarPillWindow _pill = null!;
    private DispatcherTimer _pollTimer = null!;

    private Forms.ToolStripMenuItem _pillMenuItem = null!;
    private Forms.ToolStripMenuItem _alertMenuItem = null!;

    private bool _isPolling;
    private DateTime _lastAlertUtc = DateTime.MinValue;
    private DateTime _lastPowerPlanRefreshUtc = DateTime.MinValue;
    private bool _autoStartEnabled;
    private ThermalSnapshot? _latestSnapshot;
    private IReadOnlyList<PowerPlanInfo> _powerPlans = Array.Empty<PowerPlanInfo>();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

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
        _powerPlans = _powerPlanService.GetPlans();
        _lastPowerPlanRefreshUtc = DateTime.UtcNow;
        _autoStartEnabled = AutoStartService.IsEnabled();

        InitializeWindows();
        InitializeTrayIcon();

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Clamp(_config.PollIntervalMs, 500, 5000))
        };
        _pollTimer.Tick += async (_, _) => await PollOnceAsync();
        _pollTimer.Start();

        _ = PollOnceAsync();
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
            var cfg = new ThermoPulseConfig();
            var hist = new ThermalHistoryBuffer(300);
            var proc = new ProcessCpuSampler();
            var powerSvc = new PowerPlanService();
            using var provider = new LibreHardwareThermalProvider();

            proc.SampleTopProcesses(5);
            Thread.Sleep(250);
            ThermalSnapshot snap = provider.CaptureSnapshot(cfg, hist, proc);

            // Sample several real ticks so the sparkline reflects actual thermal readings.
            for (int i = 0; i < 36; i++)
            {
                Thread.Sleep(120);
                snap = provider.CaptureSnapshot(cfg, hist, proc);
            }

            var plans = powerSvc.GetPlans();
            bool autoStart = AutoStartService.IsEnabled();

            var flyout = new FlyoutWindow();
            flyout.ExportShowcasePngs(outputDir, snap, hist.GetSamples(), cfg, plans, autoStart);
            flyout.Close();

            var pill = new TaskbarPillWindow();
            pill.ExportShowcasePng(System.IO.Path.Combine(outputDir, "taskbar-pill.png"), snap, hist.GetSamples());
            pill.Close();
        }
        finally
        {
            Environment.Exit(0);
        }
    }

    private void InitializeWindows()
    {
        _flyout = new FlyoutWindow();
        _flyout.TogglePillRequested += (_, _) => SetPillEnabled(!_config.ShowTaskbarPill);
        _flyout.PillPlacementRequested += (_, placement) => SetPillPlacement(placement);
        _flyout.ToggleAutoStartRequested += (_, _) => ToggleAutoStart();
        _flyout.AdjustThresholdRequested += (_, delta) => AdjustAlertThreshold(delta);
        _flyout.PollIntervalRequested += (_, ms) => SetPollInterval(ms);
        _flyout.TogglePowerPlanRequested += (_, _) => TogglePowerPlan();
        _flyout.ResetStatsRequested += (_, _) => ResetSessionStats();
        _flyout.OpenLogsRequested += (_, _) => OpenLogsFolder();
        _flyout.QuitRequested += (_, _) => ExitApplication();

        _pill = new TaskbarPillWindow();
        _pill.PillClicked += (_, _) => ToggleFlyout();
        _pill.PlacementChangeRequested += (_, placement) => SetPillPlacement(placement);
        _pill.HidePillRequested += (_, _) => SetPillEnabled(false);

        _pill.SetEnabled(_config.ShowTaskbarPill, _config.PillPlacement, _latestSnapshot, _history.GetSamples());
    }

    private void InitializeTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();

        var openItem = new Forms.ToolStripMenuItem("Ouvrir le tableau de bord");
        openItem.Click += (_, _) => ToggleFlyout(forceShow: true);
        menu.Items.Add(openItem);

        _pillMenuItem = new Forms.ToolStripMenuItem("Afficher la pilule barre des tâches")
        {
            Checked = _config.ShowTaskbarPill,
            CheckOnClick = false
        };
        _pillMenuItem.Click += (_, _) => SetPillEnabled(!_config.ShowTaskbarPill);
        menu.Items.Add(_pillMenuItem);

        _alertMenuItem = new Forms.ToolStripMenuItem($"Alertes actives (≥ {_config.CriticalThresholdC:0}°C)")
        {
            Checked = _config.AlertsEnabled,
            CheckOnClick = false
        };
        _alertMenuItem.Click += (_, _) =>
        {
            _config.AlertsEnabled = !_config.AlertsEnabled;
            _alertMenuItem.Checked = _config.AlertsEnabled;
            _configService.Save(_config);
        };
        menu.Items.Add(_alertMenuItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var resetItem = new Forms.ToolStripMenuItem("Réinitialiser Min / Max / Pics");
        resetItem.Click += (_, _) => ResetSessionStats();
        menu.Items.Add(resetItem);

        var logsItem = new Forms.ToolStripMenuItem("Ouvrir le dossier des logs CSV");
        logsItem.Click += (_, _) => OpenLogsFolder();
        menu.Items.Add(logsItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var quitItem = new Forms.ToolStripMenuItem("Quitter ThermoPulse");
        quitItem.Click += (_, _) => ExitApplication();
        menu.Items.Add(quitItem);

        int iconSize = NativeMethods.GetSmallTrayIconSize();
        _currentTrayIcon = TrayIconRenderer.CreateIcon(null, ThermalZone.Unknown, NativeMethods.IsSystemTaskbarDark(), iconSize);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _currentTrayIcon,
            Text = "ThermoPulse — Initialisation...",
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
                _lastPowerPlanRefreshUtc = DateTime.UtcNow;
            }

            UpdateTrayIcon(snapshot);
            MaybeSendThermalAlert(snapshot);

            IReadOnlyList<ThermalSample> samples = _history.GetSamples();
            if (_config.ShowTaskbarPill)
            {
                _pill.UpdateTelemetry(snapshot, samples, _config.PillPlacement);
            }

            if (_flyout.IsVisible)
            {
                _flyout.UpdateView(snapshot, samples, _config, _powerPlans, _autoStartEnabled);
            }
        }
        catch (Exception ex)
        {
            if (_notifyIcon is not null)
            {
                _notifyIcon.Text = TruncateTooltip($"ThermoPulse — Erreur : {ex.Message}");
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
        Icon nextIcon = TrayIconRenderer.CreateIcon(snapshot.PackageTempC, snapshot.Zone, dark, iconSize);

        Icon? oldIcon = _currentTrayIcon;
        _currentTrayIcon = nextIcon;
        _notifyIcon.Icon = nextIcon;
        oldIcon?.Dispose();

        string tooltip = snapshot.PackageTempC.HasValue
            ? BuildTooltip(snapshot)
            : "ThermoPulse — Sonde CPU indisponible (cliquez pour détails)";
        _notifyIcon.Text = TruncateTooltip(tooltip);
    }

    private static string BuildTooltip(ThermalSnapshot s)
    {
        string temp = $"{MathF.Round(s.PackageTempC!.Value):0}°C";
        string max = s.MaxSessionTempC.HasValue ? $"Max {MathF.Round(s.MaxSessionTempC.Value):0}°C" : "";
        string pwr = s.PackagePowerWatts.HasValue && s.SensorAvailable ? $"{s.PackagePowerWatts.Value:0}W" : "";
        string load = s.CpuLoadPercent.HasValue ? $"{s.CpuLoadPercent.Value:0}%" : "";

        var parts = new List<string> { $"CPU {temp}" };
        if (!string.IsNullOrEmpty(max)) parts.Add(max);
        if (!string.IsNullOrEmpty(pwr)) parts.Add(pwr);
        if (!string.IsNullOrEmpty(load)) parts.Add(load);
        return string.Join(" · ", parts);
    }

    private static string TruncateTooltip(string text)
    {
        return text.Length <= 63 ? text : text[..60] + "...";
    }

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
            ? $" · Processus : {top.Name} ({top.CpuPercent:0.0}%)"
            : string.Empty;

        _notifyIcon.ShowBalloonTip(
            4000,
            $"Alerte température CPU : {snapshot.PackageTempC.Value:0}°C",
            $"Le seuil de {_config.CriticalThresholdC:0}°C est dépassé{culprit}.",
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
        _lastPowerPlanRefreshUtc = DateTime.UtcNow;
        _autoStartEnabled = AutoStartService.IsEnabled();

        if (_latestSnapshot is not null)
        {
            _flyout.UpdateView(_latestSnapshot, _history.GetSamples(), _config, _powerPlans, _autoStartEnabled);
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

        IReadOnlyList<ThermalSample> samples = _history.GetSamples();
        _pill.SetEnabled(enabled, _config.PillPlacement, _latestSnapshot, samples);

        if (_flyout.IsVisible && _latestSnapshot is not null)
        {
            _flyout.UpdateView(_latestSnapshot, samples, _config, _powerPlans, _autoStartEnabled);
        }
    }

    private void SetPillPlacement(string placement)
    {
        _config.PillPlacement = placement;
        _configService.Save(_config);

        IReadOnlyList<ThermalSample> samples = _history.GetSamples();
        if (_config.ShowTaskbarPill && _latestSnapshot is not null)
        {
            _pill.UpdateTelemetry(_latestSnapshot, samples, _config.PillPlacement);
        }

        if (_flyout.IsVisible && _latestSnapshot is not null)
        {
            _flyout.UpdateView(_latestSnapshot, samples, _config, _powerPlans, _autoStartEnabled);
        }
    }

    private void ToggleAutoStart()
    {
        bool target = !_autoStartEnabled;
        if (AutoStartService.SetEnabled(target))
        {
            _autoStartEnabled = AutoStartService.IsEnabled();
            if (_flyout.IsVisible && _latestSnapshot is not null)
            {
                _flyout.UpdateView(_latestSnapshot, _history.GetSamples(), _config, _powerPlans, _autoStartEnabled);
            }
        }
    }

    private void SetPollInterval(int intervalMs)
    {
        int clamped = Math.Clamp(intervalMs, 500, 5000);
        _config.PollIntervalMs = clamped;
        _configService.Save(_config);
        _pollTimer.Interval = TimeSpan.FromMilliseconds(clamped);

        if (_flyout.IsVisible && _latestSnapshot is not null)
        {
            _flyout.UpdateView(_latestSnapshot, _history.GetSamples(), _config, _powerPlans, _autoStartEnabled);
        }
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
            _lastPowerPlanRefreshUtc = DateTime.UtcNow;

            if (_flyout.IsVisible && _latestSnapshot is not null)
            {
                _flyout.UpdateView(_latestSnapshot, _history.GetSamples(), _config, _powerPlans, _autoStartEnabled);
            }
        }
    }

    private void AdjustAlertThreshold(int delta)
    {
        _config.CriticalThresholdC = Math.Clamp(_config.CriticalThresholdC + delta, 70f, 98f);
        _alertMenuItem.Text = $"Alertes actives (≥ {_config.CriticalThresholdC:0}°C)";
        _configService.Save(_config);

        if (_flyout.IsVisible && _latestSnapshot is not null)
        {
            _flyout.UpdateView(_latestSnapshot, _history.GetSamples(), _config, _powerPlans, _autoStartEnabled);
        }
    }

    private void ResetSessionStats()
    {
        _history.ResetStats();
        if (_flyout.IsVisible && _latestSnapshot is not null)
        {
            _flyout.UpdateView(_latestSnapshot, _history.GetSamples(), _config, _powerPlans, _autoStartEnabled);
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

        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        _currentTrayIcon?.Dispose();
        _currentTrayIcon = null;

        _pill?.Close();
        _flyout?.Close();
        _thermalProvider?.Dispose();
        _singleInstanceMutex?.Dispose();

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _thermalProvider?.Dispose();
        base.OnExit(e);
    }
}
