using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Represents a Windows power plan returned by powercfg.
/// </summary>
public sealed record PowerPlanInfo(Guid Guid, string Name, bool IsActive);

/// <summary>
/// Queries and switches Windows power plans via powercfg.exe without language assumptions.
/// </summary>
public sealed partial class PowerPlanService
{
    static PowerPlanService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(([^)]+)\)(\s*\*)?", RegexOptions.Compiled)]
    private static partial Regex PowerPlanLineRegex();

    public static IReadOnlyList<PowerPlanInfo> ParsePowerCfgList(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return Array.Empty<PowerPlanInfo>();
        }

        var plans = new List<PowerPlanInfo>();
        foreach (Match match in PowerPlanLineRegex().Matches(output))
        {
            if (Guid.TryParse(match.Groups[1].Value, out Guid guid))
            {
                string name = match.Groups[2].Value.Trim();
                bool isActive = match.Groups[3].Success;
                plans.Add(new PowerPlanInfo(guid, name, isActive));
            }
        }

        return plans;
    }

    public IReadOnlyList<PowerPlanInfo> GetPlans()
    {
        try
        {
            string output = RunPowerCfg("/list");
            return ParsePowerCfgList(output);
        }
        catch
        {
            return Array.Empty<PowerPlanInfo>();
        }
    }

    public bool SetActivePlan(Guid guid)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "powercfg.exe",
                Arguments = $"/setactive {guid:D}",
                CreateNoWindow = true,
                UseShellExecute = false
            });
            proc?.WaitForExit(3000);
            return proc?.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static string RunPowerCfg(string args)
    {
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = "powercfg.exe",
            Arguments = args,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage),
            CreateNoWindow = true,
            UseShellExecute = false
        });

        if (proc is null)
        {
            return string.Empty;
        }

        string stdout = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit(3000);
        return stdout;
    }
}
