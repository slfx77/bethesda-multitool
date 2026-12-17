using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Media.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Opt-in checks of the six PSP music folders through Explore and the shipped audio decoder.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspRwsMusicRetailTests
{
    [Theory]
    [InlineData("2006-6-9", 5, 0)]
    [InlineData("2006-11-21", 7, 0)]
    [InlineData("2007-1-11", 7, 0)]
    [InlineData("2007-1-31", 7, 0)]
    [InlineData("2007-2-1", 7, 0)]
    [InlineData("2007-4-27", 29, 2)]
    public async Task EachMusicFolderClassifiesEveryTrack(string build, int count, int overFourMiB)
    {
        var directory = MusicDirectory(build);
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenFolder(directory, sniffContent: true, cancellationToken: token);
        var tracks = Tracks(session.Root).ToArray();
        Assert.Equal(count, tracks.Length);
        Assert.Equal(overFourMiB, tracks.Count(track => track.Size > 4 * 1024 * 1024));

        var onDisc = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path).Equals(".rws", StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetRelativePath(directory, path).Replace('\\', '/'))
            .Order(StringComparer.OrdinalIgnoreCase);
        var inExplore = tracks.Select(track => track.VirtualPath.Replace('\\', '/')).Order(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(onDisc, inExplore, StringComparer.OrdinalIgnoreCase);

        foreach (var track in tracks)
        {
            Assert.Equal(AssetNodeKind.Audio, track.Kind);
            Assert.True(AssetAudioSource.CanPlay(track), track.VirtualPath);
            Assert.Equal(AssetPreviewSurface.Audio, AssetPreviewRouting.Select(null, track, nativeDocumentAvailable: true));
            using var source = File.OpenRead(Path.Combine(directory, track.VirtualPath.Replace('\\', '/')));
            var header = await WaveContainerReader.ReadAsync(source, source.Length, token);
            Assert.Equal((0x0270, 2, 44_100, 384),
                ((int)header.FormatTag, (int)header.Channels, header.SampleRate, (int)header.BlockAlign));
        }
    }

    [Fact]
    public async Task AudioDecodeWritesTheTitleAsStereoPcm()
    {
        var directory = MusicDirectory("2006-11-21");
        Assert.SkipWhen(!Atrac3Wave.IsDecoderAvailable, "The ATRAC3 decode requires FFmpeg.");
        var token = TestContext.Current.CancellationToken;
        using var output = new CliExeRunner.TempDirectory();
        var source = Path.Combine(directory, "MUSTITLE.RWS");
        var run = await CliExeRunner.RunAsync(["audio", "decode", source, "-o", output.Path], token);
        Assert.True(run.ExitCode == 0, run.Describe());

        using var wave = File.OpenRead(Path.Combine(output.Path, "MUSTITLE.wav"));
        // The source fact gives 110.942 s. FFmpeg 9.1 independently emitted 4,893,696 frames (110.968 s).
        await AssertStereoPcmAsync(wave, 4_892_544, token);
    }

    [Theory]
    [InlineData("ATMOSPHERE_03.RWS", 11_438_209)]
    [InlineData("ATMOSPHERE_04.RWS", 12_416_257)]
    public async Task AprilTracksOverFourMiBDecodeThroughExplore(string name, int factFrames)
    {
        var directory = MusicDirectory("2007-4-27");
        Assert.SkipWhen(!Atrac3Wave.IsDecoderAvailable, "The ATRAC3 decode requires FFmpeg.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenFolder(directory, sniffContent: true, cancellationToken: token);
        var node = Assert.Single(Tracks(session.Root), track => track.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.True(node.Size > 4 * 1024 * 1024, node.VirtualPath);
        var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
        Assert.Equal((44_100, 16, 2), (audio.SampleRate, audio.BitsPerSample, audio.Channels));
        using var wave = new MemoryStream(audio.Riff, writable: false);
        await AssertStereoPcmAsync(wave, factFrames, token);
    }

    /// <summary>
    ///     Every track of the six builds reads through <see cref="Atrac3Wave.Read" />, what <c>audio info</c> shows,
    ///     as an independent Python reader reads it (PSP-AT3-INFO oracle/at3.py, December 17, 2026): size, rate,
    ///     channels, block, data, the fact chunk's two numbers and the smpl loops of 62 tracks. The command shows the
    ///     2006-11-21 title track's rows.
    /// </summary>
    /// <returns>A task that completes when every track was read.</returns>
    [Fact]
    public async Task AudioInfoReadsEveryTrackAsAnIndependentReaderDoes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var builds = RealAssetPaths.Travels.OblivionPspBuilds();
        Assert.SkipWhen(builds.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP"));
        var token = TestContext.Current.CancellationToken;
        var lines = new List<string>();
        foreach (var build in builds)
        {
            var parent = Path.GetDirectoryName(build)!;
            var music = Path.Combine(build, "PSP_GAME", "USRDIR", "DATA", "MUSIC");
            foreach (var file in Directory.EnumerateFiles(music, "*", SearchOption.AllDirectories)
                         .Where(static path => path.EndsWith(".rws", StringComparison.OrdinalIgnoreCase)))
            {
                var bytes = await File.ReadAllBytesAsync(file, token);
                var wave = Atrac3Wave.Read(bytes, Path.GetFileName(file));
                Assert.Equal(0, wave.TrailingBytes);
                var loops = string.Join(';', wave.Loops.Select(static loop =>
                    string.Create(CultureInfo.InvariantCulture, $"{loop.Start}-{loop.End}")));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4}|{5}|{6},{7}|{8}",
                    Path.GetRelativePath(parent, file).Replace('\\', '/'), bytes.Length, wave.SampleRate,
                    wave.Channels, wave.BlockAlign, wave.DataLength, wave.FactFrames, wave.FactOffset, loops));
            }
        }

        lines.Sort(StringComparer.Ordinal);
        Assert.Equal(62, lines.Count);
        Assert.Equal("2b7b5fd8cc325efe098c6d705f96a3214bcfd995071a57c6d645ae8b9e7794a1", Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(lines.Select(static line => line + "\n"))))));

        var run = await CliExeRunner.RunAsync(["audio", "info", Path.Combine(MusicDirectory("2006-11-21"),
            "MUSTITLE.RWS")], token);
        Assert.True(run.ExitCode == 0, run.Describe());
        foreach (var (property, value) in new[]
                 {
                     ("Block", "384 bytes, 1,024 frames (132.3 kbit/s)"),
                     ("Frames", "4,892,544 (fact; the blocks decode to 4,893,696)"), ("Fact offset", "1,083 frames"),
                     ("Loop", "frames 1,083 to 4,893,626, forward"), ("Duration", "110.942 s")
                 })
        {
            Assert.Matches(Regex.Escape(property) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S", run.StandardOutput);
        }
    }

    private static string MusicDirectory(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        var path = Path.Combine(root, "PSP_GAME", "USRDIR", "DATA", "MUSIC");
        Assert.True(Directory.Exists(path), path);
        return path;
    }

    private static IEnumerable<AssetNode> Tracks(AssetNode root)
    {
        foreach (var node in root.Children)
        {
            if (node.Kind == AssetNodeKind.Folder)
            {
                foreach (var child in Tracks(node))
                {
                    yield return child;
                }
            }
            else if (node.Name.EndsWith(".rws", StringComparison.OrdinalIgnoreCase))
            {
                yield return node;
            }
        }
    }

    private static async Task AssertStereoPcmAsync(Stream wave, int factFrames, CancellationToken token)
    {
        var header = await WaveContainerReader.ReadAsync(wave, wave.Length, token);
        Assert.Equal((1, 44_100, 2, 16, 4), ((int)header.FormatTag, header.SampleRate,
            (int)header.Channels, (int)header.BitsPerSample, (int)header.BlockAlign));
        Assert.Equal(0L, header.DataLength % header.BlockAlign);
        var frames = header.DataLength / header.BlockAlign;
        // FFmpeg versions may trim decoder delay or emit up to two additional coded blocks.
        Assert.InRange(frames, factFrames - 1_024L, factFrames + 2_048L);

        // All three independently decoded tracks have distinct, non-silent channels near the midpoint.
        var window = new byte[4 * 1024];
        wave.Position = header.DataOffset + frames / 2 * header.BlockAlign;
        await wave.ReadExactlyAsync(window, token);
        var stereoSignal = false;
        for (var i = 0; i < window.Length; i += 4)
        {
            var left = BinaryPrimitives.ReadInt16LittleEndian(window.AsSpan(i));
            var right = BinaryPrimitives.ReadInt16LittleEndian(window.AsSpan(i + 2));
            if (left != right && Math.Abs((int)left) + Math.Abs((int)right) > 256)
            {
                stereoSignal = true;
                break;
            }
        }
        Assert.True(stereoSignal, "The middle of the music should contain distinct left and right channel samples.");
    }
}
