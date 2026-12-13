using ImageUpscaler.Core;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed class ImageJob : IDisposable
{
    public required string Path { get; init; }
    public required ImageInfo Info { get; init; }
    public required SKBitmap Thumbnail { get; init; }
    public JobStatus Status { get; set; } = JobStatus.Waiting;
    public string? Error { get; set; }
    public double Progress { get; set; }
    public UpscaleResult? Result { get; set; }
    public string StatusText => Status switch
    {
        JobStatus.Processing => T($"처리 중  {Progress:P0}", $"Processing  {Progress:P0}"),
        JobStatus.Done => T("완료", "Done"),
        JobStatus.Failed => T("실패", "Failed"),
        JobStatus.Cancelled => T("취소", "Cancelled"),
        _ => T("대기", "Waiting")
    };
    public void Dispose() => Thumbnail.Dispose();
}

public enum JobStatus { Waiting, Processing, Done, Failed, Cancelled }

public sealed record HitTarget(string Id, SKRect Bounds, Action Action, bool Enabled = true);
