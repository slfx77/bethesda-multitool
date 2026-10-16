using System.IO.Compression;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Smacker;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The browser's player and the gallery's poster show a Smacker movie as the player of the install its source leads
///     to shows it, through the one routing and the one expansion. The source is a real loose folder laid out as the
///     retail Redguard build: a Disc 2 folder holding a 4x4 Y-interlaced (header 2) movie of orange rows whose palette
///     entry 0 is teal, beside a Disc 1 folder whose extracted install carries a SYSTEM.INI. SMK_interlace 1 shows orange
///     rows over teal lines (palette entry 0), 0 shows every row orange; and the poster identity carries the resolved mode,
///     so changing the setting is a new entry and changing it back hits the first. The stored discs alone (PKZIP
///     archives standing in for the images, opened as the browser opens a disc image) name their own game: the Play disc
///     takes RG.EXE's missing-key default and the Battlespire CD GAME.EXE's rule, both line-doubling a header-2 movie the
///     header rule would show with lines; and the preview's status states the decision.
/// </summary>
public sealed class SmackerPresentationSourceRoutingTests : IDisposable
{
    private static readonly byte[] Orange = [63, 16, 0];
    private static readonly byte[] Teal = [0, 32, 48];
    private static readonly byte[] OrangeRgba = [0xFF, 0x41, 0x00, 0xFF];
    private static readonly byte[] TealRgba = [0x00, 0x82, 0xC3, 0xFF];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-smk-source-").FullName;

    private string Build => Path.Combine(_root, "build");

    private string Install => Path.Combine(Build, "Disc 1 (Install)", "extracted");

    private string Disc => Path.Combine(Build, "Disc 2 (Play)");

