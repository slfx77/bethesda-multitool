using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     Index 0 of a Daggerfall TEXTURE frame through the one decode the preview, the tile, playback and `sprite
///     render` share (<see cref="SpriteRenderPipeline" />): alpha 0 with its palette entry's RGB kept where FALL.EXE
///     draws the record as a flat or a 2D picture, opaque on a model face and where no draw was read, decided per
///     record. Expected pixels are arithmetic on <see cref="SpriteIndexZeroFixtures" />'s palette (ART_PAL.COL is
///     full-range 8-bit).
/// </summary>
public sealed class SpriteIndexZeroTests
{
    /// <summary>TEXTURE.176's four texels 0, 1, 2, 0 as a flat: index 0 alpha 0 with RGB (7, 8, 9) kept.</summary>
    private static readonly byte[] FlatPixels = [7, 8, 9, 0, 1, 1, 1, 255, 2, 10, 10, 255, 7, 8, 9, 0];

    /// <summary>The same texels on a face, or with no draw read: every texel opaque.</summary>
    private static readonly byte[] OpaquePixels = [7, 8, 9, 255, 1, 1, 1, 255, 2, 10, 10, 255, 7, 8, 9, 255];

    private static readonly DaggerfallTextureDraw[] OneFlat = [DaggerfallTextureDraw.Flat];

    private static readonly DaggerfallTextureDraw[] OneFace = [DaggerfallTextureDraw.Face];

    private static readonly DaggerfallTextureDraw[] TwoFlats = [DaggerfallTextureDraw.Flat, DaggerfallTextureDraw.Flat];

    /// <summary>
    ///     A flat set (176): index 0 alpha 0 with its RGB kept, the near-black index 1 and index 2 opaque, and the
    ///     frame's draw reported. Near misses: a key on dark colors (index 1 would go too); a see-through texel with
    ///     its RGB zeroed; every texel left opaque, as before.
    /// </summary>
    [Fact]
    public void AFlatSetShowsIndexZeroSeeThroughAndKeepsItsColor()
    {
        var decoded = SpriteIndexZeroFixtures.Decode(SpriteIndexZeroFixtures.FourTexelSet(), "TEXTURE.176");

        Assert.Equal(FlatPixels, Assert.Single(decoded.Frames).Texture.Pixels);
        Assert.Equal(OneFlat, decoded.TextureDraws);
    }

    /// <summary>
    ///     A face set (150) keeps index 0 opaque, as the game draws it on a model. Near miss: index 0 see-through on
    ///     every TEXTURE set.
    /// </summary>
    [Fact]
    public void AFaceSetKeepsIndexZeroOpaque()
    {
        var decoded = SpriteIndexZeroFixtures.Decode(SpriteIndexZeroFixtures.FourTexelSet(), "TEXTURE.150");

        Assert.Equal(OpaquePixels, Assert.Single(decoded.Frames).Texture.Pixels);
        Assert.Equal(OneFace, decoded.TextureDraws);
    }

    /// <summary>
    ///     The two picture sets (432, clothing; 241, a race variant of the men's clothing) show index 0 see-through,
    ///     and a set no read reaches (506) keeps it opaque. Near misses: pictures left opaque; 506 taken for a nature
    ///     set by its shape.
    /// </summary>
    /// <param name="name">The set's file name.</param>
    /// <param name="alpha">The expected alpha of index 0.</param>
    [Theory]
    [InlineData("TEXTURE.432", 0)]
    [InlineData("TEXTURE.241", 0)]
    [InlineData("TEXTURE.506", 255)]
    public void PicturesAreSeeThroughAndAnUnreadSetIsNot(string name, int alpha)
    {
        var pixels = Assert.Single(SpriteIndexZeroFixtures.Decode(SpriteIndexZeroFixtures.FourTexelSet(), name)
            .Frames).Texture.Pixels;

        Assert.Equal(alpha, pixels[3]);
        Assert.Equal(255, pixels[7]);
    }

