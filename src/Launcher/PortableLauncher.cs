using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class PortableLauncher
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBox(IntPtr handle, string text, string title, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

    // Mirrors ImageUpscaler.Core.Localization; the launcher is compiled separately for .NET Framework.
    private static string T(string korean, string english)
    {
        string forced = (Environment.GetEnvironmentVariable("IMAGEUPSCALER_LANG") ?? "").Trim().ToLowerInvariant();
        if (forced == "ko") return korean;
        if (forced == "en") return english;
        return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko" ? korean : english;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string session = null;
        string temporaryRoot = null;
        try
        {
            string executable = Assembly.GetExecutingAssembly().Location;
            string root = Path.GetFullPath(Environment.GetEnvironmentVariable("IMAGEUPSCALER_ROOT") ?? Path.GetDirectoryName(executable));
            // Same names as ImageUpscaler.Platform.SingleInstance: a second launch only brings the open window forward.
            if (args.Length == 0 && ShowRunningInstance(root)) return 0;
            temporaryRoot = Path.GetFullPath(Environment.GetEnvironmentVariable("IMAGEUPSCALER_TEMP") ?? Path.Combine(root, "bin", "temp"));
            if (temporaryRoot.Length > Path.GetPathRoot(temporaryRoot).Length) temporaryRoot = temporaryRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            RejectLinks(root); RejectLinks(temporaryRoot);
            Directory.CreateDirectory(temporaryRoot);
            session = Path.Combine(temporaryRoot, "run-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(session);
            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            using (ZipArchive zip = new ZipArchive(payload, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string destination = Path.GetFullPath(Path.Combine(session, entry.FullName));
                    if (!destination.StartsWith(session + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException(T("잘못된 배포 파일 경로입니다.", "Invalid program file path."));
                    if (string.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(destination); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    using (Stream source = entry.Open()) using (Stream target = File.Create(destination)) source.CopyTo(target);
                }
            }
            string localState = Path.Combine(session, "state"); Directory.CreateDirectory(localState);
            ProcessStartInfo start = new ProcessStartInfo(Path.Combine(session, "ImageUpscaler.App.exe"));
            start.UseShellExecute = false;
            start.WorkingDirectory = root;
            start.Arguments = JoinArguments(args);
            start.EnvironmentVariables["IMAGEUPSCALER_ROOT"] = root;
            start.EnvironmentVariables["IMAGEUPSCALER_TEMP"] = temporaryRoot;
            start.EnvironmentVariables["IMAGEUPSCALER_EXE"] = executable;
            start.EnvironmentVariables["IMAGEUPSCALER_LAUNCHER_PID"] = Process.GetCurrentProcess().Id.ToString();
            start.EnvironmentVariables["TEMP"] = temporaryRoot;
            start.EnvironmentVariables["TMP"] = temporaryRoot;
            start.EnvironmentVariables["TMPDIR"] = temporaryRoot;
            start.EnvironmentVariables["MAGICK_TEMPORARY_PATH"] = temporaryRoot;
            start.EnvironmentVariables["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = Path.Combine(session, "bundle");
            start.EnvironmentVariables["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            start.EnvironmentVariables["APPDATA"] = localState;
            start.EnvironmentVariables["LOCALAPPDATA"] = localState;
            using (Process child = Process.Start(start)) { child.WaitForExit(); return child.ExitCode; }
        }
        catch (Exception ex)
        {
            if (args.Length == 0) MessageBox(IntPtr.Zero, ex.Message, "ImageUpscaler", 0x10);
            else if (temporaryRoot != null && Directory.Exists(temporaryRoot))
            {
                try { RejectLinks(temporaryRoot); File.WriteAllText(Path.Combine(temporaryRoot, "launcher-error.txt"), ex.ToString()); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return 1;
        }
        finally
        {
            if (session != null && session.StartsWith(temporaryRoot.TrimEnd(Path.DirectorySeparatorChar) + @"\run-", StringComparison.OrdinalIgnoreCase))
            {
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    try { RejectLinks(session); Directory.Delete(session, true); break; }
                    catch (IOException) { System.Threading.Thread.Sleep(150); }
                    catch (UnauthorizedAccessException) { System.Threading.Thread.Sleep(150); }
                }
            }
        }
    }
    private static bool ShowRunningInstance(string root)
    {
        if (root.Length > Path.GetPathRoot(root).Length) root = root.TrimEnd('\\', '/');
        string scope;
        using (SHA256 sha = SHA256.Create()) scope = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(root.ToUpperInvariant()))).Replace("-", "").Substring(0, 16);
        Mutex running;
        try { if (!Mutex.TryOpenExisting(@"Local\ImageUpscaler." + scope, out running)) return false; running.Dispose(); }
        catch (UnauthorizedAccessException) { }
        AllowSetForegroundWindow(-1);
        PostMessage((IntPtr)0xFFFF, RegisterWindowMessage("ImageUpscaler.Show." + scope), IntPtr.Zero, IntPtr.Zero);
        return true;
    }
    private static void RejectLinks(string path)
    {
        for (string current = Path.GetFullPath(path); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(T("링크 또는 junction 경로는 사용할 수 없습니다.", "Link or junction paths cannot be used."));
    }
    private static string JoinArguments(string[] args)
    {
        // Windows CommandLineToArgvW-compatible quoting, including trailing backslashes.
        string[] quoted = new string[args.Length];
        for (int i = 0; i < args.Length; i++)
        {
            System.Text.StringBuilder value = new System.Text.StringBuilder("\""); int slashes = 0;
            foreach (char ch in args[i])
            {
                if (ch == '\\') { slashes++; continue; }
                if (ch == '"') { value.Append('\\', slashes * 2 + 1); value.Append('"'); slashes = 0; }
                else { value.Append('\\', slashes); value.Append(ch); slashes = 0; }
            }
            value.Append('\\', slashes * 2); value.Append('"'); quoted[i] = value.ToString();
        }
        return string.Join(" ", quoted);
    }
}
