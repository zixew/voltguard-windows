using System.Diagnostics;

namespace VoltGuard.Infrastructure;

public sealed class ScheduledTaskService
{
    public const string TaskName = "VoltGuard-OemHelper";

    private static string SchtasksExePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe");

    public bool IsElevatedTaskInstalled()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = SchtasksExePath,
                Arguments = $"/Query /TN \"{TaskName}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            proc.WaitForExit(4000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsProtectedInstallPath(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return false;
        var full = Path.GetFullPath(exePath);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return (!string.IsNullOrEmpty(pf) && full.StartsWith(pf, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrEmpty(pf86) && full.StartsWith(pf86, StringComparison.OrdinalIgnoreCase));
    }

    public (bool Success, string Message) InstallElevatedTask()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                return (false, "Unable to locate VoltGuard.exe path.");

            if (!IsProtectedInstallPath(exePath))
                return (false, "Security policy: elevated logon task requires installation under Program Files.");

            var psi = new ProcessStartInfo
            {
                FileName = SchtasksExePath,
                Arguments = $"/Create /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\" --minimized\" /SC ONLOGON /RL HIGHEST /F",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(psi);
            if (proc is null) return (false, "Failed to start schtasks.exe.");
            proc.WaitForExit(15000);
            return proc.ExitCode == 0
                ? (true, "Elevated OEM Bridge task installed (zero-UAC on logon).")
                : (false, $"schtasks exited with code {proc.ExitCode}.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
