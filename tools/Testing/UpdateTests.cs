using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ImageUpscaler.Core;
using ImageUpscaler.Updates;

namespace ImageUpscaler.Testing;

public static class UpdateTests
{
    private static byte[] Executable(int length = 2048, byte marker = 1)
    {
        var bytes = new byte[length]; bytes[0] = 0x4D; bytes[1] = 0x5A;
        BitConverter.GetBytes(128).CopyTo(bytes, 0x3C);
        bytes[128] = 0x50; bytes[129] = 0x45; bytes[132] = 0x64; bytes[133] = 0x86;
        bytes[^1] = marker; return bytes;
    }
    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private static string NextTag => $"v{ReleaseInfo.CurrentVersion.Major}.{ReleaseInfo.CurrentVersion.Minor}.{ReleaseInfo.CurrentVersion.Build + 1}";
    private static string Metadata(byte[] bytes, string? digest, string? tag = null, bool checksum = false, string? url = null)
    {
        tag ??= NextTag;
        var prefix = $"https://github.com/{ReleaseInfo.Repository}/releases/download/{tag}/";
        var assets = new List<object> { new { name = ReleaseInfo.AssetName, state = "uploaded", size = bytes.Length, digest, browser_download_url = url ?? prefix + ReleaseInfo.AssetName } };
        if (checksum) assets.Add(new { name = "SHA256SUMS.txt", state = "uploaded", size = 87, browser_download_url = prefix + "SHA256SUMS.txt" });
        return JsonSerializer.Serialize(new { tag_name = tag, draft = false, prerelease = false, assets });
    }
    private static ReleaseInfo Parse(string json, string? sums = null)
    { using var doc = JsonDocument.Parse(json); return ReleaseInfo.Parse(doc.RootElement, sums); }
    private static void Assert(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static async Task Reject(Func<Task> action)
    {
        try { await action(); } catch (Exception ex) when (ex is IOException or OperationCanceledException) { return; }
        throw new InvalidOperationException("unsafe update was accepted");
    }
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(respond(request)); }
    }
    private sealed class Progress(Action<UpscaleProgress> action) : IProgress<UpscaleProgress>
    { public void Report(UpscaleProgress value) => action(value); }
    private static HttpResponseMessage Data(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
    private static HttpResponseMessage Text(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };

    public static async Task<int> RunAsync(string[] args)
    {
        var originalRoot = AppPaths.Root;
        var report = AppPaths.EnsureInside(args.Length > 0 ? args[0] : Path.Combine(originalRoot, "tools", "reports", "verification-updater.json"));
        var work = AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "update-verification"));
        AppPaths.RemoveWorkspace(work); Directory.CreateDirectory(work);
        var checks = new List<object>(); int passed = 0, failed = 0, skipped = 0;
        async Task Check(string name, Func<Task> action)
        {
            var watch = Stopwatch.StartNew();
            try { await action(); checks.Add(new { Name = name, Passed = true, Seconds = watch.Elapsed.TotalSeconds }); passed++; }
            catch (Exception ex) { checks.Add(new { Name = name, Passed = false, Seconds = watch.Elapsed.TotalSeconds, Detail = ex.ToString() }); failed++; }
        }
        var bytes = Executable(); var sha = Hash(bytes); var release = Parse(Metadata(bytes, "sha256:" + sha));
        await Check("stable version / official repository / release hash", async () =>
        {
            Assert(release.Tag == NextTag && release.Sha256 == sha && ReleaseInfo.ParseVersion("v1.2.3") > ReleaseInfo.CurrentVersion, "version/hash parsing");
            await Reject(() => Task.FromResult(ReleaseInfo.ParseVersion("v1.2.3-beta")));
            await Reject(() => Task.FromResult(Parse(Metadata(bytes, "sha256:" + sha, url: "https://example.com/ImageUpscaler.exe"))));
            await Reject(() => Task.FromResult(Parse(Metadata(bytes, null))));
            await Reject(() => Task.FromResult(Parse(Metadata(bytes, "sha256:" + sha).Replace("\"prerelease\":false", "\"prerelease\":true"))));
        });
        await Check("SHA256SUMS fallback / duplicate rejection", () =>
        {
            var sum = sha + "  ImageUpscaler.exe\n";
            Assert(Parse(Metadata(bytes, null), sum).Sha256 == sha, "checksum fallback failed");
            Assert(ReleaseInfo.ParseChecksum(sum + sum) is null && ReleaseInfo.ParseChecksum(sha + "  other.exe") is null, "ambiguous checksum accepted");
            return Task.CompletedTask;
        });
        await Check("no release / installed version are no-op", async () =>
        {
            using var absent = new UpdateClient(new Handler(_ => new(HttpStatusCode.NotFound)));
            Assert(await absent.CheckAsync(default) is null, "404 treated as installable");
            using var current = new UpdateClient(new Handler(_ => Text(Metadata(bytes, "sha256:" + sha, "v" + ReleaseInfo.CurrentVersion.ToString(3)))));
            Assert(await current.CheckAsync(default) is null, "same version installed");
        });
        await Check("local release metadata and sidecar download", async () =>
        {
            using var client = new UpdateClient(new Handler(r => r.RequestUri!.AbsolutePath.EndsWith("SHA256SUMS.txt") ? Text(sha + "  ImageUpscaler.exe\n") : Text(Metadata(bytes, null, checksum: true))));
            Assert((await client.CheckAsync(default))?.Sha256 == sha, "release/sidecar not checked");
        });
        await Check("stream download / hash / x64 PE", async () =>
        {
            using var client = new UpdateClient(new Handler(_ => Data(bytes)));
            var path = Path.Combine(work, "valid.exe");
            await client.DownloadAsync(release, path, null, default);
            Assert(File.ReadAllBytes(path).SequenceEqual(bytes), "valid download changed");
        });
        await Check("asset digest avoids unavailable optional sidecar", async () =>
        {
            var requests = 0;
            using var client = new UpdateClient(new Handler(request =>
            {
                requests++;
                return request.RequestUri!.Host == "api.github.com" ? Text(Metadata(bytes, "sha256:" + sha, checksum: true)) : new(HttpStatusCode.ServiceUnavailable);
            }));
            Assert((await client.CheckAsync(default))?.Sha256 == sha && requests == 1, "valid digest still depended on sidecar download");
        });
        await Check("tampered download removed", async () =>
        {
            using var client = new UpdateClient(new Handler(_ => Data(Executable(marker: 2))));
            var path = Path.Combine(work, "tampered.exe");
            await Reject(() => client.DownloadAsync(release, path, null, default));
            Assert(!File.Exists(path), "tampered partial file retained");
        });
        await Check("non-executable rejected despite matching hash", async () =>
        {
            var invalid = new byte[2048]; var invalidRelease = Parse(Metadata(invalid, "sha256:" + Hash(invalid)));
            using var client = new UpdateClient(new Handler(_ => Data(invalid)));
            var path = Path.Combine(work, "invalid.exe");
            await Reject(() => client.DownloadAsync(invalidRelease, path, null, default));
            Assert(!File.Exists(path), "invalid executable retained");
        });
        await Check("release size mismatch rejected", async () =>
        {
            using var client = new UpdateClient(new Handler(_ => Data(new byte[4096])));
            await Reject(() => client.DownloadAsync(release, Path.Combine(work, "oversize.exe"), null, default));
        });
        await Check("mid-download cancellation cleans partial file", async () =>
        {
            var large = Executable(512 * 1024); var info = Parse(Metadata(large, "sha256:" + Hash(large)));
            using var cancel = new CancellationTokenSource();
            using var client = new UpdateClient(new Handler(_ => Data(large)));
            var path = Path.Combine(work, "cancel.exe");
            await Reject(() => client.DownloadAsync(info, path, new Progress(_ => cancel.Cancel()), cancel.Token));
            Assert(!File.Exists(path), "cancel left partial executable");
        });
        await Check("existing download destination preserved", async () =>
        {
            var path = Path.Combine(work, "existing.exe"); File.WriteAllText(path, "existing");
            using var client = new UpdateClient(new Handler(_ => Data(bytes)));
            await Reject(() => client.DownloadAsync(release, path, null, default));
            Assert(File.ReadAllText(path) == "existing", "existing destination deleted");
        });

        var site = Path.Combine(work, "site"); Directory.CreateDirectory(site);
        Environment.SetEnvironmentVariable("IMAGEUPSCALER_ROOT", site); AppPaths.Initialize();
        UpdatePlan Plan()
        {
            var workspace = Path.Combine(AppPaths.Temp, "update-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(workspace);
            var target = Path.Combine(site, ReleaseInfo.AssetName); File.WriteAllText(target, "old executable fixture");
            var download = Path.Combine(workspace, "download.exe"); File.WriteAllBytes(download, bytes);
            return new(site, target, download, workspace, sha, bytes.Length, NextTag, 0, 0);
        }
        try
        {
            await Check("atomic replacement / startup confirmation / old file deletion", async () =>
            {
                var plan = Plan();
                try
                {
                    await UpdateTransaction.ApplyAsync(plan, null, p =>
                    {
                        Assert(File.ReadAllBytes(p.Target).SequenceEqual(bytes) && File.ReadAllText(p.Backup) == "old executable fixture", "swap/backup invalid");
                        return Task.CompletedTask;
                    });
                    Assert(!File.Exists(plan.Backup) && File.ReadAllText(plan.Status).Contains("complete"), "commit incomplete");
                }
                finally { AppPaths.RemoveWorkspace(plan.Workspace); }
            });
            await Check("startup failure restores original executable", async () =>
            {
                var plan = Plan();
                try
                {
                    await Reject(() => UpdateTransaction.ApplyAsync(plan, null, _ => throw new IOException("simulated startup failure")));
                    Assert(File.ReadAllText(plan.Target) == "old executable fixture" && !File.Exists(plan.Backup), "rollback failed");
                }
                finally { AppPaths.RemoveWorkspace(plan.Workspace); }
            });
            await Check("helper rechecks SHA256 before replacement", async () =>
            {
                var plan = Plan(); File.WriteAllBytes(plan.Download, Executable(marker: 4));
                try
                {
                    await Reject(() => UpdateTransaction.ApplyAsync(plan, null, _ => Task.CompletedTask));
                    Assert(File.ReadAllText(plan.Target) == "old executable fixture", "tampered helper changed target");
                }
                finally { AppPaths.RemoveWorkspace(plan.Workspace); }
            });
            await Check("concurrent updater cannot replace same target", async () =>
            {
                var plan = Plan(); var entered = new TaskCompletionSource(); var finish = new TaskCompletionSource();
                var first = UpdateTransaction.ApplyAsync(plan, null, _ => { entered.SetResult(); return finish.Task; });
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                try { await Reject(() => UpdateTransaction.ApplyAsync(plan with { Target = plan.Target.ToUpperInvariant() }, null, _ => Task.CompletedTask)); }
                finally { finish.TrySetResult(); await first; AppPaths.RemoveWorkspace(plan.Workspace); }
            });
            await Check("update plan rejects outside / nested target and non-owned workspace", async () =>
            {
                var plan = Plan();
                try
                {
                    await Reject(() => Task.Run(() => (plan with { Target = Path.Combine(work, ReleaseInfo.AssetName) }).Validate()));
                    await Reject(() => Task.Run(() => (plan with { Target = Path.Combine(site, "nested", ReleaseInfo.AssetName) }).Validate()));
                    await Reject(() => Task.Run(() => (plan with { Workspace = AppPaths.Temp }).Validate()));
                    await Reject(() => Task.Run(() => (plan with { Workspace = Path.Combine(AppPaths.Temp, "update-arbitrary") }).Validate()));
                    (plan with { Target = plan.Target.ToUpperInvariant(), Download = plan.Download.ToUpperInvariant() }).Validate();
                }
                finally { AppPaths.RemoveWorkspace(plan.Workspace); }
            });
            var portable = Environment.GetEnvironmentVariable("IMAGEUPSCALER_EXE");
            if (portable is not null)
                await Check("real portable swap / relaunch / five-second window / temp cleanup", () => PortableIntegration.RunAsync(portable, site));
            else { skipped++; checks.Add(new { Name = "real portable integration", Skipped = true, Detail = "Run tools/Test.ps1 -Portable" }); }
        }
        finally { Environment.SetEnvironmentVariable("IMAGEUPSCALER_ROOT", originalRoot); AppPaths.Initialize(); }
        File.WriteAllText(report, JsonSerializer.Serialize(new { Date = DateTime.UtcNow, Repository = ReleaseInfo.Repository, Passed = passed, Failed = failed, Skipped = skipped, Checks = checks }, new JsonSerializerOptions { WriteIndented = true }));
        AppPaths.RemoveWorkspace(work);
        return failed == 0 ? 0 : 1;
    }
}
