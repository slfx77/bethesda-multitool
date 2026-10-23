using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Media.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the Morrowind Xbox discs' audio (2002-5-18 and the Game of the Year disc,
///     2003-10-21) through the routes Track I packages 9 and 10 add. Every expected value was computed by the package's
///     standard-library Python over the same files, independently of this code (console-morrowind-xbox-audio-20261022,
///     receipts/out: xbox_audio_census.txt, xbox_audio_oracle.txt, bucketb_pins.txt, alignment_windows.txt), and agrees
///     with the verified investigation (re-console-builds-20261022, morrowind-xbox REPORT.md section 3). The PC build's
///     PCM twin of envrn\cave_wind.wav (Steam, 2026-6-15) is the outside oracle for the decode.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindXboxAudioRetailTests
{
    private const string PcSoundFx =
        @"Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files\Sound\Fx";

    private static string Build(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = build == "2002"
            ? RealAssetPaths.Consoles.MorrowindXboxBuild()
            : RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind Xbox build (" + build + ")"));
        return root;
    }

    private static string Sha256(short[] samples) =>
        Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(samples.AsSpan())));

    /// <summary>
    ///     Every file of the disc takes its route by its bytes: Xbox ADPCM (5,870 on the 2002 disc, 7,151 on the GOTY
    ///     disc, two of them stereo, 46 and 57 declaring more data than they hold, none with bytes after its last whole
    ///     block) reads through Shared's admission with every block header valid; the two PCM files pass through; one AIFF
    ///     file named .wav, and 18 WMA. The near miss of Shared's strict reader would refuse the 46 and 57. Each wave is
    ///     counted and let go, so the loop never holds more than one file (the discs carry 188 MB and 228 MB of ADPCM).
    /// </summary>
    [Theory]
    [InlineData("2002", 5_870, 46, 333_816_576L)]
    [InlineData("GOTY", 7_151, 57, 404_680_704L)]
    public void EverySoundOnTheDisc_TakesItsRoute(string build, int adpcm, int truncated, long frames)
    {
        var root = Build(build);
        var cancellationToken = TestContext.Current.CancellationToken;
        var count = 0;
        var truncatedCount = 0;
        var stereo = 0;
        var dropped = 0L;
        var frameTotal = 0L;
        var pcm = new List<string>();
        var aiff = new List<string>();
        var asf = 0;
        var head = new byte[64];
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read;
            using (var stream = File.OpenRead(path))
            {
                read = stream.ReadAtLeast(head, head.Length, false);
            }

            var leading = head.AsSpan(0, read);
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (RiffWaveFile.IsRiffWave(leading))
            {
                var bytes = File.ReadAllBytes(path);
                if (RiffWaveFile.IsXboxAdpcm(bytes))
                {
                    var wave = XboxAdpcmWave.Read(bytes, relative, cancellationToken);
                    count++;
                    if (wave.Container.IsDataTruncated)
                    {
                        truncatedCount++;
                    }

                    if (wave.Channels == 2)
                    {
                        stereo++;
                    }

                    dropped += wave.DroppedPartialBlockBytes;
                    frameTotal += wave.FrameCount;
                }
                else
                {
                    // RiffWaveFile passes PCM only, so this parse is the check that the rest are PCM.
                    Assert.True(RiffWaveFile.Parse(bytes, relative).FrameCount > 0, relative);
                    pcm.Add(relative);
                }
            }
            else if (AiffFile.IsAiff(leading))
            {
                aiff.Add(relative);
            }
            else if (AsfAudioHeader.IsAsf(leading))
            {
                asf++;
            }
        }

        Assert.Equal(adpcm, count);
        Assert.Equal(truncated, truncatedCount);
        Assert.Equal(2, stereo);
        Assert.Equal(0L, dropped);
        Assert.Equal(frames, frameTotal);
        Assert.Equal(["Media/choose.wav", "Media/move.wav"], pcm.Order(StringComparer.Ordinal));
        Assert.Equal(["FOOT/dirtFOOT/runl2.wav"], aiff);
        Assert.Equal(18, asf);
    }

    /// <summary>
    ///     envrn\cave_wind.wav decodes to the pinned samples (135,104 at 22,050 Hz, 2,111 blocks; the PC IMA reading would
    ///     give 137,215) and lines up with its PC twin at lag 0 at the start and at the end: best of lags -4 to 4 with r
    ///     above 0.9999 in 4,096-sample windows at frames 16 and 130,976 (Python: 0.999973 and 0.999979). Both conditions
    ///     are needed: 64 nibbles after an unused header still score 0.996 at lag 0, but their best lag is 1.
    /// </summary>
    [Theory]
    [InlineData("2002")]
    [InlineData("GOTY")]
    public async Task CaveWind_DecodesToThePinnedSamples_AlignedWithItsPcTwin(string build)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(Build(build), "envrn", "cave_wind.wav"), cancellationToken);

        var wave = XboxAdpcmWave.Read(bytes, "cave_wind.wav", cancellationToken);
        var samples = wave.Decode(cancellationToken);

        Assert.Equal((22_050, 1, 2_111L, 135_104L), (wave.SampleRate, wave.Channels, wave.BlockCount, wave.FrameCount));
        Assert.Equal("9b44284fed259bb4418ca428bc68938d633f257cce5ee74cd9da4b1025712017", Sha256(samples));
        short[] first = [2298, 2311, 2341, 2404, 2540, 2834, 3465, 4822];
        Assert.Equal(first, samples[..8]);
        Assert.Equal(11817, samples[^1]);

        var pcPath = RealAssetPaths.SampleFile(Path.Combine(PcSoundFx, "envrn", "cave_wind.wav"));
        Assert.SkipWhen(pcPath is null, RealAssetPaths.SkipMessage(Path.Combine(PcSoundFx, "envrn", "cave_wind.wav")));
        var pc = await ReadPcm16Async(pcPath, cancellationToken);
        Assert.Equal(135_158, pc.Length);
        int[] windows = [16, 130_976];
        foreach (var start in windows)
        {
            var best = Enumerable.Range(-4, 9).MaxBy(lag => Pearson(samples, pc, start, lag));
            Assert.Equal(0, best);
            Assert.True(Pearson(samples, pc, start, 0) > 0.9999, $"r at lag 0 from frame {start}");
        }
    }

    /// <summary>
    ///     Dagoth\Hit_DU016.wav, one of the two stereo files: 16,000 Hz, 13,760 frames, the pinned samples, and its two
    ///     channels equal frame for frame (dual mono, measured): a reading that took the stereo block as two 36-byte mono
    ///     halves could not produce equal channels from these blocks.
    /// </summary>
    [Fact]
    public async Task DagothHit_IsStereoAndDualMono()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(Build("2002"), "Dagoth", "Hit_DU016.wav"),
            cancellationToken);

        var wave = XboxAdpcmWave.Read(bytes, "Hit_DU016.wav", cancellationToken);
        var samples = wave.Decode(cancellationToken);

        Assert.Equal((16_000, 2, 13_760L), (wave.SampleRate, wave.Channels, wave.FrameCount));
        Assert.Equal("de2f0041bc7bc18f33a6faf61033f8c5ccb4586e7fa7a7b659f0acdc3ef9b31c", Sha256(samples));
        for (var frame = 0; frame < 13_760; frame++)
        {
            Assert.Equal(samples[2 * frame], samples[2 * frame + 1]);
        }
    }

    /// <summary>
    ///     a\f\Hlo_AF120.wav declares 60,928 data bytes and holds 59,940 (1,665 whole blocks): read as what it holds,
    ///     106,560 frames of the pinned samples, the declaration kept. Shared's strict reader refuses it.
    /// </summary>
    [Fact]
    public async Task AShortDataChunk_ReadsWhatItHolds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(Build("2002"), "a", "f", "Hlo_AF120.wav"),
            cancellationToken);

        var wave = XboxAdpcmWave.Read(bytes, "Hlo_AF120.wav", cancellationToken);

        Assert.True(wave.Container.IsDataTruncated);
        Assert.Equal((59_940L, 60_928L), (wave.Container.DataLength, wave.Container.DeclaredDataLength));
        Assert.Equal((32_000, 1_665L, 106_560L), (wave.SampleRate, wave.BlockCount, wave.FrameCount));
        Assert.Equal("2914a8b9cf25e0c054c7db2611a37cf1a730f955969e1f5a95e2e8a3913ec374",
            Sha256(wave.Decode(cancellationToken)));
        using var stream = new MemoryStream(bytes, false);
        await Assert.ThrowsAsync<InvalidWaveContainerException>(() =>
            WaveContainerReader.ReadXboxAdpcmAsync(stream, false, bytes.Length, cancellationToken));
    }

    /// <summary>
    ///     FOOT\dirtFOOT\runl2.wav is AIFF: 1 channel, 12,722 frames, 16-bit, 44,100 Hz, chunks COMM, INST, SSND and APPL,
    ///     the pinned samples read big-endian (its PC twin, at half the rate, matches every second one at lag 0 with
    ///     r 0.99884; read little-endian, r is 0.041 at lag 0 and 0.050 at its best lag, 16). In the Assets pane all 25
    ///     sounds of its folder play: the 24 Xbox ADPCM ones at 16,000 Hz and this one at 44,100 Hz, each converted to
    ///     16-bit PCM.
    /// </summary>
    [Theory]
    [InlineData("2002")]
    [InlineData("GOTY")]
    public async Task Runl2_IsAiff_AndItsFolderPlaysInTheAssetsPane(string build)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var folder = Path.Combine(Build(build), "FOOT", "dirtFOOT");
        var bytes = await File.ReadAllBytesAsync(Path.Combine(folder, "runl2.wav"), cancellationToken);

        var aiff = AiffFile.Parse(bytes, "runl2.wav");

        Assert.Equal((1, 12_722, 16, 44_100), (aiff.Channels, aiff.FrameCount, aiff.BitsPerSample, aiff.SampleRate));
        Assert.Equal(["COMM", "INST", "SSND", "APPL"], aiff.ChunkTags);
        Assert.Equal("4c93366b83e09259e7b8bf825748e207e9ed3eba75fc90fd5bfa36653afbdc37",
            Convert.ToHexStringLower(SHA256.HashData(aiff.Samples)));
        Assert.Equal(-781, BinaryPrimitives.ReadInt16LittleEndian(aiff.Samples));

        var fileSystem = new LooseFileSystem(folder);
        using var session = new AssetBrowseSession(fileSystem, "dirtFOOT", folder,
            AssetTreeBuilder.Build(fileSystem, "dirtFOOT", cancellationToken: cancellationToken));
        var played = session.Root.Children
            .Select(node => (node.Name, Audio: AssetAudioSource.TryLoad(session, node, cancellationToken)))
            .ToList();
        Assert.Equal(25, played.Count);
        Assert.All(played, static item => Assert.True(item.Audio is { BitsPerSample: 16 }, item.Name));
        Assert.Equal(24, played.Count(static item => item.Audio is { SampleRate: 16_000 }));
        var runl2 = Assert.Single(played, static item => item.Audio is { SampleRate: 44_100 });
        Assert.Equal("runl2.wav", runl2.Name);
        Assert.Equal(12_722, runl2.Audio.GetValueOrDefault().FrameCount);
        Assert.Equal(179_634, played.Sum(static item => item.Audio.GetValueOrDefault().FrameCount));
    }

    /// <summary>
    ///     Morrowind Title.wma: WMA version 2 (0x0161), stereo, 44,100 Hz, 128,000 bits a second, block align 5,945,
    ///     16 bits, 114.380 s by its header, 1,840,658 bytes; named .wma from its bytes, as Media Foundation needs (under
    ///     .wav it refuses it, 0xC00D36C4). All 18 tracks: codec 0x0161, at 96,000 (6), 128,000 (11) and 160,000 (1) bits
    ///     a second. In the Assets pane the Explore folder's 8 tracks are audio and pass through unchanged.
    /// </summary>
    [Theory]
    [InlineData("2002")]
    [InlineData("GOTY")]
    public async Task Music_IsWmaVersion2_AndPassesThroughInTheAssetsPane(string build)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var music = Path.Combine(Build(build), "Data Files", "Music");
        var title = await File.ReadAllBytesAsync(Path.Combine(music, "Explore", "Morrowind Title.wma"), cancellationToken);

        var asf = AsfAudioHeader.Read(title, "Morrowind Title.wma", cancellationToken);

        Assert.Equal((0x0161, 2, 44_100L, 128_000L), (asf.FormatTag, asf.Channels, asf.SampleRate, asf.BitRate));
        Assert.Equal((5_945, 16, 1_840_658L), (asf.BlockAlign, asf.BitsPerSample, asf.TotalLength));
        Assert.NotNull(asf.DurationSeconds);
        Assert.Equal(114.380, asf.DurationSeconds.GetValueOrDefault(), 3);
        Assert.Equal(".wma", AudioContainerFormat.ExtensionFor(title));

        var tracks = new List<AsfAudioHeader>();
        foreach (var path in Directory.EnumerateFiles(music, "*", SearchOption.AllDirectories))
        {
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            tracks.Add(AsfAudioHeader.Read(bytes, Path.GetFileName(path), cancellationToken));
        }

        Assert.Equal(18, tracks.Count);
        Assert.All(tracks, static track => Assert.Equal(0x0161, track.FormatTag));
        Assert.Equal([(96_000L, 6), (128_000L, 11), (160_000L, 1)],
            tracks.GroupBy(static track => track.BitRate).OrderBy(static group => group.Key)
                .Select(static group => (group.Key, group.Count())));

        var explore = Path.Combine(music, "Explore");
        var fileSystem = new LooseFileSystem(explore);
        using var session = new AssetBrowseSession(fileSystem, "Explore", explore,
            AssetTreeBuilder.Build(fileSystem, "Explore", cancellationToken: cancellationToken));
        Assert.Equal(8, session.Root.Children.Count);
        Assert.All(session.Root.Children, node =>
        {
            Assert.Equal(AssetNodeKind.Audio, node.Kind);
            var sound = AssetAudioSource.TryLoad(session, node, cancellationToken);
            Assert.True(sound is { SampleRate: 0 }, node.Name);
            Assert.Equal(".wma", AudioContainerFormat.ExtensionFor(sound.GetValueOrDefault().Riff));
        });
    }

    /// <summary>The 16-bit samples of a PCM WAVE, found through Shared's strict container reader.</summary>
    private static async Task<short[]> ReadPcm16Async(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        using var stream = new MemoryStream(bytes, false);
        var container = await WaveContainerReader.ReadAsync(stream, bytes.Length, cancellationToken);
        Assert.Equal((1, 1, 16), ((int)container.FormatTag, (int)container.Channels, (int)container.BitsPerSample));
        var samples = new short[container.DataLength / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan((int)container.DataOffset + 2 * i));
        }

        return samples;
    }

    /// <summary>Pearson r of 4,096 samples from <paramref name="start" /> against the PC twin moved by <paramref name="lag" />.</summary>
    private static double Pearson(short[] xbox, short[] pc, int start, int lag)
    {
        const int window = 4096;
        double sumX = 0, sumY = 0;
        for (var i = 0; i < window; i++)
        {
            sumX += xbox[start + i];
            sumY += pc[start + lag + i];
        }

        var meanX = sumX / window;
        var meanY = sumY / window;
        double xy = 0, xx = 0, yy = 0;
        for (var i = 0; i < window; i++)
        {
            var dx = xbox[start + i] - meanX;
            var dy = pc[start + lag + i] - meanY;
            xy += dx * dy;
            xx += dx * dx;
            yy += dy * dy;
        }

        return xy / Math.Sqrt(xx * yy);
    }
}
