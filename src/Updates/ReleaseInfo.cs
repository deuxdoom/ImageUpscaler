using System.Text.Json;
using System.Text.RegularExpressions;

namespace ImageUpscaler.Updates;

public sealed record ReleaseInfo(string Tag, string DownloadUrl, long Size, string Sha256, string PageUrl)
{
    public const string Repository = "deuxdoom/ImageUpscaler";
    public const string AssetName = "ImageUpscaler.exe";
    public const long MaximumSize = 256L * 1024 * 1024;
    public static Version CurrentVersion
    {
        get { var v = typeof(ReleaseInfo).Assembly.GetName().Version!; return new(v.Major, v.Minor, v.Build); }
    }
    public static Version ParseVersion(string tag)
    {
        var match = Regex.Match(tag, @"^[vV]?(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:\+[0-9A-Za-z.-]+)?$");
        if (!match.Success) throw new IOException(T("정식 릴리스 버전 번호를 읽을 수 없습니다.", "Could not read the release version number."));
        return new(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value));
    }

    public static ReleaseInfo Parse(JsonElement data, string? checksumText = null)
    {
        if (data.TryGetProperty("draft", out var draft) && draft.GetBoolean() ||
            data.TryGetProperty("prerelease", out var pre) && pre.GetBoolean())
            throw new IOException(T("공개된 정식 릴리스만 설치할 수 있습니다.", "Only published stable releases can be installed."));
        var tag = data.GetProperty("tag_name").GetString() ?? "";
        ParseVersion(tag);
        var asset = FindAsset(data);
        var url = asset.GetProperty("browser_download_url").GetString() ?? "";
        var expected = $"https://github.com/{Repository}/releases/download/{Uri.EscapeDataString(tag)}/{AssetName}";
        if (url != expected) throw new IOException(T("공식 저장소의 릴리스 파일 주소가 아닙니다.", "The file address is not from an official repository release."));
        var size = asset.GetProperty("size").GetInt64();
        if (size < 1024 || size > MaximumSize) throw new IOException(T("업데이트 파일 크기가 허용 범위를 벗어났습니다.", "The update file size is outside the allowed range."));
        var hash = ReadDigest(data) ?? ParseChecksum(checksumText);
        if (hash is null) throw new IOException(T("릴리스 SHA256 확인값이 없습니다. 파일을 교체하지 않습니다.", "The release has no SHA256 checksum, so the file will not be replaced."));
        return new(tag, url, size, hash.ToLowerInvariant(), $"https://github.com/{Repository}/releases/tag/{Uri.EscapeDataString(tag)}");
    }

    internal static string? ReadDigest(JsonElement data)
    {
        var asset = FindAsset(data);
        var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() ?? "" : "";
        return Regex.IsMatch(digest, "^sha256:[0-9a-fA-F]{64}$") ? digest[7..] : null;
    }

    private static JsonElement FindAsset(JsonElement data)
    {
        var assets = data.GetProperty("assets").EnumerateArray().Where(a =>
            a.GetProperty("name").GetString() == AssetName && a.GetProperty("state").GetString() == "uploaded").ToArray();
        if (assets.Length != 1) throw new IOException(T("릴리스에 ImageUpscaler.exe 파일이 준비되지 않았습니다.", "The release has no ImageUpscaler.exe file."));
        return assets[0];
    }

    public static string? ParseChecksum(string? text)
    {
        if (text is null) return null;
        var matches = Regex.Matches(text, @"(?m)^([0-9a-fA-F]{64})[ \t]+\*?ImageUpscaler\.exe[ \t]*\r?$");
        return matches.Count == 1 ? matches[0].Groups[1].Value : null;
    }
}
