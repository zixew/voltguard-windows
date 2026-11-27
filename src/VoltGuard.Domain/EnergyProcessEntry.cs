namespace VoltGuard.Domain;

public enum EnergyImpactLevel
{
    Low,
    Medium,
    High
}

public sealed record EnergyProcessEntry(
    int ProcessId,
    string Name,
    double CpuPercent,
    double MemoryMb,
    EnergyImpactLevel Impact
)
{
    public static EnergyImpactLevel ClassifyCpu(double cpuPercent) => cpuPercent switch
    {
        >= 15.0 => EnergyImpactLevel.High,
        >= 4.0 => EnergyImpactLevel.Medium,
        _ => EnergyImpactLevel.Low
    };
}
