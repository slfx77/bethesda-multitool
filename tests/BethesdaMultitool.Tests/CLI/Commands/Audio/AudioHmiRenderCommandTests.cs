using System.Buffers.Binary;
using System.CommandLine;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using BethesdaMultitool.CLI.Commands.Audio;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Audio;

/// <summary>
///     <c>audio decode &lt;HMI&gt; --render gm</c> (slice S2): beside the .mid, every route (a loose song, an archive
///     entry, <c>--all</c>) writes <c>&lt;stem&gt;.gm.wav</c> and <c>&lt;stem&gt;.render.json</c> through the one export
///     service the Assets pane uses (<see cref="HmiMusicExport" />), with <c>--loop</c>, <c>--float</c> and
///     <c>--master-volume</c> reaching the render; an FM song renders only when asked and is labeled; what cannot be
///     rendered is refused before anything is written. The bank is the synthetic one (<see cref="SoundFontTestBank" />),
///     handed to the command's factory in place of the shipped bank; the command runs against a recording console.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class AudioHmiRenderCommandTests
{
    private static Command Audio()
    {
        return AudioCommand.Create(static () => SoundFontTestBank.Bank());
    }

    private static Task<(int ExitCode, string Output)> InvokeAsync(Command command, string[] arguments)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(command, arguments, TestContext.Current.CancellationToken);
    }

    /// <summary>Channel 0 at CC 7 127 with one note of velocity 127; no global loop; it ends at tick 120.</summary>
    private static byte[] Loud()
    {
        byte[] events = [0x00, 0xB0, 0x69, 0x01, 0x00, 0xB0, 0x07, 0x7F, 0x00, 0x90, 0x3C, 0x7F, 0x3C, 0x78, 0xFF, 0x2F, 0x00];
        return HmiSongFixture.Build([new HmiSongFixture.Track { Channel = 0, Events = events }]);
    }

    private static string[] Files(string directory)
    {
        return [.. Directory.GetFiles(directory).Select(static f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];
    }

    private static async Task<JsonDocument> ReceiptAsync(string path)
    {
        return JsonDocument.Parse(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Each route writes the .mid, the render and its receipt; the WAV is byte for byte the export service's render of
    ///     the same song, which sounds (so the comparison sees samples, not silence), so the CLI and the Assets pane share
    ///     one path, and the receipt names what was read: the loose file, or the archive with its entry and hash. A loose
    ///     song or an entry prints its render line; a batch prints its summary.
    /// </summary>
    [Theory]
    [InlineData("loose")]
    [InlineData("entry")]
    [InlineData("all")]
    public async Task DecodeRenderGm_WritesTheMidTheWaveAndItsReceipt(string route)
    {
        using var directory = new CliExeRunner.TempDirectory();
        using var reference = new CliExeRunner.TempDirectory();
        var song = Loud();
        var archive = DaggerfallBlockFixture.Archive(("OVERSNOW.HMI", song));
        var input = Path.Combine(directory.Path, route == "loose" ? "OVERSNOW.HMI" : "MIDI.BSA");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, route == "loose" ? song : archive, TestContext.Current.CancellationToken);
        var args = new List<string> { "decode", input, "-o", output, "--render", "gm" };
        if (route == "entry")
        {
            args.AddRange(["-e", "OVERSNOW.HMI"]);
        }
        else if (route == "all")
        {
            args.Add("--all");
        }

        var (exitCode, text) = await InvokeAsync(Audio(), [.. args]);

        Assert.Equal(0, exitCode);
        string[] files = ["OVERSNOW.gm.wav", "OVERSNOW.mid", "OVERSNOW.render.json"];
        Assert.Equal(files, Files(output));
        Assert.Equal(HmiFile.Parse(song, "OVERSNOW.HMI").ToStandardMidi(),
            await File.ReadAllBytesAsync(Path.Combine(output, "OVERSNOW.mid"), TestContext.Current.CancellationToken));
        var expected = HmiMusicExport.WriteGeneralMidi(HmiMusicSource.FromBytes(song, "OVERSNOW.HMI", "other", null, null),
            new HmiRenderRequest(HmiFile.DefaultDevice, HmiPlayer.DefaultMasterVolume, HmiLoopExport.Once,
                MusicSampleFormat.Pcm16), new MeltySynthGmRenderer(SoundFontTestBank.Bank()), reference.Path, false,
            TestContext.Current.CancellationToken);
        Assert.Equal(await File.ReadAllBytesAsync(expected.WavePath, TestContext.Current.CancellationToken),
            await File.ReadAllBytesAsync(Path.Combine(output, "OVERSNOW.gm.wav"), TestContext.Current.CancellationToken));

        Assert.NotNull(expected.Receipt.Output.PeakDbfs);
        using var receipt = await ReceiptAsync(Path.Combine(output, "OVERSNOW.render.json"));
        var read = receipt.RootElement.GetProperty("input");
        (string Source, string? Entry, string? Container) identity = ("OVERSNOW.HMI", null, null);
        if (route != "loose")
        {
            identity = ("MIDI.BSA", "OVERSNOW.HMI", Convert.ToHexStringLower(SHA256.HashData(archive)));
        }

        Assert.Equal(identity, (read.GetProperty("source").GetString(), read.GetProperty("entry").GetString(),
            read.GetProperty("containerSha256").GetString()));
        if (route == "all")
        {
            Assert.Contains("Rendered 1 HMI song(s) on General MIDI (MeltySynth 2.4.1 at -4.5 dB, game master volume 127)",
                text, StringComparison.Ordinal);
            Assert.Contains("Decoded 1 file(s)", text, StringComparison.Ordinal);
        }
        else
        {
            // One note on one channel: a voice at a time, its tail ended by the quiet rule or the 10 s limit. The line
            // names the renderer's one fixed level apart from the game's master volume.
            Assert.Matches(
                @"General MIDI song \(FALL\.EXE table A slot 32, read\), MeltySynth 2\.4\.1 at -4\.5 dB \(one fixed level\), " +
                @"synthetic test bank, game master volume 127, loop: once through, 1\.000 s \+ \d+\.\d{3} s tail \((quiet|10 s limit)\), " +
                @"peak -\d+\.\d dBFS, RMS -\d+\.\d dBFS, polyphony peak 1, 16-bit PCM, 0 sample\(s\) clipped, not normalized; " +
                @"receipt OVERSNOW\.render\.json", text);
        }
    }

    /// <summary>
    ///     <c>--loop passes:2</c> and <c>--float</c> reach the render: the song plays to its second loop end (tick 1,440),
    ///     the WAV is 32-bit float (format 3), the render line names the jump rules' status, and the .mid takes the same
    ///     loop. Near miss: a render that ignored the loop would stop at 720.
    /// </summary>
    [Fact]
    public async Task DecodeRenderGm_TakesTheLoopCountAndFloat()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var vector = HmiMidiConverterTests.Vector();
        var input = Path.Combine(directory.Path, "OVERSNOW.HMI");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, vector, TestContext.Current.CancellationToken);

        var (exitCode, text) = await InvokeAsync(Audio(),
            ["decode", input, "-o", output, "--render", "gm", "--float", "--loop", "passes:2"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("loop: 2 passes, 12.000 s + 0.500 s tail (quiet)", text, StringComparison.Ordinal);
        Assert.Contains("32-bit float, 0 sample(s) beyond full scale, not normalized; " + HmiLoopExport.JumpRuleStatus,
            text, StringComparison.Ordinal);
        var wave = await File.ReadAllBytesAsync(Path.Combine(output, "OVERSNOW.gm.wav"), TestContext.Current.CancellationToken);
        Assert.Equal(3, BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(20)));
        using var receipt = await ReceiptAsync(Path.Combine(output, "OVERSNOW.render.json"));
        var playback = receipt.RootElement.GetProperty("playback");
        Assert.Equal(("passes:2", 1_440L, 1), (playback.GetProperty("loop").GetString(),
            playback.GetProperty("stopTick").GetInt64(), playback.GetProperty("jumps").GetInt32()));
        Assert.Equal(HmiFile.Parse(vector, "OVERSNOW.HMI").ToStandardMidi(loop: HmiLoopExport.ForPasses(2)),
            await File.ReadAllBytesAsync(Path.Combine(output, "OVERSNOW.mid"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     What a render cannot make is refused before anything is written: the stored stream (the .mid's only) and
    ///     XMIDI's markers, each with the render's own reason, --float without a render, a render that is not gm, master
    ///     volume 128 without a render (a .mid cannot hold it) or above 128, and a driver type that is not General MIDI.
    ///     Each names its reason. Near miss for markers: the loop's own refusal, which offers the stream a render refuses.
    /// </summary>
    [Theory]
    [InlineData("--render gm --loop stream", "stream applies to the .mid only; a render plays once (the default) or passes:K.")]
    [InlineData("--render gm --loop markers", "markers applies to XMIDI songs only; a render plays once (the default) or passes:K.")]
    [InlineData("--float", "--float applies to a render: pass --render gm.")]
    [InlineData("--render fm", "'fm' is not a render: none (the default, the .mid only) or gm (the General MIDI device).")]
    [InlineData("--master-volume 128", "--master-volume 128 renders only: the engine then sends data bytes of 128")]
    [InlineData("--render gm --master-volume 129", "--master-volume takes 0 to 128")]
    [InlineData("--render gm --device A002", "--render gm plays what a General MIDI driver receives: --device A002 is not one")]
    public async Task DecodeRender_RefusesWhatItCannotWrite_BeforeWritingAnything(string options, string reason)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "OVERSNOW.HMI");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, HmiMidiConverterTests.Vector(), TestContext.Current.CancellationToken);

        var (exitCode, text) = await InvokeAsync(Audio(), ["decode", input, "-o", output, .. options.Split(' ')]);

        Assert.Equal(1, exitCode);
        Assert.Contains(reason, text, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any());
    }

    /// <summary>
    ///     A bank that cannot be loaded (none shipped beside the executable) is refused by its own message before the
    ///     first file, the .mid included, is written: on a loose song and before a batch's first entry.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeRenderGm_WithoutTheBank_WritesNothing(bool batch)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var vector = HmiMidiConverterTests.Vector();
        var input = Path.Combine(directory.Path, batch ? "MIDI.BSA" : "OVERSNOW.HMI");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, batch ? DaggerfallBlockFixture.Archive(("OVERSNOW.HMI", vector)) : vector,
            TestContext.Current.CancellationToken);
        var missing = AudioCommand.Create(static () => throw new FileNotFoundException("GeneralUser GS 2.0.3 BETA was not found"));
        string[] args = batch
            ? ["decode", input, "--all", "-o", output, "--render", "gm"]
            : ["decode", input, "-o", output, "--render", "gm"];

        var (exitCode, text) = await InvokeAsync(missing, args);

        Assert.Equal(1, exitCode);
        Assert.Contains("GeneralUser GS 2.0.3 BETA was not found", text, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(output));
    }

    /// <summary>
    ///     An FM song renders on General MIDI only when asked and says General MIDI is not the game's device for it, in its
    ///     render line and its receipt.
    /// </summary>
    [Fact]
    public async Task DecodeRenderGm_LabelsAnFmSong()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "FMOVER_S.HMI");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, HmiMidiConverterTests.Vector(), TestContext.Current.CancellationToken);

        var (exitCode, text) = await InvokeAsync(Audio(), ["decode", input, "-o", output, "--render", "gm"]);

        Assert.Equal(0, exitCode);
        Assert.Contains(
            "FM song (FALL.EXE table A slot 93, read) rendered on General MIDI: not the game's device for this song, MeltySynth 2.4.1",
            text, StringComparison.Ordinal);
        using var receipt = await ReceiptAsync(Path.Combine(output, "FMOVER_S.render.json"));
        var song = receipt.RootElement.GetProperty("song");
        Assert.False(song.GetProperty("renderedOnItsDevice").GetBoolean());
        Assert.Equal(HmiMusicExport.NotTheGameDevice, song.GetProperty("note").GetString());
    }

    /// <summary>
    ///     S2b: at master volume 128 the render plays what the engine sends after a save loads, its device stage dropping
    ///     the CC 7 of 128 (named in the render line and counted in the receipt), and no .mid is written. Near miss: a
    ///     render at 127 drops nothing.
    /// </summary>
    [Theory]
    [InlineData(128, 1)]
    [InlineData(127, 0)]
    public async Task DecodeRenderGm_AtTheLoadedSaveVolume_DropsTheDataBytesOf128(int masterVolume, int dropped)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "21.HMI");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, Loud(), TestContext.Current.CancellationToken);
        var master = masterVolume.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var (exitCode, text) = await InvokeAsync(Audio(),
            ["decode", input, "-o", output, "--render", "gm", "--master-volume", master]);

        Assert.Equal(0, exitCode);
        string[] files = masterVolume == 128 ? ["21.gm.wav", "21.render.json"] : ["21.gm.wav", "21.mid", "21.render.json"];
        Assert.Equal(files, Files(output));
        Assert.Equal(masterVolume == 128, text.Contains("21.HMI: no .mid at master volume 128", StringComparison.Ordinal));
        Assert.Equal(masterVolume == 128,
            text.Contains("; the device stage dropped 1 message(s) carrying a data byte of 128", StringComparison.Ordinal));
        Assert.Contains("song " + HmiMusicExport.UnclassifiedNote + ", MeltySynth 2.4.1", text, StringComparison.Ordinal);
        using var receipt = await ReceiptAsync(Path.Combine(output, "21.render.json"));
        var root = receipt.RootElement;
        Assert.Equal(masterVolume, root.GetProperty("playback").GetProperty("masterVolume").GetInt32());
        Assert.Equal(dropped, root.GetProperty("deviceStage").GetProperty("messagesDropped").GetInt32());
    }

    /// <summary>
    ///     Owner decision D2: a song without a loop point ignores the count, plays to its end, and says so: on the render
    ///     line (here at master volume 128, where no .mid line is written to say it), in a quiet batch as a note, and in
    ///     the receipt; a batch at 128 says it wrote no .mid. Near miss: the render line naming "loop: 3 passes".
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeRenderGm_PassesOnASongWithoutALoop_SaysTheCountDoesNotApply(bool batch)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var song = Loud();
        var input = Path.Combine(directory.Path, batch ? "MIDI.BSA" : "FOLK3.HMI");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, batch ? DaggerfallBlockFixture.Archive(("FOLK3.HMI", song)) : song,
            TestContext.Current.CancellationToken);
        string[] options = ["-o", output, "--render", "gm", "--loop", "passes:3", "--master-volume", "128"];
        string[] args = batch ? ["decode", input, "--all", .. options] : ["decode", input, .. options];

        var (exitCode, text) = await InvokeAsync(Audio(), args);

        Assert.Equal(0, exitCode);
        Assert.Contains("no global loop: played to the end of track; passes:3 does not apply", text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("loop: 3 passes", text, StringComparison.Ordinal);
        Assert.Equal(batch, text.Contains("no .mid at master volume 128 (a MIDI file cannot hold", StringComparison.Ordinal));
        string[] files = ["FOLK3.gm.wav", "FOLK3.render.json"];
        Assert.Equal(files, Files(output));
        using var receipt = await ReceiptAsync(Path.Combine(output, "FOLK3.render.json"));
        Assert.Equal("no global loop: played to the end of track; passes:3 does not apply",
            receipt.RootElement.GetProperty("playback").GetProperty("loopNote").GetString());
    }

    /// <summary>
    ///     A batch renders every song it converts and sums them up after its songs, counting the FM songs it rendered on
    ///     General MIDI.
    /// </summary>
    [Fact]
    public async Task DecodeAllRenderGm_SumsUpTheRenders()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var vector = HmiMidiConverterTests.Vector();
        var input = Path.Combine(directory.Path, "MIDI.BSA");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input,
            DaggerfallBlockFixture.Archive(("OVERSNOW.HMI", vector), ("FMOVER_S.HMI", vector)),
            TestContext.Current.CancellationToken);

        var (exitCode, text) = await InvokeAsync(Audio(), ["decode", input, "--all", "-o", output, "--render", "gm"]);

        Assert.Equal(0, exitCode);
        Assert.Contains(
            "Rendered 2 HMI song(s) on General MIDI (MeltySynth 2.4.1 at -4.5 dB, game master volume 127); 1 FM song(s), for which General MIDI is not the game's device",
            text, StringComparison.Ordinal);
        Assert.DoesNotContain("no .mid at master volume 128", text, StringComparison.Ordinal);
        Assert.Contains("Decoded 2 file(s)", text, StringComparison.Ordinal);
        Assert.Equal(6, Files(output).Length);
    }

    /// <summary>
    ///     The render options on an input that holds no HMI song are named as not applying, and nothing is rendered: the
    ///     render's own checks (a stream, a driver type that is not General MIDI) are made when a song is met, so they
    ///     refuse no other input. Near miss: checking them before reading the input refuses this batch.
    /// </summary>
    [Fact]
    public async Task DecodeRender_OnAnInputWithoutSongs_SaysTheOptionsDidNotApply()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, "MIDI.BSA");
        var output = Path.Combine(directory.Path, "decoded");
        await File.WriteAllBytesAsync(input, DaggerfallBlockFixture.Archive(("README.TXT", "not music"u8.ToArray())),
            TestContext.Current.CancellationToken);

        var (exitCode, text) = await InvokeAsync(Audio(),
            ["decode", input, "--all", "-o", output, "--render", "gm", "--loop", "stream", "--device", "A002"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("--render, --float and --master-volume apply to HMI songs; MIDI.BSA held none.", text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Rendered", text, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(output));
    }

    /// <summary>
    ///     <c>audio info</c> names the song's device class, where FALL.EXE names it and its counterparts; for a song
    ///     FALL.EXE does not name, that a render plays it on General MIDI, without claiming info rendered it.
    /// </summary>
    [Theory]
    [InlineData("OVERSNOW.HMI", "General MIDI (FALL.EXE table A slot 32; read); FM counterpart FMOVER_S.HMI")]
    [InlineData("FMOVER_S.HMI",
        "FM (FALL.EXE table A slot 93, table A slot 94; read): a General MIDI render is not the game's device for it; General MIDI counterpart OVERSNOW.HMI, SNOWING.HMI")]
    [InlineData("VECTOR.HMI", HmiMusicExport.UnclassifiedInfo)]
    public async Task Info_NamesTheDeviceClass(string name, string expected)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var input = Path.Combine(directory.Path, name);
        await File.WriteAllBytesAsync(input, HmiMidiConverterTests.Vector(), TestContext.Current.CancellationToken);

        var (exitCode, text) = await InvokeAsync(Audio(), ["info", input]);

        Assert.Equal(0, exitCode);
        Assert.Matches(Regex.Escape("Device class") + @"\s+\S\s+" + Regex.Escape(expected) + @"\s+\S", text);
    }
}
