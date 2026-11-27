using System.Drawing;
using System.Windows.Forms;
using VoltGuard.Domain;

namespace VoltGuard.App.Tray;

public sealed class TrayIconController : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _toggleLimitItem;
    private readonly ToolStripMenuItem _topUpItem;
    private Icon? _currentIcon;

    public event Action? OpenDashboardRequested;
    public event Action? ToggleLimitRequested;
    public event Action? TopUpRequested;
    public event Action? CheckUpdatesRequested;
    public event Action? QuitRequested;

    public TrayIconController()
    {
        var menu = new ContextMenuStrip();
        _statusItem = new ToolStripMenuItem("VoltGuard: Monitoring") { Enabled = false };
        _toggleLimitItem = new ToolStripMenuItem("Pause Charge Guard", null, (_, _) => ToggleLimitRequested?.Invoke());
        _topUpItem = new ToolStripMenuItem("Top Up to 100%", null, (_, _) => TopUpRequested?.Invoke());
        var openItem = new ToolStripMenuItem("Open VoltGuard Dashboard", null, (_, _) => OpenDashboardRequested?.Invoke());
        var updateItem = new ToolStripMenuItem("Check for Updates", null, (_, _) => CheckUpdatesRequested?.Invoke());
        var quitItem = new ToolStripMenuItem("Quit VoltGuard", null, (_, _) => QuitRequested?.Invoke());

        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(openItem);
        menu.Items.Add(_toggleLimitItem);
        menu.Items.Add(_topUpItem);
        menu.Items.Add(updateItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(quitItem);

        _notifyIcon = new NotifyIcon
        {
            Text = "VoltGuard",
            ContextMenuStrip = menu,
            Visible = true,
            Icon = SystemIcons.Shield
        };

        _notifyIcon.DoubleClick += (_, _) => OpenDashboardRequested?.Invoke();
    }

    public void UpdateTelemetry(BatteryTelemetry telemetry, GuardStatus status, AppSettings settings)
    {
        _statusItem.Text = $"{telemetry.Percentage}% • {status} ({telemetry.TemperatureCelsius:F1} °C)";
        _toggleLimitItem.Text = settings.IsLimitEnabled ? "Pause Charge Guard" : "Resume Charge Guard";
        _notifyIcon.Text = $"VoltGuard {telemetry.Percentage}% ({settings.ChargeLimitPercent}% cap)";

        if (settings.ShowTrayPercentage)
        {
            var nextIcon = CreatePercentageIcon(telemetry.Percentage, status);
            _notifyIcon.Icon = nextIcon;
            _currentIcon?.Dispose();
            _currentIcon = nextIcon;
        }
    }

    public void ShowBalloon(string title, string body, ToolTipIcon icon = ToolTipIcon.Info)
    {
        _notifyIcon.ShowBalloonTip(3500, title, body, icon);
    }

    private static Icon CreatePercentageIcon(int percent, GuardStatus status)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);

        var bgColor = status switch
        {
            GuardStatus.ThermalPaused => Color.FromArgb(248, 81, 73),
            GuardStatus.LimitReachedPaused => Color.FromArgb(46, 160, 67),
            _ => Color.FromArgb(56, 152, 236)
        };

        using var bgBrush = new SolidBrush(bgColor);
        g.FillEllipse(bgBrush, 1, 1, 30, 30);

        using var font = new Font("Segoe UI", percent == 100 ? 10 : 12, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        var label = percent.ToString();
        var size = g.MeasureString(label, font);
        g.DrawString(label, font, textBrush, (32 - size.Width) / 2f, (32 - size.Height) / 2f);

        var hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _currentIcon?.Dispose();
    }
}
