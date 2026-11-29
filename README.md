# VoltGuard for Windows 10/11

**VoltGuard Windows v2.1.3** — Fluent 2 desktop battery protection with OEM EC charge limits (Lenovo/ASUS), 2-Way Smart-Plug Webhooks, ACPI Thermal Zone Guard (`43°C` tropical default), PowerCfg Battery Report scanner, and Dual-Phase Realtime Silent Updates.

## Key Features
- **Charge Guard & OEM EC Support**: Applies native EC charge thresholds on supported Lenovo/ASUS laptops, or triggers Home Assistant / Smart-Plug webhooks on any Windows 10/11 laptop.
- **ACPI Thermal Zone Guard (`43°C` Default)**: Calibrated `35°C–55°C` system thermal zone thresholds with `AC Room (40°C)` and `Non-AC / Tropical (44°C)` quick presets.
- **8-Check System Diagnostics & PowerCfg Scanner**: Verifies WMI battery sensors, ACPI thermal zones, power plans, and parses Windows `powercfg /batteryreport`.
- **Dual-Phase Realtime Silent Updates**: Separate `1. Download Package (0–100%)` and `2. Verify & Install (0–100%)` progress bars with SHA-256 verification.
- **Contact Support**: Submit bug reports with images, videos, and Windows diagnostics directly to `https://voltguard-mocha.vercel.app/api/support`.

## Build & Test
```powershell
dotnet test VoltGuard.sln
```

## Download & Ecosystem
- Latest Setup EXE: https://github.com/zixew/voltguard-windows/releases/latest
- Website & Downloads: https://voltguard-mocha.vercel.app
