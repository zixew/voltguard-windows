using System.Diagnostics;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed class ProcessEnergyMonitor
{
    private readonly Dictionary<int, (TimeSpan Cpu, DateTimeOffset Timestamp)> _previousSamples = new();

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
                double cpuPct = 0;

                if (_previousSamples.TryGetValue(proc.Id, out var prev))
                {
                    var elapsedMs = (now - prev.Timestamp).TotalMilliseconds;
                    if (elapsedMs > 100)
                    {
                        var cpuDeltaMs = (totalCpu - prev.Cpu).TotalMilliseconds;
                        cpuPct = Math.Clamp((cpuDeltaMs / (elapsedMs * cpuCores)) * 100.0, 0, 100);
                    }
                }

                _previousSamples[proc.Id] = (totalCpu, now);
                var memMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);

                results.Add(new EnergyProcessEntry(
                    ProcessId: proc.Id,
                    Name: proc.ProcessName,
                    CpuPercent: Math.Round(cpuPct, 1),
                    MemoryMb: memMb,
                    Impact: EnergyProcessEntry.ClassifyCpu(cpuPct)
                ));
            }
            catch { /* Access denied or exited process */ }
            finally
            {
                proc.Dispose();
            }
        }

        foreach (var staleId in _previousSamples.Keys.Where(id => !seenIds.Contains(id)).ToList())
            _previousSamples.Remove(staleId);

        return results
            .OrderByDescending(p => p.CpuPercent)
            .ThenByDescending(p => p.MemoryMb)
            .Take(maxCount)
            .ToList();
    }

    public bool TryTerminateProcess(int processId)
    {
        try
        {
            using var proc = Process.GetProcessById(processId);
            proc.Kill(entireProcessTree: true);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