    /// <summary>Deletes only this test's temporary directory.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>The preview routes the Disc 2 movie to Disc 1's install and plays what its SYSTEM.INI selects.</summary>
    /// <param name="smkInterlace">The install's SMK_interlace.</param>
    /// <param name="blackLines">Whether the frame shows the black-line layout rather than the line-doubled one.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task PreviewPlaysTheInstallsSetting(int smkInterlace, bool blackLines)
    {
        Lay(smkInterlace);
        using var session = Open(out var node);
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), TestContext.Current.CancellationToken);

        await using var prepared = await FlicPreviewPreparation.OpenAsync(browser.Current!, node,
            TestContext.Current.CancellationToken);

        Assert.Equal(SmackerPlayer.Redguard, prepared.SmackerPlayback.Player);
        Assert.Equal(Path.Combine(Install, RedguardSystemIni.FileName), prepared.SmackerPlayback.SystemIniPath);
        Assert.NotNull(prepared.SmackerPresentation);
        Assert.Equal(blackLines ? SmackerDisplayMode.BlackLineInterlaced : SmackerDisplayMode.LineDoubled,
            prepared.SmackerPresentation.Mode);
        var decoded = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
        await using var frame = Assert.IsType<DecodedVideoSample>(
            await decoded.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal((4, 8), (frame.Image.Width, frame.Image.Height));
        Assert.Equal(blackLines ? Interlaced() : Doubled(), frame.Image.Pixels.ToArray());
        Assert.Equal(" \u00B7 " + prepared.SmackerPresentation.StatusLabel, prepared.PresentationStatus);
        Assert.Contains("SMK_interlace = " + smkInterlace + " (stored word " + smkInterlace + ") in " +
            Path.Combine(Install, RedguardSystemIni.FileName), prepared.PresentationStatus, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A stored disc opened alone names its own game, in the preview and in the poster alike: the Play disc image
    ///     (Intro.SMK and FindRedguard.exe at its root, no install beside it) plays line-doubled under RG.EXE's
    ///     missing-key default, and the status says the SYSTEM.INI was not found; the Battlespire CD image (the batspire
    ///     install in it) plays line-doubled under GAME.EXE. The header rule both took before shows lines (teal) instead.
    /// </summary>
    /// <param name="playDisc">The Play disc image, else the Battlespire CD image.</param>
    /// <param name="player">The player the image's own entries name.</param>
    /// <param name="stated">Words the preview's status must hold.</param>
    [Theory]
    [InlineData(true, SmackerPlayer.Redguard, "line-doubled: Redguard's RG.EXE, not found: RG.EXE missing-key default 0")]
    [InlineData(false, SmackerPlayer.Battlespire, "line-doubled: Battlespire's GAME.EXE")]
    internal async Task AStoredDiscAloneNamesItsGame(bool playDisc, SmackerPlayer player, string stated)
    {
        var image = DiscImage(playDisc);
        using var session = AssetBrowseSession.OpenArchive(image);
        var node = Find(session.Root, playDisc ? "Intro.smk" : "CHOP2.SMK");
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), TestContext.Current.CancellationToken);

        await using var prepared = await FlicPreviewPreparation.OpenAsync(browser.Current!, node,
            TestContext.Current.CancellationToken);

        Assert.Equal(player, prepared.SmackerPlayback.Player);
        Assert.Contains(stated, prepared.PresentationStatus, StringComparison.Ordinal);
        var decoded = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
        await using var frame = Assert.IsType<DecodedVideoSample>(
            await decoded.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(Doubled(), frame.Image.Pixels.ToArray());
        var poster = VideoPosterProducer.Uncached.TryRender(session, node, 8, 1, TestContext.Current.CancellationToken);
        Assert.Equal(Doubled(), Assert.NotNull(poster.Thumbnail).Rgba);
    }

    /// <summary>The gallery's poster takes the same route and the same rows as the preview.</summary>
    /// <param name="smkInterlace">The install's SMK_interlace.</param>
    /// <param name="blackLines">Whether the poster shows the black-line layout rather than the line-doubled one.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void PosterShowsTheInstallsSetting(int smkInterlace, bool blackLines)
    {
        Lay(smkInterlace);
        using var session = Open(out var node);

        var poster = VideoPosterProducer.Uncached.TryRender(session, node, 8, 1, TestContext.Current.CancellationToken);

        Assert.Equal(blackLines ? Interlaced() : Doubled(), Assert.NotNull(poster.Thumbnail).Rgba);
        Assert.Equal(new AssetImageInfo(4, 8, 1), poster.ImageInfo);
    }

    /// <summary>
    ///     The poster identity carries the resolved mode and the setting: under 1 the poster is stored, a second visit hits
    ///     it; switching the install to 0 is a miss with the line-doubled poster (keyed by bytes and path alone, the old
    ///     poster would have been handed back); switching back to 1 hits the first entry again.
    /// </summary>
    [Fact]
    public void ChangingTheSettingIsANewPosterEntry()
    {
        Lay(1);
        var producer = new VideoPosterProducer(new ApplicationThumbnailCache("BmtSmackerPosterTests",
            Path.Combine(_root, "pixels")), new VideoPosterDescriptionStore(Path.Combine(_root, "descriptions")));

        var first = Render(producer);
        var again = Render(producer);
        WriteSystemIni(0);
        var doubled = Render(producer);
        WriteSystemIni(1);
        var back = Render(producer);

        Assert.False(first.CacheHit);
        Assert.True(again.CacheHit);
        Assert.False(doubled.CacheHit);
        Assert.True(back.CacheHit);
        Assert.Equal(Interlaced(), Assert.NotNull(first.Thumbnail).Rgba);
        Assert.Equal(Doubled(), Assert.NotNull(doubled.Thumbnail).Rgba);
        Assert.Equal(Interlaced(), Assert.NotNull(back.Thumbnail).Rgba);
    }

    /// <summary>
    ///     The identity a Smacker poster carries is the recipe with the resolved presentation; a FLIC's carries none, so
    ///     a movie of another format keys exactly as before the Smacker rule existed beside it.
    /// </summary>
    [Fact]
    public void OnlyASmackerPostersRecipeCarriesAPresentation()
    {
        var presentation = SmackerPresentation.Resolve(SmackerPlayback.Format, SmackerFile.FlagYInterlaced);

        var smacker = VideoPosterProducer.RecipeFor(FlicPlayback.Format, presentation);
        var flic = VideoPosterProducer.RecipeFor(FlicPlayback.Format, null);

        Assert.StartsWith("bmt-video-poster/v4;", VideoPosterProducer.Recipe, StringComparison.Ordinal);
        Assert.EndsWith(";" + presentation.Identity, smacker, StringComparison.Ordinal);
        Assert.EndsWith(";flic-playback=format", flic, StringComparison.Ordinal);
    }

    /// <summary>Lays the build out: the movie on Disc 2 and Disc 1's extracted install with its SYSTEM.INI.</summary>
    private void Lay(int smkInterlace)
    {
        Directory.CreateDirectory(Install);
        File.WriteAllText(Path.Combine(Install, "WORLD.INI"), string.Empty);
        File.WriteAllText(Path.Combine(Install, "ENGLISH.RTX"), string.Empty);
        WriteSystemIni(smkInterlace);
        Directory.CreateDirectory(Disc);
        SmackerFixtureFrame[] frames = [new(Orange, null, Teal)];
        File.WriteAllBytes(Path.Combine(Disc, "SCENE.SMK"),
            SmackerMediaFixture.Create(frames, 0, flags: SmackerFile.FlagYInterlaced));
    }

    /// <summary>Writes the install's SYSTEM.INI with one SMK_interlace value, as the retail file spells the key.</summary>
    private void WriteSystemIni(int smkInterlace) =>
        File.WriteAllText(Path.Combine(Install, RedguardSystemIni.FileName),
            "[screen]\r\ncandle_mode=2\r\nsmk_interlace=" + smkInterlace + "\r\n\r\n[system]\r\nrtx_filename=ENGLISH.RTX\r\n");

    /// <summary>Opens the Disc 2 folder as a plain folder source, as the browser opens a disc folder, and finds the movie.</summary>
    private AssetBrowseSession Open(out AssetNode node)
    {
        var files = new LooseFileSystem(Disc);
        var session = new AssetBrowseSession(files, "Disc 2 (Play)", Disc, AssetTreeBuilder.Build(files, "Disc 2 (Play)"));
        node = Assert.Single(session.Root.Children, static child => child.Name == "SCENE.SMK");
        return session;
    }

    /// <summary>
    ///     A PKZIP archive standing for a stored disc, two folders below this test's root (so the search beside it stays
    ///     inside it): the Play disc (Intro.smk, a header-2 movie of orange rows over a teal entry 0, and FindRedguard.exe
    ///     at its root), or the Battlespire CD (the batspire install's two archives and the same movie as videos/CHOP2.SMK).
    /// </summary>
    private string DiscImage(bool playDisc)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "media", playDisc ? "play" : "battlespire")).FullName;
        var path = Path.Combine(folder, playDisc ? "PLAY.zip" : "BATTLESPIRE.zip");
        SmackerFixtureFrame[] frames = [new(Orange, null, Teal)];
        var movie = SmackerMediaFixture.Create(frames, 0, flags: SmackerFile.FlagYInterlaced);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        if (playDisc)
        {
            Entry(zip, "Intro.smk", movie);
            Entry(zip, "FindRedguard.exe", []);
        }
        else
        {
            Entry(zip, "batspire/GAMEDATA/3D.BS6", []);
            Entry(zip, "batspire/GAMEDATA/BSI.BSA", []);
            Entry(zip, "videos/CHOP2.SMK", movie);
        }

        return path;
    }

    /// <summary>Writes one entry of an archive being created.</summary>
    private static void Entry(ZipArchive zip, string name, byte[] data)
    {
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(data);
    }

    /// <summary>The leaf named <paramref name="name" /> anywhere in a source's tree.</summary>
    private static AssetNode Find(AssetNode root, string name)
    {
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Kind != AssetNodeKind.Folder && node.Name.Equals(name, StringComparison.Ordinal))
            {
                return node;
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        throw new InvalidOperationException(name + " is not in the source.");
    }

    /// <summary>Renders the movie's tile from a freshly opened source, as a reopened browser does.</summary>
    private AssetThumbnailResult Render(VideoPosterProducer producer)
    {
        using var session = Open(out var node);
        return producer.TryRender(session, node, 8, 1, TestContext.Current.CancellationToken);
    }

    /// <summary>Four orange rows, each over a row of palette entry 0 (teal).</summary>
    private static byte[] Interlaced() => Rows(OrangeRgba, TealRgba);

    /// <summary>Eight orange rows.</summary>
    private static byte[] Doubled() => Rows(OrangeRgba, OrangeRgba);

    /// <summary>A 4x8 frame whose even rows are <paramref name="even" /> and odd rows <paramref name="odd" />.</summary>
    private static byte[] Rows(byte[] even, byte[] odd)
    {
        var rgba = new byte[4 * 8 * 4];
        for (var pixel = 0; pixel < 4 * 8; pixel++)
        {
            (pixel / 4 % 2 == 0 ? even : odd).AsSpan().CopyTo(rgba.AsSpan(pixel * 4));
        }

        return rgba;
    }
}
