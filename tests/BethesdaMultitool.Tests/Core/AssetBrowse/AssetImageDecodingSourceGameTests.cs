using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The browser's decode route (<see cref="AssetImageDecoding" />, behind both the gallery
///     thumbnail and the preview pane) must resolve a classic sprite's game exactly as
///     <c>sprite render</c> does. Arena and Daggerfall share .IMG/.CIF/.RCI; the CLI tells them
///     apart by the palette files beside the source, the browser by the session's profile, and both
///     feed the one rule in <c>SpriteRenderPipeline.ResolveGame</c>.
///     <para>
///         The Daggerfall vectors fail on the old route, which never passed a game: a headerless
///         Daggerfall IMG was parsed as an Arena header (and refused), a special screen took
///         ART_PAL.COL, and an .RCI was not a supported Arena format at all.
///     </para>
/// </summary>
public sealed class AssetImageDecodingSourceGameTests : IDisposable
{
    private const byte Probe = 7;

    private static readonly byte[] Green = [0, 255, 0, 255];
    private static readonly byte[] Blue = [0, 0, 255, 255];
    private static readonly byte[] Red = [255, 0, 0, 255];

    /// <summary>FMAP_PAL.COL's probe entry, stored (221, 178, 7), as the travel map's DAC shows it.</summary>
    private static readonly byte[] FmapShown = [223, 178, 4, 255];

    /// <summary>The same entry as stored, the near miss.</summary>
    private static readonly byte[] FmapStored = [221, 178, 7, 255];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-source-game-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // ---- the Daggerfall rules reach the browser -----------------------------------------------

    [Fact]
    public void DaggerfallSession_DecodesAHeaderlessImgByItsSizeTable()
    {
        // 720 bytes is the Daggerfall headerless 9x80 size; read as an Arena header its first
        // bytes declare compression 0x07 and the old route refused the file.
        Write("TEST00I0.IMG", Filled(720));
        Write("ART_PAL.COL", Col(0, 255, 0));
        using var session = Open(BethesdaGame.Daggerfall);

        var frames = AssetImageDecoding.TryDecodeFrames(session, Node(session, "TEST00I0.IMG"));

        Assert.NotNull(frames);
        var frame = Assert.Single(frames);
        Assert.Equal((9, 80), (frame.Width, frame.Height));
        Assert.Equal(Green, frame.Rgba.AsSpan(0, 4).ToArray());
    }

    [Fact]
    public void DaggerfallSession_LightsASpecialScreenWithItsOwnPalette()
    {
        // TMAP00I0.IMG is one of the screens Daggerfall routes to MAP.PAL rather than ART_PAL.COL.
        Write("TMAP00I0.IMG", Filled(64000));
        Write("ART_PAL.COL", Col(0, 255, 0));
        Write("MAP.PAL", Vga(0, 0, 63));
        using var session = Open(BethesdaGame.Daggerfall);

        var frames = AssetImageDecoding.TryDecodeFrames(session, Node(session, "TMAP00I0.IMG"));

        Assert.NotNull(frames);
        var frame = Assert.Single(frames);
        Assert.Equal((320, 200), (frame.Width, frame.Height));
        Assert.Equal(Blue, frame.Rgba.AsSpan(0, 4).ToArray());
    }

    [Fact]
    public void DaggerfallSession_DecodesAnRciThroughTheDaggerfallReader()
    {
        // BUTTONS.RCI is headerless 32x16 records; the Arena route has no .RCI reader at all.
        Write("BUTTONS.RCI", Filled(32 * 16 * 2));
        Write("ART_PAL.COL", Col(0, 255, 0));
        using var session = Open(BethesdaGame.Daggerfall);

        var frames = AssetImageDecoding.TryDecodeFrames(session, Node(session, "BUTTONS.RCI"));

        Assert.NotNull(frames);
        Assert.Equal(new[] { "r00", "r01" }, frames.Select(frame => frame.Label));
        Assert.All(frames, frame => Assert.Equal((32, 16), (frame.Width, frame.Height)));
    }

    [Fact]
    public void DaggerfallSession_TheThumbnailAndThePreviewBothGetTheGame()
    {
        Write("TEST00I0.IMG", Filled(720));
        Write("ART_PAL.COL", Col(0, 255, 0));
        using var session = Open(BethesdaGame.Daggerfall);
        var node = Node(session, "TEST00I0.IMG");

        var thumbnail = AssetThumbnailSource.TryRender(session, node, 32, null, 1, TestContext.Current.CancellationToken);
        var preview = AssetImagePreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.True(thumbnail.HasValue);
        Assert.NotNull(preview);
        var frame = Assert.Single(preview.Frames);
        Assert.Equal((9, 80), (frame.Width, frame.Height));
    }

