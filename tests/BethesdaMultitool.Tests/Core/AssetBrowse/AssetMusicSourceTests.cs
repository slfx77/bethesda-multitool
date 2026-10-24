using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Daggerfall songs in the Assets pane and in DMUS records (<see cref="AssetMusicSource" />, slice S2): read and
///     classified by FALL.EXE's song tables with the identity the CLI's receipts give them, a General MIDI or unnamed
///     song previewed as its General MIDI render with a status line naming the device class, the synthesizer at its
///     fixed level, the bank, the game's master volume, span, peak, clipped samples, the player's volume and that
///     nothing is normalized; an FM song refused by name. Songs are synthetic, rendered with the synthetic SoundFont
///     bank (<see cref="SoundFontTestBank" />); the text is the English resources'.
/// </summary>
public sealed class AssetMusicSourceTests
{
    private static readonly EnglishResourceCatalog Strings = new(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>A song without a global loop: channel 0 at CC 7 127, one note of velocity 127, ending at tick 120 (1 s).</summary>
    private static byte[] Loud()
    {
        byte[] events = [0x00, 0xB0, 0x69, 0x01, 0x00, 0xB0, 0x07, 0x7F, 0x00, 0x90, 0x3C, 0x7F, 0x3C, 0x78, 0xFF, 0x2F, 0x00];
        return HmiSongFixture.Build([new HmiSongFixture.Track { Channel = 0, Events = events }]);
    }

    private static AssetMusicSong Read(string name, byte[] bytes)
    {
        using var directory = new CliExeRunner.TempDirectory();
        File.WriteAllBytes(Path.Combine(directory.Path, name), bytes);
        using var fileSystem = new LooseFileSystem(directory.Path);
        return AssetMusicSource.Read(fileSystem, name);
    }

    private static AssetMusicPreview Preview(AssetMusicSong song)
    {
        return AssetMusicSource.RenderPreview(song, new MeltySynthGmRenderer(SoundFontTestBank.Bank()));
    }

    private static string Status(AssetMusicPreview preview, double volume = 0.8)
    {
        return AssetMusicSource.StatusLine(AssetMusicSource.StatusOf(preview), volume, Strings);
    }

    /// <summary>
    ///     A loose song is read with the identity the CLI gives a loose song (its own file name, no entry, no archive
    ///     hash) and classified by its name: OVERSNOW.HMI previews (General MIDI), FMOVER_S.HMI does not (FM), 21.HMI
    ///     does (named nowhere).
    /// </summary>
    [Theory]
    [InlineData("OVERSNOW.HMI", true)]
    [InlineData("FMOVER_S.HMI", false)]
    [InlineData("21.HMI", true)]
    public void Read_KeepsTheSongsIdentityAndClassifiesIt(string name, bool canPreview)
    {
        var vector = HmiMidiConverterTests.Vector();

        var song = Read(name, vector);

        Assert.Equal((name, name), (song.Name, song.Source.Source));
        Assert.Null(song.Source.Entry);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(vector)), song.Source.SongSha256);
        Assert.Null(song.Source.ContainerSha256);
        Assert.Equal(canPreview, song.CanPreview);
        Assert.True(song.HasLoop);
        Assert.False(Read("FOLK3.HMI", Loud()).HasLoop);
    }

    /// <summary>
    ///     A song read from an archive carries the input the CLI's <c>-e</c> and <c>--all</c> receipts carry: the
    ///     archive's file name, the entry and the archive's SHA-256 (AudioHmiRenderCommandTests pins the same three), so
    ///     an export from the pane and from the CLI name what they read alike. Near miss: the layer the tree names (the
    ///     loose root, or no hash) instead of the layer the bytes came from.
    /// </summary>
    [Fact]
    public void Read_FromAnArchive_NamesTheArchiveTheEntryAndItsHash()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var archive = DaggerfallBlockFixture.Archive(("OVERSNOW.HMI", HmiMidiConverterTests.Vector()));
        var path = Path.Combine(directory.Path, "MIDI.BSA");
        File.WriteAllBytes(path, archive);
        using var fileSystem = new ArchiveFileSystem(path);

        var song = AssetMusicSource.Read(fileSystem, "OVERSNOW.HMI", TestContext.Current.CancellationToken);

        (string Source, string? Entry, string? Container) expected =
            ("MIDI.BSA", "OVERSNOW.HMI", Convert.ToHexStringLower(SHA256.HashData(archive)));
        Assert.Equal(expected, (song.Source.Source, song.Source.Entry, song.Source.ContainerSha256));
    }

    /// <summary>A path the source does not hold is refused by name.</summary>
    [Fact]
    public void Read_RefusesAMissingSongByName()
    {
        using var directory = new CliExeRunner.TempDirectory();
        using var fileSystem = new LooseFileSystem(directory.Path);

        var refusal = Assert.Throws<InvalidDataException>(() => AssetMusicSource.Read(fileSystem, "OVERSNOW.HMI",
            TestContext.Current.CancellationToken));

        Assert.Equal("OVERSNOW.HMI: no such song in this source.", refusal.Message);
    }

    /// <summary>
    ///     A DMUS record names its MIDI.BSA entry: the editor id DaggerfallRecordSource builds, its last underscore made
    ///     the dot again (GDAY___D.HMI keeps its own three). Near miss: turning every underscore into a dot. Any other
    ///     record or object names no song.
    /// </summary>
    [Theory]
    [InlineData("GDAY___D.HMI")]
    [InlineData("FM_SQR_2.HMI")]
    [InlineData("10.HMI")]
    public void SongNameOf_MapsADmusRecordToItsEntry(string name)
    {
        var record = DaggerfallRecordSource.BuildMusicRecord(0, name, null);

        Assert.Equal(name, AssetMusicSource.SongNameOf(record));
        Assert.Null(AssetMusicSource.SongNameOf(name));
        Assert.Null(AssetMusicSource.SongNameOf(null));
    }

    /// <summary>
    ///     A silent render says so: VECTOR.HMI as OVERSNOW.HMI has no CC 7 on its melody channel, which the Init phase
    ///     left at 0, and its drums play at the fresh drum volume's velocity 0; once through it is 720 ticks (6 s) and its
    ///     tail ends after the 0.5 s of quiet. The line names the renderer's one fixed level apart from the game's master
    ///     volume, and the player's volume as it is: 80 % when the player starts, 50 % after a move. Near misses: a fixed
    ///     "80%", and a level line that names the game's 127 alone.
    /// </summary>
    [Fact]
    public void StatusLine_ForASilentGeneralMidiSong()
    {
        var preview = Preview(Read("OVERSNOW.HMI", HmiMidiConverterTests.Vector()));

        Assert.Equal(
            "General MIDI song (FALL.EXE table A slot 32) · MeltySynth 2.4.1 at -4.5 dB, one fixed level · " +
            "synthetic test bank · game master volume 127 · once through to the loop point, 6.000 s + 0.5 s release · " +
            "silent · 0 samples clipped · preview at 80% volume · not normalized", Status(preview));
        Assert.EndsWith("preview at 50% volume · not normalized", Status(preview, 0.5), StringComparison.Ordinal);
        Assert.Equal((44_100, 16, 2), (preview.Audio.SampleRate, preview.Audio.BitsPerSample, preview.Audio.Channels));
    }

    /// <summary>A song FALL.EXE does not name, without a loop: its span runs to its end, and its peak is named.</summary>
    [Fact]
    public void StatusLine_ForAnUnclassifiedSongWithoutALoop()
    {
        var preview = Preview(Read("21.HMI", Loud()));

        Assert.Matches(
            @"^Song not named in FALL\.EXE's song tables, played on General MIDI · MeltySynth 2\.4\.1 at -4\.5 dB, one fixed level · " +
            @"synthetic test bank · game master volume 127 · to its end, 1\.000 s \+ \d+\.\d s release · " +
            @"peak -\d+\.\d dBFS · 0 samples clipped · preview at 80% volume · not normalized$", Status(preview));
    }

    /// <summary>
    ///     An FM song is refused, never rendered on the General MIDI synthesizer: the refusal names where FALL.EXE names
    ///     it and the songs the game plays in its place on General MIDI.
    /// </summary>
    [Fact]
    public void FmSong_IsRefusedByName()
    {
        var song = Read("FMOVER_S.HMI", HmiMidiConverterTests.Vector());

        Assert.Throws<InvalidOperationException>(() => Preview(song));
        var refusal = AssetMusicSource.FmRefusal(song, Strings);
        Assert.StartsWith("FM playback unavailable: ", refusal, StringComparison.Ordinal);
        Assert.Contains("HMIMDRV.386", refusal, StringComparison.Ordinal);
        Assert.Contains("FM chip (FALL.EXE table A slot 93)", refusal, StringComparison.Ordinal);
        Assert.EndsWith("Its General MIDI counterpart is OVERSNOW.HMI, SNOWING.HMI; Export MIDI still writes this song's notes.",
            refusal, StringComparison.Ordinal);
    }

    /// <summary>A song without a loop point takes no loop count, and says why.</summary>
    [Fact]
    public void NoLoop_SaysWhyTheExportsTakeNoCount()
    {
        Assert.Equal("FOLK3.HMI has no loop point: it plays to its end, so its exports take no loop count.",
            AssetMusicSource.NoLoop(Read("FOLK3.HMI", Loud()), Strings));
    }

    /// <summary>
    ///     The export row's count field: 1 is once through, K passes of the loop otherwise; an empty field (NaN) is 1 and
    ///     a value outside 1 to 1,000 its nearest end, a fraction rounded (half to even).
    /// </summary>
    [Theory]
    [InlineData(1.0, "once")]
    [InlineData(2.0, "passes:2")]
    [InlineData(double.NaN, "once")]
    [InlineData(0.0, "once")]
    [InlineData(-5.0, "once")]
    [InlineData(2.5, "passes:2")]
    [InlineData(3.5, "passes:4")]
    [InlineData(1_000.0, "passes:1000")]
    [InlineData(5_000.0, "passes:1000")]
    public void LoopFromCount_TakesTheNearestValidCount(double count, string expected)
    {
        Assert.Equal(expected, AssetMusicSource.LoopFromCount(count).ToString());
    }

    /// <summary>
    ///     Every key the preview and its exports use exists in the English resources, without an em or en dash, and
    ///     formats with the arguments its caller passes, each of them used.
    /// </summary>
    [Fact]
    public void Resources_AreAuthoredAndTakeTheirCallersArguments()
    {
        var arguments = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["AssetMusic_Status"] = 9, ["AssetMusic_ClassGeneralMidi"] = 1, ["AssetMusic_ClassFm"] = 1, ["AssetMusic_ClassUnclassified"] = 0,
            ["AssetMusic_SiteRead"] = 1, ["AssetMusic_SiteInferred"] = 1, ["AssetMusic_SpanOnce"] = 2,
            ["AssetMusic_SpanToEnd"] = 2, ["AssetMusic_Peak"] = 1, ["AssetMusic_Silent"] = 0, ["AssetMusic_FmRefused"] = 3,
            ["AssetMusic_Rendering"] = 1, ["AssetMusic_NoLoop"] = 1, ["AssetMusic_WroteMidi"] = 1,
            ["AssetMusic_WroteWav"] = 2, ["AssetMusic_TooManyPasses"] = 2, ["AssetMusic_WavUnavailable"] = 0,
            ["MusicRecord_Heading"] = 0
        };
        string[] controls =
        [
            "AssetMusic_LoopPasses.Header", "AssetMusic_LoopPasses.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name",
            "AssetMusic_LoopPasses.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip", "AssetMusic_ExportMidi.Content",
            "AssetMusic_ExportMidi.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip", "AssetMusic_ExportWav.Content",
            "AssetMusic_ExportWav.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"
        ];

        Assert.Equal(arguments.Keys.Order(StringComparer.Ordinal), AssetMusicSource.ResourceKeys.Order(StringComparer.Ordinal));
        foreach (var key in arguments.Keys.Concat(controls))
        {
            var text = Assert.Contains(key, EnglishResources.All);
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
            var count = arguments.GetValueOrDefault(key);
            object?[] sentinels =
                [.. Enumerable.Range(0, count).Select(static i => "<" + i.ToString(CultureInfo.InvariantCulture) + ">")];
            var formatted = string.Format(CultureInfo.InvariantCulture, text, sentinels);
            for (var i = 0; i < count; i++)
            {
                Assert.Contains("<" + i.ToString(CultureInfo.InvariantCulture) + ">", formatted, StringComparison.Ordinal);
            }
        }
    }
}
