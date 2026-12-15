using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Starfield's Wwise sounds (<c>.wem</c>) in Explore &gt; Assets: listed as sound, offered to the player and
///     decoded by the route the player and the export take (every input hand-built, <see cref="WwiseFixture" />).
/// </summary>
public sealed class AssetWwiseAudioTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-wwise-assets-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>The extension is a sound the browser hands to its player; it was listed as Other before.</summary>
    [Fact]
    public void AWemIsAPlayableSound()
    {
        Assert.Equal(AssetNodeKind.Audio, AssetTreeBuilder.ClassifyExtension("0000487F.WEM"));
        Assert.True(AssetAudioSource.CanPlay(new AssetNode("x.wem", "x.wem", AssetNodeKind.Audio, 1)));
    }

    /// <summary>
    ///     A PCM sound plays from its samples alone. A Vorbis one finds the program above the folder it was opened
    ///     from and plays at its own rate, channels and frames. The synchronous route, which cannot wait for FFmpeg,
    ///     hands over neither, and a file of another kind under the name is not a sound.
    /// </summary>
    [Fact]
    public async Task SelectedSoundsAreDecodedForThePlayer()
    {
        var token = TestContext.Current.CancellationToken;
        var data = Directory.CreateDirectory(Path.Combine(_folder, "Data")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(_folder, "Starfield.exe"), WwiseFixture.Program(), token);
        await File.WriteAllBytesAsync(Path.Combine(data, "pcm.wem"), WwiseFixture.Pcm(2, 44_100, 50), token);
        await File.WriteAllBytesAsync(Path.Combine(data, "vorbis.wem"),
            WwiseFixture.Vorbis(2, 2_076, 100, [0], [1], [1], [0]), token);
        await File.WriteAllBytesAsync(Path.Combine(data, "other.wem"), new byte[100], token);
        using var session = AssetBrowseSession.OpenFolder(data, true, token);
        var nodes = session.Root.Children.ToDictionary(static node => node.Name, StringComparer.Ordinal);

        Assert.All(nodes.Values, static node => Assert.True(AssetAudioSource.CanPlay(node)));
        Assert.All(nodes.Values, node => Assert.Null(AssetAudioSource.TryLoad(session, node, token)));
        Assert.Null(await AssetAudioSource.LoadAsync(session, nodes["other.wem"], token));

        var pcm = Assert.NotNull(await AssetAudioSource.LoadAsync(session, nodes["pcm.wem"], token));
        Assert.Equal((44_100, 16, 2, 50), (pcm.SampleRate, pcm.BitsPerSample, pcm.Channels, pcm.FrameCount));
        Assert.Equal(WwiseFixture.PcmData(100), pcm.Riff[44..]);

        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode Vorbis.");
        var vorbis = Assert.NotNull(await AssetAudioSource.LoadAsync(session, nodes["vorbis.wem"], token));
        Assert.Equal((48_000, 16, 2, 2_076),
            (vorbis.SampleRate, vorbis.BitsPerSample, vorbis.Channels, vorbis.FrameCount));
    }

    /// <summary>Without the game's program the pane gets the reason, which names the file it needs.</summary>
    [Fact]
    public async Task AVorbisSoundWithoutTheProgramSaysWhatIsMissing()
    {
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(_folder, "x.wem"), WwiseFixture.Vorbis(1, 576, 0, [0], [1]), token);
        using var session = AssetBrowseSession.OpenFolder(_folder, true, token);

        var refused = await Assert.ThrowsAsync<InvalidDataException>(() =>
            AssetAudioSource.LoadAsync(session, Assert.Single(session.Root.Children), token));

        Assert.Contains("Starfield.exe", refused.Message, StringComparison.Ordinal);
    }
}
