using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     An Oblivion mobile <c>.cml</c> atlas as its sprite frames (<see cref="OblivionMobileAtlasSprites" />), through the
///     sprite pipeline's in-memory route and through Explore &gt; Assets. Every expected value is derived by hand from the
///     bytes of <see cref="OblivionMobileAtlasFixture" /> and the cut rule (design section 5.1, and the addendum of
///     2026-11-16 section 5 for the whole-image facts T12 and T13); none comes from the code under test.
/// </summary>
public sealed class OblivionMobileAtlasSpritesTests : IDisposable
{
    private static readonly byte[] NotAnAtlas = [0, 1];

    private static readonly string[] FixtureLabels =
        ["e00_s000_id005_f00", "e00_s000_id005_f01", "e00_s001_id006_f00", "e01_s000_id007_f00", "e02"];

    private static readonly string[] FixtureDetails =
    [
        "entry 0, sprite id 5, frame 1 of 2, loop flag set; /s.png with 1 palette pair(s) applied",
        "entry 0, sprite id 5, frame 2 of 2, loop flag set, mirrored; /s.png with 1 palette pair(s) applied",
        "entry 0, sprite id 6, frame 1 of 1, reaches past the sheet's edge; /s.png with 1 palette pair(s) applied",
        "entry 1, sprite id 7, frame 1 of 1; /s.png as stored",
        "entry 2, whole image, id 9; /w.png as stored"
    ];

    /// <summary>Row 0, columns 0 and 1 of <c>s.png</c>: A recolored red by entry 0's pair, then B.</summary>
    private static readonly byte[] PairedFramePixels = [255, 0, 0, 255, 40, 50, 60, 255];

    /// <summary>Row 1, columns 1 and 2 flipped: box column 0 is sheet column 2 (B), column 1 sheet column 1 (A, red).</summary>
    private static readonly byte[] MirroredFramePixels = [40, 50, 60, 255, 255, 0, 0, 255];

