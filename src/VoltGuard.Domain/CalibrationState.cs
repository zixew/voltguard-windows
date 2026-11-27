namespace VoltGuard.Domain;

public enum CalibrationStage
{
    Idle = 0,
    ChargingTo100 = 1,
    HoldingAt100 = 2,
    DischargingTo15 = 3,
    HoldingAt15 = 4,
    RestoringLimit = 5,
    Completed = 6
}

public sealed record CalibrationState(
    CalibrationStage Stage,
    DateTimeOffset? StageStartedAt,
    int TargetAfterCalibrationPercent,
    string StatusMessage
)
{
    public static readonly TimeSpan HoldDuration = TimeSpan.FromMinutes(30);

    public static CalibrationState Idle(int targetLimit = 80) =>
        new(CalibrationStage.Idle, null, targetLimit, "Ready to start 5-stage calibration.");

    public CalibrationState Start(int currentLimit, DateTimeOffset now) =>
        new(CalibrationStage.ChargingTo100, now, currentLimit, "Stage 1/5: Charging battery to 100%. Keep AC connected.");

    public CalibrationState Advance(BatteryTelemetry telemetry, DateTimeOffset now)
    {
        var started = StageStartedAt ?? now;
        return Stage switch
        {
            CalibrationStage.ChargingTo100 when telemetry.Percentage >= 100 =>
                new(CalibrationStage.HoldingAt100, now, TargetAfterCalibrationPercent, "Stage 2/5: Holding at 100% for 30 minutes to settle cell voltage."),
            CalibrationStage.HoldingAt100 when now - started >= HoldDuration =>
                new(CalibrationStage.DischargingTo15, now, TargetAfterCalibrationPercent, "Stage 3/5: Unplug AC or switch to battery discharge down to 15%."),
            CalibrationStage.DischargingTo15 when telemetry.Percentage <= 15 =>
                new(CalibrationStage.HoldingAt15, now, TargetAfterCalibrationPercent, "Stage 4/5: Holding at 15% for 30 minutes to calibrate low-end gauge."),
            CalibrationStage.HoldingAt15 when now - started >= HoldDuration =>
                new(CalibrationStage.RestoringLimit, now, TargetAfterCalibrationPercent, $"Stage 5/5: Reconnect AC to restore daily limit ({TargetAfterCalibrationPercent}%)."),
            CalibrationStage.RestoringLimit when telemetry.IsAcConnected && telemetry.Percentage >= Math.Min(TargetAfterCalibrationPercent, 50) =>
                new(CalibrationStage.Completed, now, TargetAfterCalibrationPercent, "Calibration complete. Daily charge limit restored."),
            _ => this
        };
    }
}
