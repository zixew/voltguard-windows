# VoltGuard for Windows (v3.1.0)

Battery charge guard, thermal protection, and guided calibration for Windows 10 and 11 laptops.

## Core Capabilities
- **Hardware Charge Limit & Alerts**: Applies built-in battery caps on supported Lenovo and ASUS laptops, or triggers real-time unplug alerts on any Windows PC.
- **Custom Profile & Discharge Controls**: Save and apply Custom Profiles alongside Manual, Automatic, and Clamshell Discharge modes.
- **Thermal Guard & Calibration**: Monitors system temperature, switches to Power Saver above your threshold, and runs a 5-stage battery calibration flow.
- **System Tray & Precision Volt Dial**: Quick limit controls and live wattages from the system tray with zero UI-thread freezes (`Task.Run` WMI and `StreamGeometry` charts).
- **Verified In-App Updates**: Checks SHA-256 checksums before running the silent installer.

## Quick Start
1. Download `VoltGuard-Windows-Setup.exe` from [GitHub Releases](https://github.com/zixew/voltguard-windows/releases/latest/download/VoltGuard-Windows-Setup.exe) or [voltguard-mocha.vercel.app](https://voltguard-mocha.vercel.app/#download).
2. Run the installer and pick a profile (`Travel 100%`, `Balanced 80%`, `Desk Docked 75%`, `Max Lifespan 60%`, or Custom).
3. Use the system tray Precision Volt Dial icon for 1-click limit switches.

## VoltGuard Ecosystem
- **macOS**: [zixew/voltguard](https://github.com/zixew/voltguard)
- **iPhone & iPad**: [zixew/voltguard-ios](https://github.com/zixew/voltguard-ios)
