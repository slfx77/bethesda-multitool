using System.Globalization;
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
///     device rule, <c>--loop</c> takes XMIDI's vocabulary (once by default, passes:K, stream; markers refused for an
///     HMI song before anything is written), and <c>info</c> reports the reader's facts and the player's (each track's
///     output channel, the drum velocities it scales, the loop end and the once-through span) instead of the old "not
///     converted" note. Every input is synthetic; the command runs against a recording console.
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

        // Once through by default: the 4 note-ons before the loop end at 720 (the stream played 6 and ran to 726).
        Assert.Contains(
            "2 track(s) for device A000, 4 note-ons, loop: once through, 720 ticks (6.000 s), source loop repeats from tick 0",
            text, StringComparison.Ordinal);
    }

    /// <summary>A loose HMI payload named like its MIDI output is refused before its original bytes can be replaced.</summary>
    [Fact]
    public async Task Decode_HmiNamedMidIntoItsOwnFolder_PreservesOriginalInput()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var original = HmiMidiConverterTests.Vector();
        var input = Path.Combine(directory.Path, "VECTOR.mid");
        await File.WriteAllBytesAsync(input, original, TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(AudioCommand.Create(),
            ["decode", input, "-o", directory.Path], TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        Assert.Contains("cannot replace its original input", text, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        Assert.Equal(input, Assert.Single(Directory.GetFiles(directory.Path)));
    }

    /// <summary>
    ///     The loop choice reaches every route. VECTOR.HMI's drums play at velocity 0 (a fresh drum volume), so the
    ///     notes that sound are its channel-0 strikes: 2 once through, 4 in two passes, 3 in the stream (its tail note
    ///     too).
    /// </summary>
    [Theory]
    [InlineData("loose", null, 720, 2)]
    [InlineData("entry", null, 720, 2)]
    [InlineData("all", null, 720, 2)]
    [InlineData("loose", "once", 720, 2)]
    [InlineData("entry", "passes:2", 1440, 4)]
    [InlineData("all", "passes:2", 1440, 4)]
    [InlineData("loose", "passes:2", 1440, 4)]
    [InlineData("loose", "stream", 726, 3)]
    [InlineData("entry", "stream", 726, 3)]
    [InlineData("all", "stream", 726, 3)]
    public async Task Decode_LoopChoiceReachesLooseEntryAndBatchExports(string route, string? mode, long expectedEnd,
        int expectedStrikes)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var vector = HmiMidiConverterTests.Vector();
        var input = Path.Combine(directory.Path, route == "loose" ? "VECTOR.HMI" : "MIDI.BSA");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input,
            route == "loose" ? vector : DaggerfallBlockFixture.Archive(("VECTOR.HMI", vector)),
            TestContext.Current.CancellationToken);
        var args = new List<string> { "decode", input, "-o", output };
        if (mode is not null)
        {
            args.AddRange(["--loop", mode]);
        }

        if (route == "entry")
        {
            args.AddRange(["-e", "VECTOR.HMI"]);
        }
        else if (route == "all")
        {
            args.Add("--all");
        }

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), [.. args], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        var midi = await File.ReadAllBytesAsync(Path.Combine(output, "VECTOR.mid"),
            TestContext.Current.CancellationToken);
        var choice = HmiLoopExport.From(XmidiLoopExport.Parse(mode));
        Assert.Equal(HmiFile.Parse(vector, "VECTOR.HMI").ToStandardMidi(loop: choice), midi);
        var lines = StandardMidiTestReader.Describe(midi);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"{expectedEnd} FF 2F 00"), lines[^1]);
        Assert.Equal(expectedStrikes, lines.Count(static l => l.Split(' ') is [_, ['9', _], _, var velocity] &&
                                                              velocity != "00"));
        Assert.Equal(mode == "stream" ? 2 : 0, lines.Count(static l => l.Contains(" FF06 ", StringComparison.Ordinal)));

        // A quiet --all batch writes no Wrote line, so it names the passes label once, after its songs; nowhere else.
        Assert.Equal(route == "all" && mode == "passes:2",
            text.Contains("1 HMI song(s) at --loop passes:2: jump rules verified against FALL.EXE 1.07 by emulation",
                StringComparison.Ordinal));
    }

    /// <summary>
    ///     A version 0x010A VOC holding one 8-bit sound block at time constant 131 (8,000 Hz), four samples.
    /// </summary>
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

    [Theory]
    [InlineData("loose")]
    [InlineData("all")]
    public async Task Decode_Markers_IsRefusedForAnHmiSong_BeforeAnythingIsWritten(string route)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var vector = HmiMidiConverterTests.Vector();
        var input = Path.Combine(directory.Path, route == "loose" ? "VECTOR.HMI" : "MIDI.BSA");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input,
            route == "loose"
                ? vector
                : DaggerfallBlockFixture.Archive(("A.VOC", Voc()),
                    ("B.HMI", HmiFileTests.Song(HmiSongFixture.Tag, 2, 1)), ("VECTOR.HMI", vector)),
            TestContext.Current.CancellationToken);
        string[] args = route == "loose"
            ? ["decode", input, "-o", output, "--loop", "markers"]
            : ["decode", input, "--all", "-o", output, "--loop", "markers"];

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), args, TestContext.Current.CancellationToken);

        // An HMI stream already carries the markers, so XMIDI's 'markers' has no HMI counterpart. The batch refuses
        // before its first entry, a sound it would convert: a refusal met at the first HMI song (B.HMI) would have
        // written A.wav first, one met at the first looping song (VECTOR.HMI) A.wav and B.mid. The output directory
        // itself is made before the input is read, so it exists, empty.
        Assert.Equal(1, exitCode);
        Assert.Contains("'markers' applies to XMIDI songs only", text, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(output));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Decode_PassesOnASongWithoutALoop_SaysTheCountDoesNotApply(bool batch)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var song = HmiFileTests.Song(HmiSongFixture.Tag, 2, 1);
        var input = Path.Combine(directory.Path, batch ? "MIDI.BSA" : "FOLK3.HMI");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, batch ? DaggerfallBlockFixture.Archive(("FOLK3.HMI", song)) : song,
            TestContext.Current.CancellationToken);
        string[] args = batch
            ? ["decode", input, "--all", "-o", output, "--loop", "passes:3"]
            : ["decode", input, "-o", output, "--loop", "passes:3"];

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), args, TestContext.Current.CancellationToken);

        // FOLK3's case: nothing repeats, the song plays to its end (its stream's file), and the count is named as
        // not applying, on the Wrote line or, in a quiet batch, as a note.
        Assert.Equal(0, exitCode);
        Assert.Contains(
            batch
                ? "FOLK3.HMI: no global loop: played to the end of track; passes:3 does not apply"
                : "loop: 3 passes, 36 ticks (0.300 s), no global loop: played to the end of track; passes:3 does not apply",
            text, StringComparison.Ordinal);
        Assert.Equal(HmiFile.Parse(song, "FOLK3.HMI").ToStandardMidi(loop: HmiLoopExport.Stream),
            await File.ReadAllBytesAsync(Path.Combine(output, "FOLK3.mid"), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("passes:2",
        "2 track(s) for device A000, 8 note-ons, loop: 2 passes, 1,440 ticks (12.000 s), source loop repeats from tick 0; jump rules verified against FALL.EXE 1.07 by emulation")]
    [InlineData("stream",
        "2 track(s) for device A000, 6 note-ons, loop: the stored stream straight through, 726 ticks (6.050 s), to the end of track")]
    public async Task Decode_NamesTheLoopChoiceAndWhereTheFileEnds(string mode, string expected)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "VECTOR.HMI");
        await File.WriteAllBytesAsync(input, HmiMidiConverterTests.Vector(), TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["decode", input, "-o", Path.Combine(directory.Path, "out"), "--loop", mode],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains(expected, text, StringComparison.Ordinal);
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
        AssertRow(text, "Drums (stored stream)",
            "3 note(s) on channel 9, 3 velocity(ies) scaled by its volume (master volume 127)");
        AssertRow(text, "Loop", "loop 0 to 720 ticks (0.000 to 6.000 s)");
        AssertRow(text, "Loop end", "FE 15 in track 0 to branch 0x0180, forever; no track resumes late after a jump");

        // The default export's span beside the stored length: once through ends at the FE 15, 720, not at 726.
        AssertRow(text, "Once through", "720 ticks (6.000 s), source loop repeats from tick 0");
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
        AssertRow(text, "Once through", "20 ticks (0.167 s), to the end of track");
        Assert.DoesNotContain("Loop end", text, StringComparison.Ordinal);
        Assert.Contains("'[F]FM ONLY'", text, StringComparison.Ordinal);

        // The FM-only track has no output channel under A000: "-".
        Assert.Matches(@"1\s+\S\s+1\s+\S\s+-\s+\S\s+A002\s", text);
    }

    /// <summary>
    ///     The Loop end and Once through rows across the loop shapes: LOOPVEC (FE 15 in track 1), its tracks reordered
    ///     so the FE 15 is in track 2, a counter reset to 3 (once stops at the first jump), one reset to 0 (it falls
    ///     through, so once plays to the end of track), one no FE 14 ahead of the FE 15 sets (once refuses it), and a
    ///     song without a global loop that reaches an FE 13 (no Loop end row; once refuses it).
    /// </summary>
    [Theory]
    [InlineData("loopvec",
        "FE 15 in track 1 to branch 0x0180, forever; track 0 resumes one tick late after each jump",
        "100 ticks (0.833 s), source loop repeats from tick 10")]
    [InlineData("loop end in track 2",
        "FE 15 in track 2 to branch 0x0180, forever; tracks 0 to 1 resume one tick late after each jump",
        "100 ticks (0.833 s), source loop repeats from tick 10")]
    [InlineData("reset 3",
        "FE 15 in track 1 to branch 0x0180, counted, reset to 3 (once stops at its first jump; passes refuses it); track 0 resumes one tick late after each jump",
        "100 ticks (0.833 s), source loop repeats from tick 10")]
    [InlineData("reset 0",
        "FE 15 in track 1 to branch 0x0180, counter reset to 0, so it falls through (once plays to the end of track; passes refuses it); track 0 resumes one tick late after each jump",
        "110 ticks (0.917 s), to the end of track: the global loop's counter resets to 0, so its FE 15 falls through")]
    [InlineData("unlinked",
        "FE 15 in track 1 to branch 0x0180, its counter set by no FE 14 or FE 12 ahead of it (once and passes refuse it); track 0 resumes one tick late after each jump",
        "not modeled: LOOPVEC.HMI track 1 at tick 100: the global loop end tests a counter that no FE 14 or FE 12 ahead of it sets")]
    [InlineData("FE 13", null,
        "not modeled: LOOPVEC.HMI track 0 at tick 0: the play reaches an FE 13 (local loop end), whose branch is not modeled")]
    public async Task Info_NamesTheLoopEndAndWhereOnceThroughEnds(string song, string? loopEnd, string onceThrough)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var tracks = HmiLoopPlaybackTests.LoopVectorTracks();
        byte[] bytes = song switch
        {
            "loopvec" => HmiLoopPlaybackTests.LoopVector(),
            "loop end in track 2" => HmiSongFixture.Build([tracks[0], tracks[2], tracks[1]]),
            "reset 3" => HmiLoopPlaybackTests.LoopVector(3),
            "reset 0" => HmiLoopPlaybackTests.LoopVector(0),
            "unlinked" => HmiLoopPlaybackTests.LoopVector(counterShift: 1),
            _ => HmiSongFixture.Build([
                new HmiSongFixture.Track
                {
                    Channel = 0,
                    Events =
                    [
                        0x00, 0xB0, 0x69, 0x01,
                        0x00, 0xFE, 0x13, 0x05, 0x00, 0x00, 0x01, 0x00, 0x00, 0x02, 0x01, 0x00, 0x00,
                        0x0A, 0xB0, 0x69, 0x00, 0x00, 0xFF, 0x2F, 0x00
                    ]
                }
            ])
        };
        var input = Path.Combine(directory.Path, "LOOPVEC.HMI");
        await File.WriteAllBytesAsync(input, bytes, TestContext.Current.CancellationToken);

        var (exitCode, text) = await SemanticTes3CommandInvoker.InvokeAsync(
            AudioCommand.Create(), ["info", input], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        if (loopEnd is null)
        {
            Assert.DoesNotContain("Loop end", text, StringComparison.Ordinal);
        }
        else
        {
            AssertRow(text, "Loop end", loopEnd);
        }

        Assert.Matches(Regex.Escape("Once through") + @"\s+\S\s+" + Regex.Escape(onceThrough), text);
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
