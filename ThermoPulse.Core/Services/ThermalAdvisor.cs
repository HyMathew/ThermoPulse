using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

public enum DiagnosticCode
{
    Unavailable = 0,
    Optimal = 1,
    Warm = 2,
    ElevatedProcess = 3,
    HighSustainedLoad = 4,
    HotAtLowPower = 5,
    Throttling = 6
}

public sealed record ThermalDiagnostic(
    DiagnosticCode Code,
    string? CulpritProcess,
    double? CulpritCpuPercent,
    float? PowerWatts,
    float? DeltaTjMaxC);

/// <summary>
/// Infers actionable root-cause thermal diagnostics from live CPU and process telemetry.
/// </summary>
public static class ThermalAdvisor
{
    public static ThermalDiagnostic Analyze(ThermalSnapshot snapshot, ThermoPulseConfig config)
    {
        if (!snapshot.SensorAvailable || !snapshot.PackageTempC.HasValue)
        {
            return new ThermalDiagnostic(DiagnosticCode.Unavailable, null, null, null, null);
        }

        float temp = snapshot.PackageTempC.Value;
        ProcessCpuUsage? top = snapshot.TopProcesses.FirstOrDefault();

        if (snapshot.IsThrottling || snapshot.DistanceToTjMaxC is <= 5f)
        {
            return new ThermalDiagnostic(
                DiagnosticCode.Throttling,
                top?.Name,
                top?.CpuPercent,
                snapshot.PackagePowerWatts,
                snapshot.DistanceToTjMaxC);
        }

        if (temp >= config.HotThresholdC)
        {
            if (snapshot.PackagePowerWatts is > 0f and < 15f)
            {
                return new ThermalDiagnostic(
                    DiagnosticCode.HotAtLowPower,
                    top?.Name,
                    top?.CpuPercent,
                    snapshot.PackagePowerWatts,
                    snapshot.DistanceToTjMaxC);
            }

            if (snapshot.PackagePowerWatts is >= 35f)
            {
                return new ThermalDiagnostic(
                    DiagnosticCode.HighSustainedLoad,
                    top?.Name,
                    top?.CpuPercent,
                    snapshot.PackagePowerWatts,
                    snapshot.DistanceToTjMaxC);
            }

            if (top is not null && top.CpuPercent >= 12.0)
            {
                return new ThermalDiagnostic(
                    DiagnosticCode.ElevatedProcess,
                    top.Name,
                    top.CpuPercent,
                    snapshot.PackagePowerWatts,
                    snapshot.DistanceToTjMaxC);
            }

            return new ThermalDiagnostic(
                DiagnosticCode.HighSustainedLoad,
                top?.Name,
                top?.CpuPercent,
                snapshot.PackagePowerWatts,
                snapshot.DistanceToTjMaxC);
        }

        if (temp >= config.WarmThresholdC)
        {
            return new ThermalDiagnostic(
                DiagnosticCode.Warm,
                top?.Name,
                top?.CpuPercent,
                snapshot.PackagePowerWatts,
                snapshot.DistanceToTjMaxC);
        }

        return new ThermalDiagnostic(
            DiagnosticCode.Optimal,
            top?.Name,
            top?.CpuPercent,
            snapshot.PackagePowerWatts,
            snapshot.DistanceToTjMaxC);
    }
}