    [Fact]
    public void DaggerfallCfa_DecodesThroughTheSharedXnGineReader_OnBothRoutes()
    {
        // Daggerfall ships four .CFA animations (the moons, the riding view). Resolving the game
        // as Daggerfall must not lose them: the CLI used to refuse the extension outright.
        Write("MOON00I0.CFA", Cfa(0, Probe));
        Write("ART_PAL.COL", Col(0, 255, 0));
        using var session = Open(BethesdaGame.Daggerfall);

        var cli = SpriteRenderPipeline.Decode(Path.Combine(_root, "MOON00I0.CFA"), null);
        var browser = AssetImageDecoding.TryDecodeFrames(session, Node(session, "MOON00I0.CFA"));

        Assert.Equal(ClassicSpriteGame.Daggerfall, cli.Game);
        var pixels = Assert.Single(cli.Frames).Texture.Pixels;
        Assert.Equal(0, pixels[3]);
        Assert.Equal(Green, pixels.AsSpan(4, 4).ToArray());
        Assert.NotNull(browser);
        Assert.Equal(pixels, Assert.Single(browser).Rgba);
    }

    [Fact]
    public void DaggerfallSession_MatchesTheCliPixelForPixel()
    {
        Write("TMAP00I0.IMG", Filled(64000));
        Write("ART_PAL.COL", Col(0, 255, 0));
        Write("MAP.PAL", Vga(0, 0, 63));
        using var session = Open(BethesdaGame.Daggerfall);

        // The CLI sniffs ART_PAL.COL (and no PAL.COL) beside the file; the browser reads the profile.
        var cli = SpriteRenderPipeline.Decode(Path.Combine(_root, "TMAP00I0.IMG"), null);
        var browser = AssetImageDecoding.TryDecodeFrames(session, Node(session, "TMAP00I0.IMG"));

        Assert.Equal(ClassicSpriteGame.Daggerfall, cli.Game);
        Assert.NotNull(browser);
        Assert.Equal(Assert.Single(cli.Frames).Texture.Pixels, Assert.Single(browser).Rgba);
    }

    [Fact]
    public void DaggerfallSession_LightsAnFmapThroughTheTravelMapsDac()
    {
        // An FMAP*.IMG region picture names FMAP_PAL.COL, which FALL.EXE's travel map shifts right by 2 into the DAC
        // (sub_CD367): a stored (221, 178, 7) shows (223, 178, 4), its components' low two bits dropped and the 6-bit
        // values promoted (near miss: the stored bytes, the decode of every other .COL). Both routes agree.
        Write("FMAP0I05.IMG", Filled(64000));
        Write("ART_PAL.COL", Col(0, 255, 0));
        Write("FMAP_PAL.COL", Col(221, 178, 7));
        using var session = Open(BethesdaGame.Daggerfall);

        var browser = AssetImageDecoding.TryDecodeFrames(session, Node(session, "FMAP0I05.IMG"));
        var cli = SpriteRenderPipeline.Decode(Path.Combine(_root, "FMAP0I05.IMG"), null);

        Assert.NotNull(browser);
        var frame = Assert.Single(browser);
        Assert.Equal((320, 200), (frame.Width, frame.Height));
        Assert.Equal(FmapShown, frame.Rgba.AsSpan(0, 4).ToArray());
        Assert.NotEqual(FmapStored, frame.Rgba.AsSpan(0, 4).ToArray());
        Assert.Equal(ClassicSpriteGame.Daggerfall, cli.Game);
        Assert.Equal(Assert.Single(cli.Frames).Texture.Pixels, frame.Rgba);
    }

    // ---- controls -----------------------------------------------------------------------------

    [Fact]
    public void ArenaFiles_DecodeIdenticallyWithTheArenaProfile_WithoutAProfile_AndWithoutAHint()
    {
        var image = ArenaImg(2, 1, [0, Probe]);
        Write("FLAT.IMG", image);
        Write("PAL.COL", Col(255, 0, 0));

        using var arena = Open(BethesdaGame.Arena);
        var withProfile = AssetImageDecoding.TryDecodeFrames(arena, Node(arena, "FLAT.IMG"));
        using var plain = Open(null);
        var withoutProfile = AssetImageDecoding.TryDecodeFrames(plain, Node(plain, "FLAT.IMG"));
        var direct = SpriteRenderPipeline.DecodeBytes(
            image, "FLAT.IMG", name => name.Equals("PAL.COL", StringComparison.OrdinalIgnoreCase) ? Col(255, 0, 0) : null);

        Assert.NotNull(withProfile);
        Assert.NotNull(withoutProfile);
        var expected = Assert.Single(direct.Frames).Texture.Pixels;
        Assert.Equal(Red, expected.AsSpan(4, 4).ToArray());
        Assert.Equal(expected, Assert.Single(withProfile).Rgba);
        Assert.Equal(expected, Assert.Single(withoutProfile).Rgba);
        Assert.Equal(ClassicSpriteGame.Arena, direct.Game);
    }

