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
}
