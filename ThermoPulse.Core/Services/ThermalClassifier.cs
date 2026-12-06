using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Color and label metadata associated with a thermal zone.
/// </summary>
public readonly record struct ThermalVisualTheme(
    ThermalZone Zone,
    string Label,
    byte R,
    byte G,
    byte B);

/// <summary>
/// Classifies CPU temperatures into actionable thermal zones and colors.
/// </summary>
public static class ThermalClassifier
{
    public static ThermalZone Classify(float? tempC, ThermoPulseConfig config)
    {
        if (tempC is null || float.IsNaN(tempC.Value) || float.IsInfinity(tempC.Value))
        {
            return ThermalZone.Unknown;
        }

        float t = tempC.Value;
        if (t >= config.CriticalThresholdC)
        {
            return ThermalZone.Critical;
        }
        if (t >= config.HotThresholdC)
        {
            return ThermalZone.Hot;
        }
        if (t >= config.WarmThresholdC)
        {
            return ThermalZone.Warm;
        }
        return ThermalZone.Cool;
    }

    public static ThermalVisualTheme GetVisualTheme(ThermalZone zone, bool isThrottling = false)
    {
        if (isThrottling && zone == ThermalZone.Critical)
        {
            return new ThermalVisualTheme(ThermalZone.Critical, "Throttling", 239, 68, 68);
        }

        return zone switch
        {
            ThermalZone.Cool => new ThermalVisualTheme(ThermalZone.Cool, "Frais", 16, 185, 129),
            ThermalZone.Warm => new ThermalVisualTheme(ThermalZone.Warm, "Modéré", 245, 158, 11),
            ThermalZone.Hot => new ThermalVisualTheme(ThermalZone.Hot, "Chaud", 249, 115, 22),
            ThermalZone.Critical => new ThermalVisualTheme(ThermalZone.Critical, "Critique", 239, 68, 68),
            _ => new ThermalVisualTheme(ThermalZone.Unknown, "Indisponible", 148, 163, 184)
        };
    }
}
