using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Exports a self-contained .zip diagnostics bundle (snapshot, config, HTML report, CSV log).
/// </summary>
public static class DiagnosticsBundleExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string ExportBundle(
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        ThermoPulseConfig config,
        TimeSpan sessionUptime,
        string? logsDirectory = null,
        string? outputDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(config);

        string exportDir = outputDirectory ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThermoPulse", "exports");
        Directory.CreateDirectory(exportDir);

        string zipPath = Path.Combine(exportDir, $"thermopulse-diag-{DateTime.Now:yyyyMMdd-HHmmss}.zip");

        using FileStream fs = File.Create(zipPath);
        using var archive = new ZipArchive(fs, ZipArchiveMode.Create);

        WriteTextEntry(archive, "snapshot.json", JsonSerializer.Serialize(snapshot, JsonOptions));

        // Sanitize file path before writing config to avoid leaking local filesystem user paths unnecessarily
        var safeConfig = new
        {
            config.PollIntervalMs,
            config.WarmThresholdC,
            config.HotThresholdC,
            config.CriticalThresholdC,
            config.ShowTaskbarPill,
            config.PillPlacement,
            config.PillDensity,
            config.ThemeMode,
            config.Language,
            config.TrayIconStyle,
            config.TrayColorMode,
            config.TrayCustomHexColor,
            config.TrayFontFamily,
            config.TrayShowDegree,
            config.TrayShowAccentBar,
            HasCustomAppIcon = !string.IsNullOrWhiteSpace(config.CustomAppIconPath),
            config.AutoTurboGuardEnabled,
            config.MetricsServerEnabled,
            config.MetricsServerPort
        };
        WriteTextEntry(archive, "config.json", JsonSerializer.Serialize(safeConfig, JsonOptions));

        string htmlReport = ThermalReportExporter.BuildHtml(snapshot, history, config, sessionUptime);
        WriteTextEntry(archive, "thermal-report.html", htmlReport);

        if (!string.IsNullOrWhiteSpace(logsDirectory) && Directory.Exists(logsDirectory))
        {
            FileInfo? latestCsv = new DirectoryInfo(logsDirectory)
                .EnumerateFiles("thermo-*.csv")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latestCsv is not null)
            {
                WriteTextEntry(archive, latestCsv.Name, File.ReadAllText(latestCsv.FullName, Encoding.UTF8));
            }
        }

        return zipPath;
    }

    private static void WriteTextEntry(ZipArchive archive, string entryName, string content)
    {
        ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using Stream entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, Encoding.UTF8);
        writer.Write(content);
    }
}
