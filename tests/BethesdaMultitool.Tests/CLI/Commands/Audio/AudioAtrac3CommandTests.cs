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
}
