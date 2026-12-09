using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Worlds.OblivionPsp;

namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>One PNG per PSP texture dictionary raster, in its original order.</summary>
internal static class OblivionPspDictionarySprites
{
    /// <summary>Tests the selected file or archive member name. The dictionary reader validates the format.</summary>
    internal static bool IsDictionary(string input, string? entry) =>
        string.Equals(Path.GetExtension(entry ?? input), ".txd", StringComparison.OrdinalIgnoreCase);

    /// <summary>Decodes every admitted raster before the first PNG is published.</summary>
    internal static SpriteRenderPipeline.DecodedFrames Decode(string input, string? entry)
    {
        var frames = new List<SpriteRenderPipeline.DecodedFrame>();
        foreach (var (raster, texture) in ReadRasters(input, entry))
        {
            // The ordinal keeps duplicate names separate and never treats a name from the dictionary as a path.
            frames.Add(new SpriteRenderPipeline.DecodedFrame(Label(raster.Ordinal),
                new DecodedTexture { MipLevels = texture.MipLevels }, 0, 0));
        }

        var stem = Path.GetFileNameWithoutExtension(entry?.Replace('\\', '/') ?? input);
        return new SpriteRenderPipeline.DecodedFrames(frames, "embedded PSP rasters", ClassicSpriteGame.OblivionPsp, stem);
    }

    /// <summary>Lists the name in the original raster alongside the ordinal used for its PNG.</summary>
    internal static IReadOnlyList<SpriteRenderPipeline.FrameInfo> Describe(string input, string? entry) =>
        ReadRasters(input, entry).Select(item => new SpriteRenderPipeline.FrameInfo(Label(item.Raster.Ordinal),
            item.Texture.Width, item.Texture.Height, 0, 0, item.Raster.ExactName ?? string.Empty)).ToList();

    private static string Label(int ordinal) => "f" + ordinal.ToString("D2", CultureInfo.InvariantCulture);

    private static IEnumerable<(RwPspTextureDictionaryRaster Raster, RwPspTexture Texture)> ReadRasters(
        string input, string? entry)
    {
        var data = ReadSource(input, entry);
        var name = entry ?? Path.GetFileName(input);
        var origin = new RwPspTextureDictionaryOrigin(input, 0, name, 0, data.Length, 0, 0, name);
        var dictionary = RwPspTextureDictionaryReader.TryRead(data, origin, OblivionPspWorldZone.MaximumDictionaryBytes,
            out var error) ?? throw new InvalidDataException(error);
        if (dictionary.Rasters.Count == 0)
            throw new InvalidDataException("The PSP texture dictionary contains no rasters.");

        var remaining = OblivionPspDictionaryImages.MaximumDecodedBytes;
        foreach (var raster in dictionary.Rasters)
        {
            var texture = raster.TryDecode(Math.Min(remaining, OblivionPspWorldTextures.MaximumDecodedBytes),
                out var reason) ?? throw new InvalidDataException($"Raster {raster.Ordinal} '{raster.ExactName}': {reason}");
            remaining -= texture.MipLevels.Sum(level => (long)level.Pixels.Length);
            yield return (raster, texture);
        }
    }

    private static byte[] ReadSource(string input, string? entry)
    {
        if (entry is not null)
        {
            using var archive = ArchiveReader.Open(input);
            var member = archive.FindEntry(entry) ?? throw new FileNotFoundException($"Archive entry '{entry}' is missing.", entry);
            return archive.ExtractBounded(member, OblivionPspWorldZone.MaximumDictionaryBytes);
        }

        using var stream = File.OpenRead(input);
        if (stream.Length > OblivionPspWorldZone.MaximumDictionaryBytes)
            throw new InvalidDataException($"The texture dictionary exceeds {OblivionPspWorldZone.MaximumDictionaryBytes} bytes.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
