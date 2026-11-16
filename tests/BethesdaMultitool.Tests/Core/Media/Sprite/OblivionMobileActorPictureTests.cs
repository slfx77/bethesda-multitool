using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     The standing facings of an Oblivion mobile actor (<see cref="OblivionMobileActorPicture" />) and the first-frame
///     cut they are drawn from (<see cref="OblivionMobileAtlasSprites.FindSprite" />,
///     <see cref="OblivionMobileAtlasSprites.CutFirstFrames" />), on synthetic atlases built with
///     <see cref="OblivionMobileAtlasFixture" />.
///     <para>
///         The sheet <c>/s.png</c> is 8 x 4, indexed: pixel (x, y) has palette index 8y + x and the color
///         (8y + x, 100, 200), so a picture pixel's red channel names its source pixel. Every expected value is derived by
///         hand from the bytes and the rule of TestOutput/mobile-20261111/OBL-ACTORS/spec/ANSWERS.md Q3 (the shadow's x is
///         the actor's x plus half the body's first-frame width less half the shadow's, each halved by itself, plus the
///         shadow's dx; its y the actor's y less the shadow's height plus 3 plus its dy; the body's box at (dx, dy less its
///         first frame's height)); the derivations are in that package's PACKAGE.md section 4.
///     </para>
/// </summary>
public sealed class OblivionMobileActorPictureTests : IDisposable
{
    /// <summary>The ids of a body and a shadow.</summary>
    private static readonly byte[] BodyAndShadow = [1, 200];

    /// <summary>Sprite id 1 alone.</summary>
    private static readonly byte[] SpriteOne = [1];

    /// <summary>The shadow's id alone.</summary>
    private static readonly byte[] ShadowOnly = [200];

    /// <summary>An id the composed atlas does not define.</summary>
    private static readonly byte[] MissingId = [4];

    /// <summary>The ids the composed atlas defines.</summary>
    private static readonly byte[] ComposedIds = [1, 2, 3, 200];

    /// <summary>The top offsets of the composed atlas: points at y 2, 4, 1, facing 4 missing.</summary>
    private static readonly int[] ComposedTopOffsets = [2, 0, 3, 0];

    /// <summary>The red channels of the shadow frame (4, 3, 4, 1): source pixels 28 to 31.</summary>
    private static readonly int[] ShadowRow = [28, 29, 30, 31];

    private readonly List<string> _roots = [];

