using System.Diagnostics;
using System.Globalization;
using System.Text;
using ImageUpscaler.Core;

namespace ImageUpscaler.Engine;

public static class NeuralUpscaler
{
    public static async Task RunAsync(string input, string output, UpscaleMode mode,
        IProgress<UpscaleProgress>? progress, CancellationToken token, double progressStart = 0.16, double progressSpan = 0.67)
    {
        var executable = Path.Combine(AppPaths.Vendor, "realesrgan-ncnn-vulkan.exe");
        if (!File.Exists(executable)) throw new IOException(T("AI 엔진 파일을 찾을 수 없습니다. 배포 파일을 다시 확인해 주세요.", "The AI engine file is missing. Please download the program again."));
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true,
            WorkingDirectory = AppPaths.Vendor
        };
        var model = mode == UpscaleMode.Illustration ? "realesrgan-x4plus-anime" : "realesrgan-x4plus";
        if (Path.Combine(AppPaths.Vendor, "models", model + ".param").Length >= 240)
            throw new IOException(T("AI 모델 경로가 너무 깁니다. 프로그램을 더 짧은 경로로 옮겨 실행해 주세요.", "The AI model path is too long. Move the program to a shorter folder path and try again."));
        foreach (var arg in new[] { "-i", input, "-o", output, "-m", Path.Combine(AppPaths.Vendor, "models"),
            "-n", model, "-s", "4", "-t", "128", "-j", "1:1:1", "-f", "png" }) start.ArgumentList.Add(arg);
        start.Environment["TEMP"] = AppPaths.Temp;
        start.Environment["TMP"] = AppPaths.Temp;
        var log = new StringBuilder();
        using var process = new Process { StartInfo = start };
        token.ThrowIfCancellationRequested();
        process.Start();
        using var registration = token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } });
        var drain = Task.Run(async () =>
        {
            while (await process.StandardError.ReadLineAsync() is { } line)
            {
                if (log.Length < 12000) log.AppendLine(line);
                var value = line.Trim().TrimEnd('%');
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
                    progress?.Report(new(progressStart + Math.Clamp(percent / 100, 0, 1) * progressSpan, T("AI 디테일 복원 중", "Restoring detail with AI")));
            }
        });
        var stdout = process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync(CancellationToken.None);
        await Task.WhenAll(drain, stdout);
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0 || !File.Exists(output))
            throw new IOException(T("AI 처리에 실패했습니다. Vulkan GPU/드라이버를 확인하거나 원본 보존 모드를 선택해 주세요.\n", "AI processing failed. Check your Vulkan GPU and driver, or choose Faithful mode.\n") + log.ToString()[..Math.Min(1400, log.Length)]);
    }
}
