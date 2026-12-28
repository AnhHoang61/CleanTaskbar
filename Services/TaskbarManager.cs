using CleanTaskbar.Models;
using CleanTaskbar.Native;
using Timer = System.Windows.Forms.Timer;

namespace CleanTaskbar.Services;

internal sealed class TaskbarManager : IDisposable
{
    private readonly List<IntPtr> _eventHooks = new();
    private readonly TaskbarNative.WinEventDelegate _winEventCallback;
    private readonly Timer _refreshTimer;
    private readonly Timer _debounceTimer;
    private readonly TaskbarCreatedWindow _messageWindow;
    private readonly TapBridge _tapBridge;

    private AppConfig _config;
    private bool _disposed;

    public TaskbarManager(AppConfig config)
    {
        _config = config.Clone();
        _winEventCallback = OnWinEvent;
        _tapBridge = new TapBridge();

        _refreshTimer = new Timer
        {
            Interval = Math.Clamp(_config.RefreshIntervalMs, 100, 5000)
        };
        _refreshTimer.Tick += (_, _) => ApplyNow();

        _debounceTimer = new Timer
        {
            Interval = 40
        };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer.Stop();
            ApplyNow();
        };

        _messageWindow = new TaskbarCreatedWindow(() =>
        {
            _tapBridge.ForceReattachOnNextApply();
            ScheduleApply();
        });

        InstallHooks();
        _refreshTimer.Start();
        ApplyNow();
    }

    public AppConfig CurrentConfig => _config.Clone();

    public void UpdateConfig(AppConfig newConfig)
    {
        _config = newConfig.Clone();
        _refreshTimer.Interval = Math.Clamp(_config.RefreshIntervalMs, 100, 5000);
        ApplyNow();
    }

    public void ApplyNow()
    {
        if (_disposed)
        {
            return;
        }

        var taskbars = TaskbarNative.FindAllTaskbarWindows();
        if (taskbars.Count == 0)
        {
            return;
        }

        if (!_config.Enabled)
        {
            _tapBridge.EnsureAttachedAndSetActive(false);
            var normal = new TaskbarRule { Style = TaskbarStyle.Normal };
            foreach (var tb in taskbars)
            {
                TaskbarNative.ApplyAccent(tb, normal);
            }
            return;
        }

        HashSet<IntPtr>? maximizedMonitors = null;
        if (_config.MaximizedWindow.Enabled)
        {
            maximizedMonitors = TaskbarNative.GetMonitorsWithMaximizedWindows();
        }

        bool anyNonNormal = false;
        foreach (var tb in taskbars)
        {
            var rule = _config.Default;
            if (maximizedMonitors is not null)
            {
                var monitor = TaskbarNative.MonitorFromWindow(tb, TaskbarNative.MONITOR_DEFAULTTONULL);
                if (monitor != IntPtr.Zero && maximizedMonitors.Contains(monitor))
                {
                    rule = _config.MaximizedWindow.Rule;
                }
            }

            if (rule.Style != TaskbarStyle.Normal)
            {
                anyNonNormal = true;
            }
            TaskbarNative.ApplyAccent(tb, rule);
        }

        _tapBridge.EnsureAttachedAndSetActive(anyNonNormal);
    }

    public void RestoreDefault()
    {
        var normal = new TaskbarRule { Style = TaskbarStyle.Normal };
        foreach (var tb in TaskbarNative.FindAllTaskbarWindows())
        {
            TaskbarNative.ApplyAccent(tb, normal);
        }
    }

    private void ScheduleApply()
    {
        if (_disposed)
        {
            return;
        }

        _debounceTimer.Stop();
        _debounceTimer.Start();
    }

    private void InstallHooks()
    {
        uint flags = TaskbarNative.WINEVENT_OUTOFCONTEXT | TaskbarNative.WINEVENT_SKIPOWNPROCESS;
        TryHook(TaskbarNative.EVENT_SYSTEM_FOREGROUND, TaskbarNative.EVENT_SYSTEM_FOREGROUND, flags);
        TryHook(TaskbarNative.EVENT_SYSTEM_MOVESIZEEND, TaskbarNative.EVENT_SYSTEM_MOVESIZEEND, flags);
        TryHook(TaskbarNative.EVENT_SYSTEM_MINIMIZESTART, TaskbarNative.EVENT_SYSTEM_MINIMIZEEND, flags);
        TryHook(TaskbarNative.EVENT_OBJECT_SHOW, TaskbarNative.EVENT_OBJECT_HIDE, flags);
    }

    private void TryHook(uint min, uint max, uint flags)
    {
        var hook = TaskbarNative.SetWinEventHook(min, max, IntPtr.Zero, _winEventCallback, 0, 0, flags);
        if (hook != IntPtr.Zero)
        {
            _eventHooks.Add(hook);
        }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        // Only react to top-level window events (OBJID_WINDOW == 0).
        if (idObject != 0 || hwnd == IntPtr.Zero)
        {
            return;
        }

        ScheduleApply();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        _refreshTimer.Stop();
        _refreshTimer.Dispose();
        _debounceTimer.Stop();
        _debounceTimer.Dispose();

        foreach (var hook in _eventHooks)
        {
            TaskbarNative.UnhookWinEvent(hook);
        }
        _eventHooks.Clear();

        _messageWindow.DestroyHandle();
        _tapBridge.Dispose();
        RestoreDefault();
    }

    private sealed class TaskbarCreatedWindow : NativeWindow
    {
        private readonly uint _taskbarCreatedMsg;
        private readonly Action _onTaskbarCreated;

        public TaskbarCreatedWindow(Action onTaskbarCreated)
        {
            _onTaskbarCreated = onTaskbarCreated;
            _taskbarCreatedMsg = TaskbarNative.RegisterWindowMessage("TaskbarCreated");
            CreateHandle(new CreateParams
            {
                Caption = "CleanTaskbarMessageSink"
            });
        }

        protected override void WndProc(ref Message m)
        {
            if (_taskbarCreatedMsg != 0 && m.Msg == (int)_taskbarCreatedMsg)
            {
                _onTaskbarCreated();
            }
            base.WndProc(ref m);
        }
    }
}
