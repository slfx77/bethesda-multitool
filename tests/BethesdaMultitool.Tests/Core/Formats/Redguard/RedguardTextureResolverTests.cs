using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>Redguard's valid texture sets must not inherit Daggerfall's filename exclusions.</summary>
public sealed class RedguardTextureResolverTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-redguard-textures-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Both native pixels and legacy export resolve the game-specific sets, while malformed data still fails.</summary>
    /// <param name="archive">A set number excluded only by Daggerfall's retail files.</param>
    [Theory]
    [InlineData(215)]
    [InlineData(217)]
    [InlineData(436)]
    public void RedguardSetsResolveWhileDaggerfallRetainsItsExclusions(int archive)
    {
        var name = $"TEXTURE.{archive}";
        var (bytes, _) = XnGineTestTextureBuilder.TextureFile("Redguard actor",
            new XnGineTestTextureBuilder.TextureRecord(2, 1, [[1, 2]]));
        Assert.Throws<NotSupportedException>(() => DaggerfallTextureFile.Parse(bytes, name));
        Assert.Throws<NotSupportedException>(() => DaggerfallTextureFile.Parse(bytes, name, BethesdaGame.Daggerfall));
        var decoded = DaggerfallTextureFile.Parse(bytes, name, BethesdaGame.Redguard);
        Assert.Equal(new byte[] { 1, 2 }, Assert.Single(Assert.Single(decoded.Records).Frames).Indices);

        var palette = Palette.FromRgb8(XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, 0, 0)));
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        var resolver = new RedguardTextureResolver(_root, palette);
        var pixels = Assert.IsType<BethesdaMultitool.Core.Formats.Dds.DecodedTexture>(resolver.ResolveDecoded(archive, 0));
        Assert.Equal((2, 1), (pixels.Width, pixels.Height));
        Assert.Equal(new byte[] { 1, 0, 0, 255, 2, 0, 0, 255 }, pixels.Pixels);
        Assert.Same(pixels, resolver.ResolveDecoded(archive, 0));
        Assert.NotNull(resolver.Resolve(archive, 0));
        Assert.Null(resolver.ResolveDecoded(archive, 1));

        File.WriteAllBytes(path, [0]);
        Assert.Throws<InvalidDataException>(() => DaggerfallTextureFile.Parse(new byte[] { 0 }, name, BethesdaGame.Redguard));
        Assert.Null(new RedguardTextureResolver(_root, palette).ResolveDecoded(archive, 0));
    }
}
