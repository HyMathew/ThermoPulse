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
/// Reads CPU package, per-core (P-Core / E-Core), TjMax distance, power, load,
/// and clock telemetry via LibreHardwareMonitorLib (backed by PawnIO on Windows 11).
/// </summary>
public sealed class LibreHardwareThermalProvider : IThermalProvider
{
    private sealed class UpdateVisitor : IVisitor
    {
        public void VisitComputer(IComputer computer) => computer.Traverse(this);

        public void VisitHardware(IHardware hardware)
        {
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

    public LibreHardwareThermalProvider()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = false,
            IsMemoryEnabled = false,
            IsMotherboardEnabled = false,
            IsControllerEnabled = false,
            IsNetworkEnabled = false,
            IsStorageEnabled = false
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

        _computer.Accept(_visitor);

        string cpuName = "Processeur Intel / AMD";
        float? packageTemp = null;
        float? coreMaxTemp = null;
        float? distanceToTjMax = null;
        bool isThrottling = false;
        float? packagePower = null;
        float? cpuLoad = null;
        var coreClocks = new List<float>();
        var coreReadings = new List<CoreTempReading>();

        foreach (IHardware hardware in _computer.Hardware)
        {
            if (hardware.HardwareType != HardwareType.Cpu)
            {
                continue;
            }

            cpuName = hardware.Name;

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
                ? "Aucune sonde thermique CPU détectée. Vérifiez que le driver PawnIO est bien installé."
                : "Droits administrateur requis pour lire les registres thermiques CPU via PawnIO.";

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
            StatusMessage: statusMessage);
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
