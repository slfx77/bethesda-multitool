using System.Buffers.Binary;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     A song's exports through the one service the CLI and the Assets pane share (<see cref="HmiMusicExport" />): the
///     General MIDI render with its receipt (what was played, how, and what came out, source-generated JSON), the .mid,
///     and the preview's canonical PCM. The song is VECTOR.HMI under three names, so its device class is read from
///     FALL.EXE's tables as the CLI reads it: OVERSNOW.HMI (General MIDI, table A slot 32), FMOVER_S.HMI (FM, its
///     counterpart) and VECTOR.HMI (named nowhere).
/// </summary>
public sealed class HmiMusicExportTests
{
    private static readonly GeneralMidiBank Bank = SoundFontTestBank.Bank();

    private static HmiMusicSource Source(string name)
    {
        return HmiMusicSource.FromBytes(HmiMidiConverterTests.Vector(), name, "MIDI.BSA", name, "abc123");
    }

    private static HmiRenderRequest Request(HmiLoopExport? loop = null, MusicSampleFormat format = MusicSampleFormat.Pcm16,
        int masterVolume = HmiPlayer.DefaultMasterVolume, ushort device = HmiFile.DefaultDevice)
    {
        return new HmiRenderRequest(device, masterVolume, loop ?? HmiLoopExport.Once, format);
    }

    /// <summary>
    ///     A one-track loop song on channel 0 in the layout of HmiLoopPlaybackTests' loop songs: the claim, the FE 14
    ///     (forever) and branch point 0x180 at tick 10, note 60 held 2, <paramref name="body" />, the FE 15
    ///     <paramref name="length" /> after the body, then the claim's release and the end 10 ticks later. With a
    ///     one-byte length it is that class's LoopSong byte for byte (receipts/review/most_passes_expectations.py checks
    ///     it).
    /// </summary>
    /// <param name="length">The FE 15's delta as stored (a variable-length quantity).</param>
    /// <param name="body">The events between the note and the FE 15.</param>
    private static byte[] LoopSong(byte[] length, byte[] body)
    {
        var counter = HmiSongFixture.DataOffset(7, 1, null) + 7;
        byte[] events =
        [
            0x00, 0xB0, 0x69, 0x01,
            0x0A, 0xFE, 0x14, 0xFF, 0xFF,
            0x00, 0xFE, 0x10, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x90, 0x3C, 0x64, 0x02,
            .. body,
            .. length, 0xFE, 0x15, 0x80, 0x01, (byte)counter, (byte)(counter >> 8), 0x00, 0x00,
            0x0A, 0xB0, 0x69, 0x00,
            0x00, 0xFF, 0x2F, 0x00
        ];
        return HmiSongFixture.Build(
            [new HmiSongFixture.Track { Channel = 0, Branches = [(0x0180, 10)], Events = events }]);
    }

