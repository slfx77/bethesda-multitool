using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

/// <summary>
///     <c>audio info</c> and <c>audio decode</c> on Wwise sounds, every input hand-built
///     (<see cref="WwiseFixture" />): loose, as an archive entry, and in an <c>--all</c> batch that keeps the folders.
///     Before, both refused a <c>.wem</c> as a WAVE format they do not know.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioWwiseCommandTests
{
    private const string Female = @"sound\voice\starfield.esm\npcfsarahmorgan\0000487f";
    private const string Male = @"sound\voice\starfield.esm\npcmsamcoe\0000487f";

    /// <summary>Info names the form and reads the frames where each form has them; it asks for no program.</summary>
    [Fact]
    public async Task InfoReportsBothForms()
    {
        var token = TestContext.Current.CancellationToken;
        using var directory = new CliExeRunner.TempDirectory();
        var vorbis = Path.Combine(directory.Path, "1.wem");
        var pcm = Path.Combine(directory.Path, "2.wem");
        await File.WriteAllBytesAsync(vorbis, WwiseFixture.Vorbis(2, 2_076, 100, [0], [1], [1], [0]), token);
        await File.WriteAllBytesAsync(pcm, WwiseFixture.Pcm(1, 44_100, 22_050), token);

        var (vorbisExit, vorbisText) =
            await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(), ["info", vorbis], token);
        var (pcmExit, pcmText) =
            await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(), ["info", pcm], token);

        Assert.Equal((0, 0), (vorbisExit, pcmExit));
        Assert.Contains("1.wem RIFF/WAVE, Wwise", vorbisText, StringComparison.Ordinal);
        AssertRow(vorbisText, "Format", "Wwise Vorbis (0xFFFF)");
        AssertRow(vorbisText, "Sample rate", "48000 Hz");
        AssertRow(vorbisText, "Channels", "2");
        AssertRow(vorbisText, "Frames", "2,076");
        AssertRow(vorbisText, "Duration", "0.043 s");
        AssertRow(pcmText, "Format", "Wwise PCM (0xFFFE), 16-bit");
        AssertRow(pcmText, "Data bytes", "44,100");
        AssertRow(pcmText, "Frames", "22,050");
        AssertRow(pcmText, "Duration", "0.500 s");
    }

    /// <summary>
    ///     A loose PCM sound, an archive entry and a batch over two voice types that share a file name are written as
    ///     WAV; the batch keeps each voice folder, so neither line replaces the other.
    /// </summary>
    [Fact]
    public async Task DecodeWritesWavesLooseByEntryAndInABatch()
    {
        var token = TestContext.Current.CancellationToken;
        using var directory = new CliExeRunner.TempDirectory();
        var female = WwiseFixture.Pcm(1, 48_000, 30);
        var male = WwiseFixture.Pcm(2, 44_100, 40);
        var loose = Path.Combine(directory.Path, "7.wem");
        await File.WriteAllBytesAsync(loose, female, token);
        var archive = Path.Combine(directory.Path, "voices.bsa");
        using (var writer = new BsaWriter(false))
        {
            writer.AddFile(Female + ".wem", female);
            writer.AddFile(Male + ".wem", male);
            writer.Write(archive, token);
        }

        var one = Path.Combine(directory.Path, "one");
        var entry = Path.Combine(directory.Path, "entry");
        var all = Path.Combine(directory.Path, "all");
        var (looseExit, looseText) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", loose, "-o", one], token);
        var (entryExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", archive, "-e", Male + ".wem", "-o", entry], token);
        var (batchExit, batchText) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", archive, "--all", "-o", all], token);

        Assert.Equal((0, 0, 0), (looseExit, entryExit, batchExit));
        Assert.Contains("Wwise to 16-bit PCM", looseText, StringComparison.Ordinal);
        Assert.Contains("Decoded 2 file(s)", batchText, StringComparison.Ordinal);
        Assert.Equal(WwiseFixture.PcmData(30),
            (await File.ReadAllBytesAsync(Path.Combine(one, "7.wav"), token))[44..]);
        Assert.Equal(WwiseFixture.PcmData(80),
            (await File.ReadAllBytesAsync(Path.Combine(entry, "0000487f.wav"), token))[44..]);
        Assert.Equal(WwiseFixture.PcmData(30), (await File.ReadAllBytesAsync(
            Path.Combine(all, Female.Replace('\\', '/') + ".wav"), token))[44..]);
        Assert.Equal(WwiseFixture.PcmData(80), (await File.ReadAllBytesAsync(
            Path.Combine(all, Male.Replace('\\', '/') + ".wav"), token))[44..]);
    }

    /// <summary>
    ///     A Vorbis sound finds the game's program above the file it was given; without one the command fails, says
    ///     which program it needs and writes nothing.
    /// </summary>
    [Fact]
    public async Task DecodeFindsTheProgramAboveTheInput()
    {
        var token = TestContext.Current.CancellationToken;
        using var directory = new CliExeRunner.TempDirectory();
        var data = Directory.CreateDirectory(Path.Combine(directory.Path, "Data")).FullName;
        var input = Path.Combine(data, "7.wem");
        await File.WriteAllBytesAsync(input, WwiseFixture.Vorbis(1, 2_076, 100, [0], [1], [1], [0]), token);
        var output = Path.Combine(directory.Path, "out");

        var (missingExit, missingText) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", output], token);

        Assert.NotEqual(0, missingExit);
        Assert.Contains("Starfield.exe", missingText, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(output, "7.wav")));

        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode Vorbis.");
        await File.WriteAllBytesAsync(Path.Combine(directory.Path, "Starfield.exe"), WwiseFixture.Program(), token);
        var (exit, _) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", output], token);

        Assert.Equal(0, exit);
        Assert.Equal(44 + 2 * 2_076, new FileInfo(Path.Combine(output, "7.wav")).Length);
    }

    /// <summary>A Property/Value table row, whatever border character the recording console draws.</summary>
    private static void AssertRow(string output, string property, string value)
    {
        Assert.Matches(Regex.Escape(property) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S", output);
    }
}
