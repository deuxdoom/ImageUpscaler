using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ImageUpscaler.Core;

namespace ImageUpscaler.Updates;

public sealed class UpdateClient : IDisposable
{
    private readonly HttpClient client;
    public UpdateClient(HttpMessageHandler? handler = null)
    {
        client = handler is null ? new HttpClient() : new HttpClient(handler);
        client.Timeout = TimeSpan.FromMinutes(8);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ImageUpscaler/" + ReleaseInfo.CurrentVersion);
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2026-03-10");
    }

    public async Task<ReleaseInfo?> CheckAsync(CancellationToken token)
    {
        using var response = await client.GetAsync($"https://api.github.com/repos/{ReleaseInfo.Repository}/releases/latest", HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var json = await ReadLimitedAsync(response, 2 * 1024 * 1024, token);
        using var document = JsonDocument.Parse(json);
        var data = document.RootElement;
        var version = ReleaseInfo.ParseVersion(data.GetProperty("tag_name").GetString() ?? "");
        if (version <= ReleaseInfo.CurrentVersion) return null;
        string? checksums = null;
        var checksum = data.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString() == "SHA256SUMS.txt");
        if (ReleaseInfo.ReadDigest(data) is null && checksum.ValueKind != JsonValueKind.Undefined)
        {
            var tag = data.GetProperty("tag_name").GetString()!;
            var url = checksum.GetProperty("browser_download_url").GetString();
            if (url != $"https://github.com/{ReleaseInfo.Repository}/releases/download/{Uri.EscapeDataString(tag)}/SHA256SUMS.txt") throw new IOException(T("체크섬 주소가 공식 릴리스와 다릅니다.", "The checksum address differs from the official release."));
            using var sumResponse = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            sumResponse.EnsureSuccessStatusCode(); checksums = await ReadLimitedAsync(sumResponse, 65536, token);
        }
        return ReleaseInfo.Parse(data, checksums);
    }

    public async Task DownloadAsync(ReleaseInfo release, string destination, IProgress<UpscaleProgress>? progress, CancellationToken token)
    {
        AppPaths.EnsureTemporary(destination);
        using var response = await client.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } size && size != release.Size) throw new IOException(T("다운로드 크기가 릴리스 정보와 다릅니다.", "The download size differs from the release information."));
        var created = false;
        try
        {
            await using var input = await response.Content.ReadAsStreamAsync(token);
            await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                created = true;
                var buffer = new byte[131072]; long received = 0;
                while (await input.ReadAsync(buffer, token) is var read && read > 0)
                {
                    received += read;
                    if (received > release.Size || received > ReleaseInfo.MaximumSize) throw new IOException(T("릴리스 크기를 초과한 다운로드입니다.", "The download exceeded the release size."));
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                    progress?.Report(new((double)received / release.Size * .8, T("업데이트 다운로드 중", "Downloading update")));
                }
            }
            token.ThrowIfCancellationRequested();
            progress?.Report(new(.85, T("릴리스 SHA256 검증 중", "Verifying release SHA256")));
            await VerifyAsync(destination, release.Size, release.Sha256, token);
        }
        catch { if (created && File.Exists(destination)) File.Delete(destination); throw; }
    }

    public static async Task VerifyAsync(string path, long expectedSize, string expectedHash, CancellationToken token)
    {
        if (new FileInfo(path).Length != expectedSize || expectedHash.Length != 64) throw new IOException(T("업데이트 파일 크기 또는 SHA256이 올바르지 않습니다.", "The update file size or SHA256 is invalid."));
        await using var file = File.OpenRead(path);
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(file, token));
        if (!string.Equals(digest, expectedHash, StringComparison.OrdinalIgnoreCase)) throw new IOException(T("릴리스 SHA256과 일치하지 않습니다. 기존 파일은 보존되었습니다.", "It does not match the release SHA256. The current file was kept."));
        file.Position = 0;
        using var reader = new BinaryReader(file, System.Text.Encoding.UTF8, true);
        if (reader.ReadUInt16() != 0x5A4D || file.Length < 128) throw new IOException(T("Windows 실행 파일이 아닙니다.", "Not a Windows executable."));
        file.Position = 0x3C; var offset = reader.ReadInt32();
        if (offset < 64 || offset > file.Length - 96) throw new IOException(T("실행 파일 헤더가 손상되었습니다.", "The executable header is damaged."));
        file.Position = offset;
        if (reader.ReadUInt32() != 0x4550 || reader.ReadUInt16() != 0x8664) throw new IOException(T("Windows x64 실행 파일이 아닙니다.", "Not a Windows x64 executable."));
    }

    private static async Task<string> ReadLimitedAsync(HttpResponseMessage response, int maxBytes, CancellationToken token)
    {
        await using var input = await response.Content.ReadAsStreamAsync(token);
        using var output = new MemoryStream(); var buffer = new byte[8192];
        while (await input.ReadAsync(buffer, token) is var read && read > 0)
        { if (output.Length + read > maxBytes) throw new IOException(T("릴리스 응답이 너무 큽니다.", "The release response is too large.")); output.Write(buffer, 0, read); }
        return System.Text.Encoding.UTF8.GetString(output.ToArray());
    }
    public void Dispose() => client.Dispose();
}
