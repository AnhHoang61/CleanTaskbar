using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using CleanTaskbar.Native;

namespace CleanTaskbar.Services;

internal sealed class TapBridge : IDisposable
{
    private static readonly Guid TapClsid = new("7D8E5A21-4C9B-4E12-9F3A-8B2C1D4E5F60");
    private const string MapName = @"Local\CleanTaskbar_TapControl";
    private const string EventName = @"Local\CleanTaskbar_TapEvent";

    [StructLayout(LayoutKind.Sequential)]
    private struct TapSharedState
    {
        public uint Version;
        public uint HostPid;
        public uint Active;
        public uint Shutdown;
    }

    [DllImport("Windows.UI.Xaml.dll", CharSet = CharSet.Unicode)]
    private static extern int InitializeXamlDiagnosticsEx(
        string endPointName,
        uint pid,
        string wszDllXamlDiagnostics,
        string wszTAPDllName,
        ref Guid tapClsid,
        string wszInitializationData);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    private readonly MemoryMappedFile _mmf;
    private readonly MemoryMappedViewAccessor _view;
    private readonly EventWaitHandle _event;
    private uint _attachedExplorerPid;
    private bool _lastActive;
    private bool _disposed;

    public TapBridge()
    {
        _mmf = MemoryMappedFile.CreateOrOpen(MapName, Marshal.SizeOf<TapSharedState>());
        _view = _mmf.CreateViewAccessor(0, Marshal.SizeOf<TapSharedState>());
        _event = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);

        WriteState(active: false, shutdown: false);
    }

    public void EnsureAttachedAndSetActive(bool active)
    {
        if (_disposed)
        {
            return;
        }

        if (_lastActive != active)
        {
            WriteState(active, shutdown: false);
            _event.Set();
            _lastActive = active;
        }

        var tray = TaskbarNative.FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero)
        {
            return;
        }

        _ = GetWindowThreadProcessId(tray, out uint explorerPid);
        if (explorerPid == 0 || explorerPid == _attachedExplorerPid)
        {
            return;
        }

        var tapDllPath = Path.Combine(AppContext.BaseDirectory, "CleanTaskbarTap.dll");
        if (!File.Exists(tapDllPath))
        {
            return;
        }

        WriteState(active, shutdown: false);
        _lastActive = active;

        var clsid = TapClsid;
        for (int i = 1; i <= 32; i++)
        {
            int hr = InitializeXamlDiagnosticsEx($"VisualDiagConnection{i}", explorerPid, string.Empty, tapDllPath, ref clsid, string.Empty);
            if (hr == 0)
            {
                _attachedExplorerPid = explorerPid;
                break;
            }
        }
    }

    public void ForceReattachOnNextApply()
    {
        _attachedExplorerPid = 0;
    }

    private void WriteState(bool active, bool shutdown)
    {
        var state = new TapSharedState
        {
            Version = 1,
            HostPid = (uint)Environment.ProcessId,
            Active = active ? 1u : 0u,
            Shutdown = shutdown ? 1u : 0u
        };
        _view.Write(0, ref state);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        try
        {
            WriteState(active: false, shutdown: true);
            _event.Set();
        }
        catch
        {
            // Ignore shutdown IPC failures.
        }

        _view.Dispose();
        _mmf.Dispose();
        _event.Dispose();
    }
}