    /// <summary>
    ///     The sign set (53) decides per record: records 21 and 24 (flats too) have alpha 0, records 0 and 22 (faces
    ///     only) alpha 255. Near miss: one rule for the whole set, which is wrong for 2 or for 23 of its records here.
    /// </summary>
    [Fact]
    public void TheSignSetDecidesPerRecord()
    {
        var decoded = SpriteIndexZeroFixtures.Decode(SpriteIndexZeroFixtures.SignSet(), "TEXTURE.053");

        Assert.Equal(25, decoded.Frames.Count);
        Assert.Equal(0, decoded.Frames[21].Texture.Pixels[3]);
        Assert.Equal(0, decoded.Frames[24].Texture.Pixels[3]);
        Assert.Equal(255, decoded.Frames[0].Texture.Pixels[3]);
        Assert.Equal(255, decoded.Frames[22].Texture.Pixels[3]);
        Assert.NotNull(decoded.TextureDraws);
        Assert.Equal(DaggerfallTextureDraw.FlatAndFace, decoded.TextureDraws[21]);
        Assert.Equal(DaggerfallTextureDraw.Face, decoded.TextureDraws[22]);
    }

    /// <summary>
    ///     A frame index is not a record index: with record 0 holding two frames, frame 22 is record 21 (both ways:
    ///     alpha 0) and frame 21 is record 20 (a face: alpha 255); frame 25 is record 24 (alpha 0). Near miss: a draws
    ///     array built per record and indexed by frame, which would make frame 21 see-through and frame 22 opaque.
    /// </summary>
    [Fact]
    public void AFrameTakesItsRecordsDrawNotItsIndex()
    {
        var decoded = SpriteIndexZeroFixtures.Decode(SpriteIndexZeroFixtures.SignSetWithTwoFrameRecord(),
            "TEXTURE.053");

        Assert.Equal(26, decoded.Frames.Count);
        Assert.Equal(255, decoded.Frames[21].Texture.Pixels[3]);
        Assert.Equal(0, decoded.Frames[22].Texture.Pixels[3]);
        Assert.Equal(0, decoded.Frames[25].Texture.Pixels[3]);
        Assert.Equal(255, decoded.Frames[1].Texture.Pixels[3]);
    }

    /// <summary>
    ///     Every frame of a multi-frame flat record follows its record: frame 0's index 0 at x 0 and frame 1's at x 1
    ///     have alpha 0, the index 3 beside each stays opaque. Near miss: the rule applied to the first frame only.
    /// </summary>
    [Fact]
    public void EveryFrameOfARecordFollowsItsRecord()
    {
        var decoded = SpriteIndexZeroFixtures.Decode(SpriteIndexZeroFixtures.TwoFrameSet(), "TEXTURE.176");

        Assert.Equal(2, decoded.Frames.Count);
        Assert.Equal(TwoFlats, decoded.TextureDraws);
        Assert.Equal(0, decoded.Frames[0].Texture.Pixels[3]);
        Assert.Equal(255, decoded.Frames[0].Texture.Pixels[7]);
        Assert.Equal(255, decoded.Frames[1].Texture.Pixels[3]);
        Assert.Equal(0, decoded.Frames[1].Texture.Pixels[7]);
    }

    /// <summary>
    ///     A TEXTURE name with no three-digit set number, and a TEXTURE.nnn of a source not recognised as Daggerfall
    ///     (Redguard's 3dart sets share the name; the table is FALL.EXE's), have no draws and stay opaque. Near
    ///     misses: Daggerfall's table applied to another game's set; a name parsed loosely.
    /// </summary>
    /// <param name="name">The set's file name.</param>
    /// <param name="daggerfall">Whether the source is recognised as Daggerfall.</param>
    [Theory]
    [InlineData("TEXTURE.ABC", true)]
    [InlineData("TEXTURE.176", false)]
    public void ASetWithoutADaggerfallNumberHasNoDraws(string name, bool daggerfall)
    {
        var game = daggerfall ? ClassicSpriteGame.Daggerfall : ClassicSpriteGame.Auto;
        var decoded = SpriteIndexZeroFixtures.Decode(SpriteIndexZeroFixtures.FourTexelSet(), name, game);

        Assert.Null(decoded.TextureDraws);
        Assert.Equal(OpaquePixels, Assert.Single(decoded.Frames).Texture.Pixels);
    }
}
