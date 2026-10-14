using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The browser's player and the gallery's poster draw a FLIC as the player of the game its source declares: a movie
///     at the root of a source that declares Arena takes Arena's repeat-pair fill, and the same movie below the root (the
///     Arena CD's bundled demos sit there), or in a Daggerfall, Battlespire or unrecognized source, takes the format's.
///     Each source is a real loose directory holding <see cref="FlicPairFillFixture" />, whose frame 1 tells the two
///     playbacks apart.
/// </summary>
public sealed class FlicPlaybackSourceRoutingTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-flic-playback-").FullName;

    /// <summary>Deletes only this test's temporary directory.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>The player's frames follow the source's game and the movie's place in it.</summary>
    /// <param name="game">The game the source declares; <see cref="BethesdaGame.Unknown" /> declares none.</param>
    /// <param name="nested">Whether the movie sits below the source's root.</param>
    /// <param name="arenaFill">Whether frame 1 shows Arena's fill rather than the format's.</param>
    [Theory]
    [InlineData(BethesdaGame.Arena, false, true)]
    [InlineData(BethesdaGame.Arena, true, false)]
    [InlineData(BethesdaGame.Daggerfall, false, false)]
    [InlineData(BethesdaGame.Battlespire, false, false)]
    [InlineData(BethesdaGame.Unknown, false, false)]
    public async Task PreviewDrawsTheSourcesPlayer(BethesdaGame game, bool nested, bool arenaFill)
    {
        // Disposed in reverse: the sample, the preparation, then the browser, which retires the source and its session.
        using var session = Open(game, nested, out var node);
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), TestContext.Current.CancellationToken);
        await using var prepared = await FlicPreviewPreparation.OpenAsync(browser.Current!, node,
            TestContext.Current.CancellationToken);

        Assert.Equal(arenaFill ? FlicPlayback.ArenaAcd : FlicPlayback.Format, prepared.Playback);
        Assert.Null(prepared.StrictDeclineReason);
        var decoded = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
        await using (var first = Assert.IsType<DecodedVideoSample>(
                         await decoded.ReadVideoAsync(TestContext.Current.CancellationToken)))
        {
            Assert.Equal(FlicPairFillFixture.Frame0(), first.Image.Pixels.ToArray());
        }

        await using var second = Assert.IsType<DecodedVideoSample>(
            await decoded.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(arenaFill ? FlicPairFillFixture.ArenaFrame1() : FlicPairFillFixture.FormatFrame1(),
            second.Image.Pixels.ToArray());
    }

    /// <summary>The gallery's poster, frame 1 of the one-second movie, takes the same player as the browser's.</summary>
    /// <param name="game">The game the source declares; <see cref="BethesdaGame.Unknown" /> declares none.</param>
    /// <param name="nested">Whether the movie sits below the source's root.</param>
    /// <param name="arenaFill">Whether the poster shows Arena's fill rather than the format's.</param>
    [Theory]
    [InlineData(BethesdaGame.Arena, false, true)]
    [InlineData(BethesdaGame.Arena, true, false)]
    [InlineData(BethesdaGame.Daggerfall, false, false)]
    [InlineData(BethesdaGame.Battlespire, false, false)]
    [InlineData(BethesdaGame.Unknown, false, false)]
    public void PosterDrawsTheSourcesPlayer(BethesdaGame game, bool nested, bool arenaFill)
    {
        using var session = Open(game, nested, out var node);

        var poster = VideoPosterProducer.Uncached.TryRender(session, node, 4, 1, TestContext.Current.CancellationToken);

        Assert.Equal(arenaFill ? FlicPairFillFixture.ArenaFrame1() : FlicPairFillFixture.FormatFrame1(),
            Assert.NotNull(poster.Thumbnail).Rgba);
    }

    /// <summary>
    ///     Writes the fixture as PAIR.FLC at the root of a fresh directory, or under DEMOS, and opens the directory as a
    ///     session declaring <paramref name="game" />.
    /// </summary>
    private AssetBrowseSession Open(BethesdaGame game, bool nested, out AssetNode node)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_root, "source")).FullName;
        var folder = nested ? Directory.CreateDirectory(Path.Combine(directory, "DEMOS")).FullName : directory;
        File.WriteAllBytes(Path.Combine(folder, "PAIR.FLC"), FlicPairFillFixture.Create());
        var files = new LooseFileSystem(directory);
        var session = new AssetBrowseSession(files, "synthetic", directory, AssetTreeBuilder.Build(files, "synthetic"),
            game == BethesdaGame.Unknown ? null : GameProfiles.For(game));
        var parent = nested ? Assert.Single(session.Root.Children, static child => child.Name == "DEMOS") : session.Root;
        node = Assert.Single(parent.Children, static child => child.Name == "PAIR.FLC");
        return session;
    }
}
