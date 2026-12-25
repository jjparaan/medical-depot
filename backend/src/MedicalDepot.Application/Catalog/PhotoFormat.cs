using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Catalog;

public static class PhotoFormat
{
    public const int MaxBytes = 1_048_576;

    /// <summary>The 400 a body over <see cref="MaxBytes"/> gets, whether or not it was read.</summary>
    public static ValidationErrors TooLarge() => new ValidationErrors().Add("photo", "The photo must be 1 MB or smaller.");

    /// <summary>The content type the first bytes say, or null for anything else.</summary>
    public static string? Detect(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png"
        : bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8) ? "image/webp"
        : null;
}
