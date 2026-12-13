using System.Diagnostics;
using ImageUpscaler.Updates;

namespace ImageUpscaler.Platform;

public static class RepositoryLink
{
    public const string Url = "https://github.com/" + ReleaseInfo.Repository;
    public static void Open(string url)
    {
        if (url != Url) throw new ArgumentException(T("공식 저장소 주소만 열 수 있습니다.", "Only the official repository address can be opened."));
        Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true });
    }
}
