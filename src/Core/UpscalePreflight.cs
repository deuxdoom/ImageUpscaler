using ImageUpscaler.Imaging;

namespace ImageUpscaler.Core;

// Shared by the queue and the engine so displayed limits match actual processing limits.
internal static class UpscalePreflight
{
    public static bool ExceedsWebPSize(uint width, uint height, UpscaleSettings settings) =>
        settings.Format == ExportFormat.WebP && (ulong)Math.Max(width, height) * (uint)settings.Scale > 16383;

    public static bool ExceedsWorkingSize(uint width, uint height, UpscaleSettings settings)
    {
        var factor = settings.Scale == 8 ? 8U : settings.UsesAi ? 4U : (uint)settings.Scale;
        // Check sides first, avoiding overflow even for malformed uint dimensions.
        return width == 0 || height == 0 || (ulong)width * factor > 32768 ||
            (ulong)height * factor > 32768 || (ulong)width * height * factor * factor > ImageCodec.MaximumOutputPixels;
    }

    public static string? Issue(ImageInfo info, UpscaleSettings settings)
    {
        if (info.HasAlpha && settings.Format == ExportFormat.Jpg)
            return T("투명 이미지는 PNG·WebP·AVIF로 저장하세요.", "Transparency requires PNG, WebP or AVIF.");
        return SizeIssue(info.Width, info.Height, settings);
    }

    public static string? SizeIssue(uint width, uint height, UpscaleSettings settings)
    {
        if (!ExceedsWorkingSize(width, height, settings))
            return ExceedsWebPSize(width, height, settings)
                ? T("WebP는 한 변 최대 16,383px입니다. PNG로 바꾸거나 배율을 줄여 주세요.", "WebP allows 16,383 px per side. Choose PNG or reduce the scale.")
                : null;
        return settings.UsesAi && settings.Scale <= 4
            ? T("AI 내부 4× 한도 초과 · 원본 보존 또는 작은 원본을 선택하세요.", "AI internal 4× limit: choose Faithful or a smaller source.")
            : T("처리 크기 한도 초과 · 배율이나 원본 크기를 줄여 주세요.", "Processing limit: reduce the scale or source size.");
    }
}
