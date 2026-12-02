using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using ImageMagick;

namespace EsmAnalyzer.Commands.Dmp;

/// <summary>Retains decoded marker art for all frames from the same source directory and game.</summary>
internal sealed class DmpMapMarkerArt
{
    private readonly Dictionary<int, byte[]> images = new();
    internal BethesdaGame Game { get; }

    internal DmpMapMarkerArt(BethesdaGame game, string path, string[] assetDirectories)
    {
        Game = game;
        var paths = MapMarkerArchiveAssetCatalog.For(game) is { } plan
            ? assetDirectories.Select(directory => Path.Combine(directory, plan.ArchiveFileName)).Prepend(path)
            : Enumerable.Repeat(path, 1);
        using var provider = new ArchiveFirstMapMarkerIconProvider(game, paths);
        foreach (var entry in MapMarkerCatalog.For(game))
            if (provider.Resolve(entry, Decode) is { } bytes)
                images.Add(entry.RawValue, bytes);
    }

    internal byte[]? Get(int rawValue) => images.GetValueOrDefault(rawValue);

    private byte[]? Decode(MapMarkerIconPayload payload)
    {
        if (payload.Format == MapMarkerIconPayloadFormat.Png) return payload.Bytes;
        try
        {
            if (NifTextureLoader.DecodeTextureData(payload.Bytes) is not { } texture) return null;
            var (pixels, width, height) = Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas
                ? MapMarkerIconPixels.CropToOpaqueBounds(texture.Pixels, texture.Width, texture.Height)
                : (texture.Pixels, texture.Width, texture.Height);
            using var image = new MagickImage();
            image.ReadPixels(pixels, new PixelReadSettings((uint)width, (uint)height, StorageType.Char, PixelMapping.RGBA));
            return image.ToByteArray(MagickFormat.Png32);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or
            OverflowException or NotSupportedException or MagickException)
        {
            return null;
        }
    }
}
