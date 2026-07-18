using System.Runtime.InteropServices;

namespace QuickWheel.Services;

public readonly record struct MonitorBounds(double Left, double Top, double Width, double Height);

public static class MonitorService
{
    private const uint MonitorDefaultToNearest = 2;
    private const int MdtEffectiveDpi = 0;

    public static MonitorBounds GetMonitorUnderCursor()
    {
        GetCursorPos(out var cursor);
        var monitor = MonitorFromPoint(cursor, MonitorDefaultToNearest);

        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return new MonitorBounds(0, 0, 1920, 1080);
        }

        var dpiX = 96u;
        var dpiY = 96u;
        try
        {
            _ = GetDpiForMonitor(monitor, MdtEffectiveDpi, out dpiX, out dpiY);
        }
        catch (DllNotFoundException)
        {
            dpiX = dpiY = 96;
        }
        catch (EntryPointNotFoundException)
        {
            dpiX = dpiY = 96;
        }

        var scaleX = dpiX / 96d;
        var scaleY = dpiY / 96d;
        var rect = info.Monitor;

        return new MonitorBounds(
            rect.Left / scaleX,
            rect.Top / scaleY,
            (rect.Right - rect.Left) / scaleX,
            (rect.Bottom - rect.Top) / scaleY);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect WorkArea;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
}
