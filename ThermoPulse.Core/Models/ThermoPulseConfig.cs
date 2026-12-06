namespace ThermoPulse.Core.Models;

/// <summary>
/// Persistent user configuration for ThermoPulse.
/// </summary>
public sealed class ThermoPulseConfig
{
    public int PollIntervalMs { get; set; } = 1000;
    public float WarmThresholdC { get; set; } = 60f;
    public float HotThresholdC { get; set; } = 80f;
    public float CriticalThresholdC { get; set; } = 88f;
    public bool ShowTaskbarPill { get; set; } = true;
    public bool AlertsEnabled { get; set; } = true;
    public int AlertCooldownSeconds { get; set; } = 60;
    public bool LogSpikesToCsv { get; set; } = true;
    public string PillPlacement { get; set; } = "NearTray";
    public string PillDensity { get; set; } = "Standard";

    public string Language { get; set; } = "Auto";
    public string ThemeMode { get; set; } = "Dark";
    public string TrayIconStyle { get; set; } = "Badge";
    public string TrayColorMode { get; set; } = "Auto";
    public string TrayCustomHexColor { get; set; } = "#38BDF8";
    public string TrayFontFamily { get; set; } = "Segoe UI";
    public bool TrayShowDegree { get; set; } = false;
    public bool TrayShowAccentBar { get; set; } = true;
    public string? CustomAppIconPath { get; set; }

    public bool ShowHudOverlay { get; set; } = false;
    public bool HudLocked { get; set; } = true;
    public double HudLeft { get; set; } = 24.0;
    public double HudTop { get; set; } = 24.0;
    public bool HotkeysEnabled { get; set; } = true;

    public bool AutoTurboGuardEnabled { get; set; } = false;
    public bool MetricsServerEnabled { get; set; } = false;
    public int MetricsServerPort { get; set; } = 9182;
}
