using System.Diagnostics;
using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

public readonly record struct RawProcessSample(int Pid, string Name, TimeSpan CpuTime, long WorkingSetBytes);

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

    public static IReadOnlyList<ProcessCpuUsage> ComputeTopFromSamples(
        IDictionary<int, (TimeSpan CpuTime, DateTime TimestampUtc)> previous,
        IReadOnlyList<RawProcessSample> currentSamples,
        DateTime nowUtc,
        int logicalProcessors,
        int count = 5)
    {
        var currentPids = new HashSet<int>();
        var results = new List<ProcessCpuUsage>();

        foreach (RawProcessSample sample in currentSamples)
        {
            if (sample.Pid == 0)
            {
                continue;
            }

            currentPids.Add(sample.Pid);

            if (previous.TryGetValue(sample.Pid, out var prev))
            {
                double pct = ComputeCpuPercent(
                    prev.CpuTime,
                    prev.TimestampUtc,
                    sample.CpuTime,
                    nowUtc,
                    logicalProcessors);

                if (pct >= 0.1)
                {
                    results.Add(new ProcessCpuUsage(
                        sample.Pid,
                        sample.Name,
                        Math.Round(pct, 1),
                        Math.Round(sample.WorkingSetBytes / (1024.0 * 1024.0), 0)));
                }
            }

            previous[sample.Pid] = (sample.CpuTime, nowUtc);
        }

        foreach (int stalePid in previous.Keys.Where(k => !currentPids.Contains(k)).ToList())
        {
            previous.Remove(stalePid);
        }

        return results
            .OrderByDescending(p => p.CpuPercent)
            .ThenByDescending(p => p.WorkingSetMb)
            .Take(count)
            .ToList();
    }

    public IReadOnlyList<ProcessCpuUsage> SampleTopProcesses(int count = 5)
    {
        DateTime now = DateTime.UtcNow;
        var currentSamples = new List<RawProcessSample>();

        foreach (Process proc in Process.GetProcesses())
        {
            using (proc)
            {
                if (proc.Id == 0)
                {
                    continue;
                }

                try
                {
                    currentSamples.Add(new RawProcessSample(
                        proc.Id,
                        proc.ProcessName,
                        proc.TotalProcessorTime,
                        proc.WorkingSet64));
                }
                catch
                {
                    // Protected/exited system processes may throw AccessDenied or InvalidOperationException.
                }
            }
        }

        return ComputeTopFromSamples(_previous, currentSamples, now, _logicalProcessors, count);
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
