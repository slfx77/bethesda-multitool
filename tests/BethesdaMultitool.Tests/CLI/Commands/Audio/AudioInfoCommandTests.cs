using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

/// <summary>
///     <c>audio info</c> on XMIDI. It used to hand every non-HMI, non-ACM input to the VOC reader, so an
///     <c>.XMI</c> that <c>audio decode</c> converts failed with "not a Creative Voice File". It now reports
///     the facts of the reader decode converts with, for a loose file and for an archive entry, and a VOC
///     still reports as before. Every input is synthetic; the command runs against a recording console.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioInfoCommandTests
{
    /// <summary>
    ///     One sequence: a three-entry TIMB, then a note under 120 BPM and a note under 60 BPM. 24 EVNT bytes,
    ///     2 NOTE ONs, tempo events at ticks 0 and 60, the last release on tick 180: 0.5 s + 2 s = 2.5 s.
    /// </summary>
    private static byte[] Xmidi()
    {
        byte[] events =
        [
            0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20, // tempo 500,000 us per quarter (120 BPM) at tick 0
            0x90, 60, 100, 60, // NOTE ON, held 60 ticks
            60, // a 60-tick rest
            0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40, // tempo 1,000,000 us per quarter (60 BPM) at tick 60
            0x90, 64, 100, 120, // NOTE ON, held 120 ticks: released on tick 180
            0xFF, 0x2F, 0x00
        ];
        var form = Chunk("FORM", [.. "XMID"u8, .. Chunk("TIMB", [3, 0, 0, 0, 1, 0, 48, 1]), .. Chunk("EVNT", events)]);
        var cat = Chunk("CAT ", [.. "XMID"u8, .. form]);
        var dir = Chunk("FORM", [.. "XDIR"u8, .. Chunk("INFO", [1, 0])]);
        return [.. dir, .. cat];
    }

    /// <summary>An IFF chunk: four-character tag, big-endian length, body.</summary>
    private static byte[] Chunk(string tag, byte[] body)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, body.Length);
        return [.. Encoding.ASCII.GetBytes(tag), .. length, .. body];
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
            1, 6, 0, 0, 131, 0, 0x80, 0x81, 0x82, 0x83, // sound block: rate byte, codec 0, four samples
            0 // terminator
        ];
    }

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

    /// <summary>A Property/Value table row, whatever border character the recording console draws.</summary>
    private static void AssertRow(string output, string property, string value)
    {
        Assert.Matches(Regex.Escape(property) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S", output);
    }

    private static void AssertXmidiFacts(string output, string name)
    {
        Assert.Contains($"{name} XMIDI (FORM XDIR + CAT XMID): 1 sequence(s), 60 ticks per quarter note", output,
            StringComparison.Ordinal);
        AssertRow(output, "Sequence", "0");
        AssertRow(output, "TIMB entries", "3");
        AssertRow(output, "EVNT bytes", "24");
        AssertRow(output, "Note-ons", "2");
        AssertRow(output, "Tempo events", "2 (60.0 to 120.0 BPM)");
        AssertRow(output, "Length", "180 ticks");
        AssertRow(output, "Duration", "2.500 s");
        Assert.DoesNotContain("Creative Voice", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Info_OnALooseXmidiFile_ReportsTheReadersFacts()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "OPEN.XMI");
        await File.WriteAllBytesAsync(path, Xmidi(), TestContext.Current.CancellationToken);

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["info", path], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        AssertXmidiFacts(output, "OPEN.XMI");
    }

    [Fact]
    public async Task Info_OnAnXmidiArchiveEntry_ReportsTheReadersFacts()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "GLOBAL.BSA");
        await File.WriteAllBytesAsync(path, ArenaBsa(("NIGHT.XFM", Xmidi()), ("SND.VOC", Voc())),
            TestContext.Current.CancellationToken);

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["info", path, "-e", "NIGHT.XFM"], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        AssertXmidiFacts(output, "NIGHT.XFM");
    }

    /// <summary>The control: a VOC, loose or in the same archive, still goes to the VOC reader and reports its rate.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Info_OnAVoc_StillReportsItsSampleRate(bool inArchive)
    {
        using var directory = new CliExeRunner.TempDirectory();
        string[] arguments;
        if (inArchive)
        {
            var archive = Path.Combine(directory.Path, "GLOBAL.BSA");
            await File.WriteAllBytesAsync(archive, ArenaBsa(("NIGHT.XFM", Xmidi()), ("SND.VOC", Voc())),
                TestContext.Current.CancellationToken);
            arguments = ["info", archive, "-e", "SND.VOC"];
        }
        else
        {
            var path = Path.Combine(directory.Path, "SND.VOC");
            await File.WriteAllBytesAsync(path, Voc(), TestContext.Current.CancellationToken);
            arguments = ["info", path];
        }

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), arguments, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        AssertRow(output, "Sample rate", "8000 Hz");
        AssertRow(output, "Frames", "4");
        Assert.DoesNotContain("XMIDI", output, StringComparison.Ordinal);
    }
}
