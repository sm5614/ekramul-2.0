using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace MinimalistVideoPlayer.Helpers;

internal static class NativeMethods
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags; }

    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    /// <summary>Full bounds (including the taskbar area) of the monitor the window is on, in WPF units.</summary>
    public static Rect GetMonitorBounds(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);

        var source = PresentationSource.FromVisual(window);
        if (source?.CompositionTarget == null)
            return new Rect(info.rcMonitor.Left, info.rcMonitor.Top,
                info.rcMonitor.Right - info.rcMonitor.Left, info.rcMonitor.Bottom - info.rcMonitor.Top);

        var m = source.CompositionTarget.TransformFromDevice;
        var tl = m.Transform(new Point(info.rcMonitor.Left, info.rcMonitor.Top));
        var br = m.Transform(new Point(info.rcMonitor.Right, info.rcMonitor.Bottom));
        return new Rect(tl, br);
    }
}
