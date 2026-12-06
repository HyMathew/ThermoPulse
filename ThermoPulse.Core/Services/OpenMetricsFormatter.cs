using System.Globalization;
using System.Text;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Formats live telemetry snapshots into Prometheus / OpenMetrics text exposition format.
/// </summary>
public static class OpenMetricsFormatter
{
    public static string Format(ThermalSnapshot? snapshot, int? maxCpuPercent, bool autoGuardActive)
    {
        var sb = new StringBuilder(1024);

        sb.AppendLine("# HELP thermopulse_up Whether ThermoPulse telemetry polling has an active hardware snapshot.");
        sb.AppendLine("# TYPE thermopulse_up gauge");
        bool isUp = snapshot is { SensorAvailable: true };
        sb.AppendLine(isUp ? "thermopulse_up 1" : "thermopulse_up 0");

        if (snapshot is null)
        {
            return sb.ToString();
        }

        AppendGauge(sb, "thermopulse_cpu_package_celsius", "CPU package temperature in degrees Celsius.", snapshot.PackageTempC);
        AppendGauge(sb, "thermopulse_cpu_pcore_max_celsius", "Hottest P-Core temperature in degrees Celsius.", snapshot.PCoreMaxTempC);
        AppendGauge(sb, "thermopulse_cpu_ecore_max_celsius", "Hottest E-Core temperature in degrees Celsius.", snapshot.ECoreMaxTempC);
        AppendGauge(sb, "thermopulse_cpu_distance_tjmax_celsius", "Thermal headroom before TjMax in degrees Celsius.", snapshot.DistanceToTjMaxC);
        AppendGauge(sb, "thermopulse_cpu_package_watts", "CPU package power consumption in watts.", snapshot.PackagePowerWatts);
        AppendGauge(sb, "thermopulse_cpu_load_percent", "Total CPU utilization percentage.", snapshot.CpuLoadPercent);
        AppendGauge(sb, "thermopulse_cpu_clock_mhz", "Average CPU core frequency in MHz.", snapshot.CoreClockMhz);
        AppendGauge(sb, "thermopulse_gpu_celsius", "Primary GPU temperature in degrees Celsius.", snapshot.GpuTempC);
        AppendGauge(sb, "thermopulse_nvme_celsius", "NVMe storage composite temperature in degrees Celsius.", snapshot.StorageTempC);

        sb.AppendLine("# HELP thermopulse_thermal_throttling Non-zero when hardware thermal throttling is active.");
        sb.AppendLine("# TYPE thermopulse_thermal_throttling gauge");
        sb.AppendLine(snapshot.IsThrottling ? "thermopulse_thermal_throttling 1" : "thermopulse_thermal_throttling 0");

        sb.AppendLine("# HELP thermopulse_auto_guard_active Non-zero when Auto-Turbo Guard is currently capping CPU state.");
        sb.AppendLine("# TYPE thermopulse_auto_guard_active gauge");
        sb.AppendLine(autoGuardActive ? "thermopulse_auto_guard_active 1" : "thermopulse_auto_guard_active 0");

        sb.AppendLine("# HELP thermopulse_session_spikes_total Count of high-temperature spike events during the current session.");
        sb.AppendLine("# TYPE thermopulse_session_spikes_total counter");
        sb.AppendLine(CultureInfo.InvariantCulture, $"thermopulse_session_spikes_total {snapshot.SpikeCount}");

        if (maxCpuPercent.HasValue)
        {
            sb.AppendLine("# HELP thermopulse_max_processor_state_percent Configured Windows PROCTHROTTLEMAX cap percentage.");
            sb.AppendLine("# TYPE thermopulse_max_processor_state_percent gauge");
            sb.AppendLine(CultureInfo.InvariantCulture, $"thermopulse_max_processor_state_percent {maxCpuPercent.Value}");
        }

        if (snapshot.Cores.Count > 0)
        {
            sb.AppendLine("# HELP thermopulse_cpu_core_celsius Per-core temperature reading in degrees Celsius.");
            sb.AppendLine("# TYPE thermopulse_cpu_core_celsius gauge");
            foreach (CoreTempReading core in snapshot.Cores)
            {
                if (float.IsNaN(core.TempC) || float.IsInfinity(core.TempC))
                {
                    continue;
                }

                string kind = core.IsPCore ? "P" : core.IsECore ? "E" : "C";
                string escaped = EscapeLabelValue(core.Name);
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"thermopulse_cpu_core_celsius{{core=\"{escaped}\",kind=\"{kind}\"}} {core.TempC:0.##}");
            }
        }

        return sb.ToString();
    }

    private static void AppendGauge(StringBuilder sb, string metric, string help, float? value)
    {
        if (!value.HasValue || float.IsNaN(value.Value) || float.IsInfinity(value.Value))
        {
            return;
        }

        sb.AppendLine($"# HELP {metric} {help}");
        sb.AppendLine($"# TYPE {metric} gauge");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{metric} {value.Value:0.##}");
    }

    private static string EscapeLabelValue(string raw) =>
        raw.Replace("\\", "\\\\", StringComparison.Ordinal)
           .Replace("\"", "\\\"", StringComparison.Ordinal)
           .Replace("\r", "", StringComparison.Ordinal)
           .Replace("\n", "", StringComparison.Ordinal);
}
