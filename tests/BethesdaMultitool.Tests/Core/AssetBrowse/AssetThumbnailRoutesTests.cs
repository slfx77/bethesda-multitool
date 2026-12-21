using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;
using ImageMagick;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The extension rows and the routes the 2026-10-21 thumbnail investigation found wrong: Fallout's .FR0-.FR5
///     direction files and .RIX plates as sprites, the published still-image formats as textures (TGA no longer to
///     Arena's codec), .BK2 as a movie, Shadowkey's global.spr through its own pack reader,
///     Arena's chasm-surface RCIs as raw frames, and a model's own glyph. Each test names the near miss it rules out.
/// </summary>
public sealed class AssetThumbnailRoutesTests : IDisposable
{
    private const byte Probe = 7;

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-thumbnail-routes-").FullName;

    /// <summary>Deletes only this test's temporary source directory.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     The new rows. Near miss: every one of these names fell to Raw (5,832 direction files, 22 plates, 500 still
    ///     images in scope, 50 Bink 2 movies), whose tiles never ask for artwork. A plain .FRM keeps its row.
    /// </summary>
    [Theory]
    [InlineData("HMJMPSBA.FR0", AssetNodeKind.Sprite)]
    [InlineData("HMJMPSBA.FR3", AssetNodeKind.Sprite)]
    [InlineData("HMJMPSBA.FR5", AssetNodeKind.Sprite)]
    [InlineData("HMJMPSAA.FRM", AssetNodeKind.Sprite)]
    [InlineData("SPLASH0.RIX", AssetNodeKind.Sprite)]
    [InlineData("Splash_Netch.tga", AssetNodeKind.Texture)]
    [InlineData("cursor.bmp", AssetNodeKind.Texture)]
    [InlineData("source.tif", AssetNodeKind.Texture)]
    [InlineData("source.tiff", AssetNodeKind.Texture)]
    [InlineData("art.jpg", AssetNodeKind.Texture)]
    [InlineData("art.jpeg", AssetNodeKind.Texture)]
    [InlineData("logo.gif", AssetNodeKind.Texture)]
    [InlineData("intro.bk2", AssetNodeKind.Video)]
    public void NewRows_Classify(string fileName, AssetNodeKind expected)
    {
        using var fileSystem = new FakeGameFileSystem((fileName, 1));

        Assert.Equal(expected, Assert.Single(AssetTreeBuilder.Build(fileSystem, "root",
            cancellationToken: TestContext.Current.CancellationToken).Children).Kind);
    }