    [Fact]
    public void ResolveGame_TheSourceSettlesOnlyWhatTheNameLeavesOpen()
    {
        var asked = 0;
        bool SourceIsDaggerfall()
        {
            asked++;
            return true;
        }

        Assert.Equal(ClassicSpriteGame.Daggerfall, SpriteRenderPipeline.ResolveGame(ClassicSpriteGame.Auto, "X.IMG", SourceIsDaggerfall));
        Assert.Equal(ClassicSpriteGame.Daggerfall, SpriteRenderPipeline.ResolveGame(ClassicSpriteGame.Auto, "X.RCI", SourceIsDaggerfall));
        Assert.Equal(ClassicSpriteGame.Daggerfall, SpriteRenderPipeline.ResolveGame(ClassicSpriteGame.Auto, "SKY03.DAT", SourceIsDaggerfall));
        Assert.Equal(3, asked);

        // A name that belongs to one game decides alone, and an explicit choice overrides both.
        Assert.Equal(ClassicSpriteGame.Fallout, SpriteRenderPipeline.ResolveGame(ClassicSpriteGame.Auto, "ART.FRM", SourceIsDaggerfall));
        Assert.Equal(ClassicSpriteGame.Redguard, SpriteRenderPipeline.ResolveGame(ClassicSpriteGame.Auto, "MENU.GXA", SourceIsDaggerfall));
        Assert.Equal(ClassicSpriteGame.Battlespire, SpriteRenderPipeline.ResolveGame(ClassicSpriteGame.Auto, "A.BSI", SourceIsDaggerfall));
        Assert.Equal(ClassicSpriteGame.Arena, SpriteRenderPipeline.ResolveGame(ClassicSpriteGame.Arena, "X.IMG", SourceIsDaggerfall));
        Assert.Equal(3, asked);

        Assert.Equal(ClassicSpriteGame.Arena, SpriteRenderPipeline.ResolveGame(ClassicSpriteGame.Auto, "X.IMG", () => false));
    }

    [Theory]
    [InlineData(BethesdaGame.Daggerfall, ClassicSpriteGame.Daggerfall)]
    [InlineData(BethesdaGame.Arena, ClassicSpriteGame.Arena)]
    [InlineData(BethesdaGame.Battlespire, ClassicSpriteGame.Auto)]
    [InlineData(BethesdaGame.Redguard, ClassicSpriteGame.Auto)]
    [InlineData(BethesdaGame.Fallout1, ClassicSpriteGame.Auto)]
    [InlineData(BethesdaGame.FalloutTactics, ClassicSpriteGame.Auto)]
    internal void SpriteSourceGame_MapsOnlyTheTwoGamesThatShareExtensions(BethesdaGame game, ClassicSpriteGame expected)
    {
        Assert.Equal(expected, AssetImageDecoding.SpriteSourceGame(GameProfiles.For(game)));
    }

    [Fact]
    public void SpriteSourceGame_IsAutoWhenTheSourceWasNotRecognised()
    {
        Assert.Equal(ClassicSpriteGame.Auto, AssetImageDecoding.SpriteSourceGame(null));
    }

    // ---- fixtures -----------------------------------------------------------------------------

    private void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(_root, name), bytes);

    private AssetBrowseSession Open(BethesdaGame? game)
    {
        var fileSystem = new LooseFileSystem(_root);
        return new AssetBrowseSession(
            fileSystem, "fixture", _root, AssetTreeBuilder.Build(fileSystem, "fixture"),
            game is { } known ? GameProfiles.For(known) : null);
    }

    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children, node => node.Name == name);

    /// <summary><paramref name="length" /> bytes of palette index <see cref="Probe" />.</summary>
    private static byte[] Filled(int length)
    {
        var bytes = new byte[length];
        Array.Fill(bytes, Probe);
        return bytes;
    }

    /// <summary>A 776-byte .COL (8-bit components) whose entry <see cref="Probe" /> is the given colour.</summary>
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

    /// <summary>A raw 768-byte 6-bit palette (MAP.PAL's form) whose entry <see cref="Probe" /> is the given colour.</summary>
    private static byte[] Vga(byte r, byte g, byte b)
    {
        var rgb = new byte[Palette.RgbByteCount];
        rgb[Probe * 3] = r;
        rgb[Probe * 3 + 1] = g;
        rgb[Probe * 3 + 2] = b;
        return rgb;
    }

    /// <summary>A headered, uncompressed Arena .IMG.</summary>
    private static byte[] ArenaImg(int width, int height, byte[] pixels)
    {
        var header = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), (ushort)pixels.Length);
        return [.. header, .. pixels];
    }

    /// <summary>A one-frame, 8-bit, one-row .CFA holding exactly <paramref name="indices" />.</summary>
    private static byte[] Cfa(params byte[] indices)
    {
        const int headerSize = 76;
        var file = new byte[headerSize];
        BinaryPrimitives.WriteUInt16LittleEndian(file, (ushort)indices.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), (ushort)indices.Length);
        file[10] = 8;
        file[11] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), headerSize);
        return [.. file, (byte)(indices.Length - 1), .. indices];
    }
}
