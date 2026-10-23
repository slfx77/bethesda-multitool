using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

/// <summary>
///     <c>audio decode</c> and <c>audio info</c> on the Morrowind Xbox discs' formats (Track I packages 9 and 10), every
///     input hand-built: Xbox IMA ADPCM WAVE decodes to 16-bit PCM through Shared's decoder (loose, as an archive entry,
///     and in an <c>--all</c> batch), AIFF converts to PCM WAV and reports before the VOC reader, and WMA (ASF) reports
///     its stream while <c>decode</c> refuses it by name. Before, an Xbox ADPCM WAVE was refused as "WAVE format 105"
///     and AIFF and WMA reached the VOC reader ("not a Creative Voice File").
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioConsoleFormatsCommandTests
{
    /// <summary>An Arena-style GLOBAL.BSA: u16 count, payloads back to back, then 18-byte directory records at EOF.</summary>
    private static byte[] ArenaBsa(params (string Name, byte[] Bytes)[] entries)
    {
        var bsa = new List<byte>();
        var count = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(count, (ushort)entries.Length);
        bsa.AddRange(count);
        foreach (var (_, bytes) in entries)
        {
            bsa.AddRange(bytes);
        }

        foreach (var (name, bytes) in entries)
        {
            var record = new byte[18];
            Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(14), (uint)bytes.Length);
            bsa.AddRange(record);
        }

        return [.. bsa];
    }

    /// <summary>A version 0x010A VOC holding one 8-bit sound block at time constant 131 (8,000 Hz), four samples.</summary>
    private static byte[] Voc()
    {
        const ushort version = 0x010A;
        var checksum = (ushort)(~version + 0x1234);
        return
        [
            .. "Creative Voice File"u8, 0x1A,
            26, 0,
            (byte)(version & 0xFF), (byte)(version >> 8),
            (byte)(checksum & 0xFF), (byte)(checksum >> 8),
            1, 6, 0, 0, 131, 0, 0x80, 0x81, 0x82, 0x83,
            0
        ];
    }

    /// <summary>A Property/Value table row, whatever border character the recording console draws.</summary>
    private static void AssertRow(string output, string property, string value)
    {
        Assert.Matches(Regex.Escape(property) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S", output);
    }

    /// <summary>The format tag, channels, rate and bits of a written WAV, and its 16-bit samples.</summary>
    private static async Task<((ushort Tag, ushort Channels, int Rate, ushort Bits) Format, short[] Samples)> ReadWavAsync(
        string path)
    {
        var riff = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var format = (BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(20)),
            BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(22)),
            BinaryPrimitives.ReadInt32LittleEndian(riff.AsSpan(24)),
            BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(34)));
        return (format, ConsoleAudioFixtures.PcmSamples(riff));
    }

    /// <summary>
    ///     A loose Xbox ADPCM .wav decodes to a 16-bit PCM WAV of the same name holding the hand-computed samples, mono
    ///     and stereo; nothing reaches the VOC reader.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Decode_LooseXboxAdpcm_WritesSixteenBitPcm(int channels)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "cave_wind.wav");
        var output = Path.Combine(directory.Path, "decoded");
        var block = channels == 1 ? ConsoleAudioFixtures.MonoBlock() : ConsoleAudioFixtures.StereoBlock();
        await File.WriteAllBytesAsync(input, ConsoleAudioFixtures.XboxWave(channels, block),
            TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", output], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("Xbox IMA ADPCM decoded", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Creative Voice", text, StringComparison.Ordinal);
        var (format, samples) = await ReadWavAsync(Path.Combine(output, "cave_wind.wav"));
        Assert.Equal(((ushort)1, (ushort)channels, ConsoleAudioFixtures.Rate, (ushort)16), format);
        Assert.Equal(channels == 1 ? ConsoleAudioFixtures.MonoSamples() : ConsoleAudioFixtures.StereoSamples(), samples);
    }

    /// <summary>
    ///     In an archive, by <c>-e</c> and in an <c>--all</c> batch: the Xbox ADPCM entry decodes, the AIFF entry (named
    ///     .WAV) converts, and the VOC still decodes beside them; the WMA entry is named and counted as skipped, as a
    ///     single-file decode refuses it, where before it was passed over uncounted.
    /// </summary>
    [Fact]
    public async Task Decode_ArchiveEntriesAndBatch_DecodeXboxAdpcmAndAiff()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var archive = Path.Combine(directory.Path, "GLOBAL.BSA");
        await File.WriteAllBytesAsync(archive, ArenaBsa(
                ("CAVE.WAV", ConsoleAudioFixtures.XboxWave(1, ConsoleAudioFixtures.MonoBlock())),
                ("STEP.WAV", ConsoleAudioFixtures.MonoAiff()),
                ("SND.VOC", Voc()),
                ("MUSIC.WMA", ConsoleAudioFixtures.Asf())),
            TestContext.Current.CancellationToken);
        var one = Path.Combine(directory.Path, "one");
        var all = Path.Combine(directory.Path, "all");

        var (entryExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", archive, "-e", "CAVE.WAV", "-o", one], TestContext.Current.CancellationToken);
        var (batchExit, batchText) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", archive, "--all", "-o", all], TestContext.Current.CancellationToken);

        Assert.Equal((0, 0), (entryExit, batchExit));
        Assert.Equal(ConsoleAudioFixtures.MonoSamples(), (await ReadWavAsync(Path.Combine(one, "CAVE.wav"))).Samples);
        Assert.Contains("Decoded 3 file(s)", batchText, StringComparison.Ordinal);
        Assert.Contains("(1 skipped)", batchText, StringComparison.Ordinal);
        Assert.Contains("MUSIC.WMA: Windows Media Audio (ASF)", batchText, StringComparison.Ordinal);
        Assert.Equal(ConsoleAudioFixtures.MonoSamples(), (await ReadWavAsync(Path.Combine(all, "CAVE.wav"))).Samples);
        var step = await ReadWavAsync(Path.Combine(all, "STEP.wav"));
        short[] stepSamples = [0x0102, -2, short.MaxValue, short.MinValue];
        Assert.Equal(((ushort)1, (ushort)1, 44_100, (ushort)16), step.Format);
        Assert.Equal(stepSamples, step.Samples);
        Assert.True(File.Exists(Path.Combine(all, "SND.wav")));
    }

    /// <summary>
    ///     A single-file decode whose WAV would replace its own input is refused before anything is written: with
    ///     <c>-o</c> naming the input's folder, an Xbox ADPCM or AIFF .wav would be overwritten by its conversion. Exit 1,
    ///     the input's bytes unchanged; on Windows also with the folder spelled in upper case, which names the same file
    ///     there. The near miss: another <c>-o</c> writes the conversion.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Decode_IntoTheInputsOwnFolder_IsRefusedAndLeavesTheInput(bool aiff)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "runl2.wav");
        var original = aiff
            ? ConsoleAudioFixtures.MonoAiff()
            : ConsoleAudioFixtures.XboxWave(1, ConsoleAudioFixtures.MonoBlock());
        await File.WriteAllBytesAsync(input, original, TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", directory.Path], TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.Contains("would overwrite it", text, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        if (OperatingSystem.IsWindows())
        {
            var (upperExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
                ["decode", input, "-o", directory.Path.ToUpperInvariant()], TestContext.Current.CancellationToken);
            Assert.Equal(1, upperExit);
            Assert.Equal(original, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        }

        var elsewhere = Path.Combine(directory.Path, "decoded");
        var (elsewhereExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", elsewhere], TestContext.Current.CancellationToken);
        Assert.Equal(0, elsewhereExit);
        Assert.True(File.Exists(Path.Combine(elsewhere, "runl2.wav")));
        Assert.Equal(original, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     <c>audio info</c> on an Xbox ADPCM .wav reports the reader decode uses: rate, channels, the 36-byte block of 64
    ///     frames, and a data chunk that declares 108 bytes beside the 72 it holds.
    /// </summary>
    [Fact]
    public async Task Info_XboxAdpcm_ReportsItsBlocksAndDeclaredData()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "Hlo_AF120.wav");
        byte[] blocks = [.. ConsoleAudioFixtures.MonoBlock(), .. ConsoleAudioFixtures.MonoBlock()];
        await File.WriteAllBytesAsync(input, ConsoleAudioFixtures.XboxWave(1, blocks, declaredData: 108),
            TestContext.Current.CancellationToken);

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(), ["info", input],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("Hlo_AF120.wav RIFF/WAVE, Xbox IMA ADPCM", output, StringComparison.Ordinal);
        AssertRow(output, "Format", "Xbox IMA ADPCM (0x0069), 4-bit");
        AssertRow(output, "Sample rate", "22050 Hz");
        AssertRow(output, "Channels", "1");
        AssertRow(output, "Block", "36 bytes, 64 frames");
        AssertRow(output, "Data bytes", "72 present, 108 declared");
        AssertRow(output, "Blocks", "2");
        AssertRow(output, "Frames", "128");
        AssertRow(output, "Duration", "0.006 s");
        Assert.DoesNotContain("Creative Voice", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An AIFF named .wav reports as AIFF, before the VOC reader that used to call it "not a Creative Voice File", and
    ///     decodes to a PCM WAV of the same stem.
    /// </summary>
    [Fact]
    public async Task InfoAndDecode_AiffNamedWav_AreNotReadAsVoc()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "runl2.wav");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, ConsoleAudioFixtures.MonoAiff(), TestContext.Current.CancellationToken);

        var (infoExit, info) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(), ["info", input],
            TestContext.Current.CancellationToken);
        var (decodeExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", output], TestContext.Current.CancellationToken);

        Assert.Equal((0, 0), (infoExit, decodeExit));
        Assert.Contains("runl2.wav AIFF", info, StringComparison.Ordinal);
        AssertRow(info, "Sample rate", "44100 Hz");
        AssertRow(info, "Bit depth", "16-bit");
        AssertRow(info, "Frames", "4");
        AssertRow(info, "Chunks", "COMM, APPL, SSND");
        Assert.DoesNotContain("Creative Voice", info, StringComparison.Ordinal);
        var (format, samples) = await ReadWavAsync(Path.Combine(output, "runl2.wav"));
        short[] expected = [0x0102, -2, short.MaxValue, short.MinValue];
        Assert.Equal(((ushort)1, (ushort)1, 44_100, (ushort)16), format);
        Assert.Equal(expected, samples);
    }

    /// <summary>
    ///     <c>audio info</c> on a .wma reports its ASF stream: codec, rate, channels, bit rate and duration. <c>audio
    ///     decode</c> refuses it by name, writing nothing: the cross-platform CLI has no WMA decoder.
    /// </summary>
    [Fact]
    public async Task InfoAndDecode_Wma_ReportsTheStreamAndRefusesToDecode()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "Morrowind Title.wma");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, ConsoleAudioFixtures.Asf(), TestContext.Current.CancellationToken);

        var (infoExit, info) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(), ["info", input],
            TestContext.Current.CancellationToken);
        var (decodeExit, decode) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", output], TestContext.Current.CancellationToken);

        Assert.Equal(0, infoExit);
        AssertRow(info, "Codec", "WMA version 2 (0x0161)");
        AssertRow(info, "Sample rate", "44100 Hz");
        AssertRow(info, "Channels", "2");
        AssertRow(info, "Bit rate", "128,000 bit/s");
        AssertRow(info, "Duration", "114.380 s (play duration less preroll)");
        Assert.DoesNotContain("Creative Voice", info, StringComparison.Ordinal);
        Assert.Equal(1, decodeExit);
        Assert.Contains("Windows Media Audio (ASF)", decode, StringComparison.Ordinal);
        Assert.DoesNotContain("Creative Voice", decode, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(output));
    }
}