    /// <summary>
    ///     An .FR3 direction file decodes as the FRM it is, through COLOR.PAL. Near miss: today's Raw glyph, which never
    ///     asks for artwork.
    /// </summary>
    [Fact]
    public void DirectionFile_DecodesAsAnFrm()
    {
        Write("HMJMPSBA.FR3", Frm());
        Write("COLOR.PAL", Vga(0, 63, 0));
        using var session = Open(BethesdaGame.Fallout1, out _);
        var node = Node(session, "HMJMPSBA.FR3");

        var frames = AssetImageDecoding.TryDecodeFrames(session, node);

        Assert.True(AssetThumbnailSource.CanRender(node));
        Assert.NotNull(frames);
        var frame = Assert.Single(frames);
        Assert.Equal((2, 2), (frame.Width, frame.Height));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, frame.Rgba[..4]);
    }

    /// <summary>A .RIX plate decodes through its own 6-bit palette (63 promotes to 255). Near miss: Raw, no artwork.</summary>
    [Fact]
    public void RixPlate_DecodesThroughItsOwnPalette()
    {
        Write("SPLASH0.RIX", Rix(2, 1, 5, [5, 5]));
        using var session = Open(BethesdaGame.Fallout1, out _);

        var frames = AssetImageDecoding.TryDecodeFrames(session, Node(session, "SPLASH0.RIX"));

        Assert.NotNull(frames);
        var frame = Assert.Single(frames);
        Assert.Equal((2, 1), (frame.Width, frame.Height));
        Assert.Equal(new byte[] { 255, 0, 0, 255, 255, 0, 0, 255 }, frame.Rgba);
    }

    /// <summary>
    ///     A bottom-left-origin TGA, as all 17 retail TGAs counted are, decodes top row first. Near misses: the
    ///     NotSupportedException Arena's codec raised for every TGA, and the stored row order, which is upside down.
    /// </summary>
    [Fact]
    public void Tga_DecodesTopRowFirst()
    {
        Write("SPLASH.TGA", BottomLeftTga());
        using var session = Open(null, out _);

        var frames = AssetImageDecoding.TryDecodeFrames(session, Node(session, "SPLASH.TGA"));

        Assert.NotNull(frames);
        var frame = Assert.Single(frames);
        Assert.Equal((1, 2), (frame.Width, frame.Height));
        Assert.Equal(new byte[] { 0, 255, 0, 255, 255, 0, 0, 255 }, frame.Rgba);
    }

    /// <summary>
    ///     A still image is admitted only when its name and its content agree: a .tga whose header is no TGA, a JPEG under
    ///     another name and a .jpg without the JPEG marker are not standard images, so a game file is never routed there.
    /// </summary>
    [Fact]
    public void StandardImage_NeedsTheNameAndTheContentToAgree()
    {
        Assert.Equal("TGA", StandardImageDecoder.FormatName(BottomLeftTga(), "SPLASH.TGA"));
        Assert.Null(StandardImageDecoder.FormatName(new byte[18], "BAD.TGA"));
        Assert.Equal("JPEG", StandardImageDecoder.FormatName([0xFF, 0xD8, 0xFF, 0xE0], "art.jpg"));
        Assert.Null(StandardImageDecoder.FormatName([0xFF, 0xD8, 0xFF, 0xE0], "art.dat"));
        Assert.Null(StandardImageDecoder.FormatName([0x00, 0xD8, 0xFF, 0xE0], "art.jpg"));
        Assert.Equal("GIF", StandardImageDecoder.FormatName("GIF89a"u8, "logo.gif"));
        Assert.Equal("TIFF", StandardImageDecoder.FormatName([0x49, 0x49, 0x2A, 0x00], "source.tif"));
        Assert.Equal("BMP", StandardImageDecoder.FormatName("BM"u8, "cursor.bmp"));
    }

    /// <summary>
    ///     A Bink 2 tile asks the player's decoder: a movie of a version it does not know is declined in the decoder's
    ///     own words, after one read. Near miss: the fixed "no decoder" line every .bk2 got, without a read.
    /// </summary>
    [Fact]
    public void Bink2Tile_StatesTheDecodersOwnReason()
    {
        var bytes = new byte[64];
        "KB2k"u8.CopyTo(bytes);
        Write("intro.bk2", bytes);
        using var session = Open(null, out var reads);
        var movie = Node(session, "intro.bk2");

        var tile = AssetThumbnailSource.Render(session, movie, 16, null, null, 1, TestContext.Current.CancellationToken);

        Assert.True(AssetThumbnailSource.CanRender(movie));
        Assert.True(tile.Declined);
        Assert.Null(tile.Thumbnail);
        Assert.NotNull(tile.Diagnostic);
        Assert.Contains("KB2k", tile.Diagnostic.Resolve(new KeyCatalog()), StringComparison.Ordinal);
        Assert.Equal(1, reads.ReadsOf("intro.bk2"));
    }

    /// <summary>
    ///     Shadowkey's global.spr decodes through its pack reader: one frame per sprite, labeled by slot, its own game,
    ///     and <c>sprite info</c> describes it the same way. Near miss: the Fallout Tactics reader the extension sent it
    ///     to, which refused it.
    /// </summary>
    [Fact]
    public void ShadowkeySpritePack_DecodesThroughItsOwnReader()
    {
        var pack = SpritePack();
        Write("global.spr", pack);

        var decoded = SpriteRenderPipeline.DecodeBytes(pack, "global.spr", _ => null);
        var rows = SpriteRenderPipeline.Describe(Path.Combine(_root, "global.spr"), null, ClassicSpriteGame.Auto,
            out _, out var describedGame, out _);

        Assert.Equal(ClassicSpriteGame.Shadowkey, decoded.Game);
        var frame = Assert.Single(decoded.Frames);
        Assert.Equal("s000", frame.Label);
        Assert.Equal((2, 1), (frame.Texture.Width, frame.Texture.Height));
        Assert.Equal(new byte[] { 255, 0, 0, 255, 255, 0, 0, 255 }, frame.Texture.Pixels);
        Assert.Equal(ClassicSpriteGame.Shadowkey, describedGame);
        var row = Assert.Single(rows);
        Assert.Equal((2, 1), (row.Width, row.Height));
    }

    /// <summary>
    ///     WATERANI.RCI decodes as five raw 320 x 100 frames through PAL.COL, index 0 drawn as a color. Near misses: Arena's
    ///     codec refused every .RCI, and keying index 0 would cut holes in the water. Control: SPPARTS.RCI stays undecoded.
    /// </summary>
    [Fact]
    public void ChasmSurface_DecodesAsFiveRawFrames()
    {
        const int frameBytes = ArenaChasmSurfaces.FrameWidth * ArenaChasmSurfaces.FrameHeight;
        var surface = new byte[ArenaChasmSurfaces.FrameCount * frameBytes];
        for (var frame = 1; frame < ArenaChasmSurfaces.FrameCount; frame++)
        {
            surface.AsSpan(frame * frameBytes, frameBytes).Fill(Probe);
        }

        Write(ArenaChasmSurfaces.WaterFileName, surface);
        Write("SPPARTS.RCI", new byte[81]);
        Write("PAL.COL", Col(0, 0, 255));
        using var session = Open(BethesdaGame.Arena, out _);

        var frames = AssetImageDecoding.TryDecodeFrames(session, Node(session, ArenaChasmSurfaces.WaterFileName));

        Assert.NotNull(frames);
        Assert.Equal(ArenaChasmSurfaces.FrameCount, frames.Count);
        Assert.All(frames, frame => Assert.Equal((320, 100), (frame.Width, frame.Height)));
        Assert.Equal((byte)255, frames[0].Rgba[3]);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, frames[1].Rgba[..4]);
        Assert.Null(AssetImageDecoding.TryDecodeFrames(session, Node(session, "SPPARTS.RCI")));
    }

    /// <summary>
    ///     A model's tile shows its own glyph, the cube, and every listed kind's glyph differs from the others; a declined
    ///     picture shows its own glyph too, which differs from every kind's, from the Shared tile's pending artwork glyph
    ///     (U+E91B) and from its failure marker (U+E783), while a declined movie keeps its film. Near misses: the old table,
    ///     where a model shared the page glyph with unclassified files, and a declined texture tile that looked exactly like
    ///     one still waiting for its artwork.
    /// </summary>
    [Fact]
    public void EveryListedKind_HasItsOwnGlyph()
    {
        AssetNodeKind[] listed =
        [
            AssetNodeKind.Folder, AssetNodeKind.Video, AssetNodeKind.Audio, AssetNodeKind.Model, AssetNodeKind.Map,
            AssetNodeKind.Archive,
            AssetNodeKind.Plugin, AssetNodeKind.Text, AssetNodeKind.Save, AssetNodeKind.Raw, AssetNodeKind.Actor
        ];

        var glyphs = listed.Select(AssetKindGlyphs.For).ToArray();
        string?[] everyGlyph =
        [
            .. glyphs, AssetKindGlyphs.DeclinedPicture, AssetKindGlyphs.SharedPending, AssetKindGlyphs.SharedFailure
        ];

        Assert.Equal("\uF158", AssetKindGlyphs.For(AssetNodeKind.Model));
        Assert.Equal("\uE8B7", AssetKindGlyphs.For(AssetNodeKind.Folder));
        Assert.Equal("\uE7B8", AssetKindGlyphs.For(AssetNodeKind.Archive));
        Assert.Equal(AssetKindGlyphs.For(AssetNodeKind.Folder),
            new AssetNode("Data", "", AssetNodeKind.Folder, 0).DisplayGlyph);
        Assert.All(glyphs, glyph => Assert.Single(Assert.IsType<string>(glyph)));
        Assert.Equal(listed.Length, glyphs.Distinct(StringComparer.Ordinal).Count());
        Assert.Null(AssetKindGlyphs.For(AssetNodeKind.Texture));
        Assert.Null(AssetKindGlyphs.For(AssetNodeKind.Sprite));
        Assert.Equal(("\uE91B", "\uE783", "\uF140"),
            (AssetKindGlyphs.SharedPending, AssetKindGlyphs.SharedFailure, AssetKindGlyphs.DeclinedPicture));
        Assert.Equal(everyGlyph.Length, everyGlyph.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(AssetKindGlyphs.DeclinedPicture, AssetKindGlyphs.DeclinedFor(AssetNodeKind.Texture));
        Assert.Equal(AssetKindGlyphs.DeclinedPicture, AssetKindGlyphs.DeclinedFor(AssetNodeKind.Sprite));
        Assert.Equal(AssetKindGlyphs.DeclinedPicture, AssetKindGlyphs.DeclinedFor(AssetNodeKind.Model));
        Assert.NotEqual(AssetKindGlyphs.For(AssetNodeKind.Model), AssetKindGlyphs.DeclinedFor(AssetNodeKind.Model));
        Assert.Null(AssetKindGlyphs.DeclinedFor(AssetNodeKind.Video));
    }

    /// <summary>
    ///     A CMYK JPEG decodes to its red, green and blue: ImageMagick keeps such a file in CMYK, so the decoder converts it
    ///     to sRGB before the RGBA export. The fixture is a red 8 x 8 image ImageMagick itself writes as CMYK. Near miss:
    ///     the export straight from CMYK, which hands cyan, magenta and yellow back as red, green and blue (red reads as
    ///     cyan, red 0); the test reads that export too, so the near miss is shown to exist.
    /// </summary>
    [Fact]
    public void CmykJpeg_DecodesToItsColors()
    {
        byte[] jpeg;
        using (var source = new MagickImage(MagickColors.Red, 8, 8))
        {
            source.ColorSpace = ColorSpace.CMYK;
            jpeg = source.ToByteArray(MagickFormat.Jpeg);
        }

        byte[] naive;
        using (var stored = new MagickImage(jpeg))
        {
            Assert.Equal(ColorSpace.CMYK, stored.ColorSpace);
            using var pixels = stored.GetPixels();
            naive = Assert.IsType<byte[]>(pixels.ToByteArray(PixelMapping.RGBA));
        }

        var texture = StandardImageDecoder.Decode(jpeg, "art.jpg");

        Assert.True(naive[0] < 64, "the CMYK export's red is cyan's 0");
        Assert.Equal((8, 8), (texture.Width, texture.Height));
        Assert.True(texture.Pixels[0] > 200 && texture.Pixels[1] < 56 && texture.Pixels[2] < 56,
            $"decoded {texture.Pixels[0]}, {texture.Pixels[1]}, {texture.Pixels[2]}");
        Assert.Equal(255, texture.Pixels[3]);
    }

    /// <summary>
    ///     A still image larger than the DDS decoder's 4096-pixel edge is refused from its header, before a pixel is
    ///     decoded (Starfield ships a 10,500 x 12,400 TIFF); one at the limit decodes. Near miss: decoding it whole on the
    ///     single thumbnail worker, as the first route did.
    /// </summary>
    [Fact]
    public void StandardImageOverTheEdgeLimit_IsRefusedBeforeDecoding()
    {
        var refused = Assert.Throws<InvalidDataException>(() =>
            StandardImageDecoder.Decode(Bmp(StandardImageDecoder.MaximumEdge + 1), "wide.bmp"));
        var atLimit = StandardImageDecoder.Decode(Bmp(StandardImageDecoder.MaximumEdge), "wide.bmp");

        Assert.Contains("4096", refused.Message, StringComparison.Ordinal);
        Assert.Equal((4096, 1), (atLimit.Width, atLimit.Height));
    }

    private void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(_root, name), bytes);

    /// <summary>Opens the fixture directory as a source, counting payload reads per file name.</summary>
    private AssetBrowseSession Open(BethesdaGame? game, out CountingFileSystem reads)
    {
        reads = new CountingFileSystem(new LooseFileSystem(_root));
        return new AssetBrowseSession(reads, "fixture", _root, AssetTreeBuilder.Build(reads, "fixture"),
            game is { } known ? GameProfiles.For(known) : null);
    }

    /// <summary>Returns one exact builder-owned occurrence, not a reconstructed path-only node.</summary>
    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children, node => node.Name == name);

    /// <summary>
    ///     A 1 x 2, 24-bit TGA with descriptor 0 (bottom-left origin): the first stored row, red, is the BOTTOM row, so the
    ///     picture top row first is green, then red.
    /// </summary>
    private static byte[] BottomLeftTga() =>
        [0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 2, 0, 24, 0, 0, 0, 255, 0, 255, 0];

    /// <summary>One 2 x 2 FRM frame of palette index <see cref="Probe" />, the fixed header the format documents.</summary>
    private static byte[] Frm()
    {
        var header = new byte[FalloutFrmFile.HeaderLength];
        BinaryPrimitives.WriteUInt32BigEndian(header, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(8), 1);
        var frame = new byte[FalloutFrmFile.FrameHeaderLength];
        BinaryPrimitives.WriteUInt16BigEndian(frame, 2);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4), 4);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(FalloutFrmFile.FrameAreaSizePosition),
            (uint)(frame.Length + 4));
        return [.. header, .. frame, Probe, Probe, Probe, Probe];
    }

    /// <summary>A 24-bit BMP one row high and <paramref name="width" /> pixels wide (BITMAPINFOHEADER, black).</summary>
    private static byte[] Bmp(int width)
    {
        var row = (width * 3 + 3) / 4 * 4;
        var bytes = new byte[54 + row];
        "BM"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(2), (uint)bytes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(10), 54);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), 24);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(34), (uint)row);
        return bytes;
    }

    /// <summary>A RIX3 plate: magic, LE width and height, the 0x00AF word, a 6-bit palette (entry red), the indices.</summary>
    private static byte[] Rix(int width, int height, byte red, byte[] indices)
    {
        var bytes = new byte[FalloutRixImage.HeaderLength + Palette.RgbByteCount + indices.Length];
        "RIX3"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), 0x00AF);
        bytes[FalloutRixImage.HeaderLength + red * 3] = 63;
        indices.CopyTo(bytes, FalloutRixImage.HeaderLength + Palette.RgbByteCount);
        return bytes;
    }

    /// <summary>A raw 768-byte 6-bit palette whose entry <see cref="Probe" /> is the given color.</summary>
    private static byte[] Vga(byte r, byte g, byte b)
    {
        var rgb = new byte[Palette.RgbByteCount];
        rgb[Probe * 3] = r;
        rgb[Probe * 3 + 1] = g;
        rgb[Probe * 3 + 2] = b;
        return rgb;
    }

    /// <summary>A 776-byte .COL (8-bit components) whose entry <see cref="Probe" /> is the given color.</summary>
    private static byte[] Col(byte r, byte g, byte b)
    {
        var file = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteUInt32LittleEndian(file, Palette.ColFileLength);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), Palette.DaggerfallColMagic);
        file[8 + Probe * 3] = r;
        file[8 + Probe * 3 + 1] = g;
        file[8 + Probe * 3 + 2] = b;
        return file;
    }

    /// <summary>
    ///     A one-slot global.spr: the size table (one u32), then one 2 x 1 sprite whose palette entry 1 is 0x0F00 (red,
    ///     4:4:4) and whose one row spans both pixels with index 1.
    /// </summary>
    private static byte[] SpritePack()
    {
        var blob = new byte[4 + 512 + 4 + 2];
        BinaryPrimitives.WriteUInt16LittleEndian(blob, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(4 + 2), 0x0F00);
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(4 + 512), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(4 + 512 + 2), 2);
        blob[4 + 512 + 4] = 1;
        blob[4 + 512 + 5] = 1;
        var pack = new byte[4 + blob.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(pack, (uint)blob.Length);
        blob.CopyTo(pack, 4);
        return pack;
    }

    /// <summary>Resolves a message to its key, so a test can read which resource a tile states.</summary>
    private sealed class KeyCatalog : Slfx77.Multitool.Core.Localization.IStringCatalog
    {
        /// <inheritdoc />
        public System.Globalization.CultureInfo Culture => System.Globalization.CultureInfo.InvariantCulture;

        /// <inheritdoc />
        public string GetString(string key) => key;

        /// <inheritdoc />
        public string Format(string key, params object?[] arguments) => key;
    }

    /// <summary>Counts whole-file and bounded payload reads per file name over a real loose source.</summary>
    private sealed class CountingFileSystem(IGameFileSystem inner) : IGameFileSystem
    {
        private readonly Dictionary<string, int> _reads = new(StringComparer.OrdinalIgnoreCase);

        /// <inheritdoc />
        public string Label => inner.Label;

        /// <summary>The number of payload reads of the file with this name.</summary>
        internal int ReadsOf(string name) => _reads.GetValueOrDefault(name);

        /// <inheritdoc />
        public bool Exists(string path) => inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            Count(path);
            return inner.TryReadAllBytes(path);
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Count(path);
            return inner.TryReadAllBytesBounded(path, maximumBytes);
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose() => inner.Dispose();

        /// <summary>Counts one read under the path's file name.</summary>
        private void Count(string path)
        {
            var name = Path.GetFileName(path.Replace('\\', '/'));
            _reads[name] = _reads.GetValueOrDefault(name) + 1;
        }
    }
}
