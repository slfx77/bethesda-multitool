using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Tests.Core.Formats.Bink;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class AssetSelectionMediaTests
{
    private static readonly AssetExtractionOptions Options = new(null, false, false, null, false, false,
        null, false, false, false, null, false, null, 0, null);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TrimmedBinkExportsFromBothPhysicalAndArchivedInputs(bool archived)
    {
        Assert.SkipUnless(FfmpegRunner.IsAvailable, "Movie encoding requires FFmpeg.");
        var data = BinkMediaFixture.Create([32, 64, 96, 128], dividend: 10, divisor: 1);
        if (archived)
        {
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                using var item = zip.CreateEntry("clip.bik").Open();
                item.Write(data);
            }
            data = buffer.ToArray();
        }
        var options = Options with { Video = true, RecursiveArchives = archived, TrimPath = "clip.bik", Start = 0.1, End = 0.3 };
        var result = await Extract(archived ? "movies.zip" : "clip.bik", data, options,
            archived ? Path.Combine("movies.zip", "clip.mp4") : "clip.mp4");
        Assert.InRange(Mp4Duration(result), 0.19, 0.21);
    }

    [Theory]
    [InlineData("wav", "RIFF")]
    [InlineData("mp3", "ID3")]
    [InlineData("flac", "fLaC")]
    public async Task CheckedAudioIsEncodedInRequestedFormat(string format, string signature)
    {
        Assert.SkipUnless(FfmpegRunner.IsAvailable, "Audio encoding requires FFmpeg.");
        var data = WavWriter.BuildPcm(new byte[16000], 8000, 16, 1);
        var result = await Extract("sound.wav", data, Options with { Audio = format }, "sound." + format);
        Assert.StartsWith(signature, Encoding.ASCII.GetString(result, 0, signature.Length));
    }

    [Fact]
    public async Task CheckedSequenceCanKeepMidiEvents()
    {
        byte[] midi = [.. "MThd"u8, 0,0,0,6, 0,0,0,1,0,96, .. "MTrk"u8, 0,0,0,4, 0,255,47,0];
        Assert.Equal(midi, await Extract("song.mid", midi, Options with { Audio = "wav", Midi = true }, "song.mid"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TrimmedDosMovieIsPublishedInTheChosenContainer(bool gif)
    {
        Assert.SkipUnless(FfmpegRunner.IsAvailable, "Movie encoding requires FFmpeg.");
        var movie = DaggerfallVidFileTests.Movie(3, 2, 1,
            DaggerfallVidFileTests.FullFrame(4, 0x82, 0x07), DaggerfallVidFileTests.FullFrame(4, 0x82, 0x64),
            DaggerfallVidFileTests.FullFrame(4, 0x82, 0xc8), DaggerfallVidFileTests.EndOfFile);
        var options = Options with { Video = true, DosGif = gif, TrimPath = "clip.vid", Start = 0.02, End = 0.15 };
        var result = await Extract("clip.vid", movie, options, gif ? "clip.gif" : "clip.mp4");
        Assert.Equal(gif ? "GIF" : "ftyp", Encoding.ASCII.GetString(result, gif ? 0 : 4, gif ? 3 : 4));
        double duration;
        if (gif)
        {
            using var frames = new ImageMagick.MagickImageCollection(result);
            duration = frames.Sum(frame => (double)frame.AnimationDelay / frame.AnimationTicksPerSecond);
        }
        else duration = Mp4Duration(result);
        Assert.InRange(duration, 0.12, 0.14);
    }

    private static double Mp4Duration(byte[] result)
    {
        var header = result.AsSpan().IndexOf("mvhd"u8);
        Assert.True(header >= 0);
        var clock = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(header + 16));
        var ticks = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(header + 20));
        return (double)ticks / clock;
    }

    [Fact]
    public async Task AnMp4MovieIsCopiedAsStoredUnlessTrimmed()
    {
        // MP4 is already what a movie export writes (Oblivion Remastered's ShaderLoadingScreen.mp4): never re-encoded.
        byte[] movie = [0, 0, 0, 16, .. "ftypisom"u8, 0, 0, 2, 0, 0, 0, 0, 8, .. "free"u8];
        Assert.Equal(movie, await Extract("intro.mp4", movie, Options with { Video = true }, "intro.mp4"));
    }

    private static async Task<byte[]> Extract(string name, byte[] data, AssetExtractionOptions options, string outputName)
    {
        var token = TestContext.Current.CancellationToken;
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var source = temp.CreateSubdirectory("source").FullName;
            var output = temp.CreateSubdirectory("output").FullName;
            await File.WriteAllBytesAsync(Path.Combine(source, name), data, token);
            using var session = AssetBrowseSession.OpenFolder(source);
            var node = Assert.Single(session.Root.Children);
            var results = new Results();
            await AssetSelectionExtraction.RunAsync(session, [node], options, output, false, results, _ => { }, token);
            var result = Assert.Single(results);
            Assert.True(result.Success, result.Error);
            return await File.ReadAllBytesAsync(Path.Combine(output, outputName), token);
        }
        finally { temp.Delete(true); }
    }

    private sealed class Results : List<AssetExportResult>, IProgress<AssetExportResult>
    {
        public void Report(AssetExportResult value) => Add(value);
    }
}