    public void Dispose()
    {
        foreach (var root in _roots)
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch (IOException)
            {
                // A leftover temp folder is not worth failing a test over.
            }
        }
    }

    /// <summary>
    ///     P1: entries in file order, the first sprite of id 1 wins: entry 1's (source pixel (1, 0), red 1), label
    ///     <c>e01_s000_id001_f00</c>. Near misses: the last definition (red 2, <c>e02_...</c>); another id's frame (red 0).
    /// </summary>
    [Fact]
    public void FindSprite_TakesTheFirstDefinition()
    {
        var atlas = Parse(OblivionMobileAtlasFixture.Cml(
            OblivionMobileAtlasFixture.PlainEntry("/s.png", OblivionMobileAtlasFixture.SpriteBlock(2, 0, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1))),
            OblivionMobileAtlasFixture.PlainEntry("/s.png", OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(1, 0, 1, 1))),
            OblivionMobileAtlasFixture.PlainEntry("/s.png", OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(2, 0, 1, 1)))));

        var location = OblivionMobileAtlasSprites.FindSprite(atlas, 1);
        Assert.NotNull(location);
        Assert.Equal(1, location.EntryIndex);
        Assert.Equal(0, location.Ordinal);
        Assert.Equal("e01_s000_id001_f00", location.FirstFrameLabel);

        var frame = Assert.Single(OblivionMobileAtlasSprites.CutFirstFrames(atlas, SpriteOne, Reader()));
        Assert.NotNull(frame);
        Assert.Equal(1, frame.Texture.Pixels[0]);
    }

    /// <summary>
    ///     P1b: an entry named <c>/4.png</c> is skipped as the cut skips it, and a whole-image entry that takes the id
    ///     first ends the lookup with nothing. Near misses: the <c>/4.png</c> entry's sprite (entry 0); the later
    ///     sprite behind the whole image.
    /// </summary>
    [Fact]
    public void FindSprite_SkipsTheSkippedImageAndStopsAtAWholeImage()
    {
        var skipped = Parse(OblivionMobileAtlasFixture.Cml(
            OblivionMobileAtlasFixture.PlainEntry("/4.png", OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1))),
            OblivionMobileAtlasFixture.PlainEntry("/s.png", OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(1, 0, 1, 1)))));
        Assert.Equal(1, OblivionMobileAtlasSprites.FindSprite(skipped, 1)?.EntryIndex);

        var whole = Parse(OblivionMobileAtlasFixture.Cml(
            OblivionMobileAtlasFixture.WholeEntry("/s.png", 1, 0, 0),
            OblivionMobileAtlasFixture.PlainEntry("/s.png", OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(1, 0, 1, 1)))));
        Assert.Null(OblivionMobileAtlasSprites.FindSprite(whole, 1));
    }

    /// <summary>
    ///     P2: sprite 1 has frames (0, 0) and (0, 1); the first is cut: red 0, label <c>..._f00</c>. Near miss: the second
    ///     frame (red 8).
    /// </summary>
    [Fact]
    public void CutFirstFrames_TakesTheFirstFrame()
    {
        var atlas = Parse(OblivionMobileAtlasFixture.Cml(OblivionMobileAtlasFixture.PlainEntry("/s.png",
            OblivionMobileAtlasFixture.SpriteBlock(1, 1, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1), OblivionMobileAtlasFixture.Frame(0, 1, 1, 1)))));

        var frame = Assert.Single(OblivionMobileAtlasSprites.CutFirstFrames(atlas, SpriteOne, Reader()));

        Assert.NotNull(frame);
        Assert.Equal(0, frame.Texture.Pixels[0]);
        Assert.Equal("e00_s000_id001_f00", frame.Location.FirstFrameLabel);
    }

    /// <summary>
    ///     P3: the shadow sits in entry 0, whose pair turns index 0's (0, 100, 200) into (255, 0, 0); the body in entry 1
    ///     of the same PNG without pairs keeps (0, 100, 200). Near misses: pairs by path (both red, or both stored); the
    ///     pair on the body.
    /// </summary>
    [Fact]
    public void CutFirstFrames_UsesEachFramesOwnEntrysPairs()
    {
        byte[] pair = [0x00, 0x64, 0xC8, 0xFF, 0x00, 0x00];
        var atlas = Parse(OblivionMobileAtlasFixture.Cml(
            OblivionMobileAtlasFixture.Entry("/s.png", pair, OblivionMobileAtlasFixture.SpriteBlock(200, 0, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1))),
            OblivionMobileAtlasFixture.PlainEntry("/s.png", OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1)))));

        var frames = OblivionMobileAtlasSprites.CutFirstFrames(atlas, BodyAndShadow, Reader());

        var body = frames[0];
        var shadow = frames[1];
        Assert.NotNull(body);
        Assert.NotNull(shadow);
        Assert.Equal(0, body.Texture.Pixels[0]);
        Assert.Equal(100, body.Texture.Pixels[1]);
        Assert.Equal(200, body.Texture.Pixels[2]);
        Assert.Equal("/s.png as stored", body.PaletteSource);
        Assert.Equal(255, shadow.Texture.Pixels[0]);
        Assert.Equal(0, shadow.Texture.Pixels[1]);
        Assert.Equal(0, shadow.Texture.Pixels[2]);
        Assert.Equal("/s.png with 1 palette pair(s) applied", shadow.PaletteSource);
    }

    /// <summary>
    ///     P12, the review's atlas (finding 3). Shadow: 1 x 1 at (7, 3), d(1, 1), so S.Width &gt;&gt; 1 = 0 and its y is
    ///     -1 + 3 + 1 = 3. Facing 1 (3 x 2 at (0, 0)): shadow x 1 + 1 = 2; 3 x 6, point (0, 2). Facing 2 (4 x 3 at (3, 0),
    ///     d(3, -1), mirrored): shadow x 2 + 1 = 3, body y -4; 4 x 8, point (-3, 4). Facing 3 (1 x 1 at (7, 0), d(-1, 0)):
    ///     shadow x 0 + 1 = 1; 3 x 5, point (1, 1). No sprite 4. Each near miss and the value it gives is in PACKAGE.md
    ///     section 4; each assertion message names the one it catches.
    /// </summary>
    [Fact]
    public void Facings_AreComposedByTheGamesRule()
    {
        var pictures = OblivionMobileActorPicture.Draw(Parse(ComposedAtlas()), Reader());

        Assert.Equal(4, pictures.Facings.Count);
        Assert.Equal("e01_s000_id200_f00", pictures.ShadowLabel);

        // Facing 1. Near miss, the shadow's stored offsets dropped: 3 x 5.
        var one = pictures.Facings[0];
        Assert.Equal("e00_s000_id001_f00", one.BodyLabel);
        Assert.False(one.StoredMirrored);
        Assert.Equal((3, 6), (one.Width, one.Height));
        Assert.Equal((0, 2), (one.PointX, one.PointY));
        Assert.Equal(0, Red(one, 0, 0));
        Assert.Equal(10, Red(one, 2, 1));
        Assert.Equal(31, Red(one, 2, 5));
        Assert.Equal(0, Alpha(one, 0, 5));

        // Facing 2. Near misses: the difference of the widths halved, 5 x 8 and point (-2, 4); the body placed from its
        // second frame's height, 4 x 6 and point (-3, 2); the offsets dropped, 5 x 7; unmirrored, red 3 then 6.
        var two = pictures.Facings[1];
        Assert.Equal("e00_s001_id002_f00", two.BodyLabel);
        Assert.True(two.StoredMirrored);
        Assert.Equal((4, 8), (two.Width, two.Height));
        Assert.Equal((-3, 4), (two.PointX, two.PointY));
        Assert.Equal((6, 3), (Red(two, 0, 0), Red(two, 3, 0)));
        Assert.Equal(31, Red(two, 0, 7));

        // Facing 3. Near misses: sprite 1's width centering every shadow, 4 x 5; the offsets dropped, 2 x 4.
        var three = pictures.Facings[2];
        Assert.Equal("e00_s002_id003_f00", three.BodyLabel);
        Assert.False(three.StoredMirrored);
        Assert.Equal((3, 5), (three.Width, three.Height));
        Assert.Equal((1, 1), (three.PointX, three.PointY));
        Assert.Equal(7, Red(three, 0, 0));
        Assert.Equal(31, Red(three, 2, 4));

        // Facing 4. Near misses: a picture from another sprite, or an exception.

        var four = pictures.Facings[3];
        Assert.Null(four.Rgba);
        Assert.Null(four.BodyLabel);
        Assert.Equal("no sprite 4", four.Missing);

        Assert.Equal(ComposedTopOffsets, OblivionMobileActorPicture.TopOffsets(pictures.Facings));
        Assert.Equal(
            "Standing, facings 1 to 4 (down-left, up-right, down-right, up-left); a spawned actor faces 2. t.cml. "
            + "Mirrored frames placed by an inferred rule. No sprite 4.",
            pictures.Caption);
        Assert.Equal("Facing 2, up-right", OblivionMobileActorPicture.FacingName(2));
    }

    /// <summary>
    ///     P6: body 2 x 3 at (0, 0), d(1, -1): box x 1..2, y -4..-2; shadow 4 x 1 at (4, 3): x (2 &gt;&gt; 1) - (4 &gt;&gt; 1)
    ///     = -1, so -1..2, and y -1 + 3 = 2. Picture 4 x 7, point (1, 4); (2, 0) is the body's first pixel (red 0) and
    ///     row 6 the shadow (28 to 31). Near misses: the shadow not centered (point (0, 4)); the shadow's bottom on the
    ///     point (height 4).
    /// </summary>
    [Fact]
    public void Shadow_IsUnderTheBodyCenteredAndDropped()
    {
        var atlas = Parse(OblivionMobileAtlasFixture.Cml(OblivionMobileAtlasFixture.PlainEntry("/s.png",
            OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(0, 0, 2, 3, dx: 1, dy: -1)),
            OblivionMobileAtlasFixture.SpriteBlock(200, 0, OblivionMobileAtlasFixture.Frame(4, 3, 4, 1)))));

        var facing = OblivionMobileActorPicture.Draw(atlas, Reader()).Facings[0];

        Assert.Equal(4, facing.Width);
        Assert.Equal(7, facing.Height);
        Assert.Equal(1, facing.PointX);
        Assert.Equal(4, facing.PointY);
        Assert.Equal(0, Red(facing, 2, 0));
        Assert.Equal(255, Alpha(facing, 2, 0));
        Assert.Equal(ShadowRow, Enumerable.Range(0, 4).Select(x => Red(facing, x, 6)));
    }

    /// <summary>
    ///     P7: body 1 x 1, d(0, 3), so its box is (0, 2); the shadow 4 x 1 spans x -2..1 at y 2. Picture 4 x 1; (2, 0) is
    ///     the body (red 0) over the shadow; with the body cut at index 7, whose alpha is 0, the shadow's (6, 3) shows
    ///     (red 30). Near misses: the shadow over the body (30 in the first case); alpha 0 copied (alpha 0 in the second).
    /// </summary>
    [Fact]
    public void Body_IsDrawnOverTheShadow()
    {
        var opaque = OblivionMobileActorPicture.Draw(Parse(OverShadowAtlas(0)), Reader()).Facings[0];
        Assert.Equal(4, opaque.Width);
        Assert.Equal(1, opaque.Height);
        Assert.Equal(0, Red(opaque, 2, 0));

        var transparent = OblivionMobileActorPicture.Draw(Parse(OverShadowAtlas(7)), TransparentSevenReader()).Facings[0];
        Assert.Equal(30, Red(transparent, 2, 0));
        Assert.Equal(255, Alpha(transparent, 2, 0));
    }

    /// <summary>
    ///     P9: sprites 1 to 4 and no sprite 200. The game's draw fails for a missing id and draws the shadow first, so no
    ///     facing has a picture and the caption names sprite 200. Near miss: the bodies drawn alone.
    /// </summary>
    [Fact]
    public void NoShadowSprite_GivesNoPictureAndSaysSo()
    {
        var atlas = Parse(OblivionMobileAtlasFixture.Cml(OblivionMobileAtlasFixture.PlainEntry("/s.png",
            OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1)),
            OblivionMobileAtlasFixture.SpriteBlock(2, 0, OblivionMobileAtlasFixture.Frame(1, 0, 1, 1)),
            OblivionMobileAtlasFixture.SpriteBlock(3, 0, OblivionMobileAtlasFixture.Frame(2, 0, 1, 1)),
            OblivionMobileAtlasFixture.SpriteBlock(4, 0, OblivionMobileAtlasFixture.Frame(3, 0, 1, 1)))));

        var pictures = OblivionMobileActorPicture.Draw(atlas, Reader());

        Assert.All(pictures.Facings, static facing => Assert.Null(facing.Rgba));
        Assert.All(pictures.Facings, static facing => Assert.Equal("no sprite 200", facing.Missing));
        Assert.Null(pictures.ShadowLabel);
        Assert.Equal("No picture: t.cml has no sprite 200 (the game's draw fails for a missing sprite id).",
            pictures.Caption);
    }

    /// <summary>
    ///     P10: the same pictures from a folder and from a JAR (a file is mounted as an archive, a folder as a loose
    ///     tree), and a sprite set the install does not hold gives no picture and a caption naming it, without an
    ///     exception. Near misses: one mount failing; a FileNotFoundException.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DrawFromInstall_ReadsAFolderAndAJarAlike(bool folder)
    {
        var directory = NewRoot();
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["t.cml"] = ComposedAtlas(),
            ["s.png"] = Sheet()
        };
        string root;
        if (folder)
        {
            OblivionMobileAtlasFixture.WriteFolder(directory, files);
            root = directory;
        }
        else
        {
            root = Path.Combine(directory, "t.jar");
            OblivionMobileAtlasFixture.WriteJar(root, files);
        }

        var pictures = OblivionMobileActorListBuilder.DrawFromInstall(root, "/t.cml");
        Assert.Equal("t.cml", pictures.Atlas);
        Assert.Equal("e00_s001_id002_f00", pictures.Facings[1].BodyLabel);
        Assert.Equal(4, pictures.Facings[1].Width);
        Assert.Equal(8, pictures.Facings[1].Height);
        Assert.Equal(-3, pictures.Facings[1].PointX);
        Assert.Equal(6, Red(pictures.Facings[1], 0, 0));
        Assert.Equal("no sprite 4", pictures.Facings[3].Missing);

        var missing = OblivionMobileActorListBuilder.DrawFromInstall(root, "/b.cml");
        Assert.All(missing.Facings, static facing => Assert.Null(facing.Rgba));
        Assert.Equal(
            "No picture: the install holds no /b.cml. The game cannot spawn this template in this build: its atlas "
            + "loader fails and the game stops at its error screen.",
            missing.Caption);
    }

    /// <summary>
    ///     P11, consistency only (both cuts share the same private helpers, so this cannot catch a defect they share): each
    ///     first frame of the composed atlas has the label and the pixels the whole cut gives it.
    /// </summary>
    [Fact]
    public void CutFirstFrames_AgreesWithCut()
    {
        var atlas = Parse(ComposedAtlas());
        var cut = OblivionMobileAtlasSprites.Cut(atlas, Reader()).Frames.ToDictionary(static frame => frame.Label,
            StringComparer.Ordinal);

        var firsts = OblivionMobileAtlasSprites.CutFirstFrames(atlas, ComposedIds, Reader());

        Assert.Equal(ComposedIds.Length, firsts.Count);
        foreach (var first in firsts)
        {
            Assert.NotNull(first);
            var whole = cut[first.Location.FirstFrameLabel];
            Assert.Equal(whole.Texture.Width, first.Texture.Width);
            Assert.Equal(whole.Texture.Height, first.Texture.Height);
            Assert.Equal(whole.Texture.Pixels, first.Texture.Pixels);
        }
    }

    /// <summary>
    ///     A needed sheet that the source does not hold is the cut's FileNotFoundException, and an id the atlas does not
    ///     define asks for no sheet (its element is null). Near misses: an empty picture for the missing sheet; a sheet
    ///     read for a missing id.
    /// </summary>
    [Fact]
    public void CutFirstFrames_ReadsOnlyTheSheetsItNeeds()
    {
        var atlas = Parse(ComposedAtlas());

        Assert.Throws<FileNotFoundException>(() => OblivionMobileAtlasSprites.CutFirstFrames(atlas, ShadowOnly, NoSheets()));
        Assert.Null(Assert.Single(OblivionMobileAtlasSprites.CutFirstFrames(atlas, MissingId, NoSheets())));
    }

    /// <summary>
    ///     The review's atlas (finding 3): entry 0 <c>/s.png</c> with sprite 1 (0, 0, 3 x 2), sprite 2 (3, 0, 4 x 3,
    ///     d(3, -1), mirrored; a second frame (0, 3, 2 x 1)) and sprite 3 (7, 0, 1 x 1, d(-1, 0)); entry 1 <c>/s.png</c>
    ///     with sprite 200 (7, 3, 1 x 1, d(1, 1)). No sprite 4.
    /// </summary>
    private static byte[] ComposedAtlas()
    {
        return OblivionMobileAtlasFixture.Cml(
            OblivionMobileAtlasFixture.PlainEntry("/s.png",
                OblivionMobileAtlasFixture.SpriteBlock(1, 1, OblivionMobileAtlasFixture.Frame(0, 0, 3, 2, dx: 0, dy: 0)),
                OblivionMobileAtlasFixture.SpriteBlock(2, 1,
                    OblivionMobileAtlasFixture.Frame(3, 0, 4, 3, dx: 3, dy: -1, mirror: true),
                    OblivionMobileAtlasFixture.Frame(0, 3, 2, 1, dx: 0, dy: 0, mirror: true)),
                OblivionMobileAtlasFixture.SpriteBlock(3, 1, OblivionMobileAtlasFixture.Frame(7, 0, 1, 1, dx: -1, dy: 0))),
            OblivionMobileAtlasFixture.PlainEntry("/s.png",
                OblivionMobileAtlasFixture.SpriteBlock(200, 0, OblivionMobileAtlasFixture.Frame(7, 3, 1, 1, dx: 1, dy: 1))));
    }

    /// <summary>P7's atlas: sprite 1 one pixel at (<paramref name="column" />, 0), d(0, 3); sprite 200 (4, 3, 4 x 1).</summary>
    private static byte[] OverShadowAtlas(int column)
    {
        return OblivionMobileAtlasFixture.Cml(OblivionMobileAtlasFixture.PlainEntry("/s.png",
            OblivionMobileAtlasFixture.SpriteBlock(1, 0, OblivionMobileAtlasFixture.Frame(column, 0, 1, 1, dx: 0, dy: 3)),
            OblivionMobileAtlasFixture.SpriteBlock(200, 0, OblivionMobileAtlasFixture.Frame(4, 3, 4, 1))));
    }

    /// <summary>The 8 x 4 sheet: index 8y + x, color (8y + x, 100, 200), every entry opaque.</summary>
    private static byte[] Sheet()
    {
        return IndexedPngEncoder.Encode(8, 4, Indices(), Palette());
    }

    /// <summary>The same sheet with index 7 (pixel (7, 0)) fully transparent.</summary>
    private static byte[] SheetWithTransparentSeven()
    {
        var alpha = Enumerable.Repeat((byte)255, 32).ToArray();
        alpha[7] = 0;
        return IndexedPngEncoder.Encode(8, 4, Indices(), Palette(), alpha);
    }

    private static byte[] Indices()
    {
        return [.. Enumerable.Range(0, 32).Select(static index => (byte)index)];
    }

    private static byte[] Palette()
    {
        return [.. Enumerable.Range(0, 32).SelectMany(static index => new[] { (byte)index, (byte)100, (byte)200 })];
    }

    private static Func<string, byte[]?> Reader()
    {
        var sheet = Sheet();
        return name => string.Equals(name, "s.png", StringComparison.Ordinal) ? sheet : null;
    }

    private static Func<string, byte[]?> TransparentSevenReader()
    {
        var sheet = SheetWithTransparentSeven();
        return name => string.Equals(name, "s.png", StringComparison.Ordinal) ? sheet : null;
    }

    private static Func<string, byte[]?> NoSheets()
    {
        return static _ => null;
    }

    private static OblivionMobileAtlas Parse(byte[] bytes)
    {
        return OblivionMobileAtlas.Parse(bytes, "t.cml");
    }

    private static int Red(OblivionMobileFacingPicture facing, int x, int y)
    {
        Assert.NotNull(facing.Rgba);
        return facing.Rgba[(y * facing.Width + x) * 4];
    }

    private static int Alpha(OblivionMobileFacingPicture facing, int x, int y)
    {
        Assert.NotNull(facing.Rgba);
        return facing.Rgba[(y * facing.Width + x) * 4 + 3];
    }

    private string NewRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "obmobile-actors-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _roots.Add(root);
        return root;
    }
}
