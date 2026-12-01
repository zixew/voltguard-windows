using System.Globalization;
using System.Net;

namespace VoltGuard.Domain;

public enum UnderpoweredChargerStatus
{
    Normal,
    DrainingPending,
    AlertTriggered,
    AlertActive
}

public sealed class UnderpoweredChargerDetector
{
    public double ThresholdWatts { get; }
    public double DwellSeconds { get; }
    public double CooldownSeconds { get; }

    private DateTimeOffset? _drainStartAt;
    private DateTimeOffset? _lastAlertAt;

    public UnderpoweredChargerDetector(
        double thresholdWatts = -2.0,
        double dwellSeconds = 120.0,
        double cooldownSeconds = 1800.0)
    {
        ThresholdWatts = thresholdWatts;
        DwellSeconds = dwellSeconds;
        CooldownSeconds = cooldownSeconds;
    }

    public UnderpoweredChargerStatus Evaluate(
        bool isAcConnected,
        double batteryPowerWatts,
        GuardStatus status,
        DateTimeOffset? now = null)
    {
        var currentTime = now ?? DateTimeOffset.UtcNow;

        if (!isAcConnected
            || double.IsNaN(batteryPowerWatts)
            || double.IsInfinity(batteryPowerWatts)
            || status is GuardStatus.CalibrationActive or GuardStatus.LimitReachedPaused or GuardStatus.SailingHold or GuardStatus.ThermalPaused)
        {
            _drainStartAt = null;
            return UnderpoweredChargerStatus.Normal;
        }

        if (batteryPowerWatts < ThresholdWatts)
        {
            if (_drainStartAt is null)
            {
                _drainStartAt = currentTime;
                return UnderpoweredChargerStatus.DrainingPending;
            }

            if ((currentTime - _drainStartAt.Value).TotalSeconds < DwellSeconds)
                return UnderpoweredChargerStatus.DrainingPending;

            if (_lastAlertAt is null || (currentTime - _lastAlertAt.Value).TotalSeconds >= CooldownSeconds)
            {
                _lastAlertAt = currentTime;
                return UnderpoweredChargerStatus.AlertTriggered;
            }

            return UnderpoweredChargerStatus.AlertActive;
        }

        _drainStartAt = null;
        return UnderpoweredChargerStatus.Normal;
    }
}

public sealed record BatteryLifespanEstimate(
    int? RemainingCyclesTo80,
    int? EstimatedMonthsTo80,
    bool AlreadyBelowThreshold
);

public static class BatteryLifespanEstimator
{
    public static BatteryLifespanEstimate Estimate(double healthPercent, int cycleCount)
    {
        if (!double.IsFinite(healthPercent))
            return new BatteryLifespanEstimate(null, null, false);

        var clampedHealth = Math.Clamp(BatteryTelemetry.SanitizeDouble(healthPercent, 100.0), 0.0, 100.0);
        if (clampedHealth <= 80.0)
            return new BatteryLifespanEstimate(0, 0, true);

        if (cycleCount < 15)
            return new BatteryLifespanEstimate(null, null, false);

        var wearPercent = Math.Max(0.5, 100.0 - clampedHealth);
        var wearPerCycle = wearPercent / cycleCount;
        if (wearPerCycle <= 0)
            return new BatteryLifespanEstimate(null, null, false);

        var remainingHealthMargin = clampedHealth - 80.0;
        var remainingCycles = Math.Max(1, Math.Min((int)Math.Round(remainingHealthMargin / wearPerCycle), 5000));
        var estimatedMonths = Math.Max(1, (int)Math.Round(remainingCycles / 15.0));
        return new BatteryLifespanEstimate(remainingCycles, estimatedMonths, false);
    }
}

public static class HealthReportFormatter
{
    public static string FormatPrintableHtml(
        string oemModel,
        BatteryTelemetry telemetry,
        BatteryLifespanEstimate estimate,
        bool isIndonesian = false,
        DateTimeOffset? generatedAt = null)
    {
        var timestamp = (generatedAt ?? DateTimeOffset.Now).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var safeModel = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(oemModel) ? "Windows PC" : oemModel);

        string lifespanLine;
        if (estimate.AlreadyBelowThreshold)
        {
            lifespanLine = isIndonesian
                ? "Kesehatan sudah di bawah ambang 80%"
                : "Health is already below the 80% threshold";
        }
        else if (estimate.RemainingCyclesTo80 is int cycles && estimate.EstimatedMonthsTo80 is int months)
        {
            lifespanLine = isIndonesian
                ? $"~{cycles} siklus (~{months} bulan) lagi menuju 80%"
                : $"~{cycles} cycles (~{months} months) remaining to 80%";
        }
        else
        {
            lifespanLine = isIndonesian
                ? "Kondisi sangat baik — mengumpulkan tren siklus"
                : "Healthy — gathering wear trend";
        }

        var title = isIndonesian ? "Laporan Kesehatan Baterai VoltGuard" : "VoltGuard Battery Health Report";
        var printLabel = isIndonesian ? "Cetak / Simpan PDF" : "Print / Save PDF";
        var lang = isIndonesian ? "id" : "en";

        return $$"""
            <!DOCTYPE html>
            <html lang="{{lang}}">
            <head>
              <meta charset="utf-8">
              <title>{{title}}</title>
              <style>
                body { font-family: "Segoe UI", system-ui, sans-serif; color: #0F172A; max-width: 780px; margin: 32px auto; padding: 0 20px; }
                .header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 16px; }
                h1 { font-size: 22px; margin: 0 0 4px 0; }
                .meta { color: #475569; font-size: 13px; }
                .print-btn { padding: 8px 14px; border-radius: 8px; border: 1px solid #CBD5E1; background: #F8FAFC; cursor: pointer; font-weight: 600; }
                .grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; margin-bottom: 20px; }
                .card { border: 1px solid #CBD5E1; border-radius: 10px; padding: 12px; margin-bottom: 12px; }
                .label { font-size: 11px; color: #64748B; text-transform: uppercase; }
                .val { font-size: 20px; font-weight: 700; margin-top: 4px; }
                @media print { body { margin: 12px; } .print-btn { display: none; } }
              </style>
            </head>
            <body>
              <div class="header">
                <div>
                  <h1>{{title}}</h1>
                  <div class="meta">{{safeModel}} · {{timestamp}}</div>
                </div>
                <button class="print-btn" onclick="window.print()">{{printLabel}}</button>
              </div>
              <div class="grid">
                <div class="card"><div class="label">Health</div><div class="val">{{BatteryTelemetry.SanitizeDouble(telemetry.HealthPercentage, 100.0):F1}}%</div></div>
                <div class="card"><div class="label">Cycles</div><div class="val">{{telemetry.CycleCount}}</div></div>
                <div class="card"><div class="label">Capacity</div><div class="val">{{telemetry.FullChargeCapacityMwh}} / {{telemetry.DesignCapacityMwh}} mWh</div></div>
              </div>
              <div class="card"><strong>Lifespan Estimate:</strong> {{lifespanLine}}</div>
              <div class="card"><strong>Temperature:</strong> {{BatteryTelemetry.SanitizeDouble(telemetry.TemperatureCelsius):F1}} °C · <strong>Voltage:</strong> {{BatteryTelemetry.SanitizeDouble(telemetry.VoltageVolts):F2}} V · <strong>OEM:</strong> {{WebUtility.HtmlEncode(telemetry.OemVendor)}}</div>
            </body>
            </html>
            """;
    }
}
