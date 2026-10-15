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
///     still reports as before. The XMIDI table says where the notes end and where a sequence loops, not only
///     the converted file's length, and RIFF/WAVE reports through the reader decode passes it through with.
///     Every input is synthetic; the command runs against a recording console.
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
        AssertRow(output, "Notes end", "180 ticks (2.500 s)");
        AssertRow(output, "Loop", "none");
        Assert.DoesNotContain("Creative Voice", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     SUNNYDAY.XMI's shape: FOR (CC 116, count 0) at tick 30, a note to tick 80, 60 BPM from tick 60, NEXT (CC 117)
    ///     at tick 90, then a 254-tick rest and one controller. The length runs to that controller; the table also says
    ///     where the notes end and where the sequence loops, through the tempo map.
    /// </summary>
    private static byte[] LoopingXmidi()
    {
        byte[] events =
        [
            0x1E, 0xBF, 0x74, 0x00, // 30 ticks, then FOR (count 0: forever)
            0x90, 60, 100, 50, // NOTE ON held 50 ticks: released on tick 80
            0x1E, 0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40, // tick 60: 1,000,000 us per quarter (60 BPM)
            0x1E, 0xBF, 0x75, 0x7F, // tick 90: NEXT
            0x7F, 0x7F, 0xB5, 0x5B, 0x4C, // a 254-tick rest, then CC 91 on tick 344
            0xFF, 0x2F, 0x00
        ];
        var form = Chunk("FORM", [.. "XMID"u8, .. Chunk("TIMB", [1, 0, 0, 0]), .. Chunk("EVNT", events)]);
        var cat = Chunk("CAT ", [.. "XMID"u8, .. form]);
        var dir = Chunk("FORM", [.. "XDIR"u8, .. Chunk("INFO", [1, 0])]);
        return [.. dir, .. cat];
    }

    /// <summary>
    ///     An 8,000 Hz 8-bit mono RIFF/WAVE of 16,000 data bytes with a LIST chunk after them, declaring one byte more
    ///     than it holds, as 9 of Battlespire's SPIRE.SND entries do.
    /// </summary>
    private static byte[] Wave()
    {
        var wave = new List<byte>();
        wave.AddRange("RIFF"u8.ToArray());
        wave.AddRange(new byte[4]);
        wave.AddRange("WAVE"u8.ToArray());
        wave.AddRange("fmt "u8.ToArray());
        wave.AddRange(BitConverter.GetBytes(16));
        wave.AddRange(BitConverter.GetBytes((ushort)1)); // PCM
        wave.AddRange(BitConverter.GetBytes((ushort)1)); // mono
        wave.AddRange(BitConverter.GetBytes(8000));
        wave.AddRange(BitConverter.GetBytes(8000));
        wave.AddRange(BitConverter.GetBytes((ushort)1)); // block align
        wave.AddRange(BitConverter.GetBytes((ushort)8));
        wave.AddRange("data"u8.ToArray());
        wave.AddRange(BitConverter.GetBytes(16_000));
        wave.AddRange(Enumerable.Repeat((byte)0x80, 16_000));
        wave.AddRange("LIST"u8.ToArray());
        wave.AddRange(BitConverter.GetBytes(10));
        wave.AddRange(new byte[10]);
        var bytes = wave.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8 + 1);
        return bytes;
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

    /// <summary>
    ///     A sequence that loops and then rests: the length (344 ticks, 5.233 s) is the converted file's, and the table
    ///     says the notes end on tick 80 and the loop runs 30 to 90 ticks, 0.250 to 1.000 s through the tempo map (120 BPM
    ///     throughout would end it at 0.750 s). The table used to stop at the length.
    /// </summary>
    [Fact]
    public async Task Info_OnALoopingXmidi_SaysWhereTheNotesEndAndWhereItLoops()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "SUNNY.XMI");
        await File.WriteAllBytesAsync(path, LoopingXmidi(), TestContext.Current.CancellationToken);

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["info", path], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        AssertRow(output, "Length", "344 ticks");
        AssertRow(output, "Duration", "5.233 s");
        AssertRow(output, "Notes end", "80 ticks (0.833 s)");
        AssertRow(output, "Loop", "30 to 90 ticks (0.250 to 1.000 s), forever");
    }

    /// <summary>
    ///     <c>audio info</c> on RIFF/WAVE, loose or as a numbered archive entry like SPIRE.SND's: it used to reach the VOC
    ///     reader ("not a Creative Voice File") although <c>audio decode</c> passes the sound through. The duration is
    ///     the data chunk's, 2 s, not the file less a 44-byte header (2.002 s with the LIST chunk counted), and the RIFF
    ///     length it declares is shown beside the one decode writes.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Info_OnARiffWave_ReportsItsDataChunk(bool inArchive)
    {
        using var directory = new CliExeRunner.TempDirectory();
        string[] arguments;
        string name;
        if (inArchive)
        {
            var archive = Path.Combine(directory.Path, "GLOBAL.BSA");
            await File.WriteAllBytesAsync(archive, ArenaBsa(("NIGHT.XFM", Xmidi()), ("89", Wave())),
                TestContext.Current.CancellationToken);
            arguments = ["info", archive, "-e", "89"];
            name = "89";
        }
        else
        {
            var path = Path.Combine(directory.Path, "TEST.WAV");
            await File.WriteAllBytesAsync(path, Wave(), TestContext.Current.CancellationToken);
            arguments = ["info", path];
            name = "TEST.WAV";
        }

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), arguments, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains(name + " RIFF/WAVE, PCM (decode writes it through as .wav)", output, StringComparison.Ordinal);
        AssertRow(output, "Sample rate", "8000 Hz");
        AssertRow(output, "Bit depth", "8-bit");
        AssertRow(output, "Channels", "1");
        AssertRow(output, "Data bytes", "16,000");
        AssertRow(output, "Frames", "16,000");
        AssertRow(output, "Duration", "2.000 s");
        AssertRow(output, "Chunks", "fmt, data, LIST");
        AssertRow(output, "RIFF length", "16,055 declared, 16,054 present (decode writes 16,054)");
        Assert.DoesNotContain("Creative Voice", output, StringComparison.Ordinal);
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