    /// <summary>(2, 1) is B; x 3 and y 2 lie past the 3 x 2 sheet and stay transparent.</summary>
    private static readonly byte[] EdgeFramePixels = [40, 50, 60, 255, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>The first frame's rectangle through entry 1, which has no pairs: A and B as stored.</summary>
    private static readonly byte[] PlainFramePixels = [10, 20, 30, 255, 40, 50, 60, 255];

    /// <summary><c>w.png</c>, its one pixel.</summary>
    private static readonly byte[] WholeImagePixels = [1, 2, 3, 255];

    /// <summary><c>s.png</c> whole, as stored: rows A B C and D A B.</summary>
    private static readonly byte[] WholeSheetPixels =
        [10, 20, 30, 255, 40, 50, 60, 255, 70, 80, 90, 255, 100, 110, 120, 255, 10, 20, 30, 255, 40, 50, 60, 255];

    /// <summary>The first pixel of <c>s.png</c> as stored (A).</summary>
    private static readonly byte[] FirstSheetPixel = [10, 20, 30, 255];

    /// <summary>A 2 x 2 box over rows A B / D A, flipped left to right: B A, then A D.</summary>
    private static readonly byte[] MirroredSquarePixels =
        [40, 50, 60, 255, 10, 20, 30, 255, 10, 20, 30, 255, 100, 110, 120, 255];

    /// <summary>An atlas of no entries: the prefix length 0 and nothing after it.</summary>
    private static readonly byte[] EmptyAtlas = [0];

    /// <summary>Three bytes with no PNG signature.</summary>
    private static readonly byte[] NotAPng = [1, 2, 3];

    private static readonly string[] DefaultIdDetails =
    [
        "entry 0, whole image, id 12; /w.png as stored",
        "entry 1, whole image, id 13; /w.png as stored",
        "entry 2, whole image, id 15; /w.png as stored"
    ];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-oblivion-atlas-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     T1. Every frame is cut through its own entry: the first frame of entry 0 shows A recolored red by the entry's
    ///     pair, the same rectangle through entry 1 (no pairs) shows A as stored, and the labels are the five of the
    ///     fixture in file order. Near miss: frames cut by sheet path (one decode of <c>/s.png</c> shared by both entries)
    ///     give both frames the same first pixel, red for both if the paired entry is decoded first, (10, 20, 30) for both
    ///     if the plain one is.
    /// </summary>
    [Fact]
    public void FramesAreCutThroughTheirEntry()
    {
        var decoded = Decode(OblivionMobileAtlasFixture.Files());

        Assert.Equal(ClassicSpriteGame.OblivionMobile, decoded.Game);
        Assert.Equal("fixture", decoded.BaseName);
        Assert.Equal(FixtureLabels, decoded.Frames.Select(static frame => frame.Label));
        var paired = decoded.Frames[0];
        Assert.Equal(PairedFramePixels, paired.Texture.Pixels);
        Assert.Equal((-1, 2), (paired.XOffset, paired.YOffset));
        Assert.Equal("/s.png with 1 palette pair(s) applied", paired.PaletteSource);
        var plain = decoded.Frames[3];
        Assert.Equal(PlainFramePixels, plain.Texture.Pixels);
        Assert.Equal("/s.png as stored", plain.PaletteSource);
        Assert.Equal("embedded (PNG sheets; palette pairs applied to 1 of 3 entries)", decoded.PaletteSource);
    }

    /// <summary>
    ///     T2. A mirrored frame is its source rectangle flipped left to right in the same box, and its stored dx is kept.
    ///     Near misses: the stored orientation gives (255, 0, 0, 255, 40, 50, 60, 255); a flip that negates dx gives the
    ///     offset (-2, 0) (the stored dx is added unchanged in the mirrored placement, Read: en g.txt @263-304, cn0910
    ///     e.txt @201-259).
    /// </summary>
    [Fact]
    public void MirroredFrame_IsFlippedInsideItsBox()
    {
        var frame = Decode(OblivionMobileAtlasFixture.Files()).Frames[1];

        Assert.Equal("e00_s000_id005_f01", frame.Label);
        Assert.Equal((2, 1), (frame.Texture.Width, frame.Texture.Height));
        Assert.Equal(MirroredFramePixels, frame.Texture.Pixels);
        Assert.Equal((2, 0), (frame.XOffset, frame.YOffset));
    }

    /// <summary>
    ///     T3. A frame that reaches past the sheet keeps its stored box, transparent where no sheet pixel exists. Near
    ///     misses: a box clamped to the sheet gives 1 x 1; a reader that throws on an overhang fails the decode.
    /// </summary>
    [Fact]
    public void FramePastTheSheetEdge_KeepsItsBoxAndIsTransparentThere()
    {
        var frame = Decode(OblivionMobileAtlasFixture.Files()).Frames[2];

        Assert.Equal("e00_s001_id006_f00", frame.Label);
        Assert.Equal((2, 2), (frame.Texture.Width, frame.Texture.Height));
        Assert.Equal(EdgeFramePixels, frame.Texture.Pixels);
    }

    /// <summary>
    ///     T4. A whole-image entry whose block states no width or height is one frame, the whole PNG at the PNG's own size,
    ///     moved by its stored offsets. Near miss: BMT's level-tile rule (<c>OblivionMobileAtlas.cs</c> line 248) uses the
    ///     stored size, 0 x 0, which yields no picture (nothing drawn for a block without a size).
    /// </summary>
    [Fact]
    public void WholeImageEntry_IsTheWholePngAtItsOwnSize()
    {
        var frame = Decode(OblivionMobileAtlasFixture.Files()).Frames[4];

        Assert.Equal("e02", frame.Label);
        Assert.Equal((1, 1), (frame.Texture.Width, frame.Texture.Height));
        Assert.Equal(WholeImagePixels, frame.Texture.Pixels);
        Assert.Equal((3, -4), (frame.XOffset, frame.YOffset));
        Assert.Equal("/w.png as stored", frame.PaletteSource);
    }

    /// <summary>
    ///     T5. An entry named <c>/4.png</c> gives no frame, its sheet is never asked for, and the summary says so. Near
    ///     miss: treating <c>/4.png</c> as any sheet asks for <c>4.png</c> and throws a FileNotFoundException naming it
    ///     (the corpus ships no <c>/4.png</c>).
    /// </summary>
    [Fact]
    public void SkippedImage_GivesNoFrameAndIsSaid()
    {
        var atlas = OblivionMobileAtlasFixture.Cml(
            OblivionMobileAtlasFixture.WholeEntry("/4.png", 4, 0, 0),
            OblivionMobileAtlasFixture.WholeEntry("/w.png", 9, 3, -4));
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["startup.cml"] = atlas,
            ["w.png"] = OblivionMobileAtlasFixture.WholeImage()
        };
        var asked = new List<string>();

        var cut = OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(atlas, "startup.cml"), name =>
        {
            asked.Add(name);
            return Lookup(files, name);
        });

