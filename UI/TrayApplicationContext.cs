using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CleanTaskbar.Models;
using CleanTaskbar.Services;

namespace CleanTaskbar.UI;

internal sealed class TrayApplicationContext : ApplicationContext
{
    // Loaded from assets/appicon.ico; fallback to the drawn shape if missing.
    private const string TrayIconResource = "appicon.ico";
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly IntPtr _trayIconHandle;
    private readonly TaskbarManager _manager;
    private AppConfig _config;
    private SettingsForm? _settingsForm;

    private ToolStripMenuItem _mnuEnabled = null!;
    private ToolStripMenuItem _mnuMaxEnabled = null!;
    private ToolStripMenuItem _mnuStartup = null!;
    private readonly Dictionary<TaskbarStyle, ToolStripMenuItem> _desktopStyleItems = new();
    private readonly Dictionary<TaskbarStyle, ToolStripMenuItem> _maxStyleItems = new();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public TrayApplicationContext()
    {
        _config = ConfigStore.Load();
        _manager = new TaskbarManager(_config);

        (_trayIcon, _trayIconHandle) = CreateTrayIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "CleanTaskbar",
            Visible = true,
            ContextMenuStrip = BuildContextMenu()
        };
        _notifyIcon.DoubleClick += (_, _) => OpenSettings();

        SyncMenuChecks();
    }

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        _mnuEnabled = new ToolStripMenuItem("Bật CleanTaskbar");
        _mnuEnabled.Click += (_, _) =>
        {
            _config.Enabled = !_config.Enabled;
            SaveAndApply();
        };

        var mnuDesktop = new ToolStripMenuItem("Chế độ Desktop");
        AddStyleChoices(mnuDesktop, _desktopStyleItems, style =>
        {
            _config.Default.Style = style;
            SaveAndApply();
        });

        var mnuMaximized = new ToolStripMenuItem("Khi cửa sổ Maximize");
        _mnuMaxEnabled = new ToolStripMenuItem("Bật đổi màu khi Maximize");
        _mnuMaxEnabled.Click += (_, _) =>
        {
            _config.MaximizedWindow.Enabled = !_config.MaximizedWindow.Enabled;
            SaveAndApply();
        };
        mnuMaximized.DropDownItems.Add(_mnuMaxEnabled);
        mnuMaximized.DropDownItems.Add(new ToolStripSeparator());
        AddStyleChoices(mnuMaximized, _maxStyleItems, style =>
        {
            _config.MaximizedWindow.Rule.Style = style;
            SaveAndApply();
        });

        var mnuSettings = new ToolStripMenuItem("Cài đặt màu && độ trong suốt...");
        mnuSettings.Click += (_, _) => OpenSettings();

        _mnuStartup = new ToolStripMenuItem("Khởi động cùng Windows");
        _mnuStartup.Click += (_, _) =>
        {
            var next = !StartupService.IsEnabled();
            StartupService.SetEnabled(next);
            SyncMenuChecks();
        };

        var mnuRefresh = new ToolStripMenuItem("Áp dụng lại ngay");
        mnuRefresh.Click += (_, _) => _manager.ApplyNow();

        var mnuExit = new ToolStripMenuItem("Thoát");
        mnuExit.Click += (_, _) => ExitThread();

        menu.Items.Add(_mnuEnabled);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(mnuDesktop);
        menu.Items.Add(mnuMaximized);
        menu.Items.Add(mnuSettings);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_mnuStartup);
        menu.Items.Add(mnuRefresh);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(mnuExit);

        return menu;
    }

    private static void AddStyleChoices(
        ToolStripMenuItem parent,
        Dictionary<TaskbarStyle, ToolStripMenuItem> targetDict,
        Action<TaskbarStyle> onSelect)
    {
        var choices = new (TaskbarStyle Style, string Label)[]
        {
            (TaskbarStyle.Clear, "Trong suốt (Clear)"),
            (TaskbarStyle.Acrylic, "Mờ kính (Acrylic)"),
            (TaskbarStyle.Blur, "Mờ cổ điển (Blur)"),
            (TaskbarStyle.Opaque, "Màu đặc (Opaque)"),
            (TaskbarStyle.Normal, "Mặc định Windows")
        };

        foreach (var (style, label) in choices)
        {
            var item = new ToolStripMenuItem(label);
            item.Click += (_, _) => onSelect(style);
            targetDict[style] = item;
            parent.DropDownItems.Add(item);
        }
    }

    private void SaveAndApply()
    {
        ConfigStore.Save(_config);
        _manager.UpdateConfig(_config);
        SyncMenuChecks();
    }

    private void SyncMenuChecks()
    {
        _mnuEnabled.Checked = _config.Enabled;
        _mnuMaxEnabled.Checked = _config.MaximizedWindow.Enabled;
        _mnuStartup.Checked = StartupService.IsEnabled();

        foreach (var (style, item) in _desktopStyleItems)
        {
            item.Checked = _config.Default.Style == style;
        }

        foreach (var (style, item) in _maxStyleItems)
        {
            item.Checked = _config.MaximizedWindow.Rule.Style == style;
        }
    }

    private void OpenSettings()
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.Activate();
            return;
        }

        _settingsForm = new SettingsForm(_config, StartupService.IsEnabled(), (updatedConfig, startup) =>
        {
            _config = updatedConfig;
            StartupService.SetEnabled(startup);
            SaveAndApply();
        });
        _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        _settingsForm.Show();
    }

    protected override void ExitThreadCore()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _manager.Dispose();
        _trayIcon.Dispose();
        if (_trayIconHandle != IntPtr.Zero)
        {
            DestroyIcon(_trayIconHandle);
        }
        base.ExitThreadCore();
    }

    private static (Icon Icon, IntPtr Handle) CreateTrayIcon()
    {
        // Prefer the packaged app icon so tray, taskbar and Alt-Tab all match.
        string? iconPath = Path.Combine(AppContext.BaseDirectory, TrayIconResource);
        if (!File.Exists(iconPath))
        {
            iconPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "assets", TrayIconResource);
        }
        if (File.Exists(iconPath))
        {
            try
            {
                var icon = new Icon(iconPath, new Size(32, 32));
                return (icon, icon.Handle);
            }
            catch
            {
                // fall through to drawn icon
            }
        }

        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new LinearGradientBrush(
            new Rectangle(2, 2, 28, 28),
            Color.FromArgb(255, 56, 189, 248),
            Color.FromArgb(255, 37, 99, 235),
            45f);
        using var path = RoundedRect(new Rectangle(2, 2, 28, 28), 7);
        g.FillPath(bgBrush, path);

        // Minimalist taskbar bar at bottom
        using var barBrush = new SolidBrush(Color.FromArgb(230, 255, 255, 255));
        using var barPath = RoundedRect(new Rectangle(6, 20, 20, 5), 2);
        g.FillPath(barBrush, barPath);

        var handle = bmp.GetHicon();
        return (Icon.FromHandle(handle), handle);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
