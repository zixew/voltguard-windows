namespace VoltGuard.Domain;

public enum AppThemeMode
{
    ObsidianSlate,
    PaperLight,
    NordicMist,
    MidnightAmber
}

public enum AppLanguage
{
    English,
    Indonesian
}

public enum TrayIconStyle
{
    Percentage,
    Wattage,
    Temperature,
    Shield
}

public enum BatteryColorStyle
{
    AdaptiveSpectrum,
    ThermalReactive,
    ThemeAccent
}

public sealed record CustomChargeProfile(
    int ChargeLimitPercent,
    bool IsLimitEnabled,
    bool IsSailingEnabled,
    int SailingHysteresisPercent,
    bool IsThermalGuardEnabled,
    double MaxTemperatureCelsius
);

public sealed record AppSettings(
    int ChargeLimitPercent = 80,
    bool IsLimitEnabled = true,
    bool IsSailingEnabled = true,
    int SailingHysteresisPercent = 5,
    bool IsThermalGuardEnabled = true,
    double MaxTemperatureCelsius = 43.0,
    bool LaunchAtStartup = false,
    bool RestoreOnQuit = true,
    bool ShowTrayPercentage = true,
    TrayIconStyle TrayStyle = TrayIconStyle.Percentage,
    bool PopoverCompactMode = false,
    bool PopoverShowQuickLimits = true,
    bool PreventSleepDuringActiveGuard = true,
    bool EnableTrayNotifications = true,
    bool AutoCheckUpdates = true,
    bool AutoInstallSilentUpdates = false,
    AppThemeMode Theme = AppThemeMode.ObsidianSlate,
    string AccentHex = "#10B981",
    double CornerRadius = 12.0,
    AppLanguage Language = AppLanguage.English,
    List<ScheduleRule>? Schedules = null,
    bool EnableSoundAlerts = true,
    string? WebhookUrl = null,
    bool TriggerWebhookOnLimit = false,
    bool TriggerWebhookOnThermal = false,
    string? ChargeOnWebhookUrl = null,
    bool HasCompletedOnboarding = false,
    List<ProcessProfileRule>? ProcessProfiles = null,
    BatteryColorStyle BatteryCellColorStyle = BatteryColorStyle.AdaptiveSpectrum,
    bool UseCustomWallpaper = false,
    string? CustomWallpaperPath = null,
    double WallpaperScrimOpacity = 0.70,
    double SurfaceOpacity = 0.94,
    bool ManualDischarge = false,
    bool AutoDischarge = false,
    bool ClamshellDischarge = false,
    bool StopChargingOnSleep = false,
    CustomChargeProfile? CustomProfile = null
)
{
    public static AppSettings Default { get; } = new(
        ChargeLimitPercent: 80,
        IsLimitEnabled: true,
        IsSailingEnabled: true,
        SailingHysteresisPercent: 5,
        IsThermalGuardEnabled: true,
        MaxTemperatureCelsius: 43.0,
        LaunchAtStartup: false,
        RestoreOnQuit: true,
        ShowTrayPercentage: true,
        TrayStyle: TrayIconStyle.Percentage,
        PopoverCompactMode: false,
        PopoverShowQuickLimits: true,
        PreventSleepDuringActiveGuard: true,
        EnableTrayNotifications: true,
        AutoCheckUpdates: true,
        AutoInstallSilentUpdates: false,
        Theme: AppThemeMode.ObsidianSlate,
        AccentHex: "#10B981",
        CornerRadius: 12.0,
        Language: AppLanguage.English,
        Schedules:
        [
            new ScheduleRule(
                Id: Guid.Parse("11111111-1111-1111-1111-111111111111"),
                Name: "Weekday Desk",
                Days: [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
                TriggerTime: new TimeOnly(8, 30),
                TargetLimitPercent: 80,
                StartCalibration: false,
                IsEnabled: true
            ),
            new ScheduleRule(
                Id: Guid.Parse("22222222-2222-2222-2222-222222222222"),
                Name: "Friday Travel Top-Up",
                Days: [DayOfWeek.Friday],
                TriggerTime: new TimeOnly(16, 0),
                TargetLimitPercent: 100,
                StartCalibration: false,
                IsEnabled: false
            )
        ],
        EnableSoundAlerts: true,
        WebhookUrl: null,
        TriggerWebhookOnLimit: false,
        TriggerWebhookOnThermal: false,
        ChargeOnWebhookUrl: null,
        HasCompletedOnboarding: false,
        ProcessProfiles:
        [
            new ProcessProfileRule(
                Id: Guid.Parse("33333333-3333-3333-3333-333333333333"),
                ProcessName: "blender",
                PowerPlanName: "HighPerf",
                MaxTempCelsius: 36.5,
                TargetLimitPercent: null,
                IsEnabled: false
            )
        ]
    );

    public ChargePolicy ToPolicy(bool topUpTo100Active) => new(
        ChargeLimitPercent: ChargeLimitPercent,
        IsLimitEnabled: IsLimitEnabled,
        IsSailingEnabled: IsSailingEnabled,
        SailingHysteresisPercent: SailingHysteresisPercent,
        IsThermalGuardEnabled: IsThermalGuardEnabled,
        MaxTemperatureCelsius: MaxTemperatureCelsius,
        TopUpTo100Active: topUpTo100Active
    );
}
