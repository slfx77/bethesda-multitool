using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Mp4;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Mp4;

/// <summary>
///     A movie FFmpeg encodes here (three seconds of its <c>testsrc2</c> pattern at 10 pictures a second, H.264 with
///     two B pictures and a key picture every ten, and a 440 Hz tone as stereo AAC) plays as FFmpeg's own reading of
///     the file decodes it: every picture in display order, each jump, and the sound cut by the file's edit.
/// </summary>
/// <remarks>
///     FFmpeg decodes the file by its path, through its own MP4 reader and the file's edit lists; the app hands it the
///     H.264 stream its own index cuts out, and the AAC frames as ADTS, and times and cuts them itself. Skipped when
///     FFmpeg is missing or cannot encode H.264 and AAC.
/// </remarks>
public sealed class Mp4EncodedMovieTests
{
    /// <summary>
    ///     Every one of the 30 distinct pictures with its time, the four jumps and the 132,300 sample frames of sound
    ///     equal FFmpeg's.
    /// </summary>
    /// <returns>A task that completes when the movie was checked.</returns>
    [Fact]
    public async Task AnEncodedMoviePlaysAsFfmpegsOwnReadingDecodesIt()
    {
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to encode and decode the movie.");
        var token = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("bmt-mp4-").FullName;
        try
        {
            var path = Path.Combine(folder, "movie.mp4");
            var encoded = await RunAsync(token, "-f", "lavfi", "-i", "testsrc2=size=64x48:rate=10:duration=3", "-f",
                "lavfi", "-i", "sine=frequency=440:sample_rate=44100:duration=3", "-c:v", "libx264", "-bf", "2", "-g",
                "10", "-keyint_min", "10", "-sc_threshold", "0", "-pix_fmt", "yuv420p", "-c:a", "aac", "-ac", "2",
                path);
            Assert.SkipUnless(encoded, "This FFmpeg cannot encode H.264 with AAC sound.");
            var picturesPath = Path.Combine(folder, "pictures.txt");
            var soundPath = Path.Combine(folder, "sound.pcm");
            Assert.True(await RunAsync(token, "-i", path, "-map", "0:v:0", "-fps_mode", "passthrough", "-pix_fmt",
                "rgba", "-f", "framehash", "-hash", "sha256", picturesPath));
            Assert.True(await RunAsync(token, "-i", path, "-map", "0:a:0", "-c:a", "pcm_s16le", "-f", "s16le",
                soundPath));
            var expected = ReadFrameHashes(await File.ReadAllLinesAsync(picturesPath, token));
            Assert.Equal((30, 30),
                (expected.Count, expected.Select(static picture => picture.Sha256).Distinct().Count()));

            var bytes = await File.ReadAllBytesAsync(path, token);
            var file = Mp4File.Parse(bytes, "movie.mp4", token);
            int[] keys = [0, 10, 20];
            Assert.Equal(30, file.PictureCount);
            Assert.Equal(keys, Enumerable.Range(0, file.PictureCount).Select(file.KeyPictureAtOrBefore).Distinct());

            await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, "movie.mp4", "test:mp4", null, token);
            List<(TimeSpan Start, string Sha256)> shown = [];
            while (await decoder.ReadVideoAsync(token) is { } frame)
            {
                shown.Add((frame.Timestamp, Convert.ToHexStringLower(SHA256.HashData(frame.Image.Pixels.Span))));
            }

            Assert.Equal(expected, shown);

            // Backward into the last group, into the first, forward within a group, and onto a key picture.
            foreach (var target in new[] { 29, 3, 7, 20 })
            {
                var middle = TimeSpan.FromTicks(((2L * target) + 1) * TimeSpan.TicksPerSecond / 20);
                await decoder.SeekAsync(new DecodedMediaSeekRequest(middle, decoder.Selection), token);
                var frame = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
                Assert.Equal(expected[target],
                    (frame.Timestamp, Convert.ToHexStringLower(SHA256.HashData(frame.Image.Pixels.Span))));
            }

            // The encoder's 1,024 priming samples are cut, then the three seconds the edit keeps.
            var sound = Assert.IsType<Mp4Sound>(file.Sound);
            Assert.Equal((1024L, 132_300L), (sound.SkipFrames, sound.SampleFrames));
            var pcm = await Mp4Soundtrack.DecodePcmAsync(file, token);
            var ownSound = await File.ReadAllBytesAsync(soundPath, token);
            Assert.Equal(132_300 * 4, pcm.Length);
            Assert.True(pcm.AsSpan().SequenceEqual(ownSound));
            Assert.Contains(pcm, static value => value != 0);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>
    ///     FFmpeg's <c>framehash</c> lines: each picture's timestamp (its pts in the stated time base) and the
    ///     SHA-256 of its RGBA.
    /// </summary>
    private static List<(TimeSpan Start, string Sha256)> ReadFrameHashes(string[] lines)
    {
        var timeBase = lines.Single(static line => line.StartsWith("#tb 0: ", StringComparison.Ordinal))[7..]
            .Split('/').Select(static part => long.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        return lines.Where(static line => !line.StartsWith('#')).Select(line => line.Split(','))
            .Select(fields => (TimeSpan.FromTicks(long.Parse(fields[2], CultureInfo.InvariantCulture) *
                timeBase[0] * TimeSpan.TicksPerSecond / timeBase[1]), fields[5].Trim())).ToList();
    }

    /// <summary>Runs FFmpeg quietly, overwriting its output; true when it succeeds.</summary>
    private static async Task<bool> RunAsync(CancellationToken token, params string[] arguments)
    {
        var start = new ProcessStartInfo(FfmpegLocator.FfmpegPath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var argument in (string[])["-v", "error", "-y", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        await process.StandardError.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        return process.ExitCode == 0;
    }
}
