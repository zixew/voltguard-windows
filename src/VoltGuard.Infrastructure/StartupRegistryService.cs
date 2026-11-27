using Microsoft.Win32;

namespace VoltGuard.Infrastructure;

public sealed class StartupRegistryService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRunPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "VoltGuard";

    public bool IsEnabled()
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var hasRun = runKey?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
            if (!hasRun) return false;

            // Check Windows 10/11 Task Manager StartupApproved status (odd first byte = disabled)
            using var approvedKey = Registry.CurrentUser.OpenSubKey(ApprovedRunPath, writable: false);
            if (approvedKey?.GetValue(ValueName) is byte[] raw && raw.Length > 0)
                return raw[0] % 2 == 0;

            return true;
        }
        catch
        {
            return false;
        }
    }

    public void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null) return;

            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                    key.SetValue(ValueName, $"\"{exePath}\" --minimized");

                using var approvedKey = Registry.CurrentUser.OpenSubKey(ApprovedRunPath, writable: true);
                approvedKey?.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch { }
    }
}
