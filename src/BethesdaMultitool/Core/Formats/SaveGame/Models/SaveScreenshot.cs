namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>The picture a save carries, top row first, three bytes (red, green, blue) for each pixel.</summary>
public sealed record SaveScreenshot(int Width, int Height, byte[] Rgb)
{
    /// <summary>How many rows from the top are the saved picture; in a damaged save the rows after them are black.</summary>
    public int IntactRows { get; init; } = Height;

    /// <summary>Copies the picture the header points at, or gives null when there is no whole RGB picture.</summary>
    internal static SaveScreenshot? Read(ReadOnlySpan<byte> payload, SaveFileHeader header, SaveDamage? damage = null)
    {
        var size = (long)header.ScreenshotWidth * header.ScreenshotHeight * 3;
        if (size == 0 || size != header.ScreenshotDataSize || header.ScreenshotDataOffset + size > payload.Length)
        {
            return null;
        }

        var (start, stride) = (header.ScreenshotDataOffset, (int)header.ScreenshotWidth * 3);
        var whole = damage == null ? size : Math.Min(size, damage.IntactEnd(start) - start);
        var rows = (int)(whole / stride);
        if (rows == 0)
        {
            return null;
        }

        var rgb = new byte[size];
        payload.Slice(start, rows * stride).CopyTo(rgb);
        return new SaveScreenshot((int)header.ScreenshotWidth, (int)header.ScreenshotHeight, rgb) { IntactRows = rows };
    }
}
