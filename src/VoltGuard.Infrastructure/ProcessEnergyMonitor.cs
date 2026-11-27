using System.Diagnostics;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed class ProcessEnergyMonitor
{
    private static readonly HashSet<string> CriticalSystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "smss", "csrss", "wininit", "winlogon",
        "services", "lsass", "svchost", "dwm", "fontdrvhost", "Memory Compression"
    };

    private readonly object _sampleLock = new();
    private readonly Dictionary<int, (TimeSpan Cpu, DateTimeOffset Timestamp, DateTime StartTime)> _previousSamples = new();

    public IReadOnlyList<EnergyProcessEntry> SampleTopProcesses(int maxCount = 25)
    {
        var now = DateTimeOffset.UtcNow;
        var cpuCores = Math.Max(1, Environment.ProcessorCount);
        var results = new List<EnergyProcessEntry>();
        var seenIds = new HashSet<int>();

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4) continue;
                seenIds.Add(proc.Id);

                var totalCpu = proc.TotalProcessorTime;
                var startTime = proc.StartTime;
                double cpuPct = 0;

                lock (_sampleLock)
                {
                    if (_previousSamples.TryGetValue(proc.Id, out var prev) && prev.StartTime == startTime)
                    {
                        var elapsedMs = (now - prev.Timestamp).TotalMilliseconds;
                        if (elapsedMs > 100)
                        {
                            var cpuDeltaMs = Math.Max(0, (totalCpu - prev.Cpu).TotalMilliseconds);
                            cpuPct = Math.Clamp((cpuDeltaMs / (elapsedMs * cpuCores)) * 100.0, 0, 100);
                        }
                    }

                    _previousSamples[proc.Id] = (totalCpu, now, startTime);
                }

                var memMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);

                results.Add(new EnergyProcessEntry(
                    ProcessId: proc.Id,
                    Name: proc.ProcessName,
                    CpuPercent: Math.Round(cpuPct, 1),
                    MemoryMb: memMb,
                    Impact: EnergyProcessEntry.ClassifyCpu(cpuPct)
                ));
            }
            catch { }
            finally
            {
                proc.Dispose();
            }
        }

        lock (_sampleLock)
        {
            foreach (var staleId in _previousSamples.Keys.Where(id => !seenIds.Contains(id)).ToList())
                _previousSamples.Remove(staleId);
        }

        return results
            .OrderByDescending(p => p.CpuPercent)
            .ThenByDescending(p => p.MemoryMb)
            .Take(maxCount)
            .ToList();
    }

    public static bool IsProtectedProcess(int processId, string? processName) =>
        processId <= 4 ||
        processId == Environment.ProcessId ||
        (!string.IsNullOrWhiteSpace(processName) && CriticalSystemProcesses.Contains(processName));

    public bool TryTerminateProcess(int processId)
    {
        try
        {
            using var proc = Process.GetProcessById(processId);
            if (IsProtectedProcess(proc.Id, proc.ProcessName) || proc.HasExited)
                return false;

            proc.Kill();
            proc.WaitForExit(1500);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
