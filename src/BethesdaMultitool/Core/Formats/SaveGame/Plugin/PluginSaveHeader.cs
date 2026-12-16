using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>What a Skyrim or Fallout 4 save says about itself before its picture.</summary>
/// <param name="FileTime">A FILETIME in UTC.</param>
/// <param name="Compression">The stored compression type; null in the versions without one.</param>
internal sealed record PluginSaveHeader(
    uint Version,
    uint SaveNumber,
    string PlayerName,
    uint Level,
    string Location,
    string PlayedTime,
    string Race,
    ushort Sex,
    float Experience,
    float NextLevelExperience,
    long FileTime,
    uint ScreenshotWidth,
    uint ScreenshotHeight,
    int? Compression)
{
    /// <summary>Reads the header behind the magic; its declared size must be what its fields take.</summary>
    internal static PluginSaveHeader Read(PluginSaveReader reader, bool isSkyrim, string path)
    {
        var size = reader.UInt32();
        var start = reader.Position;
        var version = reader.UInt32();
        var header = new PluginSaveHeader(version, reader.UInt32(), reader.Text(), reader.UInt32(), reader.Text(),
            reader.Text(), reader.Text(), reader.UInt16(), reader.Single(), reader.Single(), reader.Int64(),
            reader.UInt32(), reader.UInt32(), isSkyrim && version >= 12 ? reader.UInt16() : null);
        return reader.Position == start + size
            ? header
            : throw new InvalidDataException(
                $"Save header of '{path}' declares {size} bytes, but its fields take {reader.Position - start}.");
    }

    /// <summary>Copies the picture behind the header without its fourth channel.</summary>
    internal SaveScreenshot? ReadScreenshot(ReadOnlySpan<byte> pixels, int channels)
    {
        var count = (long)ScreenshotWidth * ScreenshotHeight;
        if (count == 0 || count * channels != pixels.Length)
        {
            return null;
        }

        var rgb = new byte[count * 3];
        if (channels == 3)
        {
            pixels.CopyTo(rgb);
        }
        else
        {
            for (var pixel = 0; pixel < count; pixel++)
            {
                pixels.Slice(pixel * channels, 3).CopyTo(rgb.AsSpan(pixel * 3));
            }
        }

        return new SaveScreenshot((int)ScreenshotWidth, (int)ScreenshotHeight, rgb);
    }
}
