using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using CleanTaskbar.Models;

namespace CleanTaskbar.Native;

internal static class TaskbarNative
{
    public const int DWMWA_CLOAKED = 14;
    public const uint MONITOR_DEFAULTTONULL = 0;

    public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    public const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    public const uint EVENT_OBJECT_SHOW = 0x8002;
    public const uint EVENT_OBJECT_HIDE = 0x8003;

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    public delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    private enum AccentState
    {
        ACCENT_DISABLED = 0,
        ACCENT_ENABLE_GRADIENT = 1,
        ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
        ACCENT_ENABLE_BLURBEHIND = 3,
        ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
        ACCENT_INVALID_STATE = 5
    }

    private enum WindowCompositionAttribute
    {
        WCA_ACCENT_POLICY = 19
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public uint AccentFlags;
        public uint GradientColor;
        public uint AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public WindowCompositionAttribute Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern uint RegisterWindowMessage(string lpString);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    public static string GetWindowClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        var len = GetClassName(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString(0, len) : string.Empty;
    }

    public static bool IsWindowCloaked(IntPtr hwnd)
    {
        var hr = DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int));
        return hr == 0 && cloaked != 0;
    }

    public static List<IntPtr> FindAllTaskbarWindows()
    {
        var result = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            var cls = GetWindowClassName(hwnd);
            if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            {
                result.Add(hwnd);
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    public static HashSet<IntPtr> GetMonitorsWithMaximizedWindows()
    {
        var monitors = new HashSet<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || !IsZoomed(hwnd) || IsWindowCloaked(hwnd))
            {
                return true;
            }

            var cls = GetWindowClassName(hwnd);
            if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW")
            {
                return true;
            }

            var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONULL);
            if (monitor != IntPtr.Zero)
            {
                monitors.Add(monitor);
            }
            return true;
        }, IntPtr.Zero);

        return monitors;
    }

    public static void ApplyAccent(IntPtr taskbarHwnd, TaskbarRule rule)
    {
        if (taskbarHwnd == IntPtr.Zero)
        {
            return;
        }

        var color = rule.GetColor();
        var policy = BuildPolicy(rule.Style, color);

        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WindowCompositionAttribute.WCA_ACCENT_POLICY,
                Data = ptr,
                SizeOfData = size
            };
            SetWindowCompositionAttribute(taskbarHwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static AccentPolicy BuildPolicy(TaskbarStyle style, Color color)
    {
        return style switch
        {
            TaskbarStyle.Normal => new AccentPolicy
            {
                AccentState = AccentState.ACCENT_DISABLED,
                AccentFlags = 0,
                GradientColor = 0,
                AnimationId = 0
            },
            TaskbarStyle.Opaque => new AccentPolicy
            {
                AccentState = AccentState.ACCENT_ENABLE_GRADIENT,
                AccentFlags = 2,
                GradientColor = ToAbgr(255, color.R, color.G, color.B),
                AnimationId = 0
            },
            TaskbarStyle.Clear => new AccentPolicy
            {
                AccentState = AccentState.ACCENT_ENABLE_TRANSPARENTGRADIENT,
                AccentFlags = 2,
                GradientColor = ToAbgr(color.A, color.R, color.G, color.B),
                AnimationId = 0
            },
            TaskbarStyle.Blur => new AccentPolicy
            {
                AccentState = AccentState.ACCENT_ENABLE_BLURBEHIND,
                AccentFlags = 2,
                GradientColor = ToAbgr(color.A, color.R, color.G, color.B),
                AnimationId = 0
            },
            TaskbarStyle.Acrylic => new AccentPolicy
            {
                AccentState = AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND,
                AccentFlags = 2,
                // Windows Acrylic ignores or glitches when alpha == 0; clamp to at least 1.
                GradientColor = ToAbgr(Math.Max((byte)1, color.A), color.R, color.G, color.B),
                AnimationId = 0
            },
            _ => new AccentPolicy
            {
                AccentState = AccentState.ACCENT_DISABLED
            }
        };
    }

    private static uint ToAbgr(byte a, byte r, byte g, byte b) =>
        ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;
}
