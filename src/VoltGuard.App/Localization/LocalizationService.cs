using System.ComponentModel;
using VoltGuard.Domain;

namespace VoltGuard.App.Localization;

public sealed class LocalizationService : INotifyPropertyChanged
{
    private AppLanguage _language = AppLanguage.English;

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppLanguage Language => _language;

    public string this[string key] => Get(key, _language);

    public void SetLanguage(AppLanguage language)
    {
        if (_language == language) return;
        _language = language;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    public static string Get(string key, AppLanguage lang)
    {
        var table = lang == AppLanguage.Indonesian ? Indonesian : English;
        if (table.TryGetValue(key, out var val)) return val;
        if (English.TryGetValue(key, out var fallback)) return fallback;
        return key;
    }

    public static IReadOnlyCollection<string> AllKeys => English.Keys;

    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        ["NavOverview"] = "Overview",
        ["NavPower"] = "Power & Limits",
        ["NavEnergy"] = "Energy Monitor",
        ["NavCalibration"] = "Calibration & Schedule",
        ["NavAppearance"] = "Appearance",
        ["NavSystem"] = "System & Guide",
        ["NavUpdates"] = "Software Updates",
        ["SidebarTopUp"] = "Top Up to 100%",
        ["SidebarSupport"] = "Contact Support",
        ["SidebarTopUpActive"] = "Cancel Top Up",
        ["SidebarUpdateReady"] = "Update Available",

        ["OverviewTitle"] = "Overview",
        ["DragTip"] = "Tip: Drag vertically on the battery cell to adjust your charge cap.",
        ["TrendPower"] = "Live Power Flow Trend",
        ["TrendThermal"] = "Live Thermal Trend",
        ["History24h"] = "24h",
        ["History7d"] = "7d",
        ["ExportCsv"] = "Export CSV",
        ["BatteryHealth"] = "Battery Health",
        ["RecommendedProfiles"] = "Recommended Profiles",
        ["ProfileDesk"] = "Desk 80%",
        ["ProfileTravel"] = "Travel 100%",
        ["ProfileStorage"] = "Storage 60%",
        ["WindowsPowerPlan"] = "Windows Power Plan",
        ["PlanSaver"] = "Saver",
        ["PlanBalanced"] = "Balanced",
        ["PlanHighPerf"] = "High Perf",

        ["PowerTitle"] = "Power & Charge Limits",
        ["DailyChargeLimit"] = "Daily Charge Limit",
        ["EnableChargeGuard"] = "Enable Charge Limit Guard & Unplug Alerts",
        ["SailingModeTitle"] = "Sailing Mode (let battery rest before recharging)",
        ["SailingHysteresis"] = "Rest Drop Buffer (%)",
        ["ThermalGuardTitle"] = "Thermal Guard (cool-down & Power Saver above max temp)",
        ["MaxSafeTemp"] = "Max Safe Temp (°C)",
        ["ThermalPresetAC"] = "Cool Room (40°C)",
        ["ThermalPresetTropical"] = "Warm Room (44°C)",
        ["SoundAlerts"] = "Play gentle system chime when charge limit or max thermal alert triggers",
        ["WebhookSectionTitle"] = "Smart-Plug / Home Assistant Webhook Automation",
        ["WebhookHint"] = "Trigger a local smart plug or Home Assistant webhook to cut physical AC power when your cap or thermal limit is reached (ideal for Acer/Dell/HP).",
        ["WebhookOnLimit"] = "Trigger webhook when battery reaches Daily Charge Limit",
        ["WebhookOnThermal"] = "Trigger webhook when Thermal Guard triggers",
        ["TestWebhook"] = "Test Webhook",

        ["EnergyTitle"] = "Energy Monitor",
        ["EnergyEnd"] = "End",
        ["CalibrationTitle"] = "5-Stage Calibration & Schedules",
        ["GuidedCalibration"] = "Guided 5-Stage Calibration",
        ["StartCalibration"] = "Start Calibration",
        ["Cancel"] = "Cancel",
        ["AutomatedSchedules"] = "Automated Weekday Schedules",
        ["AddScheduleRule"] = "+ Add Schedule Rule",
        ["Remove"] = "Remove",

        ["AppearanceTitle"] = "Appearance & Theme Studio",
        ["ThemePresets"] = "Theme Presets",
        ["AccentSwatches"] = "Accent Color Swatches",
        ["CornerRadiusLabel"] = "Card Corner Radius",
        ["TrayPopoverSection"] = "Tray Icon & Quick Popover",
        ["TrayBadgeMode"] = "System Tray Badge Mode",
        ["ShowLiveBadge"] = "Show Live Badge in System Tray Icon",
        ["ShowQuickLimitChips"] = "Show Quick Limit Chips (60% / 80% / 100%) in Tray Popover",
        ["IndonesianToggle"] = "Bahasa Indonesia (full app UI & changelog)",

        ["SystemTitle"] = "System Safety & Diagnostics",
        ["LaunchAtStartup"] = "Launch VoltGuard automatically on Windows Startup",
        ["KeepAwake"] = "Keep laptop awake during 5-Stage Calibration & Top-Up (Sleep Control)",
        ["RestoreOnQuit"] = "Restore default Windows Power Plan & 100% cap on Quit",
        ["TrayAlertsToggle"] = "Enable Windows Tray Alerts (Thermal & Charge Limit)",
        ["OemAdapterSection"] = "Hardware Adapter Status & Privileges",
        ["RestartAdmin"] = "Restart as Administrator (OEM BIOS/WMI)",
        ["BatteryReportSection"] = "Windows Battery Report Analyzer (powercfg /batteryreport)",
        ["ScanBatteryReport"] = "Scan Battery Report",
        ["CompatibilitySection"] = "Windows 10/11 Compatibility & CLI Automation",

        ["UpdatesTitle"] = "Software Updates",
        ["AutoCheckUpdates"] = "Automatically check for updates in background (startup & every 4 hours)",
        ["AutoSilentUpdates"] = "Automatically download and apply updates silently without opening installer",
        ["CheckForUpdates"] = "Check for Updates",
        ["UpdateSilentlyNow"] = "Update Silently Now",
        ["ReleaseNotes"] = "Release Notes",

        ["PopoverDashboard"] = "Dashboard",
        ["PopoverQuickLimit"] = "Quick Charge Limit",
        ["PopoverPowerPlan"] = "Power Plan & Thermal",
        ["PopoverThermalGuard"] = "Thermal Guard",
        ["PopoverToggleGuard"] = "Toggle Guard",
        ["PopoverQuit"] = "Quit",

        ["ChargeOnWebhookLabel"] = "Smart-Plug Resume ON Webhook URL (Sailing Floor)",
        ["ProcessProfilesTitle"] = "App & Game Auto-Profiles",
        ["AddProcessProfile"] = "+ Add App Profile",
        ["InstallElevatedTask"] = "Enable Elevated OEM Bridge (Zero-UAC)",
        ["OnboardingTitle"] = "Welcome to VoltGuard 2.0",
        ["OnboardingSubtitle"] = "Choose your default protection profile and language. You can change these anytime.",
        ["OnboardingFinish"] = "Start Protecting Battery",
        ["CoachTitle"] = "Battery Health Coach",
        ["CoachRunCal"] = "Run Calibration",
        ["CoachApplyBalanced"] = "Apply Balanced 80%",
        ["LivePowerFlow"] = "Live Power Flow",
        ["AdapterIn"] = "Adapter In",
        ["SystemDraw"] = "System Draw",
        ["BatteryNet"] = "Battery Net",
        ["DiagTitle"] = "System Diagnostics",
        ["DiagRunTest"] = "Run Self-Test",
        ["CompatProfileTitle"] = "Windows Compatibility Profile",
        ["InfoChargeGuard"] = "Monitors battery percentage and alerts you to unplug or applies OEM EC limit when supported.",
        ["InfoSailing"] = "Lets battery drain from Limit down to Sailing Floor (e.g. 80% -> 75%) before recharging to avoid micro-cycles. Requires writable OEM EC or Smart-Plug.",
        ["InfoThermal"] = "Reads Windows ACPI System Thermal Zone (typically 5-10°C warmer than battery cells). Switches to Power Saver and pauses charge alerts above threshold.",
        ["InfoDischarge"] = "Hardware forced discharge while plugged in is not exposed by Windows 10/11 battery drivers.",
        ["WallpaperSection"] = "Workspace Background",
        ["SolidTheme"] = "Solid Theme",
        ["CustomImage"] = "Custom Image...",
        ["ClearImage"] = "Clear",
        ["SupportTitleHint"] = "Short summary of the problem",
        ["SupportDescHint"] = "What happened, and what did you expect? Attach a screenshot if you can.",
        ["DimBackground"] = "Dim background",
        ["WallpaperHint"] = "Changing the theme resets the custom background.",
        ["BatteryStyleLabel"] = "Battery Cell Color Style",
        ["MinimizeBtn"] = "Minimize",
        ["QuitBtn"] = "Quit VoltGuard"
    };

