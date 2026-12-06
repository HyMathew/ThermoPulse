using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Represents a Windows power plan returned by powercfg.
/// </summary>
public sealed record PowerPlanInfo(Guid Guid, string Name, bool IsActive);

public interface ICommandExecutor
{
    (int ExitCode, string StdOut) Run(string fileName, string arguments);
}

internal sealed class ProcessCommandExecutor : ICommandExecutor
{
    public (int ExitCode, string StdOut) Run(string fileName, string arguments)
    {
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage),
            CreateNoWindow = true,
            UseShellExecute = false
        });

        if (proc is null)
        {
            return (-1, string.Empty);
        }

        string stdout = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit(3000);
        return (proc.ExitCode, stdout);
    }
}

/// <summary>
/// Queries and switches Windows power plans and processor max throttle caps via powercfg.exe.
/// </summary>
public sealed partial class PowerPlanService
{
    private readonly ICommandExecutor _executor;

    static PowerPlanService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public PowerPlanService(ICommandExecutor? executor = null)
    {
        _executor = executor ?? new ProcessCommandExecutor();
    }

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(([^)]+)\)(\s*\*)?", RegexOptions.Compiled)]
    private static partial Regex PowerPlanLineRegex();

    [GeneratedRegex(@"(?:courant alternatif|AC Power Setting Index)[^:\r\n]*:\s*0x([0-9a-fA-F]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex AcIndexRegex();

    [GeneratedRegex(@":\s*0x([0-9a-fA-F]{1,8})\s*$", RegexOptions.Compiled | RegexOptions.Multiline)]
    private static partial Regex TrailingHexValueRegex();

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

    public static int? ParseThrottleMaxPercent(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        Match acMatch = AcIndexRegex().Match(output);
        if (acMatch.Success && int.TryParse(acMatch.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int acVal))
        {
            return Math.Clamp(acVal, 0, 100);
        }

        // Locale-agnostic fallback: the last two 0x values in powercfg /q output are AC then DC index.
        MatchCollection matches = TrailingHexValueRegex().Matches(output);
        if (matches.Count >= 2 &&
            int.TryParse(matches[^2].Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int fallbackAc))
        {
            return Math.Clamp(fallbackAc, 0, 100);
        }

        return null;
    }

    public IReadOnlyList<PowerPlanInfo> GetPlans()
    {
        try
        {
            var (_, stdout) = _executor.Run("powercfg.exe", "/list");
            return ParsePowerCfgList(stdout);
        }
        catch
        {
            return Array.Empty<PowerPlanInfo>();
        }
    }

    public bool SetActivePlan(Guid guid) => RunExitCode($"/setactive {guid:D}") == 0;

    public int? GetMaxProcessorStatePercent()
    {
        try
        {
            var (_, stdout) = _executor.Run("powercfg.exe", "/q SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX");
            return ParseThrottleMaxPercent(stdout);
        }
        catch
        {
            return null;
        }
    }

    public bool SetMaxProcessorStatePercent(int percent)
    {
        int clamped = Math.Clamp(percent, 50, 100);
        bool acOk = RunExitCode($"/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX {clamped}") == 0;
        bool dcOk = RunExitCode($"/setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX {clamped}") == 0;
        bool applyOk = RunExitCode("/setactive SCHEME_CURRENT") == 0;
        return (acOk || dcOk) && applyOk;
    }

    private int RunExitCode(string args)
    {
        try
        {
            var (code, _) = _executor.Run("powercfg.exe", args);
            return code;
        }
        catch
        {
            return -1;
        }
    }
}
