using System.Diagnostics;
using System.Text.Json;
using ImageUpscaler.Core;

namespace ImageUpscaler.Updates;

public sealed record UpdatePlan(string Root, string Target, string Download, string Workspace, string Hash,
    long Size, string Tag, int AppPid, int LauncherPid)
{
    public string Backup => Path.Combine(Workspace, "previous.exe");
    public string Ready => Path.Combine(Workspace, "ready.txt");
    public string Status => Path.Combine(Workspace, "status.json");
    public void Validate()
    {
        if (!Path.GetFullPath(Root).Equals(AppPaths.Root, StringComparison.OrdinalIgnoreCase)) throw new IOException(T("업데이트 프로젝트 루트가 다릅니다.", "The update project root differs."));
        var target = AppPaths.EnsureInside(Target);
        var workspace = AppPaths.EnsureTemporary(Workspace);
        var download = AppPaths.EnsureTemporary(Download);
        if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(workspace), "^update-[0-9a-f]{32}$") ||
            !Path.GetDirectoryName(workspace)!.Equals(AppPaths.Temp, StringComparison.OrdinalIgnoreCase) ||
            !target.Equals(Path.Combine(AppPaths.Root, ReleaseInfo.AssetName), StringComparison.OrdinalIgnoreCase) ||
            !download.Equals(Path.Combine(workspace, "download.exe"), StringComparison.OrdinalIgnoreCase))
            throw new IOException(T("업데이트 파일 경로가 올바르지 않습니다.", "The update file path is invalid."));
        AppPaths.EnsureTemporary(Backup); AppPaths.EnsureTemporary(Ready); AppPaths.EnsureTemporary(Status);
        ReleaseInfo.ParseVersion(Tag);
        if (Size > ReleaseInfo.MaximumSize || Size < 1024 || !System.Text.RegularExpressions.Regex.IsMatch(Hash, "^[0-9a-fA-F]{64}$")) throw new IOException(T("업데이트 검증 정보가 올바르지 않습니다.", "The update verification data is invalid."));
    }

    public static UpdatePlan Read(string path)
    {
        AppPaths.EnsureTemporary(path);
        if (new FileInfo(path).Length > 65536) throw new IOException(T("업데이트 계획 파일이 너무 큽니다.", "The update plan file is too large."));
        var plan = JsonSerializer.Deserialize<UpdatePlan>(File.ReadAllText(path)) ?? throw new IOException(T("업데이트 계획 파일이 비어 있습니다.", "The update plan file is empty."));
        plan.Validate(); return plan;
    }

    public static Process LaunchHelper(ReleaseInfo release, string download, string workspace)
    {
        var target = Environment.GetEnvironmentVariable("IMAGEUPSCALER_EXE") ?? throw new IOException(T("자동 업데이트는 배포된 단일 EXE에서 사용할 수 있습니다.", "Automatic updates work only in the released single EXE."));
        var plan = new UpdatePlan(AppPaths.Root, target, download, workspace, release.Sha256, release.Size, release.Tag,
            Environment.ProcessId, int.TryParse(Environment.GetEnvironmentVariable("IMAGEUPSCALER_LAUNCHER_PID"), out var id) ? id : 0);
        plan.Validate();
        var manifest = Path.Combine(workspace, "plan.json");
        File.WriteAllText(manifest, JsonSerializer.Serialize(plan));
        var helper = Path.Combine(workspace, "helper.exe"); File.Copy(target, helper);
        var start = new ProcessStartInfo(helper) { UseShellExecute = false, WorkingDirectory = AppPaths.Root };
        start.ArgumentList.Add("--update-helper"); start.ArgumentList.Add(manifest);
        start.Environment["IMAGEUPSCALER_ROOT"] = AppPaths.Root;
        return Process.Start(start) ?? throw new IOException(T("업데이트 프로세스를 시작하지 못했습니다.", "Could not start the update process."));
    }
}
