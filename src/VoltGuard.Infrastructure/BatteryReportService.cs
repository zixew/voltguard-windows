using System.Diagnostics;
using System.IO;
using System.Xml.Linq;

namespace VoltGuard.Infrastructure;

public sealed record BatteryReportSession(
    string StartTime,
    string State,
    string Source,
    string CapacityRemaining
);

public sealed record BatteryReportSummary(
    bool Success,
    string SystemModel,
    string BiosVersion,
    string OsBuild,
    string ConnectedStandby,
    int DesignCapacityMwh,
    int FullChargeCapacityMwh,
    int CycleCount,
    IReadOnlyList<BatteryReportSession> RecentSessions,
    string? ErrorMessage = null
);

public sealed class BatteryReportService
{
    public async Task<BatteryReportSummary> GenerateAndParseAsync(CancellationToken ct = default)
    {
        var tempXml = Path.Combine(Path.GetTempPath(), $"voltguard-battery-{Guid.NewGuid():N}.xml");
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "powercfg.exe"),
                Arguments = $"/batteryreport /xml /output \"{tempXml}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return EmptyFailure("Unable to launch powercfg.exe.");

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));
            await proc.WaitForExitAsync(timeoutCts.Token);

            if (!File.Exists(tempXml))
                return EmptyFailure("Windows did not produce a battery report XML (battery may not be present).");

            var xmlText = await File.ReadAllTextAsync(tempXml, timeoutCts.Token);
            return ParseXml(xmlText);
        }
        catch (Exception ex)
        {
            return EmptyFailure(ex.Message);
        }
        finally
        {
            try
            {
                if (File.Exists(tempXml)) File.Delete(tempXml);
            }
            catch { }
        }
    }

    public static BatteryReportSummary ParseXml(string xmlContent)
    {
        if (string.IsNullOrWhiteSpace(xmlContent))
            return EmptyFailure("Empty battery report XML.");

        try
        {
            var doc = XDocument.Parse(xmlContent);
            var root = doc.Root;
            if (root is null) return EmptyFailure("Invalid XML root.");

            var ns = root.Name.Namespace;
            var sysInfo = root.Element(ns + "SystemInformation");
            var manufacturer = sysInfo?.Element(ns + "SystemManufacturer")?.Value?.Trim() ?? string.Empty;
            var product = sysInfo?.Element(ns + "SystemProductName")?.Value?.Trim() ?? string.Empty;
            var systemModel = $"{manufacturer} {product}".Trim();
            if (string.IsNullOrWhiteSpace(systemModel)) systemModel = "Windows PC";

            var bios = sysInfo?.Element(ns + "BIOSVersion")?.Value?.Trim() ?? "Unknown";
            var osBuild = sysInfo?.Element(ns + "OSBuild")?.Value?.Trim() ?? "Unknown";
            var cs = sysInfo?.Element(ns + "ConnectedStandby")?.Value?.Trim() ?? "Unknown";

            var battery = root.Element(ns + "Batteries")?.Element(ns + "Battery");
            int.TryParse(battery?.Element(ns + "DesignCapacity")?.Value, out var designCap);
            int.TryParse(battery?.Element(ns + "FullChargeCapacity")?.Value, out var fullCap);
            int.TryParse(battery?.Element(ns + "CycleCount")?.Value, out var cycles);

            var sessions = root.Element(ns + "RecentUsage")?
                .Elements(ns + "UsageEntry")
                .TakeLast(6)
                .Reverse()
                .Select(e =>
                {
                    var ts = e.Attribute("Timestamp")?.Value ?? "";
                    if (DateTimeOffset.TryParse(ts, out var dto))
                        ts = dto.ToLocalTime().ToString("MM-dd HH:mm");
                    var state = e.Attribute("EntryType")?.Value ?? "Active";
                    var ac = e.Attribute("AC")?.Value == "1" ? "AC" : "Battery";
                    var pct = e.Attribute("ChargeCapacity")?.Value ?? "--";
                    return new BatteryReportSession(ts, state, ac, $"{pct} mWh");
                })
                .ToList() ?? [];

            return new BatteryReportSummary(
                Success: true,
                SystemModel: systemModel,
                BiosVersion: bios,
                OsBuild: osBuild,
                ConnectedStandby: cs,
                DesignCapacityMwh: designCap,
                FullChargeCapacityMwh: fullCap,
                CycleCount: cycles,
                RecentSessions: sessions);
        }
        catch (Exception ex)
        {
            return EmptyFailure(ex.Message);
        }
    }

    private static BatteryReportSummary EmptyFailure(string error) => new(
        Success: false,
        SystemModel: "Unavailable",
        BiosVersion: "--",
        OsBuild: "--",
        ConnectedStandby: "--",
        DesignCapacityMwh: 0,
        FullChargeCapacityMwh: 0,
        CycleCount: 0,
        RecentSessions: [],
        ErrorMessage: error);
}
