using System.Diagnostics;
using System.Security.Principal;
using System.Text;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Manages elevated startup registration via Windows Task Scheduler (ThermoPulse task).
/// </summary>
public static class AutoStartService
{
    public const string TaskName = "ThermoPulse";

    public static bool IsEnabled()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/Query /TN \"{TaskName}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            proc?.WaitForExit(3000);
            return proc?.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled, string? executablePath = null)
    {
        string targetExe = executablePath ?? Environment.ProcessPath ?? string.Empty;
        if (enabled && (string.IsNullOrWhiteSpace(targetExe) || !File.Exists(targetExe)))
        {
            return false;
        }

        string userId = WindowsIdentity.GetCurrent().Name;
        string psScript = enabled
            ? BuildEnableScript(targetExe, userId)
            : BuildDisableScript();

        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));
        bool isAdmin = LibreHardwareThermalProvider.IsProcessElevated();

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                UseShellExecute = !isAdmin,
                CreateNoWindow = isAdmin
            };

            if (!isAdmin)
            {
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
            }

            using var proc = Process.Start(psi);
            proc?.WaitForExit(15000);
            return proc?.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static string BuildEnableScript(string exePath, string userId)
    {
        string escapedExe = exePath.Replace("'", "''");
        string escapedDir = (Path.GetDirectoryName(exePath) ?? string.Empty).Replace("'", "''");
        string escapedUser = userId.Replace("'", "''");

        return
            $"$action = New-ScheduledTaskAction -Execute '{escapedExe}' -WorkingDirectory '{escapedDir}'; " +
            $"$trigger = New-ScheduledTaskTrigger -AtLogOn -User '{escapedUser}'; " +
            "$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -StartWhenAvailable; " +
            $"$principal = New-ScheduledTaskPrincipal -UserId '{escapedUser}' -LogonType Interactive -RunLevel Highest; " +
            $"Register-ScheduledTask -TaskName '{TaskName}' -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Force -ErrorAction Stop | Out-Null";
    }

    public static string BuildDisableScript()
    {
        return $"if (Get-ScheduledTask -TaskName '{TaskName}' -ErrorAction SilentlyContinue) {{ Unregister-ScheduledTask -TaskName '{TaskName}' -Confirm:$false -ErrorAction Stop }}";
    }
}
