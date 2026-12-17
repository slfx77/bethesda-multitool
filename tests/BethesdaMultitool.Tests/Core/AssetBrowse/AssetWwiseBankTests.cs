using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Starfield's sound banks in Explore &gt; Assets: which <c>.bnk</c> the tree offers as a container, and the sounds
///     of a bank copied out of its archive, as Explore copies one before it opens (every input hand-built,
///     <see cref="WwiseBankBytes" /> and <see cref="WwiseFixture" />).
/// </summary>
public sealed class AssetWwiseBankTests : IDisposable
{
    private readonly string _game = Directory.CreateTempSubdirectory("bmt-wwise-bank-game-").FullName;
    private readonly string _staging = Directory.CreateTempSubdirectory("bmt-wwise-bank-copy-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_game, true);
        Directory.Delete(_staging, true);
    }

    /// <summary>
    ///     A bank whose second chunk is its media index is a container, whatever the case of its name; a bank of events
    ///     alone stays a plain file, and so does every bank when the tree reads no heads.
    /// </summary>
    [Fact]
    public void ABankIsAContainerOnlyWhenItEmbedsMedia()
    {
        Assert.Equal(AssetNodeKind.Archive, Leaf(@"sound\soundbanks\2858723854.bnk", WwiseBankBytes.TwoMedia, true));
        Assert.Equal(AssetNodeKind.Archive, Leaf(@"sound\soundbanks\2858723854.BNK", WwiseBankBytes.TwoMedia, true));
        Assert.Equal(AssetNodeKind.Raw, Leaf(@"sound\soundbanks\2344192837.bnk", WwiseBankBytes.EventsOnly, true));
        Assert.Equal(AssetNodeKind.Raw, Leaf(@"sound\soundbanks\2858723854.bnk", WwiseBankBytes.TwoMedia, false));
    }

    /// <summary>
    ///     The copy sits in a temporary folder with no program above it. Without its origin the Vorbis sound says the
    ///     program was not found; with it the program above the archive the bank came from decodes it. A PCM sound
    ///     needs no program, and plugin data is no sound.
    /// </summary>
    /// <returns>A task that completes when the sounds were loaded.</returns>
    [Fact]
    public async Task ABankCopiedOutOfItsArchiveFindsTheProgramAboveTheArchive()
    {
        var token = TestContext.Current.CancellationToken;
        var data = Directory.CreateDirectory(Path.Combine(_game, "Data")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(_game, "Starfield.exe"), WwiseFixture.Program(), token);
        var vorbis = WwiseFixture.Vorbis(2, 2_076, 100, [0], [1], [1], [0]);
        var pcm = WwiseFixture.Pcm(1, 48_000, 50);
        var bank = Path.Combine(_staging, "2858723854.bnk");
        await File.WriteAllBytesAsync(bank, WwiseBankBytes.Bank(WwiseBankBytes.Header(),
            WwiseBankBytes.Chunk("DIDX", [
                .. WwiseBankBytes.Entry(11, 0, vorbis.Length),
                .. WwiseBankBytes.Entry(12, vorbis.Length, pcm.Length),
                .. WwiseBankBytes.Entry(13, vorbis.Length + pcm.Length, WwiseBankBytes.PluginData.Length)
            ]),
            WwiseBankBytes.Chunk("DATA", [.. vorbis, .. pcm, .. WwiseBankBytes.PluginData])), token);
        var origin = NestedArchiveLabel.Format(Path.Combine(data, "Starfield - WwiseSoundsPatch.ba2"),
            "sound/soundbanks/2858723854.bnk");
        var plan = new ExploreSourcePlan(bank, bank, ExploreAssetSourceKind.Archive, null, AnalysisFileType.Unknown,
            []);

        await using (var copy = BethesdaBrowseSource.Open(plan, sniffContent: true, cancellationToken: token))
        {
            var nodes = Nodes(copy.Session);
            Assert.Null(copy.Session.Origin);
            var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
                AssetAudioSource.LoadAsync(copy.Session, nodes["11.wem"], token));
            Assert.Contains("Starfield.exe, which was not found", error.Message, StringComparison.Ordinal);
            var sound = Assert.NotNull(await AssetAudioSource.LoadAsync(copy.Session, nodes["12.wem"], token));
            Assert.Equal((48_000, 1, 50), (sound.SampleRate, sound.Channels, sound.FrameCount));
            Assert.Null(await AssetAudioSource.LoadAsync(copy.Session, nodes["13.wem"], token));
        }

        await using var traced = BethesdaBrowseSource.Open(plan with { Origin = origin }, sniffContent: true,
            cancellationToken: token);
        Assert.Equal(origin, traced.Session.Origin);
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode Vorbis.");
        var decoded = Assert.NotNull(await AssetAudioSource.LoadAsync(traced.Session, Nodes(traced.Session)["11.wem"],
            token));
        Assert.Equal((48_000, 2, 2_076), (decoded.SampleRate, decoded.Channels, decoded.FrameCount));
    }

    private static AssetNodeKind Leaf(string path, byte[] bytes, bool readHeads)
    {
        var reader = readHeads ? (Func<GameFileEntry, ReadOnlyMemory<byte>>)(_ => bytes) : null;
        return AssetTreeBuilder.CreateLeaf(new GameFileEntry(path, bytes.Length, "Starfield - WwiseSounds02.ba2"),
            path, reader, TestContext.Current.CancellationToken).Kind;
    }

    private static Dictionary<string, AssetNode> Nodes(AssetBrowseSession session)
    {
        Assert.All(session.Root.Children, static node => Assert.Equal(AssetNodeKind.Audio, node.Kind));
        return session.Root.Children.ToDictionary(static node => node.Name, StringComparer.Ordinal);
    }
}
