using System.Buffers.Binary;

namespace ImageUpscaler.Imaging;

// Check the container before probing. Some decoders return only the default still image.
internal static class ImageContainer
{
    internal static IOException Unsupported() => new(T(
        "파일 내용이 지원하는 이미지 형식이 아닙니다.", "The file contents are not a supported image format."));

    private static IOException Animated() => new(T(
        "움직이는 이미지는 지원하지 않습니다. 정지 이미지로 저장한 뒤 추가해 주세요.",
        "Animated images are not supported. Save a still image first."));

    public static void Validate(FileStream input)
    {
        Span<byte> start = stackalloc byte[12];
        if (input.Length < start.Length) throw Unsupported();
        input.ReadExactly(start);
        if (start[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            input.Position = 8;
            CheckPng(input);
        }
        else if (start[..4].SequenceEqual("RIFF"u8) && start[8..].SequenceEqual("WEBP"u8))
        {
            Span<byte> chunk = stackalloc byte[9];
            input.ReadExactly(chunk);
            if (chunk[..4].SequenceEqual("VP8X"u8) && (chunk[8] & 2) != 0) throw Animated();
        }
        else if (start[4..8].SequenceEqual("ftyp"u8))
        {
            if (start[8..].SequenceEqual("avis"u8)) throw Animated();
            // Generic HEIF brands are checked against the detected codec after probing.
        }
        else if (!(start[0] == 0xff && start[1] == 0xd8 && start[2] == 0xff)
            && !start.StartsWith("BM"u8) && !start.StartsWith("II"u8) && !start.StartsWith("MM"u8))
            throw Unsupported();
        input.Position = 0;
    }

    private static void CheckPng(Stream input)
    {
        Span<byte> chunk = stackalloc byte[8];
        while (input.Length - input.Position >= 12)
        {
            input.ReadExactly(chunk);
            var length = BinaryPrimitives.ReadUInt32BigEndian(chunk);
            if (length > input.Length - input.Position - 4) throw Unsupported();
            if (chunk[4..].SequenceEqual("acTL"u8)) throw Animated();
            if (chunk[4..].SequenceEqual("IDAT"u8)) return;
            input.Position += length + 4L; // data and CRC
        }
        throw Unsupported();
    }
}
