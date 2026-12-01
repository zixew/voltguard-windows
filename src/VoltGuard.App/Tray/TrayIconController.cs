using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using VoltGuard.Domain;

namespace VoltGuard.App.Tray;

public sealed class TrayIconController : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _toggleLimitItem;
    private readonly ToolStripMenuItem _topUpItem;
    private readonly Icon _brandIcon;
    private Icon? _currentIcon;
    private string _lastIconKey = "";

    public event Action? TrayLeftClicked;
    public event Action? OpenDashboardRequested;
    public event Action? ToggleLimitRequested;
    public event Action? TopUpRequested;
    public event Action? CheckUpdatesRequested;
    public event Action? QuitRequested;

    public TrayIconController()
    {
        _menu = new ContextMenuStrip();
        _statusItem = new ToolStripMenuItem("VoltGuard: Monitoring") { Enabled = false };
        _toggleLimitItem = new ToolStripMenuItem("Pause Charge Guard", null, (_, _) => ToggleLimitRequested?.Invoke());
        _topUpItem = new ToolStripMenuItem("Top Up to 100%", null, (_, _) => TopUpRequested?.Invoke());
        var openItem = new ToolStripMenuItem("Open VoltGuard Dashboard", null, (_, _) => OpenDashboardRequested?.Invoke());
        var updateItem = new ToolStripMenuItem("Check for Updates", null, (_, _) => CheckUpdatesRequested?.Invoke());
        var quitItem = new ToolStripMenuItem("Quit VoltGuard", null, (_, _) => QuitRequested?.Invoke());

        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(openItem);
        _menu.Items.Add(_toggleLimitItem);
        _menu.Items.Add(_topUpItem);
        _menu.Items.Add(updateItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(quitItem);

        _brandIcon = CreateBrandShieldIcon();
        _notifyIcon = new NotifyIcon
        {
            Text = "VoltGuard",
            ContextMenuStrip = _menu,
            Visible = true,
            Icon = _brandIcon
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                TrayLeftClicked?.Invoke();
        };
        _notifyIcon.DoubleClick += (_, _) => OpenDashboardRequested?.Invoke();
    }

    public void UpdateTelemetry(BatteryTelemetry telemetry, GuardStatus status, AppSettings settings)
    {
        if (!telemetry.HasBattery)
        {
            _statusItem.Text = $"Desktop / AC Power • {status}";
            _notifyIcon.Text = "VoltGuard (No Battery)";
        }
        else
        {
            var tempLabel = telemetry.TemperatureCelsius > 0 ? $" ({telemetry.TemperatureCelsius:F1} °C)" : "";
            _statusItem.Text = $"{telemetry.Percentage}% • {status}{tempLabel}";
            _notifyIcon.Text = $"VoltGuard {telemetry.Percentage}% ({settings.ChargeLimitPercent}% cap)";
        }

        _toggleLimitItem.Text = settings.IsLimitEnabled ? "Pause Charge Guard" : "Resume Charge Guard";

        var label = FormatTrayLabel(telemetry, settings.TrayStyle);
        var nextKey = $"{settings.TrayStyle}:{label}:{status}:{settings.ShowTrayPercentage}:{telemetry.HasBattery}";

        if (settings.ShowTrayPercentage && settings.TrayStyle != TrayIconStyle.Shield && telemetry.HasBattery)
        {
            if (_lastIconKey != nextKey)
            {
                var nextIcon = CreateBadgeIcon(label, status);
                _notifyIcon.Icon = nextIcon;
                _currentIcon?.Dispose();
                _currentIcon = nextIcon;
                _lastIconKey = nextKey;
            }
        }
        else if (_currentIcon is not null)
        {
            _notifyIcon.Icon = _brandIcon;
            _currentIcon.Dispose();
            _currentIcon = null;
            _lastIconKey = "";
        }
    }

    public static string FormatTrayLabel(BatteryTelemetry telemetry, TrayIconStyle style) => style switch
    {
        TrayIconStyle.Wattage => $"{Math.Abs(telemetry.PowerWatts):F0}W",
        TrayIconStyle.Temperature => telemetry.TemperatureCelsius > 0 ? $"{telemetry.TemperatureCelsius:F0}°" : "--",
        _ => telemetry.Percentage.ToString()
    };

    public void ShowBalloon(string title, string body, ToolTipIcon icon = ToolTipIcon.Info)
    {
        _notifyIcon.ShowBalloonTip(3500, title, body, icon);
    }

    public static Icon CreatePercentageIcon(int percent, GuardStatus status) =>
        CreateBadgeIcon(percent.ToString(), status);

    public static Icon CreateBadgeIcon(string label, GuardStatus status)
    {
        var size = SystemInformation.SmallIconSize;
        var w = Math.Max(16, size.Width);
        var h = Math.Max(16, size.Height);

        using var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        var bgColor = status switch
        {
            GuardStatus.ThermalPaused => Color.FromArgb(239, 68, 68),
            GuardStatus.LimitReachedPaused => Color.FromArgb(16, 185, 129),
            _ => Color.FromArgb(14, 165, 233)
        };

        using var bgBrush = new SolidBrush(bgColor);
        g.FillEllipse(bgBrush, 1, 1, w - 2, h - 2);

        var fontSize = (label.Length >= 3 ? 0.34f : 0.42f) * h;
        using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        var textSize = g.MeasureString(label, font);
        g.DrawString(label, font, textBrush, (w - textSize.Width) / 2f, (h - textSize.Height) / 2f);

        var hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public static Icon CreateBrandShieldIcon()
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        // Bright Ice-Sky rounded badge (#F0F9FF -> #C9E9FE) with #7DD3FC border
        var badgeRect = new RectangleF(0.5f, 0.5f, size - 1f, size - 1f);
        using var badgePath = CreateRoundedRectPath(badgeRect.X, badgeRect.Y, badgeRect.Width, badgeRect.Height, 8f);
        using var badgeBrush = new LinearGradientBrush(
            new PointF(0, 0),
            new PointF(size, size),
            Color.FromArgb(0xF0, 0xF9, 0xFF),
            Color.FromArgb(0xC9, 0xE9, 0xFE));
        g.FillPath(badgeBrush, badgePath);

        using var borderPen = new Pen(Color.FromArgb(0x7D, 0xD3, 0xFC), 1f);
        g.DrawPath(borderPen, badgePath);

        // Unified Prism Shield (#0284C7 -> #3898EC)
        using var shieldPath = new GraphicsPath();
        shieldPath.AddLines(new PointF[]
        {
            new(16f, 5.5f),
            new(24.8f, 9.4f),
            new(23.6f, 17.6f),
            new(16f, 26.5f),
            new(8.4f, 17.6f),
            new(7.2f, 9.4f)
        });
        shieldPath.CloseFigure();
        using var shieldBrush = new LinearGradientBrush(
            new PointF(7f, 5.5f),
            new PointF(25f, 26.5f),
            Color.FromArgb(0x02, 0x84, 0xC7),
            Color.FromArgb(0x38, 0x98, 0xEC));
        g.FillPath(shieldBrush, shieldPath);

        // Crisp white bolt (#FFFFFF)
        PointF[] boltPoints =
        [
            new(17.5f, 10.8f),
            new(13.0f, 16.8f),
            new(16.0f, 16.8f),
            new(14.6f, 22.0f),
            new(19.0f, 16.0f),
            new(16.1f, 16.0f)
        ];
        using var boltBrush = new SolidBrush(Color.White);
        g.FillPolygon(boltBrush, boltPoints);

        var hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRectPath(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2f, Math.Min(width, height));
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Icon = null;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _currentIcon?.Dispose();
        _brandIcon.Dispose();
    }
}
