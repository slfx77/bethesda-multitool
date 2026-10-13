using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) comparison of the native VID adapter with the retail ARENA2's 17 movies and with
///     the frames <see cref="DaggerfallVidFile.EnumerateFrames" /> paints.
/// </summary>
/// <remarks>
///     <para>
///         The pinned figures were measured 2026-10-11 by an independent Python walk of the block stream (the package's
///         <c>scripts/measure/vid_clock.py</c> and its placement pass), before the adapter was written: each movie's frame
///         count, its video length in samples (the sum over frames of (header delay + frame delay) x 185 at 11,025 Hz),
///         and where its placed audio ends. On 16 movies the placed audio is the concatenated audio byte for byte; on
///         ANIM0001, which restarts its audio twice, the blocks land on their frames with silence between, ending at
///         147,518 where the concatenation ends at 138,655.
///     </para>
///     <para>
///         The retired frame-timer clip read the header delay as milliseconds, so it ran 16.78 (the movies whose frames
///         add no delay of their own) to 35.5 (ANIM0011) times faster than the clock the audio follows; each movie's
///         duration is checked against that reading as a control. The painted frames are the reference for the pixels,
///         which do not depend on the clock.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallVidDecodedMediaDecoderRetailTests
{
    private const int ReadFrames = 65536;

    /// <summary>Per movie: frame count, video samples, placed audio end, and whether the placed audio is the concatenation.</summary>
    private static readonly Dictionary<string, (int Frames, long VideoSamples, long AudioEnd, bool Gapless)> Pinned =
        new(StringComparer.Ordinal)
        {
            ["ANIM0000.VID"] = (633, 501_905, 475_054, true),
            ["ANIM0001.VID"] = (190, 150_590, 147_518, false),
            ["ANIM0002.VID"] = (47, 59_940, 59_940, true),
            ["ANIM0003.VID"] = (207, 157_620, 157_620, true),
            ["ANIM0004.VID"] = (77, 117_845, 95_302, true),
            ["ANIM0005.VID"] = (590, 503_755, 456_049, true),
            ["ANIM0006.VID"] = (204, 188_700, 188_700, true),
            ["ANIM0007.VID"] = (138, 178_710, 178_710, true),
            ["ANIM0008.VID"] = (240, 222_000, 216_666, true),
            ["ANIM0009.VID"] = (200, 222_000, 205_375, true),
            ["ANIM0010.VID"] = (197, 168_165, 140_112, true),
            ["ANIM0011.VID"] = (35, 68_450, 55_297, true),
            ["ANIM0012.VID"] = (130, 165_390, 165_390, true),
            ["ANIM0013.VID"] = (151, 139_675, 139_675, true),
            ["ANIM0014.VID"] = (218, 186_110, 177_525, true),
            ["ANIM0015.VID"] = (240, 242_165, 242_165, true),
            ["DAG2.VID"] = (1164, 1_344_025, 1_340_176, true)
        };

    /// <summary>Every pinned movie name.</summary>
    public static TheoryData<string> AllMovies => [.. Pinned.Keys];

    /// <summary>The theory names every VID the retail ARENA2 ships, and no other.</summary>
    [Fact]
    public void TheTheoryCoversEveryRetailMovie()
    {
        var root = RequireArena2();
        var shipped = Directory.EnumerateFiles(root, "*.VID")
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(DaggerfallVidFile.IsVidFileName)
            .Select(name => name.ToUpperInvariant())
            .Order(StringComparer.Ordinal)
            .ToList();
        var pinned = Pinned.Keys.Order(StringComparer.Ordinal).ToList();

        Assert.Equal(pinned, shipped);
    }

    /// <summary>
    ///     Every frame sits on the delay clock and matches the painted frame's pixels; the audio is placed on the same clock
    ///     and a seek lands both streams on the frame's first sample.
    /// </summary>
    /// <param name="name">The movie's file name.</param>
    [Theory]
    [MemberData(nameof(AllMovies))]
    public async Task EveryMovieRunsOnItsDelayClock(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var (frames, videoSamples, audioEnd, gapless) = Pinned[name];
        var path = Path.Combine(RequireArena2(), name);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(name));
        var bytes = await File.ReadAllBytesAsync(path, token);
        var vid = DaggerfallVidFile.Parse(bytes, name);
        await using var decoder = new DaggerfallVidDecodedMediaDecoder(bytes, name, "retail:" + name,
            cancellationToken: token);

        var positions = FrameSamples(vid);
        Assert.Equal(frames, vid.FrameCount);
        Assert.Equal(frames, decoder.FrameCount);
        Assert.Equal(videoSamples, positions[^1]);
        var description = decoder.Description;
        var audio = Assert.IsType<DecodedAudioFormat>(description.Tracks[1].Audio);
        Assert.Equal((DaggerfallVidFile.SampleRate, 1), (audio.SampleRate, audio.Channels));
        Assert.Equal(description.Tracks[1].Id, decoder.Selection.AudioTrackId);
        var duration = Assert.NotNull(description.Duration);
        Assert.Equal(Ticks(Math.Max(videoSamples, audioEnd)), duration.Ticks);
        // The control: the retired reading, the header delay as milliseconds per frame, runs at least 16 times shorter.
        var retiredSeconds = frames * vid.GlobalDelay / 1000.0;
        Assert.True(duration.TotalSeconds >= 16 * retiredSeconds,
            $"{name}: {duration.TotalSeconds} s is within 16 times the millisecond reading's {retiredSeconds} s.");

        var middle = frames / 2;
        byte[]? middlePixels = null;
        using (var painted = vid.EnumerateFrames().GetEnumerator())
        {
            for (var frame = 0; frame < frames; frame++)
            {
                var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
                Assert.Equal(Ticks(positions[frame]), read.Timestamp.Ticks);
                Assert.Equal(Ticks(positions[frame + 1]) - Ticks(positions[frame]), read.Duration.Ticks);
                Assert.True(painted.MoveNext(), $"{name}: the block stream painted only {frame} frames.");
                var expected = painted.Current.Bitmap.ToDecodedTexture(painted.Current.Palette).Pixels;
                Assert.True(read.Image.Pixels.Span.SequenceEqual(expected), $"{name}: frame {frame} differs from the painted frame.");
                middlePixels = frame == middle ? expected : middlePixels;
            }
        }

        Assert.Null(await decoder.ReadVideoAsync(token));
        var placed = await ReadAllAudioAsync(decoder, token);
        Assert.Equal(audioEnd, placed.Length);
        if (gapless)
        {
            Assert.True(placed.AsSpan().SequenceEqual(vid.Audio.Span), $"{name}: the placed audio is not the concatenation.");
        }
        else
        {
            AssertBlocksOnTheirFrames(vid, positions, placed);
        }

        var position = await decoder.SeekAsync(
            new DecodedMediaSeekRequest(TimeSpan.FromTicks(Ticks(positions[middle])), decoder.Selection), token);
        Assert.Equal(Ticks(positions[middle]), position.Position.Ticks);
        var replayed = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
        Assert.True(replayed.Image.Pixels.Span.SequenceEqual(Assert.IsType<byte[]>(middlePixels)),
            $"{name}: frame {middle} differs after a seek.");
        var resumed = await decoder.ReadAudioAsync(new float[16], token);
        Assert.Equal(Math.Min(positions[middle], audioEnd), resumed.StartFrame);
    }

    /// <summary>Every block lands at its frame's first sample, after the earlier blocks before that frame; the rest is silence.</summary>
    private static void AssertBlocksOnTheirFrames(DaggerfallVidFile vid, long[] positions, byte[] placed)
    {
        var covered = new bool[placed.Length];
        var audio = vid.Audio.Span;
        var frame = -1;
        long before = 0;
        foreach (var block in vid.AudioBlocks)
        {
            if (block.FrameIndex != frame)
            {
                frame = block.FrameIndex;
                before = 0;
            }

            var start = checked((int)(positions[frame] + before));
            Assert.True(placed.AsSpan(start, block.Length).SequenceEqual(audio.Slice(block.AudioOffset, block.Length)),
                $"{vid.Name}: the block before frame {frame} is not at sample {start}.");
            covered.AsSpan(start, block.Length).Fill(true);
            before += block.Length;
        }

        for (var sample = 0; sample < placed.Length; sample++)
        {
            if (!covered[sample])
            {
                Assert.Equal(128, placed[sample]);
            }
        }

        Assert.Contains(false, covered);
    }

    /// <summary>Reads the selected audio to its end and converts each float back to its unsigned 8-bit sample.</summary>
    private static async Task<byte[]> ReadAllAudioAsync(DaggerfallVidDecodedMediaDecoder decoder,
        CancellationToken cancellationToken)
    {
        var samples = new float[ReadFrames];
        var placed = new List<byte>();
        long next = 0;
        while (true)
        {
            var read = await decoder.ReadAudioAsync(samples, cancellationToken);
            if (read.FrameCount == 0)
            {
                return [.. placed];
            }

            Assert.Equal(next, read.StartFrame);
            for (var index = 0; index < read.FrameCount; index++)
            {
                placed.Add((byte)((int)(samples[index] * 128f) + 128));
            }

            next += read.FrameCount;
        }
    }

    /// <summary>Each frame's first sample on the delay clock and, last, the movie's end.</summary>
    private static long[] FrameSamples(DaggerfallVidFile vid)
    {
        var positions = new long[vid.FrameCount + 1];
        for (var frame = 0; frame < vid.FrameCount; frame++)
        {
            positions[frame + 1] = positions[frame] + (long)(vid.GlobalDelay + vid.FrameDelays[frame]) * 185;
        }

        return positions;
    }

    /// <summary>A sample position as the floor of its time in 100 ns ticks.</summary>
    private static long Ticks(long samples) => samples * TimeSpan.TicksPerSecond / DaggerfallVidFile.SampleRate;

    private static string RequireArena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        return root;
    }
}
