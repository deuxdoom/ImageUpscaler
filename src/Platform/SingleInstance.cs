using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ImageUpscaler.Core;

namespace ImageUpscaler.Platform;

// One window per program folder. A second launch asks the running window to come forward and exits.
// The portable launcher repeats the same check before extracting, using the same names.
public static class SingleInstance
{
    private const int Broadcast = 0xFFFF, AnyProcess = -1;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

    private static string Scope
    {
        get
        {
            var root = Path.GetFullPath(AppPaths.Root);
            if (root.Length > Path.GetPathRoot(root)!.Length) root = root.TrimEnd('\\', '/');
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root.ToUpperInvariant())))[..16];
        }
    }

    public static int ShowMessage { get; } = RegisterWindowMessage("ImageUpscaler.Show." + Scope);

    public static Mutex? Acquire()
    {
        var mutex = new Mutex(true, @"Local\ImageUpscaler." + Scope, out var created);
        if (created) return mutex;
        mutex.Dispose();
        return null;
    }

    public static void ShowExisting()
    {
        AllowSetForegroundWindow(AnyProcess);
        PostMessage((IntPtr)Broadcast, ShowMessage, IntPtr.Zero, IntPtr.Zero);
    }
}
