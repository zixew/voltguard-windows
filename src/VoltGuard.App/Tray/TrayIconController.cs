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

        // Bright Porcelain-Mint rounded badge (#F7FDFA -> #D7F3E9) with #ADE0CD border
        var badgeRect = new RectangleF(0.5f, 0.5f, size - 1f, size - 1f);
        using var badgePath = CreateRoundedRectPath(badgeRect.X, badgeRect.Y, badgeRect.Width, badgeRect.Height, 8f);
        using var badgeBrush = new LinearGradientBrush(
            new PointF(0, 0),
            new PointF(size, size),
            Color.FromArgb(0xF7, 0xFD, 0xFA),
            Color.FromArgb(0xD7, 0xF3, 0xE9));
        g.FillPath(badgeBrush, badgePath);

        using var borderPen = new Pen(Color.FromArgb(0xAD, 0xE0, 0xCD), 1f);
        g.DrawPath(borderPen, badgePath);

        // 80% Guard Ring (#3310B981 track + #0EA575 arc)
        using var trackPen = new Pen(Color.FromArgb(0x33, 0x10, 0xB9, 0x81), 2.0f);
        g.DrawEllipse(trackPen, 4.5f, 4.5f, 23f, 23f);

        using var arcPen = new Pen(Color.FromArgb(0x0E, 0xA5, 0x75), 2.0f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        g.DrawArc(arcPen, 4.5f, 4.5f, 23f, 23f, -90f, 250f);

        // Battery terminal
        using var terminalBrush = new SolidBrush(Color.FromArgb(0x0E, 0xA5, 0x75));
        using var terminalPath = CreateRoundedRectPath(13.8f, 7.2f, 4.4f, 1.6f, 0.7f);
        g.FillPath(terminalBrush, terminalPath);

        // Emerald-Cyan battery core (#10B981 -> #06B6D4)
        var coreRect = new RectangleF(10.5f, 9.3f, 11.0f, 14.4f);
        using var corePath = CreateRoundedRectPath(coreRect.X, coreRect.Y, coreRect.Width, coreRect.Height, 2.8f);
        using var coreBrush = new LinearGradientBrush(
            new PointF(coreRect.Left, coreRect.Top),
            new PointF(coreRect.Right, coreRect.Bottom),
            Color.FromArgb(0x10, 0xB9, 0x81),
            Color.FromArgb(0x06, 0xB6, 0xD4));
        g.FillPath(coreBrush, corePath);

        // Crisp white V-bolt (#FFFFFF)
        PointF[] boltPoints =
        [
            new(17.4f, 11.9f),
            new(13.4f, 16.6f),
            new(16.0f, 16.6f),
            new(14.8f, 21.1f),
            new(18.8f, 16.1f),
            new(16.2f, 16.1f)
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
