using System.Buffers.Binary;
using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioAtrac3CommandTests
{
    [Fact]
    public async Task MissingFfmpegNamesRemedyAndLeavesExistingDestinationIntact()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(directory.Path, "music.rws");
        var output = Directory.CreateDirectory(Path.Combine(directory.Path, "decoded")).FullName;
        var destination = Path.Combine(output, "music.wav");
        await File.WriteAllBytesAsync(input, Atrac3WaveTests.StereoSilence(), token);
        var command = AudioCommand.Create(() => throw new InvalidOperationException(),
            decodeAtrac3: (bytes, cancellation) => Atrac3Wave.DecodeAsync(bytes, null, cancellation));

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(command, ["decode", input, "-o", output], token);
        Assert.Equal(1, exit);
        Assert.Contains(Atrac3Wave.MissingFfmpegMessage, text, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(output));

        byte[] original = [1, 2, 3];
        await File.WriteAllBytesAsync(destination, original, token);
        var (retryExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(command, ["decode", input, "-o", output], token);
        Assert.Equal(1, retryExit);
        Assert.Equal(original, await File.ReadAllBytesAsync(destination, token));
        Assert.Single(Directory.GetFiles(output));
    }

    [Fact]
    public async Task DecodeReadsFormatFromContentsAndPublishesCanonicalWave()
    {
        Assert.SkipUnless(Atrac3Wave.IsDecoderAvailable, Atrac3Wave.MissingFfmpegMessage);
        using var directory = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(directory.Path, "song.rws");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, Atrac3WaveTests.StereoSilence(), token);

        var (exit, _) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", output], token);
        Assert.Equal(0, exit);
        Assert.Equal(WavWriter.BuildPcm(new byte[4096], 44100, 16, 2),
            await File.ReadAllBytesAsync(Path.Combine(output, "song.wav"), token));
    }

    [Fact]
    public async Task InvalidAtrac3PacketProducesNoWave()
    {
        Assert.SkipUnless(Atrac3Wave.IsDecoderAvailable, Atrac3Wave.MissingFfmpegMessage);
        using var directory = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(directory.Path, "broken.rws");
        var output = Path.Combine(directory.Path, "decoded");
        var wave = Atrac3WaveTests.StereoSilence();
        Array.Clear(wave, wave.Length - 384, 384);
        await File.WriteAllBytesAsync(input, wave, token);

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", output], token);
        Assert.Equal(1, exit);
        Assert.Contains("ATRAC3 decode failed", text, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(output));
    }

    /// <summary>
    ///     <c>audio info</c> reads an ATRAC3 sound without FFmpeg (the decoder delegate throws): one 384-byte block of
    ///     1,024 frames and no fact chunk; with a fact chunk and a smpl loop, both are shown.
    /// </summary>
    [Fact]
    public async Task InfoReportsBlocksFactAndLoopWithoutDecoding()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var plain = Path.Combine(directory.Path, "music.rws");
        var looped = Path.Combine(directory.Path, "looped.rws");
        await File.WriteAllBytesAsync(plain, Atrac3WaveTests.StereoSilence(), token);
        await File.WriteAllBytesAsync(looped, WithFactAndLoop(), token);
        var command = AudioCommand.Create(() => throw new InvalidOperationException(),
            decodeAtrac3: (_, _) => throw new Xunit.Sdk.XunitException("audio info decoded the sound."));

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(command, ["info", plain], token);
        Assert.Equal(0, exit);
        Assert.Contains("music.rws RIFF/WAVE, ATRAC3", text, StringComparison.Ordinal);
        AssertRow(text, "Format", "ATRAC3 (0x0270)");
        AssertRow(text, "Sample rate", "44100 Hz");
        AssertRow(text, "Channels", "2");
        AssertRow(text, "Block", "384 bytes, 1,024 frames (132.3 kbit/s)");
        AssertRow(text, "Data bytes", "384");
        AssertRow(text, "Blocks", "1");
        AssertRow(text, "Frames", "1,024 (the blocks; no fact chunk)");
        AssertRow(text, "Duration", "0.023 s");
        Assert.DoesNotContain("Fact offset", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Loop", text, StringComparison.Ordinal);

        (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(command, ["info", looped], token);
        Assert.Equal(0, exit);
        AssertRow(text, "Frames", "1,000 (fact; the blocks decode to 1,024)");
        AssertRow(text, "Fact offset", "24 frames");
        AssertRow(text, "Loop", "frames 24 to 1,023, forward");
        AssertRow(text, "Duration", "0.023 s");
    }

    /// <summary>A RIFF that declares more bytes than the file holds is refused by name, not read as PCM.</summary>
    [Fact]
    public async Task InfoRefusesATruncatedAtrac3Sound()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(directory.Path, "cut.rws");
        var wave = Atrac3WaveTests.StereoSilence();
        await File.WriteAllBytesAsync(input, wave.AsSpan(0, wave.Length - 100).ToArray(), token);

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(), ["info", input], token);
        Assert.Equal(1, exit);
        Assert.Contains("incomplete or invalid ATRAC3", text, StringComparison.Ordinal);
        Assert.DoesNotContain("only PCM", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenderWareModelWithMusicSuffixNeverInvokesTheAtracDecoder()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(directory.Path, "model.rws");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, new byte[] { 0x10, 0, 0, 0, 0, 0, 0, 0, 0xff, 0xff, 3, 0x18 }, token);
        var command = AudioCommand.Create(() => throw new InvalidOperationException(),
            decodeAtrac3: (_, _) => throw new Xunit.Sdk.XunitException("A model was routed as ATRAC3 music."));
        var (exit, _) = await SemanticTes3CommandInvoker.InvokeAsync(command, ["decode", input, "-o", output], token);
        Assert.Equal(1, exit);
        Assert.Empty(Directory.GetFiles(output));
    }

    /// <summary>
    ///     <see cref="Atrac3WaveTests.StereoSilence" /> with a fact chunk (1,000 frames, then 24) and a smpl chunk of
    ///     one forward loop from frame 24 to 1,023, both before the data chunk, as the PSP tracks store them.
    /// </summary>
    private static byte[] WithFactAndLoop()
    {
        var wave = Atrac3WaveTests.StereoSilence();
        var data = wave.AsSpan().IndexOf("data"u8);
        using var chunks = new MemoryStream();
        using var writer = new BinaryWriter(chunks);
        writer.Write("fact"u8);
        writer.Write(8);
        writer.Write(1000);
        writer.Write(24);
        writer.Write("smpl"u8);
        writer.Write(60);
        writer.Write(new byte[28]); // Manufacturer to SMPTE offset.
        writer.Write(1); // One loop.
        writer.Write(0);
        foreach (var value in new[] { 0, 0, 24, 1023, 0, 0 }) // Cue, type (forward), start, end, fraction, plays.
        {
            writer.Write(value);
        }
        byte[] result = [.. wave.AsSpan(0, data), .. chunks.ToArray(), .. wave.AsSpan(data)];
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), result.Length - 8);
        return result;
    }

    private static void AssertRow(string output, string property, string value)
    {
        Assert.Matches(Regex.Escape(property) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S", output);
    }
}
