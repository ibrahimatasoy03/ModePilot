using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MonitorAutoChanger.Core.Models;

namespace MonitorAutoChanger.App.Services;

public sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly LocalizationService _loc;
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _quickSwitchMenu;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _exitItem;
    private string _lastMonitorName = "";
    private string _lastActiveRule = "";
    private bool _lastPaused;
    private bool _disposed;

    public event Action? OpenRequested;
    public event Action? ExitRequested;
    public event Action? TogglePauseRequested;
    public event Action<string>? QuickScenarioRequested;

    public TrayIconService(LocalizationService loc)
    {
        _loc = loc;
        _icon = CreateMonitorIcon();

        var menu = new ContextMenuStrip();
        _statusItem = new ToolStripMenuItem("ModePilot") { Enabled = false };
        _quickSwitchMenu = new ToolStripMenuItem(_loc["TrayQuickSwitch"]);
        _pauseItem = new ToolStripMenuItem(_loc["TrayPause"], null, (_, _) => TogglePauseRequested?.Invoke());
        _openItem = new ToolStripMenuItem(_loc["TrayOpen"], null, (_, _) => OpenRequested?.Invoke());
        _exitItem = new ToolStripMenuItem(_loc["TrayExit"], null, (_, _) => ExitRequested?.Invoke());

        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_quickSwitchMenu);
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_openItem);
        menu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "ModePilot",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke();
        _loc.LanguageChanged += _ => RefreshLocalization();
    }

    public void RefreshLocalization()
    {
        _quickSwitchMenu.Text = _loc["TrayQuickSwitch"];
        _openItem.Text = _loc["TrayOpen"];
        _exitItem.Text = _loc["TrayExit"];
        UpdateStatus(_lastMonitorName, _lastActiveRule, _lastPaused);
    }

    public void UpdateProfileModes(MonitorProfile profile)
    {
        _quickSwitchMenu.DropDownItems.Clear();
        if (profile.Features.ScenarioMode is { Values.Count: > 0 } sm)
        {
            foreach (var name in sm.Values.Keys)
            {
                string modeName = name;
                _quickSwitchMenu.DropDownItems.Add(
                    new ToolStripMenuItem(modeName, null, (_, _) => QuickScenarioRequested?.Invoke(modeName)));
            }
            _quickSwitchMenu.Enabled = true;
        }
        else
        {
            _quickSwitchMenu.Enabled = false;
        }
    }

    public void UpdateStatus(string monitorName, string activeRule, bool isPaused)
    {
        _lastMonitorName = monitorName;
        _lastActiveRule = activeRule;
        _lastPaused = isPaused;

        string state = isPaused ? _loc["TrayPausedState"] : activeRule;
        _statusItem.Text = string.IsNullOrWhiteSpace(monitorName) ? state : $"{monitorName}: {state}";
        _pauseItem.Text = isPaused ? _loc["TrayResume"] : _loc["TrayPause"];

        string tooltip = $"ModePilot — {state}";
        _notifyIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
    }

    public void ShowBalloon(string title, string text)
    {
        _notifyIcon.ShowBalloonTip(2500, title, text, ToolTipIcon.Info);
    }

    private static Icon CreateMonitorIcon()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath) && System.IO.File.Exists(exePath))
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null)
                    return extracted;
            }
        }
        catch
        {
            // Fall back to programmatically drawn icon
        }

        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bezelBrush = new SolidBrush(Color.FromArgb(24, 34, 48));
        using var borderPen = new Pen(Color.FromArgb(56, 189, 248), 2.2f);
        g.FillRectangle(bezelBrush, 3, 4, 26, 18);
        g.DrawRectangle(borderPen, 3, 4, 26, 18);

        using var accentBrush = new SolidBrush(Color.FromArgb(56, 189, 248));
        g.FillPolygon(accentBrush,
        [
            new PointF(17, 7),
            new PointF(11, 14),
            new PointF(15.5f, 14),
            new PointF(14.5f, 19),
            new PointF(21, 12),
            new PointF(16.5f, 12)
        ]);

        using var standBrush = new SolidBrush(Color.FromArgb(148, 163, 184));
        g.FillRectangle(standBrush, 13, 23, 6, 3);
        g.FillRectangle(standBrush, 9, 26, 14, 2);

        IntPtr hIcon = bmp.GetHicon();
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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
