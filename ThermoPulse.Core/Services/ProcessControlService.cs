using System.Diagnostics;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Safely adjusts priority or terminates non-system processes contributing to thermal load.
/// </summary>
public static class ProcessControlService
{
    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System",
        "Idle",
        "Registry",
        "Memory Compression",
        "smss",
        "csrss",
        "wininit",
        "services",
        "lsass",
        "svchost",
        "winlogon",
        "fontdrvhost",
        "dwm",
        "explorer",
        "ThermoPulse"
    };

    public static bool IsProtectedProcess(string processName, int pid)
    {
        if (pid <= 4 || pid == Environment.ProcessId)
        {
            return true;
        }

        return ProtectedNames.Contains(processName.Trim());
    }

    public static bool SetPriority(int pid, ProcessPriorityClass priority)
    {
        try
        {
            using Process proc = Process.GetProcessById(pid);
            if (IsProtectedProcess(proc.ProcessName, pid))
            {
                return false;
            }

            proc.PriorityClass = priority;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryTerminate(int pid)
    {
        try
        {
            using Process proc = Process.GetProcessById(pid);
            if (IsProtectedProcess(proc.ProcessName, pid))
            {
                return false;
            }

            proc.Kill(entireProcessTree: false);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
