using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Redguard's voice lines play from their RTXT records in Explore &gt; Data &gt; Records (RG-RTX-VOICE-GUI): the
///     record player asks <see cref="RedguardVoiceSource.TagOf" /> for the record's tag and reads the line from
///     Explore's source with <see cref="RedguardVoiceSource.Read" />, which takes the database <c>SYSTEM.INI</c> names
///     and reads ONE record through its index (<see cref="RedguardRtxFile.ReadLine" />). The near miss is HEAD's
///     route: the record player asked only <see cref="AssetMusicSource.SongNameOf" />, which is null for every RTXT
///     record, so the control hid itself and the voice acting played only through <c>audio decode</c>. Databases are
///     synthetic (<see cref="RedguardRtxFileTests.Build" />, the index written in reverse file order as retail's is);
///     every RIFF field is pinned by its value, not by <c>WavWriter</c>.
/// </summary>
public sealed class RedguardVoiceSourceTests : IDisposable
{
    /// <summary>The demo's spelling: SYSTEM.INI's [system] names ENGDEMO.RTX.</summary>
    private const string DemoSystemIni = "[screen]\r\nsmk_interlace=1\r\n[system]\r\nrtx_filename=ENGDEMO.RTX\r\n";

    /// <summary>An 8-bit unsigned line: values around the 0x80 midpoint.</summary>
    private static readonly byte[] JarSamples = [0x80, 0x7F, 0x81, 0x80, 0x90, 0x70];

    /// <summary>A 16-bit signed little-endian line: three frames.</summary>
    private static readonly byte[] BoneSamples = [0xE6, 0x01, 0xE2, 0x01, 0x00, 0x80];

    /// <summary>Another 8-bit line under the same tag, for the database SYSTEM.INI does NOT name.</summary>
    private static readonly byte[] DecoySamples = [0x10, 0x20, 0x30];

    /// <summary>The first copy's samples of a tag the index holds twice.</summary>
    private static readonly byte[] FirstSamples = [1, 0];

