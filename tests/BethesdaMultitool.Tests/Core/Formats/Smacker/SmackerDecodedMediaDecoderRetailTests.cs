// ORIGINAL CLEAN-ROOM TESTS for the adapter over the ORIGINAL CLEAN-ROOM Smacker decoder. NO FFmpeg- or libav-derived
// code or other third-party Smacker implementation was consulted; ffmpeg's output survives here only as the MD5s
// SmackerRetailCorpusTests pins.

using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Smacker;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) comparison of the native Smacker adapter with the legacy clip and the ffmpeg audio
///     oracle on all 17 shipped movies (Redguard Disc 2's 11, Battlespire CD's 6; SmackerRetailCorpusTests' census).
/// </summary>
/// <remarks>
///     Video: the legacy clip's frame count, frame time (within one tick) and pixels on the first frames, at the
///     doubled display height, and again after a backward seek. Audio: track 0 read whole through the adapter, chunk by
///     chunk, must reproduce ffmpeg's <c>pcm_u8</c> byte count and MD5 (the floats convert back to bytes exactly, since
///     each is (b - 128) / 128), and must end within one millisecond of the last frame, as measured on all 16 tracks.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SmackerDecodedMediaDecoderRetailTests
{
    private const int ComparedFrames = 24;
    private const int ReadFrames = 65536;

    /// <summary>Every movie's video matches its legacy clip, and its audio ends with its last frame.</summary>
    /// <param name="fileName">The movie's file name.</param>
    [Theory]
    [MemberData(nameof(SmackerRetailCorpusTests.AllMovies), MemberType = typeof(SmackerRetailCorpusTests))]
    public async Task VideoMatchesTheLegacyClip(string fileName)
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Resolve(fileName), token);
        var clip = SmackerVideoClip.TryOpen(bytes, fileName);
        Assert.NotNull(clip);
        await using var decoder = new SmackerDecodedMediaDecoder(bytes, fileName, "retail:" + fileName,
            cancellationToken: token);

        var description = decoder.Description;
        var video = Assert.IsType<DecodedVideoFormat>(description.Tracks[0].Video);
        Assert.Equal((clip.Width, clip.Height), (video.StoredWidth, video.StoredHeight));
        Assert.Equal(clip.File.AudioTracks.Count(track => track.IsPresent) + 1, description.Tracks.Count);
        var rate = clip.File.FrameRateField;
        var frameTicks = rate < 0 ? -100L * rate : TimeSpan.TicksPerMillisecond * rate;
        var videoEnd = clip.FrameCount * frameTicks;
        var legacyEnd = clip.FrameCount * clip.SecondsPerFrame * TimeSpan.TicksPerSecond;
        Assert.InRange((double)videoEnd, legacyEnd - 1, legacyEnd + 1);
        var duration = Assert.NotNull(description.Duration);
        if (decoder.Selection.AudioTrackId is null)
        {
            Assert.Equal(videoEnd, duration.Ticks);
        }
        else
        {
            Assert.InRange(duration.Ticks, videoEnd - TimeSpan.TicksPerMillisecond, videoEnd + TimeSpan.TicksPerMillisecond);
        }

        byte[]? first = null;
        for (var frame = 0; frame < Math.Min(ComparedFrames, clip.FrameCount); frame++)
        {
            var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
            var expected = clip.GetFrame(frame).Pixels;
            Assert.True(read.Image.Pixels.Span.SequenceEqual(expected), $"{fileName}: frame {frame} differs from the legacy clip.");
            Assert.Equal(frame * frameTicks, read.Timestamp.Ticks);
            first ??= expected;
        }

        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.Zero, decoder.Selection), token);
        var replayed = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
        Assert.True(replayed.Image.Pixels.Span.SequenceEqual(first), $"{fileName}: frame 0 differs after a backward seek.");
    }

    /// <summary>Track 0 read through the adapter reproduces ffmpeg's pcm_u8 output byte for byte.</summary>
    /// <param name="fileName">The movie's file name.</param>
    /// <param name="bytes">ffmpeg's byte count for track 0.</param>
    /// <param name="md5">ffmpeg's MD5 over those bytes.</param>
    [Theory]
    [MemberData(nameof(SmackerRetailCorpusTests.OracleAudio), MemberType = typeof(SmackerRetailCorpusTests))]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA5351",
        Justification = "The independent FFmpeg fixture oracle supplies MD5 digests of its PCM output.")]
    public async Task AudioMatchesTheFfmpegOracle(string fileName, int bytes, string md5)
    {
        var token = TestContext.Current.CancellationToken;
        var encoded = await File.ReadAllBytesAsync(Resolve(fileName), token);
        await using var decoder = new SmackerDecodedMediaDecoder(encoded, fileName, "retail:" + fileName,
            cancellationToken: token);
        var audio = Assert.IsType<DecodedAudioFormat>(decoder.Description.Tracks[1].Audio);
        Assert.Equal(decoder.Description.Tracks[1].Id, decoder.Selection.AudioTrackId);
        Assert.Equal(0, decoder.Description.Tracks[1].NativeIndex);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        var samples = new float[ReadFrames * audio.Channels];
        var unsigned = new byte[samples.Length];
        long total = 0;
        while (true)
        {
            var read = await decoder.ReadAudioAsync(samples, token);
            if (read.FrameCount == 0)
            {
                break;
            }

            Assert.Equal(total, read.StartFrame);
            var count = read.FrameCount * audio.Channels;
            for (var index = 0; index < count; index++)
            {
                unsigned[index] = (byte)((int)(samples[index] * 128f) + 128);
            }

            hash.AppendData(unsigned, 0, count);
            total += read.FrameCount;
        }

        Assert.Equal(bytes, total * audio.Channels);
        Assert.Equal(md5, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    /// <summary>The Redguard movies resolve from Disc 2, the rest from the Battlespire CD.</summary>
    private static string Resolve(string fileName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var redguard = fileName.Contains("ruins", StringComparison.OrdinalIgnoreCase)
                       || fileName.StartsWith("Intro", StringComparison.OrdinalIgnoreCase)
                       || fileName.StartsWith("Scene", StringComparison.OrdinalIgnoreCase)
                       || fileName.StartsWith("WIN", StringComparison.OrdinalIgnoreCase);
        var directory = redguard ? RealAssetPaths.Classics.RedguardDiscTwoMovies() : RealAssetPaths.Classics.BattlespireCdMovies();
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage("The Redguard / Battlespire CD movies"));
        var path = Path.Combine(directory, fileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(fileName));
        return path;
    }
}
