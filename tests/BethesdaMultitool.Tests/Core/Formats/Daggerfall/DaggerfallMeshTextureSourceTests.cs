using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Pins the decoded route of <see cref="DaggerfallMeshTextureSource" />, which the GUI level pane textures
///     Daggerfall blocks through: record r of <c>TEXTURE.nnn</c>, first frame, through <c>ART_PAL.COL</c>, as RGBA
///     registered under a <c>daggerfall/texture/NNN/r</c> path. The PNG route <c>classic block export</c> takes goes
///     through the same decode and must keep describing the same image.
/// </summary>
/// <remarks>
///     The companions are written by <see cref="XnGineTestTextureBuilder" />, which shares no code with the readers.
///     The expected colours are worked by hand from its palette, entry i = (i, 255 - i, 7i mod 256), full-range
///     8-bit and opaque.
/// </remarks>
public sealed class DaggerfallMeshTextureSourceTests : IDisposable
{
    private static readonly byte[] ArtPalette =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), (byte)(i * 7)));

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-dftex-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>TEXTURE.112: record 0 is 2x2 (indices 9, 8, 7, 6), record 1 is 1x1 (index 5); ART_PAL.COL beside it.</summary>
    private void WriteCompanions()
    {
        var (texture, _) = XnGineTestTextureBuilder.TextureFile("test set",
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[9, 8, 7, 6]]),
            new XnGineTestTextureBuilder.TextureRecord(1, 1, [[5]]));
        File.WriteAllBytes(Path.Combine(_root, "TEXTURE.112"), texture);
        File.WriteAllBytes(Path.Combine(_root, "ART_PAL.COL"), XnGineTestTextureBuilder.ColFile(ArtPalette));
    }

    [Fact]
    public void ResolveDecoded_IsTheRecordsFirstFrameThroughArtPal()
    {
        WriteCompanions();
        var source = new DaggerfallMeshTextureSource(_root);

        var wall = source.ResolveDecoded(112, 0);
        Assert.NotNull(wall);
        Assert.Equal((2, 2), (wall.Width, wall.Height));
        Assert.Equal(
            new byte[] { 9, 246, 63, 255, 8, 247, 56, 255, 7, 248, 49, 255, 6, 249, 42, 255 },
            wall.Pixels);

        var dot = source.ResolveDecoded(112, 1);
        Assert.NotNull(dot);
        Assert.Equal(new byte[] { 5, 250, 35, 255 }, dot.Pixels);
    }

    [Fact]
    public void Resolve_EncodesTheSameImageForTheGlb()
    {
        WriteCompanions();
        var source = new DaggerfallMeshTextureSource(_root);

        var png = source.Resolve(112, 0);

        Assert.NotNull(png);
        Assert.Equal((2, 2), (png.Width, png.Height));
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png.Png[..4]);
    }

    [Fact]
    public void AnUnresolvableMaterialIsNull()
    {
        WriteCompanions();
        var source = new DaggerfallMeshTextureSource(_root);

        Assert.Null(source.ResolveDecoded(112, 5)); // no such record
        Assert.Null(source.ResolveDecoded(113, 0)); // no such archive

        // Control: without ART_PAL.COL nothing resolves, not even a record that exists.
        var bare = Directory.CreateDirectory(Path.Combine(_root, "bare")).FullName;
        File.Copy(Path.Combine(_root, "TEXTURE.112"), Path.Combine(bare, "TEXTURE.112"));
        Assert.Null(new DaggerfallMeshTextureSource(bare).ResolveDecoded(112, 0));
    }

    [Theory]
    [InlineData(112, 3, "daggerfall/texture/112/3")]
    [InlineData(7, 0, "daggerfall/texture/007/0")]
    public void TexturePathFor_NamesTheArchiveAndRecord(int archive, int record, string expected)
    {
        Assert.Equal(expected, DaggerfallMeshTextureSource.TexturePathFor(archive, record));
    }
}
