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
    private readonly object _samplesLock = new();
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private readonly List<TelemetrySample> _samples = [];
    private readonly Task _initialLoadTask;
    private DateTimeOffset _lastSavedAt = DateTimeOffset.MinValue;

    public TelemetryHistoryStore(string? customPath = null)
    {
        _historyPath = customPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "VoltGuard",
            "telemetry-history.json");
        _initialLoadTask = LoadAsync();
    }

    public Task WaitForInitialLoadAsync() => _initialLoadTask;

    public IReadOnlyList<TelemetrySample> Samples
    {
        get
        {
            lock (_samplesLock)
                return _samples.ToArray();
        }
    }

    public void Record(BatteryTelemetry telemetry, bool forceSave = false)
    {
        if (!telemetry.HasBattery) return;

        bool shouldSave;
        lock (_samplesLock)
        {
            var now = DateTimeOffset.UtcNow;
            if (_samples.Count > 0 && (now - _samples[^1].Timestamp) < TimeSpan.FromSeconds(30) && !forceSave)
                return;

            _samples.Add(new TelemetrySample(
                Timestamp: now,
                Percentage: telemetry.Percentage,
                Wattage: Math.Round(telemetry.PowerWatts, 2),
                TemperatureCelsius: telemetry.TemperatureCelsius > 0 ? Math.Round(telemetry.TemperatureCelsius, 1) : null,
                FullChargeCapacityMwh: telemetry.FullChargeCapacityMwh,
                DesignCapacityMwh: telemetry.DesignCapacityMwh));

            PruneOldSamplesLocked(now);

            shouldSave = forceSave || (now - _lastSavedAt) >= TimeSpan.FromSeconds(60);
            if (shouldSave)
                _lastSavedAt = now;
        }

        if (shouldSave)
            _ = SaveAsync();
    }

    public IReadOnlyList<TelemetrySample> GetWindow(TimeSpan window)
    {
        var cutoff = DateTimeOffset.UtcNow - window;
        lock (_samplesLock)
            return _samples.Where(s => s.Timestamp >= cutoff).ToList();
    }

    public void Save() => _ = SaveAsync();

    public async Task SaveAsync()
    {
        TelemetrySample[] snapshot;
        lock (_samplesLock)
        {
            snapshot = _samples.ToArray();
        }

        await _saveLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var dir = Path.GetDirectoryName(_historyPath)!;
            Directory.CreateDirectory(dir);
            var temp = _historyPath + ".tmp";
            var json = await Task.Run(() => JsonSerializer.Serialize(snapshot, JsonOptions)).ConfigureAwait(false);
            await File.WriteAllTextAsync(temp, json).ConfigureAwait(false);
            File.Move(temp, _historyPath, overwrite: true);
        }
        catch { }
        finally
        {
            _saveLock.Release();
        }
    }

    public string ExportCsv(string destinationPath)
    {
        TelemetrySample[] snapshot;
        lock (_samplesLock)
            snapshot = _samples.ToArray();

        var sb = new StringBuilder();
        sb.AppendLine("TimestampUtc,Percentage,PowerWatts,TemperatureCelsius,FullChargeCapacityMwh,DesignCapacityMwh");
        foreach (var s in snapshot)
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

    public async Task LoadAsync()
    {
        try
        {
            if (!File.Exists(_historyPath)) return;
            var json = await File.ReadAllTextAsync(_historyPath).ConfigureAwait(false);
            var loaded = await Task.Run(() => JsonSerializer.Deserialize<List<TelemetrySample>>(json, JsonOptions)).ConfigureAwait(false);
            if (loaded is null) return;

            lock (_samplesLock)
            {
                if (_samples.Count == 0)
                {
                    _samples.AddRange(loaded);
                }
                else
                {
                    var combined = loaded.Concat(_samples).OrderBy(s => s.Timestamp).ToList();
                    _samples.Clear();
                    _samples.AddRange(combined);
                }
                PruneOldSamplesLocked(DateTimeOffset.UtcNow);
            }
        }
        catch { }
    }

    private void PruneOldSamplesLocked(DateTimeOffset now)
    {
        var cutoff = now - TimeSpan.FromDays(7);
        _samples.RemoveAll(s => s.Timestamp < cutoff);
        if (_samples.Count > 10_080)
            _samples.RemoveRange(0, _samples.Count - 10_080);
    }
}
