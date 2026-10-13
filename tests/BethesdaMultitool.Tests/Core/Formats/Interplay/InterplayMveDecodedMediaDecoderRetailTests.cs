using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Interplay;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) comparison of the native Interplay MVE adapter with every retail movie: Fallout's
///     13 in <c>MASTER.DAT</c>, Fallout 2's 13 in <c>master.dat</c> and the Fallout CD's loose <c>ENGAGE.MVE</c>.
/// </summary>
/// <remarks>
///     <para>
///         The pinned figures were measured 2026-10-11 by an independent Python walk of the opcode stream (the package's
///         <c>scripts/measure/mve_av.py</c>, with its own DAT1 and DAT2 readers), before the adapter was written: display
///         ticks, the timer (8,341 us x 8 on every movie but CATHEXP's 8,928 us x 8), and the audio's sample frames. The
///         DATs are vanilla even though both installs are modded, so their movie lists are pinned.
///     </para>
///     <para>
///         Every movie with audio sends its first buffer before its first display, 22,050 Hz stereo 16-bit DPCM, and its
///         audio ends 0.93 s after its last tick. ENGAGE and OVRINTRO initialize their audio twice, so their second
///         preroll's alignment is not established and the adapter describes their audio as unsupported. WALKM and WALKW
///         are silent.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class InterplayMveDecodedMediaDecoderRetailTests
{
    private const int ComparedFrames = 24;
    private const int ReadFrames = 32768;
    private const long StandardTick = 667_280;
    private const long CathedralTick = 714_240;

    /// <summary>Fallout's movies: display ticks, tick length in 100 ns ticks, audio sample frames (0 = none), audio decoded.</summary>
    private static readonly Dictionary<string, MovieFacts> Fallout1Movies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BOIL1.MVE"] = new(150, StandardTick, 241_298, true),
        ["BOIL2.MVE"] = new(150, StandardTick, 241_298, true),
        ["BOIL3.MVE"] = new(150, StandardTick, 241_298, true),
        ["CATHEXP.MVE"] = new(301, CathedralTick, 494_527, true),
        ["DIPEDV.MVE"] = new(627, StandardTick, 943_122, true),
        ["INTRO.MVE"] = new(2985, StandardTick, 4_412_528, true),
        ["IPLOGO.MVE"] = new(225, StandardTick, 351_648, true),
        ["MPLOGO.MVE"] = new(190, StandardTick, 300_148, true),
        ["OVRINTRO.MVE"] = new(1681, StandardTick, 2_514_508, false),
        ["OVRRUN.MVE"] = new(1041, StandardTick, 1_552_250, true),
        ["VEXPLD.MVE"] = new(418, StandardTick, 635_614, true),
        ["WALKM.MVE"] = new(530, StandardTick, 0, false),
        ["WALKW.MVE"] = new(530, StandardTick, 0, false)
    };

    /// <summary>Fallout 2's movies, as <see cref="Fallout1Movies" />.</summary>
    private static readonly Dictionary<string, MovieFacts> Fallout2Movies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["afailed.mve"] = new(160, StandardTick, 256_008, true),
        ["artimer1.mve"] = new(270, StandardTick, 417_858, true),
        ["artimer2.mve"] = new(280, StandardTick, 432_568, true),
        ["artimer3.mve"] = new(172, StandardTick, 273_662, true),
        ["artimer4.mve"] = new(361, StandardTick, 551_750, true),
        ["credits.mve"] = new(2333, StandardTick, 3_453_214, true),
        ["DERRICK.MVE"] = new(973, StandardTick, 1_452_204, true),
        ["ELDER.mve"] = new(1156, StandardTick, 1_721_460, true),
        ["intro.mve"] = new(2502, StandardTick, 3_701_872, true),
        ["IPLOGO.MVE"] = new(230, StandardTick, 358_998, true),
        ["TANKER.MVE"] = new(2162, StandardTick, 3_201_612, true),
        ["timeout.mve"] = new(150, StandardTick, 241_298, true),
        ["VSUIT.mve"] = new(287, StandardTick, 442_862, true)
    };

    /// <summary>Every movie in Fallout's MASTER.DAT matches its census and the decoder it adapts.</summary>
    [Fact]
    public async Task EveryFallout1MovieMatchesItsCensusAndItsDecoder()
    {
        await CompareArchiveAsync(RealAssetPaths.Classics.Fallout1(), "Fallout", "MASTER.DAT", Fallout1Movies);
    }

    /// <summary>Every movie in Fallout 2's master.dat matches its census and the decoder it adapts.</summary>
    [Fact]
    public async Task EveryFallout2MovieMatchesItsCensusAndItsDecoder()
    {
        await CompareArchiveAsync(RealAssetPaths.Classics.Fallout2(), "Fallout 2", "master.dat", Fallout2Movies);
    }

    /// <summary>The Fallout CD's ENGAGE.MVE initializes its audio twice, so its audio is described but not decoded.</summary>
    [Fact]
    public async Task TheFalloutCdEngageMovieDescribesItsReinitializedAudioAsUnsupported()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(@"Builds\Fallout (1997-9-30, PC - Final)\ENGAGE");
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage("the Fallout CD build"));
        var path = Path.Combine(directory, "ENGAGE.MVE");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("ENGAGE.MVE"));
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        await CompareAsync(bytes, "ENGAGE.MVE", new MovieFacts(628, StandardTick, 965_192, false));
    }

    /// <summary>Opens a vanilla DAT, pins its movie list and compares every movie.</summary>
    private static async Task CompareArchiveAsync(string? root, string game, string archiveName,
        Dictionary<string, MovieFacts> pinned)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(game));
        var path = Path.Combine(root, archiveName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage($"{game}'s {archiveName}"));
        using var archive = ArchiveReader.Open(path);
        var movies = archive.ListFiles()
            .Where(entry => string.Equals(entry.Extension, ".mve", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(pinned.Keys.Order(StringComparer.OrdinalIgnoreCase),
            movies.Select(entry => entry.Name).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        foreach (var entry in movies)
        {
            await CompareAsync(archive.Extract(entry), entry.Name, pinned[entry.Name]);
        }
    }

    /// <summary>
    ///     Opens one movie both ways: the tracks and the duration against the census, the timeline against the decoder's
    ///     own tick time, the first ticks and the last against a separately driven <see cref="InterplayMveDecoder" />'s
    ///     pixels, and the audio read whole against the census and that decoder's PCM.
    /// </summary>
    private static async Task CompareAsync(byte[] bytes, string name, MovieFacts facts)
    {
        var token = TestContext.Current.CancellationToken;
        var reference = new InterplayMveDecoder(bytes, name);
        await using var decoder = new InterplayMveDecodedMediaDecoder(bytes, name, "retail:" + name, cancellationToken: token);

        var description = decoder.Description;
        var video = Assert.IsType<DecodedVideoFormat>(description.Tracks[0].Video);
        Assert.Equal((reference.Width, reference.Height), (video.StoredWidth, video.StoredHeight));
        Assert.Equal(facts.Ticks, reference.DisplayTicks.Count);
        Assert.Equal(facts.Ticks, decoder.FrameCount);
        var videoEnd = facts.Ticks * facts.TickLength;
        var floatEnd = facts.Ticks * reference.SecondsPerFrame * TimeSpan.TicksPerSecond;
        Assert.InRange((double)videoEnd, floatEnd - 1, floatEnd + 1);
        var duration = Assert.NotNull(description.Duration);
        if (facts.AudioFrames == 0)
        {
            Assert.Single(description.Tracks);
            Assert.Equal(videoEnd, duration.Ticks);
        }
        else if (!facts.AudioDecoded)
        {
            var track = Assert.Single(description.Tracks, candidate => candidate.Kind == DecodedMediaKind.Audio);
            Assert.False(track.IsSupported);
            Assert.Contains("2 times", track.UnsupportedReason, StringComparison.Ordinal);
            Assert.Null(decoder.Selection.AudioTrackId);
            Assert.Equal(videoEnd, duration.Ticks);
        }
        else
        {
            var audio = Assert.IsType<DecodedAudioFormat>(description.Tracks[1].Audio);
            Assert.Equal((22_050, 2), (audio.SampleRate, audio.Channels));
            Assert.Equal(description.Tracks[1].Id, decoder.Selection.AudioTrackId);
            var audioEnd = facts.AudioFrames * TimeSpan.TicksPerSecond / audio.SampleRate;
            Assert.Equal(audioEnd, duration.Ticks);
            Assert.InRange(audioEnd - videoEnd, 9_200_000, 9_400_000);
        }

        byte[]? first = null;
        for (var frame = 0; frame < Math.Min(ComparedFrames, facts.Ticks); frame++)
        {
            var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
            var expected = Tick(reference, frame);
            Assert.True(read.Image.Pixels.Span.SequenceEqual(expected), $"{name}: tick {frame} differs from the decoder.");
            Assert.Equal((frame * facts.TickLength, facts.TickLength), (read.Timestamp.Ticks, read.Duration.Ticks));
            first ??= expected;
        }

        var last = facts.Ticks - 1;
        var position = await decoder.SeekAsync(
            new DecodedMediaSeekRequest(TimeSpan.FromTicks(last * facts.TickLength), decoder.Selection), token);
        Assert.Equal(last * facts.TickLength, position.Position.Ticks);
        var final = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
        Assert.True(final.Image.Pixels.Span.SequenceEqual(Tick(reference, last)), $"{name}: the last tick differs.");
        Assert.Null(await decoder.ReadVideoAsync(token));

        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.Zero, decoder.Selection), token);
        var replayed = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
        Assert.True(replayed.Image.Pixels.Span.SequenceEqual(first), $"{name}: tick 0 differs after a backward seek.");
        if (facts.AudioDecoded)
        {
            await AssertAudioMatchesTheDecodersPcmAsync(decoder, reference.DecodeAudioPcm(), facts.AudioFrames, token);
        }
    }

    /// <summary>
    ///     A display tick's RGBA from the reference decoder: the decode the tick shows, through the palette in force. No
    ///     retail tick comes before the first decode.
    /// </summary>
    private static byte[] Tick(InterplayMveDecoder reference, int tick)
    {
        var decoded = reference.DisplayTicks[tick];
        Assert.True(decoded >= 0, $"{reference.Name}: tick {tick} precedes the first decode.");
        reference.SeekToFrame(decoded);
        return reference.CurrentFrameRgba();
    }

    /// <summary>Reads the whole track from the start and checks every float against the decoder's signed 16-bit PCM.</summary>
    private static async Task AssertAudioMatchesTheDecodersPcmAsync(InterplayMveDecodedMediaDecoder decoder, byte[] pcm,
        long frames, CancellationToken cancellationToken)
    {
        Assert.Equal(frames * 4, pcm.LongLength);
        var samples = new float[ReadFrames * 2];
        long next = 0;
        while (true)
        {
            var read = await decoder.ReadAudioAsync(samples, cancellationToken);
            if (read.FrameCount == 0)
            {
                break;
            }

            Assert.Equal(next, read.StartFrame);
            for (var index = 0; index < read.FrameCount * 2; index++)
            {
                var offset = checked((int)((next * 2 + index) * 2));
                var expected = (short)(pcm[offset] | (pcm[offset + 1] << 8)) / 32768f;
                if (BitConverter.SingleToInt32Bits(samples[index]) != BitConverter.SingleToInt32Bits(expected))
                {
                    Assert.Fail($"{decoder.Description.Tracks[0].Label}: sample {next * 2 + index} is {samples[index]}, not {expected}.");
                }
            }

            next += read.FrameCount;
        }

        Assert.Equal(frames, next);
    }

    /// <summary>One movie's census.</summary>
    /// <param name="Ticks">Display ticks.</param>
    /// <param name="TickLength">One tick in 100 ns ticks: the timer's microseconds x subdivisions x 10.</param>
    /// <param name="AudioFrames">Audio sample frames, or 0 for a silent movie.</param>
    /// <param name="AudioDecoded">Whether the adapter decodes the audio.</param>
    private sealed record MovieFacts(int Ticks, long TickLength, long AudioFrames, bool AudioDecoded);
}
