using System.Diagnostics;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Samples per-process CPU deltas across polling ticks to identify the hottest workloads.
/// </summary>
public sealed class ProcessCpuSampler
{
    private readonly Dictionary<int, (TimeSpan CpuTime, DateTime TimestampUtc)> _previous = new();
    private readonly int _logicalProcessors;

    public ProcessCpuSampler(int? logicalProcessors = null)
    {
        _logicalProcessors = Math.Max(1, logicalProcessors ?? Environment.ProcessorCount);
    }

    /// <summary>
    /// Computes normalized CPU usage percentage from two CPU time samples.
    /// </summary>
    public static double ComputeCpuPercent(
        TimeSpan previousCpuTime,
        DateTime previousTimestampUtc,
        TimeSpan currentCpuTime,
        DateTime currentTimestampUtc,
        int logicalProcessors)
    {
        double elapsedMs = (currentTimestampUtc - previousTimestampUtc).TotalMilliseconds;
        if (elapsedMs <= 0 || logicalProcessors <= 0)
        {
            return 0d;
        }

        double cpuDeltaMs = (currentCpuTime - previousCpuTime).TotalMilliseconds;
        if (cpuDeltaMs <= 0)
        {
            return 0d;
        }

        double rawPercent = (cpuDeltaMs / (elapsedMs * logicalProcessors)) * 100.0;
        return Math.Clamp(rawPercent, 0.0, 100.0);
    }

    public IReadOnlyList<ProcessCpuUsage> SampleTopProcesses(int count = 5)
    {
        DateTime now = DateTime.UtcNow;
        var currentPids = new HashSet<int>();
        var results = new List<ProcessCpuUsage>();

        foreach (Process proc in Process.GetProcesses())
        {
            using (proc)
            {
                int pid = proc.Id;
                if (pid == 0)
                {
                    continue;
                }

                currentPids.Add(pid);

                try
                {
                    TimeSpan cpuTime = proc.TotalProcessorTime;
                    long workingSetBytes = proc.WorkingSet64;

                    if (_previous.TryGetValue(pid, out var prev))
                    {
                        double pct = ComputeCpuPercent(
                            prev.CpuTime,
                            prev.TimestampUtc,
                            cpuTime,
                            now,
                            _logicalProcessors);

                        if (pct >= 0.1)
                        {
                            results.Add(new ProcessCpuUsage(
                                pid,
                                proc.ProcessName,
                                Math.Round(pct, 1),
                                Math.Round(workingSetBytes / (1024.0 * 1024.0), 0)));
                        }
                    }

                    _previous[pid] = (cpuTime, now);
                }
                catch
                {
                    // Protected/exited system processes may throw AccessDenied or InvalidOperationException.
                }
            }
        }

        foreach (int stalePid in _previous.Keys.Where(k => !currentPids.Contains(k)).ToList())
        {
            _previous.Remove(stalePid);
        }

        return results
            .OrderByDescending(p => p.CpuPercent)
            .ThenByDescending(p => p.WorkingSetMb)
            .Take(count)
            .ToList();
    }

    public static string? TryGetExecutablePath(int pid)
    {
        try
        {
            using Process proc = Process.GetProcessById(pid);
            return proc.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }
}