    private static readonly Dictionary<string, string> Indonesian = new(StringComparer.Ordinal)
    {
        ["NavOverview"] = "Ringkasan",
        ["NavPower"] = "Daya & Batas",
        ["NavEnergy"] = "Monitor Energi",
        ["NavCalibration"] = "Kalibrasi & Jadwal",
        ["NavAppearance"] = "Tampilan",
        ["NavSystem"] = "Sistem & Panduan",
        ["NavUpdates"] = "Pembaruan",
        ["SidebarTopUp"] = "Isi Penuh 100%",
        ["SidebarSupport"] = "Hubungi Support",
        ["SidebarTopUpActive"] = "Batal Isi Penuh",
        ["SidebarUpdateReady"] = "Update Tersedia",

        ["OverviewTitle"] = "Ringkasan Baterai",
        ["DragTip"] = "Tips: Geser vertikal pada ikon sel baterai untuk atur batas cas.",
        ["TrendPower"] = "Tren Daya Langsung",
        ["TrendThermal"] = "Tren Suhu Langsung",
        ["History24h"] = "24 Jam",
        ["History7d"] = "7 Hari",
        ["ExportCsv"] = "Ekspor CSV",
        ["BatteryHealth"] = "Kesehatan Baterai",
        ["RecommendedProfiles"] = "Profil Rekomendasi",
        ["ProfileDesk"] = "Meja 80%",
        ["ProfileTravel"] = "Bepergian 100%",
        ["ProfileStorage"] = "Simpan 60%",
        ["WindowsPowerPlan"] = "Paket Daya Windows",
        ["PlanSaver"] = "Hemat",
        ["PlanBalanced"] = "Seimbang",
        ["PlanHighPerf"] = "Performa",

        ["PowerTitle"] = "Daya & Batas Pengisian",
        ["DailyChargeLimit"] = "Batas Cas Harian",
        ["EnableChargeGuard"] = "Aktifkan Penjaga Batas Cas & Peringatan Cabut Charger",
        ["SailingModeTitle"] = "Sailing Mode (jeda baterai sebelum cas ulang)",
        ["SailingHysteresis"] = "Batas Turun Istirahat (%)",
        ["ThermalGuardTitle"] = "Thermal Guard (aktifkan Power Saver di atas suhu maks)",
        ["MaxSafeTemp"] = "Suhu Aman Maksimal (°C)",
        ["ThermalPresetAC"] = "Ruangan Sejuk (40°C)",
        ["ThermalPresetTropical"] = "Ruangan Hangat (44°C)",
        ["SoundAlerts"] = "Putar suara notifikasi lembut saat batas cas atau suhu maks tercapai",
        ["WebhookSectionTitle"] = "Otomasi Smart-Plug / Webhook Home Assistant",
        ["WebhookHint"] = "Picu smart plug atau Home Assistant via webhook untuk memutus listrik AC saat batas cas/suhu tercapai (cocok untuk Acer/Dell/HP).",
        ["WebhookOnLimit"] = "Picu webhook saat baterai mencapai Batas Cas Harian",
        ["WebhookOnThermal"] = "Picu webhook saat Thermal Guard aktif",
        ["TestWebhook"] = "Uji Webhook",

        ["EnergyTitle"] = "Monitor Energi Proses",
        ["EnergyEnd"] = "Tutup",
        ["CalibrationTitle"] = "Kalibrasi 5-Tahap & Jadwal",
        ["GuidedCalibration"] = "Kalibrasi Terpandu 5-Tahap",
        ["StartCalibration"] = "Mulai Kalibrasi",
        ["Cancel"] = "Batal",
        ["AutomatedSchedules"] = "Jadwal Otomatis Hari Kerja",
        ["AddScheduleRule"] = "+ Tambah Jadwal",
        ["Remove"] = "Hapus",

        ["AppearanceTitle"] = "Studio Tampilan & Tema",
        ["ThemePresets"] = "Preset Tema",
        ["AccentSwatches"] = "Warna Aksen",
        ["CornerRadiusLabel"] = "Kelengkungan Sudut Kartu",
        ["TrayPopoverSection"] = "Ikon System Tray & Popover Cepat",
        ["TrayBadgeMode"] = "Mode Badge System Tray",
        ["ShowLiveBadge"] = "Tampilkan Badge Langsung di Ikon System Tray",
        ["ShowQuickLimitChips"] = "Tampilkan Tombol Cepat (60% / 80% / 100%) di Tray Popover",
        ["IndonesianToggle"] = "Bahasa Indonesia (antarmuka penuh & catatan rilis)",

        ["SystemTitle"] = "Keamanan Sistem & Diagnostik",
        ["LaunchAtStartup"] = "Jalankan VoltGuard otomatis saat Windows Startup",
        ["KeepAwake"] = "Jaga laptop tetap terjaga saat Kalibrasi 5-Tahap & Top-Up (Sleep Control)",
        ["RestoreOnQuit"] = "Kembalikan Power Plan Windows & batas 100% saat Keluar",
        ["TrayAlertsToggle"] = "Aktifkan Notifikasi Windows Tray (Suhu & Batas Cas)",
        ["OemAdapterSection"] = "Status Adapter Hardware & Hak Akses",
        ["RestartAdmin"] = "Buka Ulang sebagai Administrator (OEM BIOS/WMI)",
        ["BatteryReportSection"] = "Analisis Laporan Baterai Windows (powercfg /batteryreport)",
        ["ScanBatteryReport"] = "Pindai Laporan Baterai",
        ["CompatibilitySection"] = "Kompatibilitas Windows 10/11 & Otomasi CLI",

        ["UpdatesTitle"] = "Pembaruan Perangkat Lunak",
        ["AutoCheckUpdates"] = "Periksa pembaruan otomatis di latar belakang (startup & tiap 4 jam)",
        ["AutoSilentUpdates"] = "Unduh dan pasang pembaruan otomatis secara senyap",
        ["CheckForUpdates"] = "Periksa Pembaruan",
        ["UpdateSilentlyNow"] = "Perbarui Senyap Sekarang",
        ["ReleaseNotes"] = "Catatan Rilis",

        ["PopoverDashboard"] = "Dasbor",
        ["PopoverQuickLimit"] = "Batas Cas Cepat",
        ["PopoverPowerPlan"] = "Paket Daya & Suhu",
        ["PopoverThermalGuard"] = "Thermal Guard",
        ["PopoverToggleGuard"] = "Ubah Penjaga",
        ["PopoverQuit"] = "Keluar",

        ["ChargeOnWebhookLabel"] = "URL Webhook Nyalakan Smart-Plug (Batas Bawah Sailing)",
        ["ProcessProfilesTitle"] = "Profil Otomatis Aplikasi & Game",
        ["AddProcessProfile"] = "+ Tambah Profil App",
        ["InstallElevatedTask"] = "Aktifkan Jembatan OEM Bebas UAC (Scheduled Task)",
        ["OnboardingTitle"] = "Selamat Datang di VoltGuard 2.0",
        ["OnboardingSubtitle"] = "Pilih profil perlindungan awal dan bahasa Anda. Pengaturan ini dapat diubah kapan saja.",
        ["OnboardingFinish"] = "Mulai Lindungi Baterai",
        ["CoachTitle"] = "Asisten Kesehatan Baterai",
        ["CoachRunCal"] = "Jalankan Kalibrasi",
        ["CoachApplyBalanced"] = "Pakai Balanced 80%",
        ["LivePowerFlow"] = "Aliran Daya Langsung",
        ["AdapterIn"] = "Adaptor Masuk",
        ["SystemDraw"] = "Beban Sistem",
        ["BatteryNet"] = "Arus Baterai",
        ["DiagTitle"] = "Diagnostik Sistem",
        ["DiagRunTest"] = "Jalankan Uji Mandiri",
        ["CompatProfileTitle"] = "Profil Kompatibilitas Windows",
        ["InfoChargeGuard"] = "Memantau persentase baterai dan memberi peringatan cabut charger atau menerapkan batas EC OEM jika didukung.",
        ["InfoSailing"] = "Membiarkan baterai turun ke Batas Bawah Sailing (mis. 80% -> 75%) sebelum mengisi lagi agar awet. Butuh EC OEM tulis atau Smart-Plug.",
        ["InfoThermal"] = "Membaca Zona Termal Sistem ACPI Windows (umumnya 5-10°C lebih panas dari sel baterai). Mengaktifkan Power Saver saat melewati batas.",
        ["InfoDischarge"] = "Pengurasan paksa saat charger tercolok tidak disediakan oleh driver baterai Windows 10/11.",
        ["WallpaperSection"] = "Latar Belakang Ruang Kerja",
        ["SolidTheme"] = "Tema Solid",
        ["CustomImage"] = "Gambar Kustom...",
        ["ClearImage"] = "Hapus",
        ["SupportTitleHint"] = "Ringkasan singkat masalah",
        ["SupportDescHint"] = "Apa yang terjadi, dan apa yang Anda harapkan? Lampirkan screenshot jika bisa.",
        ["DimBackground"] = "Redupkan latar",
        ["WallpaperHint"] = "Mengganti tema akan mereset latar kustom.",
        ["BatteryStyleLabel"] = "Gaya Warna Sel Baterai",
        ["MinimizeBtn"] = "Perkecil",
        ["QuitBtn"] = "Keluar VoltGuard"
    };
}
