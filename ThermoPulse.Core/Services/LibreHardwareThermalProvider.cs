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
        float? packageTemp = null;
        float? coreMaxTemp = null;
        float? distanceToTjMax = null;
        bool isThrottling = false;
        float? packagePower = null;
        float? cpuLoad = null;
        var coreClocks = new List<float>();
        var coreReadings = new List<CoreTempReading>();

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
                ReadCpuSensors(
                    hardware,
                    ref packageTemp,
                    ref coreMaxTemp,
                    ref distanceToTjMax,
                    ref isThrottling,
                    ref packagePower,
                    ref cpuLoad,
                    coreClocks,
                    coreReadings);
            }
            else if (pollSecondary && IsGpuHardware(hardware.HardwareType))
            {
                ReadGpuSensors(hardware, ref gpuName, ref gpuTemp, ref gpuLoad);
            }
            else if (pollSecondary && hardware.HardwareType == HardwareType.Storage)
            {
                ReadStorageSensors(hardware, ref storageName, ref storageTemp);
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

        float? primaryTemp = packageTemp ?? coreMaxTemp ??
            (coreReadings.Count > 0 ? coreReadings.Max(c => c.TempC) : null);

        if (distanceToTjMax is <= 3f)
        {
            isThrottling = true;
        }

        var pCores = coreReadings.Where(c => c.IsPCore).ToList();
        var eCores = coreReadings.Where(c => c.IsECore).ToList();

        float? pCoreMax = pCores.Count > 0 ? pCores.Max(c => c.TempC) : coreMaxTemp;
        float? pCoreAvg = pCores.Count > 0 ? pCores.Average(c => c.TempC) : null;
        float? eCoreMax = eCores.Count > 0 ? eCores.Max(c => c.TempC) : null;
        float? eCoreAvg = eCores.Count > 0 ? eCores.Average(c => c.TempC) : null;

        if (primaryTemp.HasValue)
        {
            history.Record(now, primaryTemp.Value, config.CriticalThresholdC);
        }

        var stats = history.GetStats();
        ThermalZone zone = ThermalClassifier.Classify(primaryTemp, config);
        IReadOnlyList<ProcessCpuUsage> topProcesses = processSampler.SampleTopProcesses(5);

        bool sensorAvailable = primaryTemp.HasValue;
        string? statusMessage = sensorAvailable
            ? null
            : elevated
                ? "NEEDS_PAWNIO"
                : "NEEDS_ADMIN";

        float? avgClock = coreClocks.Count > 0 ? coreClocks.Average() : null;

        return new ThermalSnapshot(
            TimestampUtc: now,
            CpuName: cpuName,
            PackageTempC: primaryTemp,
            PCoreMaxTempC: pCoreMax,
            PCoreAvgTempC: pCoreAvg,
            ECoreMaxTempC: eCoreMax,
            ECoreAvgTempC: eCoreAvg,
            DistanceToTjMaxC: distanceToTjMax,
            IsThrottling: isThrottling,
            PackagePowerWatts: packagePower,
            CpuLoadPercent: cpuLoad,
            CoreClockMhz: avgClock,
            MinSessionTempC: stats.Min,
            MaxSessionTempC: stats.Max,
            AvgSessionTempC: stats.Avg,
            SpikeCount: stats.SpikeCount,
            Zone: zone,
            Cores: coreReadings,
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

    private static bool IsGpuHardware(HardwareType type) =>
        type is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;

    private static void ReadCpuSensors(
        IHardware hardware,
        ref float? packageTemp,
        ref float? coreMaxTemp,
        ref float? distanceToTjMax,
        ref bool isThrottling,
        ref float? packagePower,
        ref float? cpuLoad,
        List<float> coreClocks,
        List<CoreTempReading> coreReadings)
    {
        foreach (ISensor sensor in hardware.Sensors)
        {
            float? val = sensor.Value;
            if (val is null || float.IsNaN(val.Value))
            {
                continue;
            }

            string name = sensor.Name;

            switch (sensor.SensorType)
            {
                case SensorType.Temperature:
                    if (name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Package", StringComparison.OrdinalIgnoreCase))
                    {
                        packageTemp = val.Value;
                    }
                    else if (name.Contains("Core Max", StringComparison.OrdinalIgnoreCase))
                    {
                        coreMaxTemp = val.Value;
                    }
                    else if (name.Contains("Distance to TjMax", StringComparison.OrdinalIgnoreCase))
                    {
                        distanceToTjMax = distanceToTjMax.HasValue
                            ? MathF.Min(distanceToTjMax.Value, val.Value)
                            : val.Value;
                    }
                    else if (name.Contains("Core", StringComparison.OrdinalIgnoreCase) &&
                             !name.Contains("Average", StringComparison.OrdinalIgnoreCase))
                    {
                        bool isPCore = name.Contains("P-Core", StringComparison.OrdinalIgnoreCase);
                        bool isECore = name.Contains("E-Core", StringComparison.OrdinalIgnoreCase);
                        coreReadings.Add(new CoreTempReading(name, val.Value, isPCore, isECore));
                    }
                    break;

                case SensorType.Power:
                    if (name.Contains("CPU Package", StringComparison.OrdinalIgnoreCase))
                    {
                        packagePower = val.Value;
                    }
                    break;

                case SensorType.Load:
                    if (name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase))
                    {
                        cpuLoad = val.Value;
                    }
                    break;

                case SensorType.Clock:
                    if (name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                    {
                        coreClocks.Add(val.Value);
                    }
                    break;

                case SensorType.Factor:
                case SensorType.Level:
                case SensorType.Data:
                    if (name.Contains("Thermal", StringComparison.OrdinalIgnoreCase) &&
                        name.Contains("Throttl", StringComparison.OrdinalIgnoreCase) &&
                        val.Value > 0f)
                    {
                        isThrottling = true;
                    }
                    break;
            }
        }
    }

    private static void ReadGpuSensors(
        IHardware hardware,
        ref string? gpuName,
        ref float? gpuTemp,
        ref float? gpuLoad)
    {
        float? foundTemp = null;
        float? foundLoad = null;

        foreach (ISensor sensor in hardware.Sensors)
        {
            if (sensor.Value is not { } val || float.IsNaN(val))
            {
                continue;
            }

            if (sensor.SensorType == SensorType.Temperature &&
                (sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) ||
                 sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                 foundTemp is null))
            {
                foundTemp = val;
            }
            else if (sensor.SensorType == SensorType.Load &&
                     sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
            {
                foundLoad = val;
            }
        }

        if (foundTemp.HasValue && (!gpuTemp.HasValue || foundTemp.Value > gpuTemp.Value))
        {
            gpuName = hardware.Name;
            gpuTemp = foundTemp;
            gpuLoad = foundLoad;
        }
        else if (foundLoad.HasValue && !gpuLoad.HasValue)
        {
            gpuName ??= hardware.Name;
            gpuLoad = foundLoad;
        }
    }

    private static void ReadStorageSensors(
        IHardware hardware,
        ref string? storageName,
        ref float? storageTemp)
    {
        float? selected = SelectStorageTemperature(
            hardware.Sensors
                .Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue)
                .Select(s => (s.Name, s.Value!.Value)));

        if (selected.HasValue && (!storageTemp.HasValue || selected.Value > storageTemp.Value))
        {
            storageName = hardware.Name;
            storageTemp = selected.Value;
        }
    }

    public static float? SelectStorageTemperature(IEnumerable<(string Name, float Value)> sensors)
    {
        float? compositeOrPrimary = null;
        float? fallbackMax = null;

        foreach (var (name, val) in sensors)
        {
            if (float.IsNaN(val) || val <= 0f || val > 125f)
            {
                continue;
            }

            if (name.Contains("Warning", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Critical", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Threshold", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Limit", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (name.Equals("Composite Temperature", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Temperature", StringComparison.OrdinalIgnoreCase))
            {
                compositeOrPrimary = val;
            }
            else if (!fallbackMax.HasValue || val > fallbackMax.Value)
            {
                fallbackMax = val;
            }
        }

        return compositeOrPrimary ?? fallbackMax;
    }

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
