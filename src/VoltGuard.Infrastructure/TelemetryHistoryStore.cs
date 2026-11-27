using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed record TelemetrySample(
    DateTimeOffset Timestamp,
    int Percentage,
    double Wattage,
    double? TemperatureCelsius,
    int FullChargeCapacityMwh,
    int DesignCapacityMwh
);

public sealed class TelemetryHistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    private readonly string _historyPath;
    private readonly List<TelemetrySample> _samples = [];
    private DateTimeOffset _lastSavedAt = DateTimeOffset.MinValue;

    public TelemetryHistoryStore(string? customPath = null)
    {
        _historyPath = customPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "VoltGuard",
            "telemetry-history.json");
        Load();
    }

    public IReadOnlyList<TelemetrySample> Samples => _samples;

    public void Record(BatteryTelemetry telemetry, bool forceSave = false)
    {
        if (!telemetry.HasBattery) return;

        var now = DateTimeOffset.UtcNow;
        if (_samples.Count > 0 && (now - _samples[^1].Timestamp) < TimeSpan.FromSeconds(30) && !forceSave)
            return;

        _samples.Add(new TelemetrySample(
            Timestamp: now,
            Percentage: telemetry.Percentage,
            Wattage: Math.Round(telemetry.PowerWatts, 2),
            TemperatureCelsius: telemetry.TemperatureCelsius.HasValue ? Math.Round(telemetry.TemperatureCelsius.Value, 1) : null,
            FullChargeCapacityMwh: telemetry.FullChargeCapacityMwh,
            DesignCapacityMwh: telemetry.DesignCapacityMwh));

        PruneOldSamples(now);

        if (forceSave || (now - _lastSavedAt) >= TimeSpan.FromSeconds(60))
        {
            Save();
            _lastSavedAt = now;
        }
    }

    public IReadOnlyList<TelemetrySample> GetWindow(TimeSpan window)
    {
        var cutoff = DateTimeOffset.UtcNow - window;
        return _samples.Where(s => s.Timestamp >= cutoff).ToList();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_historyPath)!;
            Directory.CreateDirectory(dir);
            var temp = _historyPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_samples, JsonOptions));
            File.Move(temp, _historyPath, overwrite: true);
        }
        catch { }
    }

    public string ExportCsv(string destinationPath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("TimestampUtc,Percentage,PowerWatts,TemperatureCelsius,FullChargeCapacityMwh,DesignCapacityMwh");
        foreach (var s in _samples)
        {
            sb.Append(s.Timestamp.ToString("O", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.Percentage.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.Wattage.ToString("F2", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.TemperatureCelsius?.ToString("F1", CultureInfo.InvariantCulture) ?? string.Empty).Append(',');
            sb.Append(s.FullChargeCapacityMwh.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.AppendLine(s.DesignCapacityMwh.ToString(CultureInfo.InvariantCulture));
        }

        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(destinationPath, sb.ToString(), Encoding.UTF8);
        return destinationPath;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_historyPath)) return;
            var json = File.ReadAllText(_historyPath);
            var loaded = JsonSerializer.Deserialize<List<TelemetrySample>>(json, JsonOptions);
            if (loaded is null) return;
            _samples.Clear();
            _samples.AddRange(loaded);
            PruneOldSamples(DateTimeOffset.UtcNow);
        }
        catch { }
    }

    private void PruneOldSamples(DateTimeOffset now)
    {
        var cutoff = now - TimeSpan.FromDays(7);
        _samples.RemoveAll(s => s.Timestamp < cutoff);
        if (_samples.Count > 10_080)
            _samples.RemoveRange(0, _samples.Count - 10_080);
    }
}
