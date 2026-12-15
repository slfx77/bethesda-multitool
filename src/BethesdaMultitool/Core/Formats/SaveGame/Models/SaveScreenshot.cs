namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>The picture a save carries, top row first, three bytes (red, green, blue) for each pixel.</summary>
public sealed record SaveScreenshot(int Width, int Height, byte[] Rgb)
{
    /// <summary>Copies the picture the header points at, or gives null when there is no whole RGB picture.</summary>
    internal static SaveScreenshot? Read(ReadOnlySpan<byte> payload, SaveFileHeader header)
    {
        var size = (long)header.ScreenshotWidth * header.ScreenshotHeight * 3;
        return size == 0 || size != header.ScreenshotDataSize || header.ScreenshotDataOffset + size > payload.Length
            ? null
            : new SaveScreenshot((int)header.ScreenshotWidth, (int)header.ScreenshotHeight,
                payload.Slice(header.ScreenshotDataOffset, (int)size).ToArray());
    }
}
