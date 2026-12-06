using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

public enum SensorKind
{
    Temperature = 0,
    Power = 1,
    Load = 2,
    Clock = 3,
    Throttle = 4
}

public readonly record struct RawSensorReading(SensorKind Kind, string Name, float Value);

public sealed record CpuAggregateResult(
    float? PrimaryTempC,
    float? PCoreMaxTempC,
    float? PCoreAvgTempC,
    float? ECoreMaxTempC,
    float? ECoreAvgTempC,
    float? DistanceToTjMaxC,
    bool IsThrottling,
    float? PackagePowerWatts,
    float? CpuLoadPercent,
    float? AvgCoreClockMhz,
    IReadOnlyList<CoreTempReading> Cores);

/// <summary>
/// Pure hardware sensor aggregation helpers decoupled from LibreHardwareMonitor interfaces.
/// </summary>
public static class SensorAggregator
{
    public static CpuAggregateResult AggregateCpu(IEnumerable<RawSensorReading> sensors)
    {
        float? packageTemp = null;
        float? coreMaxTemp = null;
        float? distanceToTjMax = null;
        bool isThrottling = false;
        float? packagePower = null;
        float? cpuLoad = null;
        var coreClocks = new List<float>();
        var coreReadings = new List<CoreTempReading>();

        foreach (RawSensorReading sensor in sensors)
        {
            if (float.IsNaN(sensor.Value) || float.IsInfinity(sensor.Value))
            {
                continue;
            }

            string name = sensor.Name;
            float val = sensor.Value;

            switch (sensor.Kind)
            {
                case SensorKind.Temperature:
                    if (name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Package", StringComparison.OrdinalIgnoreCase))
                    {
                        packageTemp = val;
                    }
                    else if (name.Contains("Core Max", StringComparison.OrdinalIgnoreCase))
                    {
                        coreMaxTemp = val;
                    }
                    else if (name.Contains("Distance to TjMax", StringComparison.OrdinalIgnoreCase))
                    {
                        distanceToTjMax = distanceToTjMax.HasValue
                            ? MathF.Min(distanceToTjMax.Value, val)
                            : val;
                    }
                    else if (name.Contains("Core", StringComparison.OrdinalIgnoreCase) &&
                             !name.Contains("Average", StringComparison.OrdinalIgnoreCase))
                    {
                        bool isPCore = name.Contains("P-Core", StringComparison.OrdinalIgnoreCase);
                        bool isECore = name.Contains("E-Core", StringComparison.OrdinalIgnoreCase);
                        coreReadings.Add(new CoreTempReading(name, val, isPCore, isECore));
                    }
                    break;

                case SensorKind.Power:
                    if (name.Contains("CPU Package", StringComparison.OrdinalIgnoreCase))
                    {
                        packagePower = val;
                    }
                    break;

                case SensorKind.Load:
                    if (name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase))
                    {
                        cpuLoad = val;
                    }
                    break;

                case SensorKind.Clock:
                    if (name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                    {
                        coreClocks.Add(val);
                    }
                    break;

                case SensorKind.Throttle:
                    if (name.Contains("Thermal", StringComparison.OrdinalIgnoreCase) &&
                        name.Contains("Throttl", StringComparison.OrdinalIgnoreCase) &&
                        val > 0f)
                    {
                        isThrottling = true;
                    }
                    break;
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
        float? avgClock = coreClocks.Count > 0 ? coreClocks.Average() : null;

        return new CpuAggregateResult(
            primaryTemp,
            pCoreMax,
            pCoreAvg,
            eCoreMax,
            eCoreAvg,
            distanceToTjMax,
            isThrottling,
            packagePower,
            cpuLoad,
            avgClock,
            coreReadings);
    }

    public static void AggregateGpu(
        string hardwareName,
        IEnumerable<RawSensorReading> sensors,
        ref string? bestName,
        ref float? bestTemp,
        ref float? bestLoad)
    {
        float? foundTemp = null;
        float? foundLoad = null;

        foreach (RawSensorReading sensor in sensors)
        {
            if (float.IsNaN(sensor.Value) || float.IsInfinity(sensor.Value))
            {
                continue;
            }

            if (sensor.Kind == SensorKind.Temperature &&
                (sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) ||
                 sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                 foundTemp is null))
            {
                foundTemp = sensor.Value;
            }
            else if (sensor.Kind == SensorKind.Load &&
                     sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
            {
                foundLoad = sensor.Value;
            }
        }

        if (foundTemp.HasValue && (!bestTemp.HasValue || foundTemp.Value > bestTemp.Value))
        {
            bestName = hardwareName;
            bestTemp = foundTemp;
            bestLoad = foundLoad;
        }
        else if (foundLoad.HasValue && !bestLoad.HasValue)
        {
            bestName ??= hardwareName;
            bestLoad = foundLoad;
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
}
