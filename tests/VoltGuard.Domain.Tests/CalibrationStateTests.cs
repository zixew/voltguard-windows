using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public class CalibrationStateTests
{
    [Fact]
    public void CalibrationFlow_ProgressesThroughAllFiveStages()
    {
        var t0 = new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero);
        var state = CalibrationState.Idle(80).Start(80, t0);
        Assert.Equal(CalibrationStage.ChargingTo100, state.Stage);

        state = state.Advance(BatteryTelemetry.Empty with { Percentage = 100, IsAcConnected = true }, t0.AddMinutes(20));
        Assert.Equal(CalibrationStage.HoldingAt100, state.Stage);

        state = state.Advance(BatteryTelemetry.Empty with { Percentage = 100, IsAcConnected = true }, t0.AddMinutes(55));
        Assert.Equal(CalibrationStage.DischargingTo15, state.Stage);

        state = state.Advance(BatteryTelemetry.Empty with { Percentage = 15, IsAcConnected = false }, t0.AddHours(2));
        Assert.Equal(CalibrationStage.HoldingAt15, state.Stage);

        state = state.Advance(BatteryTelemetry.Empty with { Percentage = 15, IsAcConnected = false }, t0.AddHours(2).AddMinutes(35));
        Assert.Equal(CalibrationStage.RestoringLimit, state.Stage);

        state = state.Advance(BatteryTelemetry.Empty with { Percentage = 55, IsAcConnected = true }, t0.AddHours(3));
        Assert.Equal(CalibrationStage.RestoringLimit, state.Stage);

        state = state.Advance(BatteryTelemetry.Empty with { Percentage = 80, IsAcConnected = true }, t0.AddHours(3).AddMinutes(15));
        Assert.Equal(CalibrationStage.Completed, state.Stage);
    }
}
