using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ImageUpscaler.Platform;

public enum VulkanSupport { Checking, Available, Unavailable, Unknown }

public sealed record VulkanStatus(VulkanSupport Support, string Detail, string[] Devices)
{
    public static readonly VulkanStatus Checking = new(VulkanSupport.Checking, "", []);
    public bool BlocksAi => Support == VulkanSupport.Unavailable;
}

// Driver initialization can crash or hang on broken installs, so the check runs in a child process
// and only a definite answer from it disables AI. Timeouts and probe failures leave AI enabled.
public static class VulkanProbe
{
    private const int Found = 0, NoLoader = 10, NoInstance = 11, NoDevice = 12, CpuOnly = 13;
    private const int CpuDeviceType = 4;
    public const string ProbeArgument = "--vulkan-probe";

    [StructLayout(LayoutKind.Sequential)]
    private struct InstanceCreateInfo
    {
        public int SType; public IntPtr Next; public uint Flags; public IntPtr ApplicationInfo;
        public uint LayerCount; public IntPtr Layers; public uint ExtensionCount; public IntPtr Extensions;
    }

    [DllImport("vulkan-1.dll")] private static extern int vkCreateInstance(ref InstanceCreateInfo info, IntPtr allocator, out IntPtr instance);
    [DllImport("vulkan-1.dll")] private static extern void vkDestroyInstance(IntPtr instance, IntPtr allocator);
    [DllImport("vulkan-1.dll")] private static extern int vkEnumeratePhysicalDevices(IntPtr instance, ref uint count, [Out] IntPtr[]? devices);
    [DllImport("vulkan-1.dll")] private static extern void vkGetPhysicalDeviceProperties(IntPtr device, IntPtr properties);

    public static int Run()
    {
        try
        {
            var info = new InstanceCreateInfo { SType = 1 };
            if (vkCreateInstance(ref info, IntPtr.Zero, out var instance) != 0) return NoInstance;
            try
            {
                uint count = 0;
                if (vkEnumeratePhysicalDevices(instance, ref count, null) != 0 || count == 0) return NoDevice;
                var devices = new IntPtr[count];
                if (vkEnumeratePhysicalDevices(instance, ref count, devices) < 0) return NoDevice;
                // VkPhysicalDeviceProperties is under 1 KiB: deviceType at offset 16, UTF-8 deviceName at 20.
                var properties = Marshal.AllocHGlobal(4096);
                try
                {
                    var names = new List<string>();
                    foreach (var device in devices.Take((int)count))
                    {
                        vkGetPhysicalDeviceProperties(device, properties);
                        if (Marshal.ReadInt32(properties, 16) != CpuDeviceType) names.Add(Marshal.PtrToStringUTF8(properties + 20) ?? "GPU");
                    }
                    using var output = Console.OpenStandardOutput();
                    output.Write(Encoding.UTF8.GetBytes(string.Join("\n", names)));
                    return names.Count > 0 ? Found : CpuOnly;
                }
                finally { Marshal.FreeHGlobal(properties); }
            }
            finally { vkDestroyInstance(instance, IntPtr.Zero); }
        }
        catch (DllNotFoundException) { return NoLoader; }
        catch (Exception ex) when (ex is EntryPointNotFoundException or BadImageFormatException or ExternalException) { return 14; }
    }

    public static async Task<VulkanStatus> DetectAsync(CancellationToken token)
    {
        // Lets a machine with a working GPU preview the no-Vulkan experience.
        if (Environment.GetEnvironmentVariable("IMAGEUPSCALER_VULKAN") == "off") return Describe(NoDevice, []);
        if (Environment.ProcessPath is not { } path) return new(VulkanSupport.Unknown, T("실행 파일 경로를 확인하지 못했습니다.", "Could not find the program path."), []);
        try
        {
            var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
            start.ArgumentList.Add(ProbeArgument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("probe did not start");
            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch (InvalidOperationException) { }
                await process.WaitForExitAsync();
                await output;
                token.ThrowIfCancellationRequested();
                return new(VulkanSupport.Unknown, T("Vulkan 확인 시간이 초과되었습니다.", "The Vulkan check timed out."), []);
            }
            var devices = (await output).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return Describe(process.ExitCode, devices);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        { return new(VulkanSupport.Unknown, T("Vulkan 확인을 실행하지 못했습니다.", "Could not run the Vulkan check."), []); }
    }

    private static VulkanStatus Describe(int code, string[] devices) => code switch
    {
        Found => new(VulkanSupport.Available, string.Join(", ", devices), devices),
        NoLoader => new(VulkanSupport.Unavailable, T("Vulkan을 지원하는 그래픽 드라이버를 찾지 못했습니다.", "No graphics driver with Vulkan support was found."), []),
        NoInstance => new(VulkanSupport.Unavailable, T("그래픽 드라이버의 Vulkan을 시작하지 못했습니다.", "The graphics driver could not start Vulkan."), []),
        NoDevice => new(VulkanSupport.Unavailable, T("Vulkan을 지원하는 그래픽카드를 찾지 못했습니다.", "No graphics card with Vulkan support was found."), []),
        CpuOnly => new(VulkanSupport.Unavailable, T("그래픽카드 대신 CPU용 Vulkan만 있습니다.", "Only a CPU-based Vulkan device is available."), []),
        _ => new(VulkanSupport.Unknown, T($"Vulkan 확인 결과를 알 수 없습니다 ({code}).", $"The Vulkan check result is unknown ({code})."), [])
    };
}