    /// <summary>
    ///     A render writes <c>&lt;stem&gt;.gm.wav</c> and <c>&lt;stem&gt;.render.json</c>; the receipt states the input
    ///     hashes, the device class with its sites and counterpart, the playback with the Init phase and its assumption,
    ///     the renderer and its one master gain, the runtime that rendered, the device stage, and what came out, never
    ///     normalized.
    /// </summary>
    [Fact]
    public void WriteGeneralMidi_WritesTheWaveAndAReceiptThatStatesTheRender()
    {
        using var directory = new CliExeRunner.TempDirectory();

        var export = HmiMusicExport.WriteGeneralMidi(Source("OVERSNOW.HMI"), Request(),
            new MeltySynthGmRenderer(Bank), directory.Path, false, TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(directory.Path, "OVERSNOW.gm.wav"), export.WavePath);
        Assert.Equal(Path.Combine(directory.Path, "OVERSNOW.render.json"), export.ReceiptPath);
        Assert.False(File.Exists(export.WavePath + ".partial"));
        var wave = File.ReadAllBytes(export.WavePath);
        Assert.Equal(MusicWaveWriter.Pcm16HeaderLength + (4 * export.Rendering.Render.Frames), wave.Length);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(20)));

        using var json = JsonDocument.Parse(File.ReadAllBytes(export.ReceiptPath));
        var root = json.RootElement;
        Assert.Equal(MusicRenderReceipt.CurrentSchema, root.GetProperty("schema").GetString());
        var input = root.GetProperty("input");
        Assert.Equal(("MIDI.BSA", "OVERSNOW.HMI", "abc123"), (input.GetProperty("source").GetString(),
            input.GetProperty("entry").GetString(), input.GetProperty("containerSha256").GetString()));
        Assert.Equal(64, input.GetProperty("songSha256").GetString()?.Length);
        var song = root.GetProperty("song");
        Assert.Equal(("GeneralMidi", "read", true), (song.GetProperty("deviceClass").GetString(),
            song.GetProperty("deviceClassEvidence").GetString(), song.GetProperty("renderedOnItsDevice").GetBoolean()));
        Assert.Equal("table A slot 32 (FALL.EXE 1.07 0x18772C, 1.0 CD 0x1775F0)",
            song.GetProperty("deviceClassSites")[0].GetString());
        Assert.Equal("FMOVER_S.HMI", song.GetProperty("counterparts")[0].GetString());
        var playback = root.GetProperty("playback");
        Assert.Equal((127, "once", 720L, "GlobalLoopEnd", 45), (playback.GetProperty("masterVolume").GetInt32(),
            playback.GetProperty("loop").GetString(), playback.GetProperty("stopTick").GetInt64(),
            playback.GetProperty("stop").GetString(), playback.GetProperty("initMessages").GetInt32()));
        Assert.Equal(HmiPlayer.InitAssumption, playback.GetProperty("initAssumption").GetString());
        Assert.Equal(JsonValueKind.Null, playback.GetProperty("jumpRules").ValueKind);
        Assert.Equal(JsonValueKind.Null, playback.GetProperty("loopNote").ValueKind);
        var renderer = root.GetProperty("renderer");
        Assert.Equal(("MeltySynth", "2.4.1", 44_100, 64, 256), (renderer.GetProperty("synthesizer").GetString(),
            renderer.GetProperty("version").GetString(), renderer.GetProperty("sampleRate").GetInt32(),
            renderer.GetProperty("blockFrames").GetInt32(), renderer.GetProperty("maximumPolyphony").GetInt32()));
        Assert.Equal((true, false, -4.5), (renderer.GetProperty("reverbAndChorus").GetBoolean(),
            renderer.GetProperty("normalized").GetBoolean(), renderer.GetProperty("masterGainDb").GetDouble()));
        Assert.Contains("64 voices playing OVSN_127.MID", renderer.GetProperty("masterGainProvenance").GetString(),
            StringComparison.Ordinal);
        Assert.Equal(HmiMusicExport.Runtime, renderer.GetProperty("runtime").GetString());
        Assert.False(string.IsNullOrWhiteSpace(renderer.GetProperty("runtime").GetString()));
        Assert.Equal(0, renderer.GetProperty("restruckNotes").GetInt32());
        Assert.Equal(SoundFontTestBank.Name, renderer.GetProperty("bank").GetProperty("name").GetString());
        Assert.Equal(GmDeviceStage.Rule, root.GetProperty("deviceStage").GetProperty("rule").GetString());
        Assert.Equal(0, root.GetProperty("deviceStage").GetProperty("messagesDropped").GetInt32());
        var output = root.GetProperty("output");
        Assert.Equal(("OVERSNOW.gm.wav", "pcm16", "quiet"), (output.GetProperty("file").GetString(),
            output.GetProperty("format").GetString(), output.GetProperty("tailEnd").GetString()));
        Assert.Equal(export.Rendering.Render.Frames, output.GetProperty("frames").GetInt64());
        Assert.Equal(264_600L, output.GetProperty("songFrames").GetInt64());
        Assert.False(output.GetProperty("polyphonyLimitReached").GetBoolean());
    }

    /// <summary>
    ///     V-DET's receipt half: one render written twice, to two folders, writes the same receipt bytes, indented with
    ///     line feeds only and ending in one; the WAV bytes are the same too. Near miss: a writer that indents with the
    ///     platform's newline writes carriage returns on Windows.
    /// </summary>
    [Fact]
    public void WriteGeneralMidi_TwoRunsWriteTheSameReceipt()
    {
        using var first = new CliExeRunner.TempDirectory();
        using var second = new CliExeRunner.TempDirectory();
        var renderer = new MeltySynthGmRenderer(Bank);

        var one = HmiMusicExport.WriteGeneralMidi(Source("OVERSNOW.HMI"), Request(), renderer, first.Path, false,
            TestContext.Current.CancellationToken);
        var two = HmiMusicExport.WriteGeneralMidi(Source("OVERSNOW.HMI"), Request(), renderer, second.Path, false,
            TestContext.Current.CancellationToken);

        var receipt = File.ReadAllBytes(one.ReceiptPath);
        Assert.Equal(receipt, File.ReadAllBytes(two.ReceiptPath));
        Assert.Equal(File.ReadAllBytes(one.WavePath), File.ReadAllBytes(two.WavePath));
        Assert.DoesNotContain((byte)'\r', receipt);
        Assert.Equal((byte)'\n', receipt[^1]);
        Assert.NotEqual((byte)'\n', receipt[^2]);
    }

    /// <summary>
    ///     An FM song renders on General MIDI only when asked and says so; a song FALL.EXE's tables do not name says that.
    ///     Near miss: either labeled as rendered on its own device.
    /// </summary>
    [Theory]
    [InlineData("FMOVER_S.HMI", "Fm", false, HmiMusicExport.NotTheGameDevice)]
    [InlineData("VECTOR.HMI", "Unclassified", null, HmiMusicExport.UnclassifiedNote)]
    public void WriteGeneralMidi_SaysWhenGeneralMidiIsNotTheSongsOwnDevice(string name, string deviceClass,
        bool? onItsDevice, string note)
    {
        using var directory = new CliExeRunner.TempDirectory();

        var export = HmiMusicExport.WriteGeneralMidi(Source(name), Request(), new MeltySynthGmRenderer(Bank),
            directory.Path, false, TestContext.Current.CancellationToken);

        Assert.Equal(deviceClass, export.Receipt.Song.DeviceClass);
        Assert.Equal(onItsDevice, export.Receipt.Song.RenderedOnItsDevice);
        Assert.Equal(note, export.Receipt.Song.Note);
    }

    /// <summary>
    ///     The loop count and the format reach the files: passes:2 stops at the second FE 15 and labels the jump rules;
    ///     --float writes WAVE_FORMAT_IEEE_FLOAT (3) with its fact chunk.
    /// </summary>
    [Fact]
    public void WriteGeneralMidi_CarriesTheLoopCountAndTheFormat()
    {
        using var directory = new CliExeRunner.TempDirectory();

        var export = HmiMusicExport.WriteGeneralMidi(Source("OVERSNOW.HMI"),
            Request(HmiLoopExport.ForPasses(2), MusicSampleFormat.Float32), new MeltySynthGmRenderer(Bank),
            directory.Path, false, TestContext.Current.CancellationToken);

        Assert.Equal(("passes:2", 2, 1_440L, 1), (export.Receipt.Playback.Loop, export.Receipt.Playback.Passes,
            export.Receipt.Playback.StopTick, export.Receipt.Playback.Jumps));
        Assert.Equal(HmiLoopExport.JumpRuleStatus, export.Receipt.Playback.JumpRules);
        Assert.Equal("float32", export.Receipt.Output.Format);
        var wave = File.ReadAllBytes(export.WavePath);
        Assert.Equal(3, BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(20)));
        Assert.Equal(MusicWaveWriter.Float32HeaderLength + (8 * export.Rendering.Render.Frames), wave.Length);
    }

    /// <summary>
    ///     A render refuses what it cannot play as the game's General MIDI device does, before writing anything: the
    ///     stored stream (the .mid's only) and an FM driver type. Near miss: rendering A002's tracks on General MIDI.
    /// </summary>
    [Fact]
    public void WriteGeneralMidi_RefusesTheStreamAndANonGeneralMidiDevice()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var renderer = new MeltySynthGmRenderer(Bank);

        var stream = Assert.Throws<InvalidOperationException>(() => HmiMusicExport.WriteGeneralMidi(
            Source("OVERSNOW.HMI"), Request(HmiLoopExport.Stream), renderer, directory.Path, false,
            TestContext.Current.CancellationToken));
        var device = Assert.Throws<InvalidOperationException>(() => HmiMusicExport.WriteGeneralMidi(
            Source("OVERSNOW.HMI"), Request(device: 0xA002), renderer, directory.Path, false,
            TestContext.Current.CancellationToken));

        Assert.Equal(HmiMusicExport.StreamRefusal, stream.Message);
        Assert.Contains("device A002 is not one", device.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory.Path));
        Assert.True(HmiMusicExport.IsGeneralMidiDevice(0xA001));
        Assert.True(HmiMusicExport.IsGeneralMidiDevice(0xA008));
        Assert.False(HmiMusicExport.IsGeneralMidiDevice(0xA009));
    }

    /// <summary>
    ///     The refusal comes before any file is opened, the <c>.partial</c> file included: with a folder standing where
    ///     that file would go, a stream request is refused for being a stream. Near miss: opening the partial file first
    ///     (and deleting it afterwards) would fail on the folder instead, with an access error.
    /// </summary>
    [Fact]
    public void WriteGeneralMidi_RefusesBeforeOpeningThePartialFile()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var blocker = Path.Combine(directory.Path, "OVERSNOW.gm.wav.partial");
        Directory.CreateDirectory(blocker);

        var refusal = Assert.Throws<InvalidOperationException>(() => HmiMusicExport.WriteGeneralMidi(
            Source("OVERSNOW.HMI"), Request(HmiLoopExport.Stream), new MeltySynthGmRenderer(Bank), directory.Path,
            false, TestContext.Current.CancellationToken));

        Assert.Equal(HmiMusicExport.StreamRefusal, refusal.Message);
        Assert.Equal(blocker, Assert.Single(Directory.EnumerateFileSystemEntries(directory.Path)));
    }

    /// <summary>
    ///     A canceled render (the CLI's Ctrl+C, the pane's Cancel export) leaves nothing: its <c>.partial</c> file goes
    ///     and no receipt is written. Near miss: a render that never checked its token would write the whole file.
    /// </summary>
    [Fact]
    public void WriteGeneralMidi_Canceled_LeavesNoFile()
    {
        using var directory = new CliExeRunner.TempDirectory();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() => HmiMusicExport.WriteGeneralMidi(Source("OVERSNOW.HMI"),
            Request(), new MeltySynthGmRenderer(Bank), directory.Path, false, canceled.Token));

        Assert.Empty(Directory.EnumerateFileSystemEntries(directory.Path));
    }

    /// <summary>
    ///     Replace existing outputs off: an existing file refuses the export and stays as it was. Near miss: overwriting.
    /// </summary>
    [Fact]
    public void Exports_RefuseAnExistingFileUnlessAskedToReplaceIt()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var midi = Path.Combine(directory.Path, "OVERSNOW.mid");
        var wave = Path.Combine(directory.Path, "OVERSNOW.gm.wav");
        byte[] midiBefore = [1, 2, 3];
        byte[] waveBefore = [4, 5, 6];
        File.WriteAllBytes(midi, midiBefore);
        File.WriteAllBytes(wave, waveBefore);
        var song = Source("OVERSNOW.HMI");

        Assert.Throws<IOException>(() => HmiMusicExport.WriteMidi(song.Song, HmiFile.DefaultDevice,
            HmiPlayer.DefaultMasterVolume, HmiLoopExport.Once, directory.Path, false));
        Assert.Throws<IOException>(() => HmiMusicExport.WriteGeneralMidi(song, Request(),
            new MeltySynthGmRenderer(Bank), directory.Path, false, TestContext.Current.CancellationToken));
        Assert.Equal(midiBefore, File.ReadAllBytes(midi));
        Assert.Equal(waveBefore, File.ReadAllBytes(wave));

        var written = HmiMusicExport.WriteMidi(song.Song, HmiFile.DefaultDevice, HmiPlayer.DefaultMasterVolume,
            HmiLoopExport.ForPasses(2), directory.Path, true);
        Assert.Equal(song.Song.ToStandardMidi(loop: HmiLoopExport.ForPasses(2)), File.ReadAllBytes(written.Path));
    }

    /// <summary>
    ///     S2b: at master volume 128 the render plays what the game sends and its device stage drops the data bytes of
    ///     128 (counted in the receipt), while the .mid writer refuses 128, which a MIDI file cannot hold; a song without
    ///     a loop point says it played to its end. Near miss: writing the .mid with the 0x80 bytes in it.
    /// </summary>
    [Fact]
    public void MasterVolume128_RendersWithTheDropsCounted_AndTheMidRefusesIt()
    {
        using var directory = new CliExeRunner.TempDirectory();
        byte[] events = [0x00, 0xB0, 0x69, 0x01, 0x00, 0xB0, 0x07, 0x7F, 0x00, 0x90, 0x3C, 0x64, 0x3B, 0x3C, 0xFF, 0x2F, 0x00];
        var bytes = HmiSongFixture.Build([new HmiSongFixture.Track { Channel = 0, Events = events }]);
        var source = HmiMusicSource.FromBytes(bytes, "LOUD.HMI", "LOUD.HMI", null, null);

        var export = HmiMusicExport.WriteGeneralMidi(source, Request(masterVolume: HmiPlayer.LoadedSaveMasterVolume),
            new MeltySynthGmRenderer(Bank), directory.Path, false, TestContext.Current.CancellationToken);

        Assert.Equal(128, export.Receipt.Playback.MasterVolume);
        Assert.Equal(HmiMusicExport.NoLoopNote, export.Receipt.Playback.LoopNote);
        Assert.Equal(1, export.Receipt.DeviceStage.MessagesDropped);
        Assert.Equal(new GmMessageCount("CC 7", 1), Assert.Single(export.Receipt.DeviceStage.Dropped));
        var refusal = Assert.Throws<ArgumentOutOfRangeException>(() => HmiMusicExport.WriteMidi(source.Song,
            HmiFile.DefaultDevice, HmiPlayer.LoadedSaveMasterVolume, HmiLoopExport.Once, directory.Path, false));
        Assert.Contains("cannot hold the data bytes of 128", refusal.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(directory.Path, "LOUD.mid")));
    }

    /// <summary>
    ///     The most passes an export of a song can take, which the Assets pane checks before it exports a count: a song
    ///     without a global loop takes 1, its count not applying; VECTOR's whole passes:1000 play fits, so its .mid and
    ///     its render take 1,000; a loop that reaches one of the player's output bounds takes the passes that bound's
    ///     refusal names (1,000 CC 119 events a pass: 998, as HmiLoopPlaybackTests pins it); and a render takes the
    ///     passes whose stop, with the longest tail (10 s), fits the WAV: LONGLOOP's 5,998-tick loop from tick 10 stops
    ///     pass p at tick 6,008 + 5,998 (p - 1), so 486 fit a 16-bit WAV and 243 a float one, while its .mid takes 1,000.
    ///     The counts are S1's mirror's (receipts/out/most_passes_expectations.txt). Near misses: the WAV ignored
    ///     (1,000), the tail ignored (487 at 16 bits), the loop's start ignored (242 in float), a bound's refusal read as
    ///     1 or as 1,000.
    /// </summary>
    [Theory]
    [InlineData("no loop", null, 1)]
    [InlineData("no loop", MusicSampleFormat.Pcm16, 1)]
    [InlineData("VECTOR", null, 1_000)]
    [InlineData("VECTOR", MusicSampleFormat.Pcm16, 1_000)]
    [InlineData("events bound", null, 998)]
    [InlineData("events bound", MusicSampleFormat.Float32, 998)]
    [InlineData("LONGLOOP", null, 1_000)]
    [InlineData("LONGLOOP", MusicSampleFormat.Pcm16, 486)]
    [InlineData("LONGLOOP", MusicSampleFormat.Float32, 243)]
    internal void MostPasses_IsWhatThePlayersBoundsAndTheWaveHold(string song, MusicSampleFormat? format, int most)
    {
        byte[] bytes = song switch
        {
            "no loop" => HmiSongFixture.Build([new HmiSongFixture.Track
            {
                Channel = 0,
                Events =
                [
                    0x00, 0xB0, 0x69, 0x01, 0x00, 0x90, 0x3C, 0x64, 0x02, 0x0A, 0xB0, 0x69, 0x00, 0x00, 0xFF, 0x2F, 0x00
                ]
            }]),
            "VECTOR" => HmiMidiConverterTests.Vector(),
            "events bound" => LoopSong([0x14],
            [
                0x00, 0xB0, 0x77, 0x00,
                .. Enumerable.Repeat<byte[]>([0x00, 0x77, 0x00], 999).SelectMany(static b => b)
            ]),
            _ => LoopSong([0xAE, 0x6E], [])
        };

        Assert.Equal(most, HmiMusicExport.MostPasses(HmiFile.Parse(bytes, "T.HMI"), HmiFile.DefaultDevice,
            HmiPlayer.DefaultMasterVolume, format));
    }

    /// <summary>
    ///     The preview is the exact canonical PCM RIFF the converted-PCM route plays: a 44-byte header, format 1, 16-bit
    ///     stereo at 44,100 Hz, its RIFF and data sizes those of the file.
    /// </summary>
    [Fact]
    public void RenderPreview_IsTheCanonicalPcmTheConvertedRoutePlays()
    {
        var song = HmiFile.Parse(HmiMidiConverterTests.Vector(), "OVERSNOW.HMI");

        var preview = HmiMusicExport.RenderPreview(song, new MeltySynthGmRenderer(Bank),
            TestContext.Current.CancellationToken);
        var riff = preview.Riff;

        Assert.Equal(("RIFF", "WAVEfmt ", "data"), (System.Text.Encoding.ASCII.GetString(riff, 0, 4),
            System.Text.Encoding.ASCII.GetString(riff, 8, 8), System.Text.Encoding.ASCII.GetString(riff, 36, 4)));
        Assert.Equal((uint)(riff.Length - 8), BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(4)));
        Assert.Equal((16u, (ushort)1, (ushort)2, 44_100, (ushort)16), (BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(16)),
            BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(20)), BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(22)),
            BinaryPrimitives.ReadInt32LittleEndian(riff.AsSpan(24)), BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(34))));
        Assert.Equal((uint)(riff.Length - 44), BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(40)));
        Assert.Equal(HmiLoopMode.Once, preview.Rendering.Playback.Loop.Mode);
        Assert.Equal(264_600L, preview.Rendering.Render.SongFrames);
    }
}
