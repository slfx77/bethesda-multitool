using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class OblivionPspAudioPreviewTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-psp-song-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LooseAndUmdHeadersSeparateMusicFromRenderWare(bool disc)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_root, "MUSIC", "EXPLORE")).FullName;
        File.WriteAllBytes(Path.Combine(directory, "SONG.RWS"), SongWithMetadata());
        File.WriteAllBytes(Path.Combine(directory, "SKY.RWS"), OblivionPspPlacedObjectsTestData.SkyRws());
        File.WriteAllBytes(Path.Combine(directory, "PCM.RWS"), WavWriter.BuildPcm(new byte[4], 44100, 16, 2));

        using var image = disc ? OblivionPspDiscTestData.CreateDisc(_root) : null;
        var token = TestContext.Current.CancellationToken;
        using var session = image is null ? AssetBrowseSession.OpenFolder(_root, true, token)
            : AssetBrowseSession.OpenArchive(image.Image, sniffContent: true, cancellationToken: token);
        var folder = Assert.Single(Assert.Single(session.Root.Children).Children);
        var song = Assert.Single(folder.Children, node => node.Name == "SONG.RWS");
        Assert.Equal(AssetNodeKind.Audio, song.Kind);
        Assert.Equal(AssetPreviewSurface.Audio, AssetPreviewRouting.Select(null, song, false));
        var prefix = Assert.IsType<GameFileReadResult>(session.FileSystem.TryReadPrefix(song.VirtualPath, 80));
        Assert.Equal(song.Source, prefix.Entry.Source);
        Assert.Equal(4_656_912, prefix.Entry.Size);
        Assert.Equal(80, prefix.Data.Length);
        Assert.False(Atrac3Wave.IsAtrac3(prefix.Data)); // The second, larger header window reaches fmt.
        foreach (var other in folder.Children.Where(node => node != song))
        {
            Assert.Equal(AssetNodeKind.Raw, other.Kind);
            Assert.Equal(AssetPreviewSurface.ContentProbe, AssetPreviewRouting.Select(null, other, false));
            Assert.False(AssetAudioSource.CanPlay(other));
        }
    }

    [Fact]
    public async Task SelectedMusicPreparesPcmOrReportsTheMissingDecoder()
    {
        var path = Path.Combine(_root, "TRACK.RWS");
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(path, Atrac3WaveTests.StereoSilence(), token);
        using var session = AssetBrowseSession.OpenFolder(_root, true, token);
        var song = Assert.Single(session.Root.Children);

        if (Atrac3Wave.IsDecoderAvailable)
        {
            var prepared = await AssetAudioSource.LoadAsync(session, song, token);
            Assert.True(prepared.HasValue);
            var playable = prepared.GetValueOrDefault();
            Assert.Equal((44100, 16, 2), (playable.SampleRate, playable.BitsPerSample, playable.Channels));
            Assert.Equal(1024, playable.FrameCount);
            Assert.True(playable.Riff.AsSpan(WavWriter.HeaderLength).IndexOfAnyExcept((byte)0) < 0);
        }
        else
        {
            var failure = await Assert.ThrowsAsync<InvalidDataException>(() => AssetAudioSource.LoadAsync(session, song, token));
            Assert.Equal(Atrac3Wave.MissingFfmpegMessage, failure.Message);
        }

        await File.WriteAllBytesAsync(path, OblivionPspPlacedObjectsTestData.SkyRws(), token);
        Assert.Null(await AssetAudioSource.LoadAsync(session, song, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AssetAudioSource.LoadAsync(session, song, new CancellationToken(canceled: true)));
    }

    [Fact]
    public void HigherRenderWareCopyIsNeverClassifiedByALowerMusicFile()
    {
        var higher = Directory.CreateDirectory(Path.Combine(_root, "higher"));
        var lower = Directory.CreateDirectory(Path.Combine(_root, "lower"));
        File.WriteAllBytes(Path.Combine(higher.FullName, "SHARED.RWS"), OblivionPspPlacedObjectsTestData.SkyRws());
        File.WriteAllBytes(Path.Combine(lower.FullName, "SHARED.RWS"), Atrac3WaveTests.StereoSilence());
        using var higherLayer = new LooseFileSystem(higher.FullName);
        using var lowerLayer = new LooseFileSystem(lower.FullName);
        using var fs = new LayeredGameFileSystem([higherLayer, lowerLayer]);
        var tree = AssetTreeBuilder.Build(fs, "layered", AssetTreeBuilder.HeadReader(fs), TestContext.Current.CancellationToken);
        var node = Assert.Single(tree.Children);
        Assert.Equal(higher.FullName, node.Source);
        Assert.Equal(AssetNodeKind.Raw, node.Kind);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void RwsWithoutARangeReaderUsesTheOrdinarySniffLimit(int extraBytes, bool hasHeader)
    {
        const string path = "TRACK.RWS";
        using var fs = new FakeGameFileSystem((path, AssetTreeBuilder.MaximumSniffEntryBytes + extraBytes));
        var entry = Assert.Single(fs.EnumerateFiles());
        var header = AssetTreeBuilder.HeadReader(fs)(entry);
        Assert.Equal(hasHeader, !header.IsEmpty);
    }

    private static byte[] SongWithMetadata()
    {
        var song = Atrac3WaveTests.StereoSilence();
        var bytes = new byte[4_656_912]; // Size of the largest measured shipped track.
        song.AsSpan(0, 12).CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        "JUNK"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), 128);
        song.AsSpan(12).CopyTo(bytes.AsSpan(148));
        int tail = 148 + song.Length - 12;
        "JUNK"u8.CopyTo(bytes.AsSpan(tail));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(tail + 4), bytes.Length - tail - 8);
        return bytes;
    }
}
