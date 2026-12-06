using System.Globalization;
using System.Net;
using System.Text;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Exports a self-contained HTML thermal snapshot report with an inline SVG chart.
/// </summary>
public static class ThermalReportExporter
{
    public static string ExportToFile(
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        ThermoPulseConfig config,
        TimeSpan sessionUptime,
        string? customDirectory = null)
    {
        string dir = customDirectory ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ThermoPulse", "reports");
        Directory.CreateDirectory(dir);

        string filePath = Path.Combine(dir, $"thermo-report-{DateTime.Now:yyyyMMdd-HHmmss}.html");
        string html = BuildHtml(snapshot, history, config, sessionUptime);
        File.WriteAllText(filePath, html, Encoding.UTF8);
        return filePath;
    }

    public static string BuildHtml(
        ThermalSnapshot snapshot,
        IReadOnlyList<ThermalSample> history,
        ThermoPulseConfig config,
        TimeSpan sessionUptime)
    {
        string cpuName = WebUtility.HtmlEncode(snapshot.CpuName);
        string gpuLine = snapshot.GpuTempC.HasValue
            ? $"{WebUtility.HtmlEncode(snapshot.GpuName ?? "GPU")}: <strong>{snapshot.GpuTempC.Value:0}°C</strong>"
            : "N/A";
        string ssdLine = snapshot.StorageTempC.HasValue
            ? $"{WebUtility.HtmlEncode(snapshot.StorageName ?? "NVMe SSD")}: <strong>{snapshot.StorageTempC.Value:0}°C</strong>"
            : "N/A";

        string pkg = snapshot.PackageTempC.HasValue ? $"{snapshot.PackageTempC.Value:0.0} °C" : "--";
        string min = snapshot.MinSessionTempC.HasValue ? $"{snapshot.MinSessionTempC.Value:0} °C" : "--";
        string avg = snapshot.AvgSessionTempC.HasValue ? $"{snapshot.AvgSessionTempC.Value:0.0} °C" : "--";
        string max = snapshot.MaxSessionTempC.HasValue ? $"{snapshot.MaxSessionTempC.Value:0} °C" : "--";
        string pwr = snapshot.PackagePowerWatts.HasValue ? $"{snapshot.PackagePowerWatts.Value:0.0} W" : "--";
        string uptime = $"{(int)sessionUptime.TotalHours:00}:{sessionUptime.Minutes:00}:{sessionUptime.Seconds:00}";

        string svg = BuildSvgChart(history, config);

        var coresHtml = new StringBuilder();
        foreach (CoreTempReading core in snapshot.Cores)
        {
            string name = WebUtility.HtmlEncode(core.Name);
            string kind = core.IsPCore ? "P-Core" : core.IsECore ? "E-Core" : "Core";
            string color = core.TempC >= config.CriticalThresholdC ? "#ef4444"
                : core.TempC >= config.HotThresholdC ? "#f97316"
                : core.TempC >= config.WarmThresholdC ? "#f59e0b"
                : "#10b981";

            coresHtml.AppendLine(
                $"<tr><td>{name}</td><td>{kind}</td><td style=\"color:{color};font-weight:600\">{core.TempC.ToString("0.0", CultureInfo.InvariantCulture)} °C</td></tr>");
        }

        var procsHtml = new StringBuilder();
        foreach (ProcessCpuUsage proc in snapshot.TopProcesses)
        {
            procsHtml.AppendLine(
                $"<tr><td>{WebUtility.HtmlEncode(proc.Name)}</td><td>{proc.Pid}</td><td>{proc.CpuPercent.ToString("0.0", CultureInfo.InvariantCulture)}%</td><td>{proc.WorkingSetMb.ToString("0", CultureInfo.InvariantCulture)} MB</td></tr>");
        }

        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>ThermoPulse Thermal Report — {{cpuName}}</title>
              <style>
                body { font-family: "Segoe UI", system-ui, sans-serif; background: #0b0f17; color: #e2e8f0; margin: 0; padding: 32px; }
                .wrap { max-width: 860px; margin: 0 auto; }
                h1 { margin: 0 0 4px; font-size: 24px; color: #f8fafc; }
                .sub { color: #94a3b8; font-size: 13px; margin-bottom: 24px; }
                .grid { display: grid; grid-template-columns: repeat(4, 1fr); gap: 12px; margin-bottom: 20px; }
                .card { background: #111827; border: 1px solid #1e293b; border-radius: 10px; padding: 14px; }
                .lbl { font-size: 11px; color: #64748b; text-transform: uppercase; letter-spacing: .04em; }
                .val { font-size: 20px; font-weight: 700; margin-top: 4px; }
                table { width: 100%; border-collapse: collapse; margin-top: 8px; font-size: 13px; }
                th, td { text-align: left; padding: 8px 10px; border-bottom: 1px solid #1e293b; }
                th { color: #94a3b8; font-weight: 600; font-size: 11px; text-transform: uppercase; }
                .two { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-top: 20px; }
              </style>
            </head>
            <body>
              <div class="wrap">
                <h1>ThermoPulse — Thermal Diagnostic Report</h1>
                <div class="sub">{{cpuName}} · Generated {{DateTime.Now:yyyy-MM-dd HH:mm:ss}} · Session uptime {{uptime}}</div>

                <div class="grid">
                  <div class="card"><div class="lbl">CPU Package</div><div class="val">{{pkg}}</div></div>
                  <div class="card"><div class="lbl">Min / Avg / Max</div><div class="val" style="font-size:16px">{{min}} / {{avg}} / {{max}}</div></div>
                  <div class="card"><div class="lbl">Package Power</div><div class="val">{{pwr}}</div></div>
                  <div class="card"><div class="lbl">Thermal Spikes</div><div class="val">{{snapshot.SpikeCount}}</div></div>
                </div>

                <div class="card" style="margin-bottom:16px">
                  <div class="lbl" style="margin-bottom:8px">Secondary Sensors</div>
                  <div style="font-size:13px">GPU: {{gpuLine}} &nbsp;&nbsp;|&nbsp;&nbsp; Storage: {{ssdLine}}</div>
                </div>

                <div class="card">
                  <div class="lbl" style="margin-bottom:10px">Recent Temperature Curve ({{history.Count}} samples)</div>
                  {{svg}}
                </div>

                <div class="two">
                  <div class="card">
                    <div class="lbl">Top CPU Processes</div>
                    <table>
                      <thead><tr><th>Process</th><th>PID</th><th>CPU</th><th>RAM</th></tr></thead>
                      <tbody>{{procsHtml}}</tbody>
                    </table>
                  </div>
                  <div class="card">
                    <div class="lbl">Per-Core Temperatures</div>
                    <table>
                      <thead><tr><th>Core</th><th>Type</th><th>Temp</th></tr></thead>
                      <tbody>{{coresHtml}}</tbody>
                    </table>
                  </div>
                </div>
              </div>
            </body>
            </html>
            """;
    }

    private static string BuildSvgChart(IReadOnlyList<ThermalSample> history, ThermoPulseConfig config)
    {
        const double w = 780;
        const double h = 150;
        const float minScale = 30f;
        const float maxScale = 105f;

        if (history.Count < 2)
        {
            return "<div style=\"color:#64748b;font-size:12px\">Not enough samples collected yet.</div>";
        }

        double hotY = h - ((Math.Clamp(config.HotThresholdC, minScale, maxScale) - minScale) / (maxScale - minScale)) * h;
        var pts = new StringBuilder();
        double stepX = w / Math.Max(1, history.Count - 1);

        for (int i = 0; i < history.Count; i++)
        {
            double x = i * stepX;
            float t = Math.Clamp(history[i].TempC, minScale, maxScale);
            double y = h - ((t - minScale) / (maxScale - minScale)) * h;
            pts.Append(FormattableString.Invariant($"{x:0.0},{y:0.0} "));
        }

        return FormattableString.Invariant(
            $"""<svg viewBox="0 0 {w} {h}" width="100%" height="150" xmlns="http://www.w3.org/2000/svg"><line x1="0" y1="{hotY:0.0}" x2="{w}" y2="{hotY:0.0}" stroke="#f97316" stroke-dasharray="4 4" stroke-opacity="0.5"/><polyline fill="none" stroke="#38bdf8" stroke-width="2.2" points="{pts}"/></svg>""");
    }
}
