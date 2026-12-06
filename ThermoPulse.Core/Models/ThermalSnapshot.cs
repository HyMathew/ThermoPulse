namespace ThermoPulse.Core.Models;

/// <summary>
/// Thermal severity classification for a CPU temperature reading.
/// </summary>
public enum ThermalZone
{
    Unknown = 0,
    Cool = 1,
    Warm = 2,
    Hot = 3,
    Critical = 4
}

/// <summary>
/// Per-process CPU usage sample used to surface top thermal contributors.
/// </summary>
public sealed record ProcessCpuUsage(
    int Pid,
    string Name,
    double CpuPercent,
    double WorkingSetMb);

/// <summary>
/// Individual CPU core temperature sample.
/// </summary>
public sealed record CoreTempReading(
    string Name,
    float TempC,
    bool IsPCore,
    bool IsECore);

/// <summary>
/// Single point in the live thermal history sparkline.
/// </summary>
public readonly record struct ThermalSample(DateTime TimestampUtc, float TempC);

/// <summary>
/// Immutable telemetry snapshot captured on each polling tick.
/// </summary>
public sealed record ThermalSnapshot(
    DateTime TimestampUtc,
    string CpuName,
    float? PackageTempC,
    float? PCoreMaxTempC,
    float? PCoreAvgTempC,
    float? ECoreMaxTempC,
    float? ECoreAvgTempC,
    float? DistanceToTjMaxC,
    bool IsThrottling,
    float? PackagePowerWatts,
    float? CpuLoadPercent,
    float? CoreClockMhz,
    float? MinSessionTempC,
    float? MaxSessionTempC,
    double? AvgSessionTempC,
    int SpikeCount,
    ThermalZone Zone,
    IReadOnlyList<CoreTempReading> Cores,
    IReadOnlyList<ProcessCpuUsage> TopProcesses,
    bool SensorAvailable,
    bool IsElevated,
    string? StatusMessage,
    string? GpuName = null,
    float? GpuTempC = null,
    float? GpuLoadPercent = null,
    string? StorageName = null,
    float? StorageTempC = null);
