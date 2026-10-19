using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The legacy flat path (<c>classic level export</c>, the GUI level pane) over a synthetic <c>BSI.BSA</c>, written by
///     the test helpers rather than BMT's readers: the billboard takes the bound image's BHDR +22 as its draw scale (one
///     texel is <c>value / 256</c> world units) and the bound image is the entry's LAST, as GAME.EXE binds it (traced and
///     verified 2026-10-07).
/// </summary>
public sealed class BattlespireFlatSpriteSourceTests : IDisposable
{
    private readonly ClassicContainerFixture _fixture = new();
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-bs6-flat-sprites-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_directory, true);
    }

    /// <summary>
    ///     A 4 x 2 sprite at BHDR +22 = 128 is 2 x 1 world units through the real source and assembler; the former rule,
    ///     one unit per texel, made it 4 x 2. A sprite at 0 is not drawable (GAME.EXE would draw it zero-sized) and is
    ///     reported, not billboarded.
    /// </summary>
    [Fact]
    public void ABillboardTakesItsSizeFromTheBhdrDrawScale()
    {
        WriteArchive(("JACIEL.BSI", Sprite(4, 2, 128)), ("FLAT0.BSI", Sprite(2, 2, 0)));
        using var sprites = BattlespireFlatSpriteSource.Open(ArchiveReader.Opener, _directory);

        Assert.Equal(new Bs6FlatSpriteSize(4, 2, 128), sprites.SizeOf("jaciel"));
        Assert.Null(sprites.SizeOf("flat0"));
        var result = Bs6SceneAssembler.AssembleFlats(
            [new Bs6Flat(1, "jaciel", new Bs6Vector(0, 0, 0), 0), new Bs6Flat(2, "flat0", new Bs6Vector(0, 0, 0), 0)],
            sprites.SizeOf, sprites.Register);

        var instance = Assert.Single(result.Instances);
        Assert.Equal(new Vector3(2, 1, 0), instance.Mesh.Size);
        Assert.Equal<string[]>(["flat0"], [.. result.MissingSprites]);
    }

    /// <summary>
    ///     An entry of two images binds the LAST: its 6 x 2 at 64 (1.5 x 0.5 units), never the first image's 2 x 2 at 256.
    ///     Retail flat sprites hold one image each, so only a synthetic entry can tell the two apart.
    /// </summary>
    [Fact]
    public void TheLastImageOfAnEntryIsTheOneBound()
    {
        var both = XnGineTestTextureBuilder.Bsi(true, Image(2, 2, 256), Image(6, 2, 64));
        WriteArchive(("FAYDRA.BSI", both));
        using var sprites = BattlespireFlatSpriteSource.Open(ArchiveReader.Opener, _directory);

        Assert.Equal(new Bs6FlatSpriteSize(6, 2, 64), sprites.SizeOf("faydra"));
        var record = sprites.Register("faydra");
        var texture = sprites.ResolveDecoded(Bs6FlatBillboard.FlatTextureArchive, record);
        Assert.NotNull(texture);
        Assert.Equal((6, 2), (texture.Width, texture.Height));
    }

    private void WriteArchive(params (string Name, byte[] Payload)[] entries)
    {
        var archive = _fixture.WriteNamedBsa(entries.Select(static entry => (entry.Name, entry.Payload, false)).ToArray());
        File.Copy(archive, Path.Combine(_directory, "BSI.BSA"), true);
    }

    private static byte[] Sprite(int width, int height, short drawScale)
    {
        return XnGineTestTextureBuilder.Bsi(false, Image(width, height, drawScale));
    }

    private static XnGineTestTextureBuilder.BsiImage Image(int width, int height, short drawScale)
    {
        var pixels = Enumerable.Range(1, width * height).Select(static n => (byte)n).ToArray();
        var colorMap = Enumerable.Range(0, 768).Select(static n => (byte)(n % 64)).ToArray();
        return new XnGineTestTextureBuilder.BsiImage(width, height, [pixels], colorMap, new byte[256], null, drawScale);
    }
}
