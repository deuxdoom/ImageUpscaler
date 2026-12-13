global using static ImageUpscaler.Core.Localization;
using System.Globalization;

namespace ImageUpscaler.Core;

// Korean Windows display languages get Korean text; every other language gets English.
// IMAGEUPSCALER_LANG=ko|en pins the language for testing or personal preference.
public static class Localization
{
    public static bool Korean { get; private set; } = Detect();

    public static string T(string korean, string english) => Korean ? korean : english;

    internal static void Use(bool korean) => Korean = korean;

    private static bool Detect() => Environment.GetEnvironmentVariable("IMAGEUPSCALER_LANG")?.Trim().ToLowerInvariant() switch
    {
        "ko" => true,
        "en" => false,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko"
    };
}
