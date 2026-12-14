using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

/// <summary>
///     <c>audio info</c> and <c>audio decode</c> on the New Vegas PlayStation 3 sounds, RIFF WAVE in IMA ADPCM, every
///     input hand-built: info reports the blocks, the fact count and the bytes after the RIFF; decode writes 16-bit PCM
///     cut to the fact count, loose, as an archive entry and in an <c>--all</c> batch that keeps the voice folders.
///     Before, decode refused them as "WAVE format 17" and info failed the same way.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioImaAdpcmCommandTests
{
    private const string Female = @"sound\voice\falloutnv.esm\femaleadult04\ves34vault_greeting_0015a207_1";
    private const string Male = @"sound\voice\falloutnv.esm\maleadult01\ves34vault_greeting_0015a207_1";

    /// <summary>
    ///     <c>audio info</c> on a voice line of two 1,024-byte blocks and 12 bytes of a third, a fact count of 4,095 and a
    ///     block after the RIFF reports each through the reader decode uses.
    /// </summary>
    /// <returns>A task that completes when the report was read.</returns>
    [Fact]
    public async Task InfoReportsTheBlocksTheFactCountAndTheBytesAfterTheRiff()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "line.adp");
        await File.WriteAllBytesAsync(input,
            ImaAdpcmWaveTests.Wave(1, 48_000, 1_024, 2, 12, fact: 4_095, trailing: 1_024),
            TestContext.Current.CancellationToken);

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(), ["info", input],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("line.adp RIFF/WAVE, IMA ADPCM", output, StringComparison.Ordinal);
        AssertRow(output, "Format", "IMA ADPCM (0x0011), 4-bit");
        AssertRow(output, "Sample rate", "48000 Hz");
        AssertRow(output, "Channels", "1");
        AssertRow(output, "Block", "1024 bytes, 2041 frames");
        AssertRow(output, "Data bytes", "2,060");
        AssertRow(output, "Blocks", "2, then 12 byte(s) of one more");
        AssertRow(output, "Frames", "4,095 (fact; the blocks decode to 4,099)");
        AssertRow(output, "Duration", "0.085 s");
        AssertRow(output, "After the RIFF", "1,024 byte(s), not decoded");
    }

    /// <summary>
    ///     A loose voice line, an archive entry named by <c>-e</c>, and an <c>--all</c> batch over two voice types that
    ///     share a file name decode to the reference decoder's samples cut to the fact count; the batch keeps each voice
    ///     folder, so neither line replaces the other, and passes over the lip file.
    /// </summary>
    /// <returns>A task that completes when every output was compared.</returns>
    [Fact]
    public async Task DecodeWritesTheFactFramesAsPcmLooseByEntryAndInABatch()
    {
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode IMA ADPCM.");
        using var directory = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var female = ImaAdpcmWaveTests.Wave(1, 48_000, 1_024, 2, 12, fact: 4_095, seed: 7);
        var male = ImaAdpcmWaveTests.Wave(2, 48_000, 2_048, 1, 24, fact: 2_052, seed: 11);
        var femalePcm = ImaAdpcmWaveTests.ExpectedPcm(female, 1, 48_000, 1_024, 4_095);
        var malePcm = ImaAdpcmWaveTests.ExpectedPcm(male, 2, 48_000, 2_048, 2_052);
        var loose = Path.Combine(directory.Path, "line.adp");
        await File.WriteAllBytesAsync(loose, female, token);
        var archive = Path.Combine(directory.Path, "FALLOUT - VOICES1.BSA");
        using (var writer = new BsaWriter(false))
        {
            writer.AddFile(Female + ".adp", female);
            writer.AddFile(Female + ".lip", "LIP data"u8.ToArray());
            writer.AddFile(Male + ".adp", male);
            writer.Write(archive, token);
        }

        var looseOutput = Path.Combine(directory.Path, "loose");
        var one = Path.Combine(directory.Path, "one");
        var all = Path.Combine(directory.Path, "all");
        var (looseExit, looseText) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", loose, "-o", looseOutput], token);
        var (entryExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", archive, "-e", Male + ".adp", "-o", one], token);
        var (batchExit, batchText) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", archive, "--all", "-o", all], token);

        Assert.Equal((0, 0, 0), (looseExit, entryExit, batchExit));
        Assert.Contains("IMA ADPCM to 16-bit PCM", looseText, StringComparison.Ordinal);
        Assert.Equal(femalePcm, await File.ReadAllBytesAsync(Path.Combine(looseOutput, "line.wav"), token));
        Assert.Equal(malePcm, await File.ReadAllBytesAsync(
            Path.Combine(one, "ves34vault_greeting_0015a207_1.wav"), token));
        Assert.Contains("Decoded 2 file(s)", batchText, StringComparison.Ordinal);
        Assert.Equal(femalePcm, await File.ReadAllBytesAsync(Path.Combine(all, Female.Replace('\\', '/') + ".wav"), token));
        Assert.Equal(malePcm, await File.ReadAllBytesAsync(Path.Combine(all, Male.Replace('\\', '/') + ".wav"), token));
        Assert.Equal(2, Directory.GetFiles(all, "*", SearchOption.AllDirectories).Length);
    }

    /// <summary>A Property/Value table row, whatever border character the recording console draws.</summary>
    private static void AssertRow(string output, string property, string value)
    {
        Assert.Matches(Regex.Escape(property) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S", output);
    }
}
