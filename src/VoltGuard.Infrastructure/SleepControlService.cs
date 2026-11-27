using System.Runtime.InteropServices;

namespace VoltGuard.Infrastructure;

public sealed class SleepControlService : IDisposable
{
    [Flags]
    private enum ExecutionState : uint
    {
        EsAwaymodeRequired = 0x00000040,
        EsContinuous = 0x80000000,
        EsDisplayRequired = 0x00000002,
        EsSystemRequired = 0x00000001
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

    private bool _isPreventingSleep;

    public bool IsPreventingSleep => _isPreventingSleep;

    public void SetPreventSleep(bool prevent)
    {
        if (_isPreventingSleep == prevent) return;
        _isPreventingSleep = prevent;

        try
        {
            if (prevent)
                SetThreadExecutionState(ExecutionState.EsContinuous | ExecutionState.EsSystemRequired);
            else
                SetThreadExecutionState(ExecutionState.EsContinuous);
        }
        catch { }
    }

    public void Dispose() => SetPreventSleep(false);
}
