using System.Runtime.InteropServices;

namespace ImageUpscaler.Platform;

public static class NativeWindow
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
    [StructLayout(LayoutKind.Sequential)] private struct Margins { public int Left, Right, Top, Bottom; }

    public static void Style(IntPtr hwnd)
    {
        var dark = 1; var corner = 2;
        DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));
        var margins = new Margins { Left = 1, Right = 1, Top = 1, Bottom = 1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);
    }

    public static void Foreground(IntPtr handle) => SetForegroundWindow(handle);
    public static void Drag(IntPtr handle) { ReleaseCapture(); SendMessage(handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
    public static void Resize(IntPtr handle, int hit) { ReleaseCapture(); SendMessage(handle, 0xA1, (IntPtr)hit, IntPtr.Zero); }
}