        var frame = Assert.Single(cut.Frames);
        Assert.Equal("e01", frame.Label);
        Assert.Equal("w.png", Assert.Single(asked));
        Assert.Equal(
            "Oblivion mobile atlas: 2 image entr(ies), 0 sprite(s), 1 frame(s) cut; entry 0 (/4.png) skipped, as the game skips it",
            cut.Summary);
        Assert.Equal("embedded (PNG sheets, as stored)", cut.PaletteSource);
    }

    /// <summary>
    ///     T6. A missing sheet is named, never drawn empty: the pipeline throws with the entry and the sheet, and Explore
    ///     &gt; Assets gives no frames and the stated reason <c>AssetGallery_AtlasSheetMissing</c> with the stored sheet name
    ///     on the tile and through the shared decode, a reason the English catalog holds. Near misses: a transparent or
    ///     empty <c>e02</c> frame; today's swallowed exception (no picture, no diagnostic).
    /// </summary>
    [Fact]
    public void MissingSheet_IsNamed_NotDrawnEmpty()
    {
        var files = OblivionMobileAtlasFixture.Files();
        Assert.True(files.Remove("w.png"));

        var missing = Assert.Throws<FileNotFoundException>(() => Decode(files));

        Assert.Equal("'fixture.cml' entry 2 names the sheet '/w.png', which is not in this source.", missing.Message);
        Assert.Equal("/w.png", missing.FileName);

        OblivionMobileAtlasFixture.WriteFolder(_root, files);
        using var loose = new LooseFileSystem(_root);
        using var session = Open(loose, _root);
        var node = Leaf(session.Root, OblivionMobileAtlasFixture.AtlasName);
        var decoded = AssetImageDecoding.TryDecode(session, node,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(decoded);
        Assert.Empty(decoded.Frames);
        Assert.NotNull(decoded.Diagnostic);
        Assert.Equal("AssetGallery_AtlasSheetMissing|/w.png", decoded.Diagnostic.Resolve(new KeyEchoCatalog()));

        var tile = AssetThumbnailSource.Render(session, node, 16, null, null, 1, TestContext.Current.CancellationToken);
        Assert.Null(tile.Thumbnail);
        Assert.NotNull(tile.Diagnostic);
        Assert.Equal("AssetGallery_AtlasSheetMissing|/w.png", tile.Diagnostic.Resolve(new KeyEchoCatalog()));
        Assert.Null(AssetImageDecoding.TryDecodeFrames(session, node));

        Assert.True(EnglishResources.All.TryGetValue("AssetGallery_AtlasSheetMissing", out var text));
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains("{0}", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     T7. A sprite whose id an earlier one has is listed, labeled by its ordinal, and said never drawn. Near misses:
    ///     a label by id alone gives both frames <c>e00_id005_f00</c> (one PNG overwrites the other); keeping only the
    ///     first definition, as <c>OblivionMobileAtlas.TileIds</c> does, gives one frame.
    /// </summary>
    [Fact]
    public void RepeatedId_IsListedAndSaidNeverDrawn()
    {
        var atlas = OblivionMobileAtlasFixture.Cml(OblivionMobileAtlasFixture.PlainEntry("/s.png",
            OblivionMobileAtlasFixture.SpriteBlock(5, 0, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1)),
            OblivionMobileAtlasFixture.SpriteBlock(5, 0, OblivionMobileAtlasFixture.Frame(1, 0, 1, 1))));

        var cut = OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(atlas, "dup.cml"), SheetOnly);

        Assert.Equal(2, cut.Frames.Count);
        Assert.Equal("e00_s000_id005_f00", cut.Frames[0].Label);
        Assert.Equal("e00_s001_id005_f00", cut.Frames[1].Label);
        Assert.Equal("entry 0, sprite id 5, frame 1 of 1; /s.png as stored", cut.Frames[0].Detail);
        Assert.Equal(
            "entry 0, sprite id 5, frame 1 of 1, never drawn by the game (an earlier sprite or image has id 5); /s.png as stored",
            cut.Frames[1].Detail);
        Assert.Equal(
            "Oblivion mobile atlas: 1 image entr(ies), 2 sprite(s), 2 frame(s) cut; 1 never drawn by the game (an earlier sprite or image has the same id)",
            cut.Summary);
    }

    /// <summary>
    ///     T8. Explore &gt; Assets lists the atlas as a sprite set, tiles its first frame and previews it as an image, with
    ///     the frames and pixels of T1 to T4 and the details the command line shows. Near miss: today's tree classifies
    ///     .cml as a Map: no thumbnail (CanRender false), no frames, preview ContentProbe.
    /// </summary>
    [Fact]
    public void AssetsListsTheAtlasAsASpriteAndTilesItsFirstFrame()
    {
        OblivionMobileAtlasFixture.WriteFolder(_root, OblivionMobileAtlasFixture.Files());
        using var loose = new LooseFileSystem(_root);
        using var session = Open(loose, _root);
        var node = Leaf(session.Root, OblivionMobileAtlasFixture.AtlasName);

        Assert.Equal(AssetNodeKind.Sprite, node.Kind);
        Assert.True(AssetThumbnailSource.CanRender(node));
        var frames = AssetImageDecoding.TryDecodeFrames(session, node);
        Assert.NotNull(frames);
        Assert.Equal(FixtureLabels, frames.Select(static frame => frame.Label));
        Assert.Equal(PairedFramePixels, frames[0].Rgba);
        Assert.Equal(MirroredFramePixels, frames[1].Rgba);
        Assert.Equal(EdgeFramePixels, frames[2].Rgba);
        Assert.Equal(PlainFramePixels, frames[3].Rgba);
        Assert.Equal(WholeImagePixels, frames[4].Rgba);
        var tile = AssetThumbnailSource.Render(session, node, 16, null, null, 1, TestContext.Current.CancellationToken);
        Assert.NotNull(tile.Thumbnail);
        Assert.Equal(new AssetImageInfo(2, 1, 5), tile.ImageInfo);
        Assert.Equal(AssetPreviewSurface.Image, AssetPreviewRouting.Select(null, node, false));

        var rows = OblivionMobileAtlasSprites.Cut(
            OblivionMobileAtlas.Parse(OblivionMobileAtlasFixture.Atlas(), OblivionMobileAtlasFixture.AtlasName),
            name => Lookup(OblivionMobileAtlasFixture.Files(), name));
        Assert.Equal(FixtureDetails, rows.Frames.Select(static frame => frame.Detail));
        Assert.Equal("Oblivion mobile atlas: 3 image entr(ies), 3 sprite(s), 5 frame(s) cut", rows.Summary);
    }

    /// <summary>
    ///     T9. A sheet PNG on its own keeps its stored colors: the pairs belong to the atlas entry, not to the file. Near
    ///     miss: a pair applied to the PNG itself gives (255, 0, 0, 255).
    /// </summary>
    [Fact]
    public void ASheetPngAlone_KeepsItsStoredColors()
    {
        var decoded = SpriteRenderPipeline.DecodeBytes(OblivionMobileAtlasFixture.Sheet(), "s.png", _ => null);

        var frame = Assert.Single(decoded.Frames);
        Assert.Equal(string.Empty, frame.Label);
        Assert.Equal(FirstSheetPixel, frame.Texture.Pixels.AsSpan(0, 4).ToArray());
        Assert.Equal("embedded (PNG)", decoded.PaletteSource);
    }

    /// <summary>
    ///     T10. Bytes that are no atlas fail with the atlas reader's own message (prefix length 0 at byte 0, default id at
    ///     byte 1, the name length at byte 2 of 2; <c>OblivionMobileAtlas.cs</c> lines 183-194 and 395-404). Near miss:
    ///     today's Arena NotSupportedException ("'.cml' is not a supported Arena sprite format ...").
    /// </summary>
    [Fact]
    public void NotAnAtlas_IsRefusedByTheAtlasReader()
    {
        var refused = Assert.Throws<InvalidDataException>(() =>
            SpriteRenderPipeline.DecodeBytes(NotAnAtlas, "bad.cml", _ => null));

        Assert.Equal("'bad.cml': an image entry's name length would be read at byte 2, past the 2-byte file.",
            refused.Message);
    }

    /// <summary>
    ///     T11. Explore &gt; Assets reads an atlas's sheets from the atlas's own folder first: the atlas and its sheets sit
    ///     in <c>a</c>, a decoy <c>s.png</c> (the 1 x 1 <c>w.png</c> bytes) at the source root. Near miss: today's lookup
    ///     reads the exact path <c>s.png</c> first, the decoy, giving (1, 2, 3, 255, 0, 0, 0, 0) (the second pixel past the
    ///     1 x 1 sheet's edge).
    /// </summary>
    [Fact]
    public void AssetsReadsTheSheetsBesideTheAtlasFirst()
    {
        var atlasFolder = Path.Combine(_root, "a");
        Directory.CreateDirectory(atlasFolder);
        OblivionMobileAtlasFixture.WriteFolder(atlasFolder, OblivionMobileAtlasFixture.Files());
        File.WriteAllBytes(Path.Combine(_root, "s.png"), OblivionMobileAtlasFixture.WholeImage());
        using var loose = new LooseFileSystem(_root);
        using var session = Open(loose, _root);
        var folder = Leaf(session.Root, "a");
        var node = Leaf(folder, OblivionMobileAtlasFixture.AtlasName);

        Assert.Equal(@"a\fixture.cml", node.VirtualPath);
        var frames = AssetImageDecoding.TryDecodeFrames(session, node);
        Assert.NotNull(frames);
        Assert.Equal("e00_s000_id005_f00", frames[0].Label);
        Assert.Equal(PairedFramePixels, frames[0].Rgba);
    }

    /// <summary>
    ///     T12. A whole-image entry whose block states a source rectangle smaller than the sheet, and a mirror flag, is
    ///     still the WHOLE sheet, unmirrored, at the sheet's size (the game draws the whole PNG from (0, 0), unclipped and
    ///     unmirrored, and its loader overwrites the stored size: Read, ODD-SPOTS rules/game.md sections 1.2 and 2). Near
    ///     misses: cutting the block's own rectangle (1, 1, 1, 1) gives 1 x 1 of (10, 20, 30, 255); honoring the block's
    ///     mirror flag gives a first pixel (70, 80, 90, 255).
    /// </summary>
    [Fact]
    public void WholeImageEntry_ThatStatesASmallerRectangle_IsTheWholeSheet()
    {
        var atlas = OblivionMobileAtlasFixture.Cml(OblivionMobileAtlasFixture.ImageEntry(0, "/s.png",
            OblivionMobileAtlasFixture.RectBlock(8, 1, 1, 1, 1, mirror: true)));

        var cut = OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(atlas, "rect.cml"), SheetOnly);

        var frame = Assert.Single(cut.Frames);
        Assert.Equal("e00", frame.Label);
        Assert.Equal((3, 2), (frame.Texture.Width, frame.Texture.Height));
        Assert.Equal(WholeSheetPixels, frame.Texture.Pixels);
        Assert.Equal((0, 0), (frame.OffsetX, frame.OffsetY));
        Assert.Equal("entry 0, whole image, id 8; /s.png as stored", frame.Detail);
    }

    /// <summary>
    ///     T13. A whole-image entry takes the entry's default id when its block's id is absent OR stored as 0, and the
    ///     block's id otherwise (the game's rule, Read: SPRITES.md S1 row 1 and S5; ODD-SPOTS rules/game.md section 2). No
    ///     retail block stores 0 (Measured, SPRITES.md S1 row 1), so only this fixture holds one. Near misses: the
    ///     reader's level-tile rule (<c>Id ?? DefaultId</c>) gives entry 0 id 0; always taking the default id gives entry 2
    ///     id 14.
    /// </summary>
    [Fact]
    public void WholeImageEntry_StoredIdZero_TakesTheDefaultId()
    {
        var atlas = OblivionMobileAtlasFixture.Cml(
            OblivionMobileAtlasFixture.ImageEntry(12, "/w.png", OblivionMobileAtlasFixture.IdBlock(0)),
            OblivionMobileAtlasFixture.ImageEntry(13, "/w.png", OblivionMobileAtlasFixture.Attributes()),
            OblivionMobileAtlasFixture.ImageEntry(14, "/w.png", OblivionMobileAtlasFixture.IdBlock(15)));

        var cut = OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(atlas, "ids.cml"), WholeImageOnly);

        Assert.Equal(DefaultIdDetails, cut.Frames.Select(static frame => frame.Detail));
        Assert.All(cut.Frames, static frame => Assert.Equal(WholeImagePixels, frame.Texture.Pixels));
    }

    /// <summary>
    ///     T14. A cut stops at 16,777,216 pixels of frames. Every entry is a whole image of one 256 x 256 sheet, 65,536
    ///     pixels: 256 entries are 256 x 65,536 = 16,777,216, exactly the bound, and cut (the last label e255); 257 pass it
    ///     and are refused. One sheet decodes once, so the fact holds one 256 KiB texture. Controls that must fail: a bound
    ///     never applied (257 frames, no throw); a bound counted in bytes (4 x 65,536 an entry: the 65th entry passes it,
    ///     so the 256-entry cut throws); a bound that refuses a total equal to it (the 256-entry cut throws).
    /// </summary>
    [Fact]
    public void AnAtlasPastThePixelBound_IsRefused()
    {
        var sheet = OblivionMobileAtlasFixture.BlankImage(256, 256);
        var entry = OblivionMobileAtlasFixture.ImageEntry(0, "/b.png", OblivionMobileAtlasFixture.Attributes());
        Func<string, byte[]?> read = name => string.Equals(name, "b.png", StringComparison.Ordinal) ? sheet : null;

        var atBound = OblivionMobileAtlasSprites.Cut(
            OblivionMobileAtlas.Parse(Repeated(entry, 256), "bound.cml"), read);

        Assert.Equal(256, atBound.Frames.Count);
        Assert.Equal("e255", atBound.Frames[^1].Label);
        var refused = Assert.Throws<NotSupportedException>(() =>
            OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(Repeated(entry, 257), "bound.cml"), read));
        Assert.Equal("'bound.cml' cuts more than 16,777,216 pixels of frames; this view stops there.", refused.Message);
    }

    /// <summary>
    ///     T15. A mirrored 2 x 2 frame flips left to right only: box (c, r) is sheet (1 - c, r) over rows A B C / D A B, so
    ///     row 0 is B A and row 1 is A D. Near misses: a 180-degree turn (a flip of both axes) gives A D / B A, which T2's
    ///     one-row frame cannot tell from the left-right flip; a vertical flip alone gives D A / A B; no mirror A B / D A.
    /// </summary>
    [Fact]
    public void MirroredSquareFrame_FlipsColumnsOnly()
    {
        var atlas = OblivionMobileAtlasFixture.Cml(OblivionMobileAtlasFixture.PlainEntry("/s.png",
            OblivionMobileAtlasFixture.SpriteBlock(5, 0, OblivionMobileAtlasFixture.Frame(0, 0, 2, 2, mirror: true))));

        var cut = OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(atlas, "m.cml"), SheetOnly);

        var frame = Assert.Single(cut.Frames);
        Assert.Equal("e00_s000_id005_f00", frame.Label);
        Assert.Equal((2, 2), (frame.Texture.Width, frame.Texture.Height));
        Assert.Equal(MirroredSquarePixels, frame.Texture.Pixels);
        Assert.Equal("entry 0, sprite id 5, frame 1 of 1, mirrored; /s.png as stored", frame.Detail);
    }

    /// <summary>
    ///     T16. An atlas of no entries (the one byte 0: prefix length 0, then the end) has no frame to draw and says so with
    ///     its entry count, 0. Near miss: an empty cut returned, which the command line would report as 0 frames written.
    /// </summary>
    [Fact]
    public void EmptyAtlas_IsRefusedWithItsEntryCount()
    {
        var refused = Assert.Throws<NotSupportedException>(() =>
            OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(EmptyAtlas, "empty.cml"), _ => null));

        Assert.Equal("'empty.cml' is an atlas with no frame to draw (0 image entr(ies)).", refused.Message);
    }

    /// <summary>
    ///     T17. A sheet whose bytes are no PNG (1, 2, 3 for <c>s.png</c>, the first entry's sheet) is refused naming the
    ///     atlas, the entry (0) and the stored sheet name. Near miss: the bytes handed to the PNG decoder, whose message is
    ///     "Not a PNG image (signature or IHDR missing)." and names neither.
    /// </summary>
    [Fact]
    public void SheetThatIsNotAPng_IsRefusedByName()
    {
        var files = OblivionMobileAtlasFixture.Files();
        files["s.png"] = NotAPng;

        var refused = Assert.Throws<InvalidDataException>(() => Decode(files));

        Assert.Equal("'fixture.cml' entry 0 names the sheet '/s.png', which is not a PNG.", refused.Message);
    }

    /// <summary>
    ///     T18. A frame of width 0 gives no frame and the next keeps its stored number: sprite id 5 (loop byte 0) has a
    ///     0 x 1 frame, then a 1 x 1 frame at (0, 0), so the one frame is f01, "frame 2 of 2, loop flag not set", pixel A.
    ///     Near misses: the empty frame emitted (two frames); the frames renumbered after the skip (f00, "frame 1 of 1").
    /// </summary>
    [Fact]
    public void ZeroSizeFrame_IsSkippedAndTheNextKeepsItsNumber()
    {
        var atlas = OblivionMobileAtlasFixture.Cml(OblivionMobileAtlasFixture.PlainEntry("/s.png",
            OblivionMobileAtlasFixture.SpriteBlock(5, 0, OblivionMobileAtlasFixture.Frame(0, 0, 0, 1),
                OblivionMobileAtlasFixture.Frame(0, 0, 1, 1))));

        var cut = OblivionMobileAtlasSprites.Cut(OblivionMobileAtlas.Parse(atlas, "zero.cml"), SheetOnly);

        var frame = Assert.Single(cut.Frames);
        Assert.Equal("e00_s000_id005_f01", frame.Label);
        Assert.Equal("entry 0, sprite id 5, frame 2 of 2, loop flag not set; /s.png as stored", frame.Detail);
        Assert.Equal(FirstSheetPixel, frame.Texture.Pixels);
        Assert.Equal("Oblivion mobile atlas: 1 image entr(ies), 1 sprite(s), 1 frame(s) cut", cut.Summary);
    }

    /// <summary>An atlas of <paramref name="count" /> copies of one entry.</summary>
    private static byte[] Repeated(byte[] entry, int count) =>
        OblivionMobileAtlasFixture.Cml(Enumerable.Repeat(entry, count).ToArray());

    private static SpriteRenderPipeline.DecodedFrames Decode(Dictionary<string, byte[]> files,
        string name = OblivionMobileAtlasFixture.AtlasName) =>
        SpriteRenderPipeline.DecodeBytes(files[name], name, lookup => Lookup(files, lookup));

    private static byte[]? Lookup(Dictionary<string, byte[]> files, string name) =>
        files.TryGetValue(name, out var bytes) ? bytes : null;

    /// <summary>Serves <c>s.png</c> only.</summary>
    private static byte[]? SheetOnly(string name) =>
        string.Equals(name, "s.png", StringComparison.Ordinal) ? OblivionMobileAtlasFixture.Sheet() : null;

    /// <summary>Serves <c>w.png</c> only.</summary>
    private static byte[]? WholeImageOnly(string name) =>
        string.Equals(name, "w.png", StringComparison.Ordinal) ? OblivionMobileAtlasFixture.WholeImage() : null;

    /// <summary>
    ///     Opens a loose folder as an Assets source, as the browser does for a folder of files. The caller owns
    ///     <paramref name="files" /> and disposes it after the session.
    /// </summary>
    private static AssetBrowseSession Open(LooseFileSystem files, string root) =>
        new(files, "fixture", root,
            AssetTreeBuilder.Build(files, "fixture", cancellationToken: TestContext.Current.CancellationToken));

    /// <summary>The one child of <paramref name="parent" /> with that name.</summary>
    private static AssetNode Leaf(AssetNode parent, string name) =>
        Assert.Single(parent.Children, child => string.Equals(child.Name, name, StringComparison.Ordinal));

    /// <summary>Resolves a message to its key and its arguments in invariant form, so a test can read both.</summary>
    private sealed class KeyEchoCatalog : IStringCatalog
    {
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        public string GetString(string key) => key;

        public string Format(string key, params object?[] arguments) =>
            key + "|" + string.Join("|", arguments.Select(argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }
}
