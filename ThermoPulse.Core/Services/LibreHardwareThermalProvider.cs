using System.Security.Principal;
using LibreHardwareMonitor.Hardware;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Hardware telemetry provider contract.
/// </summary>
public interface IThermalProvider : IDisposable
{
    ThermalSnapshot CaptureSnapshot(ThermoPulseConfig config, ThermalHistoryBuffer history, ProcessCpuSampler processSampler);
}

/// <summary>
/// Reads CPU, GPU, and NVMe storage telemetry via LibreHardwareMonitorLib (backed by PawnIO).
/// Secondary devices (GPU / SSD) are polled every 3 seconds to keep overhead minimal.
/// </summary>
public sealed class LibreHardwareThermalProvider : IThermalProvider
{
    private sealed class UpdateVisitor : IVisitor
    {
        public bool IncludeSecondaryHardware { get; set; }

        public void VisitComputer(IComputer computer) => computer.Traverse(this);

        public void VisitHardware(IHardware hardware)
        {
            bool isCpu = hardware.HardwareType == HardwareType.Cpu;
            if (!isCpu && !IncludeSecondaryHardware)
            {
                return;
            }

            hardware.Update();
            foreach (IHardware subHardware in hardware.SubHardware)
            {
                subHardware.Accept(this);
            }
        }

        public void VisitSensor(ISensor sensor) { }
        public void VisitParameter(IParameter parameter) { }
    }

    private readonly Computer _computer;
    private readonly UpdateVisitor _visitor = new();
    private bool _opened;
    private bool _disposed;

    private DateTime _lastSecondaryPollUtc = DateTime.MinValue;
    private string? _cachedGpuName;
    private float? _cachedGpuTemp;
    private float? _cachedGpuLoad;
    private string? _cachedStorageName;
    private float? _cachedStorageTemp;

    public LibreHardwareThermalProvider()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsStorageEnabled = true,
            IsMemoryEnabled = false,
            IsMotherboardEnabled = false,
            IsControllerEnabled = false,
            IsNetworkEnabled = false
        };
    }

    public static bool IsProcessElevated()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static float? SelectStorageTemperature(IEnumerable<(string Name, float Value)> sensors) =>
        SensorAggregator.SelectStorageTemperature(sensors);

    public ThermalSnapshot CaptureSnapshot(
        ThermoPulseConfig config,
        ThermalHistoryBuffer history,
        ProcessCpuSampler processSampler)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        DateTime now = DateTime.UtcNow;
        bool elevated = IsProcessElevated();

        if (!_opened)
        {
            _computer.Open();
            _opened = true;
        }

        bool pollSecondary = (now - _lastSecondaryPollUtc).TotalSeconds >= 3.0;
        _visitor.IncludeSecondaryHardware = pollSecondary;
        _computer.Accept(_visitor);

        string cpuName = "Processor";
        var cpuSensors = new List<RawSensorReading>();

        string? gpuName = _cachedGpuName;
        float? gpuTemp = _cachedGpuTemp;
        float? gpuLoad = _cachedGpuLoad;
        string? storageName = _cachedStorageName;
        float? storageTemp = _cachedStorageTemp;

        if (pollSecondary)
        {
            _lastSecondaryPollUtc = now;
            gpuTemp = null;
            gpuLoad = null;
            storageTemp = null;
        }

        foreach (IHardware hardware in _computer.Hardware)
        {
            if (hardware.HardwareType == HardwareType.Cpu)
            {
                cpuName = hardware.Name;
                cpuSensors.AddRange(ToRawSensors(hardware.Sensors));
            }
            else if (pollSecondary && IsGpuHardware(hardware.HardwareType))
            {
                SensorAggregator.AggregateGpu(
                    hardware.Name,
                    ToRawSensors(hardware.Sensors),
                    ref gpuName,
                    ref gpuTemp,
                    ref gpuLoad);
            }
            else if (pollSecondary && hardware.HardwareType == HardwareType.Storage)
            {
                float? selected = SensorAggregator.SelectStorageTemperature(
                    hardware.Sensors
                        .Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue)
                        .Select(s => (s.Name, s.Value!.Value)));
                if (selected.HasValue && (!storageTemp.HasValue || selected.Value > storageTemp.Value))
                {
                    storageName = hardware.Name;
                    storageTemp = selected.Value;
                }
            }
        }

        if (pollSecondary)
        {
            _cachedGpuName = gpuName;
            _cachedGpuTemp = gpuTemp;
            _cachedGpuLoad = gpuLoad;
            _cachedStorageName = storageName;
            _cachedStorageTemp = storageTemp;
        }

        CpuAggregateResult cpu = SensorAggregator.AggregateCpu(cpuSensors);

        if (cpu.PrimaryTempC.HasValue)
        {
            history.Record(now, cpu.PrimaryTempC.Value, config.CriticalThresholdC);
        }

        var stats = history.GetStats();
        ThermalZone zone = ThermalClassifier.Classify(cpu.PrimaryTempC, config);
        IReadOnlyList<ProcessCpuUsage> topProcesses = processSampler.SampleTopProcesses(5);

        bool sensorAvailable = cpu.PrimaryTempC.HasValue;
        string? statusMessage = sensorAvailable
            ? null
            : elevated
                ? "NEEDS_PAWNIO"
                : "NEEDS_ADMIN";

        return new ThermalSnapshot(
            TimestampUtc: now,
            CpuName: cpuName,
            PackageTempC: cpu.PrimaryTempC,
            PCoreMaxTempC: cpu.PCoreMaxTempC,
            PCoreAvgTempC: cpu.PCoreAvgTempC,
            ECoreMaxTempC: cpu.ECoreMaxTempC,
            ECoreAvgTempC: cpu.ECoreAvgTempC,
            DistanceToTjMaxC: cpu.DistanceToTjMaxC,
            IsThrottling: cpu.IsThrottling,
            PackagePowerWatts: cpu.PackagePowerWatts,
            CpuLoadPercent: cpu.CpuLoadPercent,
            CoreClockMhz: cpu.AvgCoreClockMhz,
            MinSessionTempC: stats.Min,
            MaxSessionTempC: stats.Max,
            AvgSessionTempC: stats.Avg,
            SpikeCount: stats.SpikeCount,
            Zone: zone,
            Cores: cpu.Cores,
            TopProcesses: topProcesses,
            SensorAvailable: sensorAvailable,
            IsElevated: elevated,
            StatusMessage: statusMessage,
            GpuName: gpuName,
            GpuTempC: gpuTemp,
            GpuLoadPercent: gpuLoad,
            StorageName: storageName,
            StorageTempC: storageTemp);
    }

    private static IEnumerable<RawSensorReading> ToRawSensors(IEnumerable<ISensor> sensors)
    {
        foreach (ISensor sensor in sensors)
        {
            if (sensor.Value is not { } val || float.IsNaN(val))
            {
                continue;
            }

            SensorKind? kind = sensor.SensorType switch
            {
                SensorType.Temperature => SensorKind.Temperature,
                SensorType.Power => SensorKind.Power,
                SensorType.Load => SensorKind.Load,
                SensorType.Clock => SensorKind.Clock,
                SensorType.Factor or SensorType.Level or SensorType.Data => SensorKind.Throttle,
                _ => null
            };

            if (kind.HasValue)
            {
                yield return new RawSensorReading(kind.Value, sensor.Name, val);
            }
        }
    }

    private static bool IsGpuHardware(HardwareType type) =>
        type is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_opened)
        {
            _computer.Close();
            _opened = false;
        }
    }
}