    /// <summary>The second copy's samples.</summary>
    private static readonly byte[] SecondSamples = [3, 0];

    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }

    private string NewRoot()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-rgvoice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        return directory;
    }

    /// <summary>Three records in file order: a 16-bit voiced line, a text-only line and an 8-bit voiced line.</summary>
    private static byte[] Database()
    {
        return RedguardRtxFileTests.Build(
            ("#bon", RedguardRtxFileTests.Payload("BOATMAN BONE SOUND", BoneSamples)),
            ("xtor", RedguardRtxFileTests.Payload("EXAMINE TORCH")),
            ("zbza", RedguardRtxFileTests.Payload("GET BACK IN YOUR JAR.", JarSamples, 11025, false)));
    }

    /// <summary>A Steam-shaped install: the two markers Explore detects Redguard by, and ENGLISH.RTX.</summary>
    private string NewInstall()
    {
        var root = NewRoot();
        File.WriteAllText(Path.Combine(root, "WORLD.INI"), "[world]\r\n");
        File.WriteAllBytes(Path.Combine(root, RedguardRtxFile.FileName), Database());
        return root;
    }

    private static string Sentinel(int index)
    {
        return "<" + index.ToString(CultureInfo.InvariantCulture) + ">";
    }

    private static GenericEsmRecord RecordTagged(RecordCollection records, string tag)
    {
        return records.GenericRecords.Single(r => Equals(r.Fields["Tag"], tag));
    }

    /// <summary>The RIFF fields read back by offset: format, channels, rate, byte rate, block, depth, data.</summary>
    private static (string Magic, int Format, int Channels, int Rate, int ByteRate, int Block, int Bits, int Data)
        Fields(byte[] riff)
    {
        var magic = Encoding.ASCII.GetString(riff, 0, 4) + Encoding.ASCII.GetString(riff, 8, 4) +
                    Encoding.ASCII.GetString(riff, 36, 4);
        return (magic,
            BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(20)),
            BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(22)),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(24)),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(28)),
            BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(32)),
            BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(34)),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(40)));
    }

    /// <summary>
    ///     The app's route end to end: the install opens as Redguard (Explore's TryOpenGameRoot), the record source
    ///     builds the RTXT records, the record player's two questions are asked of the selected record (HEAD asked only
    ///     the first) and the line comes out of the session's file system as the 8-bit mono WAV it is.
    /// </summary>
    [Fact]
    public void VoicedRtxtRecord_PlaysItsLineFromExploresSource()
    {
        var root = NewInstall();
        var records = new RecordCollection();
        RedguardTextRecordSource.Populate(root, records, TestContext.Current.CancellationToken);
        var record = RecordTagged(records, "zbza");

        // HEAD's record player: no song, so it hid itself.
        Assert.Null(AssetMusicSource.SongNameOf(record));
        Assert.Equal("zbza", RedguardVoiceSource.TagOf(record));

        using var session = AssetBrowseSession.TryOpenGameRoot(root,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Redguard, session.Profile?.Game);
        var line = RedguardVoiceSource.Read(session.FileSystem, "zbza", TestContext.Current.CancellationToken);

        Assert.Equal(("zbza", RedguardRtxFile.FileName, RedguardVoiceRefusal.None),
            (line.Tag, line.Database, line.Refusal));
        var audio = Assert.NotNull(line.Audio);
        Assert.Equal((11025, 8, 1), (audio.SampleRate, audio.BitsPerSample, audio.Channels));
        Assert.Equal(("RIFFWAVEdata", 1, 1, 11025, 11025, 1, 8, 6), Fields(audio.Riff));
        Assert.Equal(44 + 6, audio.Riff.Length);
        Assert.Equal(JarSamples, audio.Riff[44..]);
        Assert.Equal(6, audio.FrameCount);
        Assert.Equal(6 / 11025.0, line.DurationSeconds, 9);
    }

    /// <summary>A 16-bit line keeps its depth and rate: two bytes a frame at 22,050 Hz.</summary>
    [Fact]
    public void SixteenBitLine_KeepsItsDepthAndRate()
    {
        var root = NewInstall();
        var records = new RecordCollection();
        RedguardTextRecordSource.Populate(root, records, TestContext.Current.CancellationToken);
        Assert.Equal("#bon", RedguardVoiceSource.TagOf(RecordTagged(records, "#bon")));

        using var fileSystem = new LooseFileSystem(root);
        var line = RedguardVoiceSource.Read(fileSystem, "#bon", TestContext.Current.CancellationToken);

        var audio = Assert.NotNull(line.Audio);
        Assert.Equal(("RIFFWAVEdata", 1, 1, 22050, 44100, 2, 16, 6), Fields(audio.Riff));
        Assert.Equal(BoneSamples, audio.Riff[44..]);
        Assert.Equal(3, audio.FrameCount);
    }

    /// <summary>A text-only record offers no voice; reading its tag (or an absent one) is refused by name.</summary>
    [Fact]
    public void TextOnlyRecord_HasNoVoice()
    {
        var root = NewInstall();
        var records = new RecordCollection();
        RedguardTextRecordSource.Populate(root, records, TestContext.Current.CancellationToken);
        var torch = RecordTagged(records, "xtor");

        Assert.Null(RedguardVoiceSource.TagOf(torch));
        // The voiced record under another game's text type (Battlespire's BTXT) is not a Redguard line.
        Assert.Null(RedguardVoiceSource.TagOf(RecordTagged(records, "zbza") with { RecordType = "BTXT" }));
        Assert.Null(RedguardVoiceSource.TagOf("zbza"));
        Assert.Null(RedguardVoiceSource.TagOf(null));

        using var fileSystem = new LooseFileSystem(root);
        var text = RedguardVoiceSource.Read(fileSystem, "xtor", TestContext.Current.CancellationToken);
        var absent = RedguardVoiceSource.Read(fileSystem, "none", TestContext.Current.CancellationToken);

        Assert.Equal((RedguardVoiceRefusal.NoVoicedLine, false), (text.Refusal, text.Audio.HasValue));
        Assert.Equal((RedguardVoiceRefusal.NoVoicedLine, false), (absent.Refusal, absent.Audio.HasValue));
    }

    /// <summary>
    ///     The line comes from the database SYSTEM.INI names (the demo's ENGDEMO.RTX), not from an ENGLISH.RTX beside
    ///     it whose line of the same tag differs; a source with neither database is refused by name.
    /// </summary>
    [Fact]
    public void Read_TakesTheDatabaseSystemIniNames()
    {
        var root = NewRoot();
        File.WriteAllText(Path.Combine(root, RedguardSystemIni.FileName), DemoSystemIni);
        File.WriteAllBytes(Path.Combine(root, "ENGDEMO.RTX"), Database());
        File.WriteAllBytes(Path.Combine(root, RedguardRtxFile.FileName), RedguardRtxFileTests.Build(
            ("zbza", RedguardRtxFileTests.Payload("GET BACK IN YOUR JAR.", DecoySamples, 11025, false))));

        using var fileSystem = new LooseFileSystem(root);
        var line = RedguardVoiceSource.Read(fileSystem, "zbza", TestContext.Current.CancellationToken);

        Assert.Equal(("ENGDEMO.RTX", RedguardVoiceRefusal.None), (line.Database, line.Refusal));
        Assert.Equal(JarSamples, Assert.NotNull(line.Audio).Riff[44..]);

        using var empty = new LooseFileSystem(NewRoot());
        var none = RedguardVoiceSource.Read(empty, "zbza", TestContext.Current.CancellationToken);
        Assert.Equal((RedguardRtxFile.FileName, RedguardVoiceRefusal.NoDatabase, false),
            (none.Database, none.Refusal, none.Audio.HasValue));
    }

    /// <summary>One record read through the index equals the tiling read's record, number and samples.</summary>
    [Fact]
    public void ReadLine_AgreesWithOpenOnEveryRecord()
    {
        var root = NewRoot();
        var path = Path.Combine(root, RedguardRtxFile.FileName);
        File.WriteAllBytes(path, Database());
        using var database = RedguardRtxFile.Open(path);
        using var stream = new MemoryStream(Database(), false);

        foreach (var entry in database.Entries)
        {
            var line = RedguardRtxFile.ReadLine(stream, "synthetic", entry.Tag);

            Assert.NotNull(line);
            Assert.Equal(entry, line.Entry);
            Assert.Equal(entry.IsVoiced ? database.ReadSamples(entry) : Array.Empty<byte>(), line.Samples);
        }

        Assert.Null(RedguardRtxFile.ReadLine(stream, "synthetic", "none"));
    }

    /// <summary>
    ///     A tag the index holds twice resolves to the copy first in FILE order, as <see cref="RedguardRtxFile.Find" />
    ///     does. Near miss: the index is in reverse file order, so a reader that took the first matching slot returned
    ///     the second copy.
    /// </summary>
    [Fact]
    public void ReadLine_TakesTheFirstCopyInFileOrder()
    {
        var bytes = RedguardRtxFileTests.Build(
            ("dupe", RedguardRtxFileTests.Payload("FIRST", FirstSamples)),
            ("xtor", RedguardRtxFileTests.Payload("EXAMINE TORCH")),
            ("dupe", RedguardRtxFileTests.Payload("SECOND", SecondSamples)));
        using var stream = new MemoryStream(bytes, false);

        var line = RedguardRtxFile.ReadLine(stream, "synthetic", "dupe");

        Assert.NotNull(line);
        Assert.Equal(("FIRST", 0), (line.Entry.Text, line.Entry.Index));
        Assert.Equal(FirstSamples, line.Samples);
        Assert.Equal(1, RedguardRtxFile.ReadLine(stream, "synthetic", "xtor")!.Entry.Index);
    }

    /// <summary>
    ///     The record read is checked as the tiling read checks it: a slot pointing one byte late fails, while another
    ///     record of the same file still reads (the one-record read does not prove the whole file).
    /// </summary>
    [Fact]
    public void ReadLine_ChecksTheRecordItReads()
    {
        var bytes = RedguardRtxFileTests.Build(
            ("#bon", RedguardRtxFileTests.Payload("XY", FirstSamples)),
            ("xtor", RedguardRtxFileTests.Payload("Z")));
        var indexOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(bytes.Length - 8));

        // The first index slot is xtor's (reverse file order): point it one byte late.
        var offsetAt = indexOffset + 4;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offsetAt),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offsetAt)) + 1);
        using var stream = new MemoryStream(bytes, false);

        Assert.Throws<InvalidDataException>(() => RedguardRtxFile.ReadLine(stream, "synthetic", "xtor"));
        Assert.Equal("XY", RedguardRtxFile.ReadLine(stream, "synthetic", "#bon")!.Entry.Text);
    }

    /// <summary>
    ///     Every key the voice line uses exists in the English resources, without an em or en dash, and formats with
    ///     the arguments the record player passes, each of them used.
    /// </summary>
    [Fact]
    public void Resources_AreAuthoredAndTakeTheirCallersArguments()
    {
        var arguments = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["VoiceRecord_Heading"] = 0,
            ["VoiceRecord_Ready"] = 5,
            ["VoiceRecord_NoDatabase"] = 1,
            ["VoiceRecord_NoLine"] = 2
        };

        foreach (var (key, count) in arguments)
        {
            var text = Assert.Contains(key, EnglishResources.All);
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
            object?[] sentinels = [.. Enumerable.Range(0, count).Select(Sentinel)];
            var formatted = string.Format(CultureInfo.InvariantCulture, text, sentinels);
            for (var i = 0; i < count; i++)
            {
                Assert.Contains(Sentinel(i), formatted, StringComparison.Ordinal);
            }
        }
    }
}
