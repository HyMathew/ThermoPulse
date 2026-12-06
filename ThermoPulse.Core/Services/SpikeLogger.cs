using System.Globalization;
using System.Text;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Appends lightweight CSV records when thermal spikes occur or upon manual export.
/// </summary>
public sealed class SpikeLogger
{
    private const string Header = "TimestampLocal,PackageTempC,PCoreMaxC,ECoreMaxC,PowerWatts,CpuLoadPct,TopProcess";
    private readonly string _logDir;
    private DateTime _lastLoggedUtc = DateTime.MinValue;

    public SpikeLogger(string? customDirectory = null)
    {
        _logDir = customDirectory ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThermoPulse", "logs");
        Directory.CreateDirectory(_logDir);
    }

    public string LogDirectory => _logDir;

    public string? TryLogSpike(ThermalSnapshot snapshot, ThermoPulseConfig config, bool force = false)
    {
        if (!snapshot.PackageTempC.HasValue)
        {
            return null;
        }

        if (!force)
        {
            if (!config.LogSpikesToCsv || snapshot.PackageTempC.Value < config.HotThresholdC)
            {
                return null;
            }

            if ((snapshot.TimestampUtc - _lastLoggedUtc).TotalSeconds < 10)
            {
                return null;
            }
        }

        _lastLoggedUtc = snapshot.TimestampUtc;
        string filePath = Path.Combine(_logDir, $"thermo-{DateTime.Now:yyyy-MM-dd}.csv");
        bool writeHeader = !File.Exists(filePath);

        string topProc = snapshot.TopProcesses.FirstOrDefault() is { } tp
            ? $"{tp.Name} ({tp.CpuPercent.ToString("0.0", CultureInfo.InvariantCulture)}%)"
            : "-";

        string line = string.Join(",",
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            FormatFloat(snapshot.PackageTempC),
            FormatFloat(snapshot.PCoreMaxTempC),
            FormatFloat(snapshot.ECoreMaxTempC),
            FormatFloat(snapshot.PackagePowerWatts),
            FormatFloat(snapshot.CpuLoadPercent),
            EscapeCsv(topProc));

        var sb = new StringBuilder();
        if (writeHeader)
        {
            sb.AppendLine(Header);
        }
        sb.AppendLine(line);

        File.AppendAllText(filePath, sb.ToString(), Encoding.UTF8);
        return filePath;
    }

    private static string FormatFloat(float? value) =>
        value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "";

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }
}
