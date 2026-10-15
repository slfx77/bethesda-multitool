using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

/// <summary>
///     <c>audio decode</c> and <c>audio info</c> on HMI songs: a loose file, an archive entry and <c>--all</c> write
///     exactly what <see cref="HmiFile.ToStandardMidi" /> writes, <c>--device</c> picks the tracks by FALL.EXE's
///     device rule, and <c>info</c> reports the reader's facts and the player's (each track's output channel, the
///     drum velocities it scales) instead of the old "not converted" note. Every input is synthetic; the command
///     runs against a recording console.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioHmiCommandTests
{
    private static byte[] DeviceSong()
    {
        byte[] claim = [0x00, 0xB0, 0x69, 0x01];
        byte[] end = [0x00, 0xFF, 0x2F, 0x00];
        return HmiSongFixture.Build([
            new HmiSongFixture.Track { Channel = 0, Events = [.. claim, 0x0A, 0xB0, 0x69, 0x00, .. end] },
            new HmiSongFixture.Track
            {
                Channel = 1, Devices = [0xA002], Name = "[F]FM ONLY",
                Events = [.. claim, 0x00, 0x91, 0x3C, 0x64, 0x05, 0x32, 0xB0, 0x69, 0x00, .. end]
            },
            new HmiSongFixture.Track { Channel = 2, Devices = [0xA000], Events = [.. claim, 0x14, 0xB0, 0x69, 0x00, .. end] }
        ]);
    }

    /// <summary>A Property/Value table row, whatever border character the recording console draws.</summary>
    private static void AssertRow(string output, string property, string value)
    {
        Assert.Matches(Regex.Escape(property) + @"\s+\S\s+" + Regex.Escape(value) + @"\s+\S", output);
    }

    [Fact]
    public async Task Decode_OnALooseHmiFile_WritesTheConvertersBytes()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var vector = HmiMidiConverterTests.Vector();
        var input = Path.Combine(directory.Path, "VECTOR.HMI");
        await File.WriteAllBytesAsync(input, vector, TestContext.Current.CancellationToken);
        var output = Path.Combine(directory.Path, "out");

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["decode", input, "-o", output], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Equal(HmiFile.Parse(vector, "VECTOR.HMI").ToStandardMidi(),
            await File.ReadAllBytesAsync(Path.Combine(output, "VECTOR.mid"), TestContext.Current.CancellationToken));
        Assert.Contains("2 track(s) for device A000, 6 note-ons, loop 0 to 720 ticks (0.000 to 6.000 s)", text,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Decode_WithTheFmDevice_ConvertsItsTracks_AndNamesTheOnesLeftOut()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var song = DeviceSong();
        var input = Path.Combine(directory.Path, "T.HMI");
        await File.WriteAllBytesAsync(input, song, TestContext.Current.CancellationToken);
        var output = Path.Combine(directory.Path, "out");

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["decode", input, "-o", output, "--device", "A002"],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Equal(HmiFile.Parse(song, "T.HMI").ToStandardMidi(0xA002),
            await File.ReadAllBytesAsync(Path.Combine(output, "T.mid"), TestContext.Current.CancellationToken));
        Assert.Contains("T.HMI: 1 track(s) do not play on device A002 and were left out: 2", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Decode_RefusesADeviceThatIsNotHex()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "T.HMI");
        await File.WriteAllBytesAsync(input, DeviceSong(), TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["decode", input, "-o", directory.Path, "--device", "GM"],
            TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.Contains("is not a 16-bit hex device id", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Decode_OfAnArchive_ConvertsAnEntryOrEverySong()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var first = HmiFileTests.Song(HmiSongFixture.Tag, 2, 1);
        var second = HmiMidiConverterTests.Vector();
        var archive = Path.Combine(directory.Path, "MIDI.BSA");
        await File.WriteAllBytesAsync(archive, DaggerfallBlockFixture.Archive(("D1.HMI", first), ("VECTOR.HMI", second),
            ("README.TXT", "not music"u8.ToArray())), TestContext.Current.CancellationToken);

        var one = Path.Combine(directory.Path, "one");
        var (entryExit, _) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["decode", archive, "-e", "VECTOR.HMI", "-o", one],
            TestContext.Current.CancellationToken);
        Assert.Equal(0, entryExit);
        Assert.Equal(["VECTOR.mid"], Directory.GetFiles(one).Select(static f => Path.GetFileName(f)));

        var all = Path.Combine(directory.Path, "all");
        var (allExit, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["decode", archive, "--all", "-o", all], TestContext.Current.CancellationToken);

        Assert.Equal(0, allExit);
        Assert.Contains("Decoded 2 file(s)", text, StringComparison.Ordinal);
        Assert.Equal(HmiFile.Parse(first, "D1.HMI").ToStandardMidi(),
            await File.ReadAllBytesAsync(Path.Combine(all, "D1.mid"), TestContext.Current.CancellationToken));
        Assert.Equal(HmiFile.Parse(second, "VECTOR.HMI").ToStandardMidi(),
            await File.ReadAllBytesAsync(Path.Combine(all, "VECTOR.mid"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     <c>--all</c> with a device one song has no track for skips and names that song and converts the rest. It
    ///     used to stop at that song: the converter refuses it as a caller error (InvalidOperationException), which the
    ///     batch did not catch, so nothing after it was written and the command failed. The FM-only song comes first, in
    ///     name order and in directory order, so the old batch never reached the other.
    /// </summary>
    [Fact]
    public async Task Decode_All_SkipsASongWithNoTrackForTheDevice_AndConvertsTheRest()
    {
        byte[] claim = [0x00, 0xB0, 0x69, 0x01];
        byte[] end = [0x00, 0xFF, 0x2F, 0x00];
        var fmOnly = HmiSongFixture.Build([
            new HmiSongFixture.Track
            {
                Channel = 1, Devices = [0xA002],
                Events = [.. claim, 0x00, 0x91, 0x3C, 0x64, 0x05, 0x32, 0xB0, 0x69, 0x00, .. end]
            }
        ]);
        var general = HmiMidiConverterTests.Vector();
        using var directory = new CliExeRunner.TempDirectory();
        var archive = Path.Combine(directory.Path, "MIDI.BSA");
        await File.WriteAllBytesAsync(archive, DaggerfallBlockFixture.Archive(("A_FM.HMI", fmOnly), ("B_GM.HMI", general)),
            TestContext.Current.CancellationToken);
        var output = Path.Combine(directory.Path, "all");

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["decode", archive, "--all", "-o", output], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("skipped A_FM.HMI: no track plays on device A000", text, StringComparison.Ordinal);
        Assert.Contains("Decoded 1 file(s)", text, StringComparison.Ordinal);
        Assert.Contains("(1 skipped)", text, StringComparison.Ordinal);
        Assert.Equal(["B_GM.mid"], Directory.GetFiles(output).Select(static f => Path.GetFileName(f)));
        Assert.Equal(HmiFile.Parse(general, "B_GM.HMI").ToStandardMidi(),
            await File.ReadAllBytesAsync(Path.Combine(output, "B_GM.mid"), TestContext.Current.CancellationToken));

        // The same song alone is still refused, as a caller error, with the converter's reason.
        var (oneExit, oneText) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["decode", archive, "-e", "A_FM.HMI", "-o", output],
            TestContext.Current.CancellationToken);
        Assert.Equal(1, oneExit);
        Assert.Contains("no track plays on device 0xA000", oneText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Info_OnAnHmiSong_ReportsTheSongAndItsTracks()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "VECTOR.HMI");
        await File.WriteAllBytesAsync(input, HmiMidiConverterTests.Vector(), TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["info", input], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        AssertRow(text, "Tag", "HMI-MIDISONG061595");
        AssertRow(text, "Source name", "test.mid");
        AssertRow(text, "Declared PPQN", "480");
        AssertRow(text, "Declared tempo", "120 BPM");
        AssertRow(text, "Declared meter", "4 beats per bar");
        AssertRow(text, "Controller slots", "7");
        AssertRow(text, "Device", "A000: 2 of 2 track(s)");
        AssertRow(text, "Note-ons", "6");
        AssertRow(text, "Drums", "3 note(s) on channel 9, 3 velocity(ies) scaled by its volume (master volume 127)");
        AssertRow(text, "Loop", "loop 0 to 720 ticks (0.000 to 6.000 s)");
        AssertRow(text, "Length", "726 ticks (6.050 s)");

        // The track table: index, channel, output channel, devices, events, note-ons, end tick. Channel 2 is the
        // first group to claim, so it plays on 0; the drums stay on 9.
        Assert.Matches(@"0\s+\S\s+2\s+\S\s+0\s+\S\s+A000 A002 A00A\s+\S\s+11\s+\S\s+3\s+\S\s+726", text);
        Assert.Matches(@"1\s+\S\s+9\s+\S\s+9\s+\S\s+A000 A002 A00A\s+\S\s+7\s+\S\s+3\s+\S\s+726", text);
        Assert.DoesNotContain("not converted", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Info_NamesTheTracksADeviceLeavesOut()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "T.HMI");
        await File.WriteAllBytesAsync(input, DeviceSong(), TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["info", input], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        AssertRow(text, "Device", "A000: 2 of 3 track(s); tracks 1 do not play on it");
        AssertRow(text, "Length", "20 ticks (0.167 s)");
        Assert.Contains("'[F]FM ONLY'", text, StringComparison.Ordinal);

        // The FM-only track has no output channel under A000: "-".
        Assert.Matches(@"1\s+\S\s+1\s+\S\s+-\s+\S\s+A002\s", text);
    }

    [Fact]
    public async Task Info_WithAnMpu401_PlaysTheGeneralMidiTracks()
    {
        // A001 (MPU-401) is not in any device list, and FALL.EXE still plays every track that lists A000 on it:
        // matching ids exactly would report 0 of 3.
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "T.HMI");
        await File.WriteAllBytesAsync(input, DeviceSong(), TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["info", input, "--device", "A001"], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        AssertRow(text, "Device", "A001: 2 of 3 track(s); tracks 1 do not play on it");
    }
}
