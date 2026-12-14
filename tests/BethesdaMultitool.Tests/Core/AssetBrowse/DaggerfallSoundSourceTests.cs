using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Daggerfall's sounds play from their DSND records in Explore &gt; Data &gt; Records (DF-AUDIO-1): the record
///     player asks <see cref="DaggerfallSoundSource.IndexOf" /> for the record's DAGGER.SND directory index and reads
///     the record from Explore's classic mount with <see cref="DaggerfallSoundSource.Read" />, loose, out of the 1.0
///     CD's PACKED.DAT, or from the 1995 demos' Arena-form archive
///     (<see cref="DaggerfallSoundFileTests.ArenaFormArchive" />, each record named by its id). The near miss is a read
///     by the record's listed name through the layered file system: ARCH3D.BSA
///     sorts ahead of DAGGER.SND and lists bare ids too, so "19" there is ARCH3D.BSA's record (0x99 here), and the
///     second copy of a repeated id is listed under another name. Archives are synthetic
///     (<see cref="DaggerfallSoundFileTests.Archive" />); every RIFF field is pinned by its value, not by
///     <c>WavWriter</c>.
/// </summary>
public sealed class DaggerfallSoundSourceTests : IDisposable
{
    /// <summary>Sound 19's samples, at directory index 1: 8-bit unsigned values around the 0x80 midpoint.</summary>
    private static readonly byte[] Sound19 = [0x80, 0x90, 0x70, 0x81, 0x7F];

    /// <summary>The first copy of sound id 220, at index 2.</summary>
    private static readonly byte[] FirstSound220 = [0x10, 0x20, 0x30];

    /// <summary>The second copy of sound id 220, at index 3: reachable only by its index.</summary>
    private static readonly byte[] SecondSound220 = [0x01, 0x02];

    /// <summary>ARCH3D.BSA's record of the same id, 19, which a read by name through the mount returns.</summary>
    private static readonly byte[] Arch3DRecord19 = [0x99];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-df-sound-source-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>Five records: ids 3, 19, 220 twice and an empty 7.</summary>
    private static byte[] Sounds()
    {
        return DaggerfallSoundFileTests.Archive(
            (3, [0x80, 0x80]), (19, Sound19), (220, FirstSound220), (220, SecondSound220), (7, []));
    }

    private static byte[] Arch3D()
    {
        return DaggerfallSoundFileTests.Archive((19, Arch3DRecord19));
    }

    /// <summary>An install whose ARENA2 holds a loose ARCH3D.BSA, MAPS.BSA and DAGGER.SND.</summary>
    private string LooseInstall()
    {
        var root = Path.Combine(_folder, "DAGGER");
        var arena2 = Path.Combine(root, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"), Arch3D());
        File.WriteAllBytes(Path.Combine(arena2, "MAPS.BSA"), DaggerfallSoundFileTests.Archive((3, [0x33])));
        File.WriteAllBytes(Path.Combine(arena2, DaggerfallSoundFile.FileName), Sounds());
        return root;
    }

    /// <summary>
    ///     The 1.0 CD's shape: ARCH3D.BSA and DAGGER.SND only inside PACKED.DAT, beside MAPS.BSA and BLOCKS.BSA.
    /// </summary>
    private string PackedInstall()
    {
        var root = Path.Combine(_folder, "DFCD");
        var arena2 = Path.Combine(root, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "PACKED.DAT"), DaggerfallPackedArchiveTests.BuildContainer("ARENA2",
            [("ARCH3D.BSA", Arch3D()), (DaggerfallSoundFile.FileName, Sounds())]));
        File.WriteAllBytes(Path.Combine(arena2, "MAPS.BSA"), DaggerfallSoundFileTests.Archive((3, [0x33])));
        File.WriteAllBytes(Path.Combine(arena2, "BLOCKS.BSA"), DaggerfallSoundFileTests.Archive((7, [0xBB])));
        return root;
    }

    /// <summary>
    ///     The 1995 demos' shape under <paramref name="name" />: FALL.EXE beside an ARENA2 holding TEXT.RSC and the
    ///     Arena-form ARCH3D.BSA and DAGGER.SND, and no MAPS.BSA. ARCH3D.BSA lists a record named 019, as the demo's
    ///     DAGGER.SND names sound 19, so a lookup by name through the mount finds ARCH3D.BSA's.
    /// </summary>
    private string ArenaFormInstall(string name, params (string Name, byte[] Payload, ushort Flag)[] sounds)
    {
        var root = Path.Combine(_folder, name);
        var arena2 = Path.Combine(root, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(root, "FALL.EXE"), "MZ"u8.ToArray());
        File.WriteAllBytes(Path.Combine(arena2, "TEXT.RSC"),
            DaggerfallTextFixture.TextRsc((0, DaggerfallTextFixture.Bytes("zero"))));
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"),
            DaggerfallSoundFileTests.ArenaFormArchive(("019", Arch3DRecord19, 0)));
        File.WriteAllBytes(Path.Combine(arena2, DaggerfallSoundFile.FileName),
            DaggerfallSoundFileTests.ArenaFormArchive(sounds));
        return root;
    }

    private static LayeredGameFileSystem Mount(string root)
    {
        var profile = ClassicGameLocator.DetectFromDirectory(root);
        Assert.Equal(BethesdaGame.Daggerfall, profile?.Game);
        return GameFileSystem.OpenGameRoot(profile!, root);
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

    /// <summary>The English text of a status, formatted as the record player formats it.</summary>
    private static string English(DaggerfallSoundClip clip)
    {
        var (key, arguments) = DaggerfallSoundSource.StatusOf(clip);
        return string.Format(CultureInfo.InvariantCulture, EnglishResources.All[key], arguments);
    }

    /// <summary>
    ///     The app's route end to end over a loose DAGGER.SND: the DSND record the records analysis builds for index 1
    ///     (SOUND19) names index 1, the quest page's sound link carries that record's FormID, and the record comes out
    ///     of the classic mount as the 8-bit unsigned mono WAV at 11,025 Hz it is: a 44-byte header, then the five
    ///     stored samples unchanged. Near miss: the mount's own lookup of "19", which is ARCH3D.BSA's record.
    /// </summary>
    [Fact]
    public void DsndRecord_PlaysItsRecordFromExploresSource()
    {
        var root = LooseInstall();
        var sounds = DaggerfallSoundFile.Open(Path.Combine(root, "ARENA2", DaggerfallSoundFile.FileName));
        var record = DaggerfallRecordSource.BuildSoundRecord(sounds, 1);
        using var fileSystem = Mount(root);

        Assert.Equal("SOUND19", record.EditorId);
        Assert.Equal(1, DaggerfallSoundSource.IndexOf(record));
        Assert.Equal(record.FormId, DaggerfallQuestLinkTarget.Sound(1).FormId);
        Assert.Equal(Arch3DRecord19, fileSystem.TryReadAllBytes("19"));

        var clip = DaggerfallSoundSource.Read(fileSystem, 1, TestContext.Current.CancellationToken);

        Assert.Equal((1, (uint?)19, DaggerfallSoundRefusal.None), (clip.Index, clip.SoundId, clip.Refusal));
        var audio = Assert.NotNull(clip.Audio);
        Assert.Equal((11025, 8, 1), (audio.SampleRate, audio.BitsPerSample, audio.Channels));
        Assert.Equal(("RIFFWAVEdata", 1, 1, 11025, 11025, 1, 8, 5), Fields(audio.Riff));
        Assert.Equal(44 + 5, audio.Riff.Length);
        Assert.Equal(Sound19, audio.Riff[44..]);
        Assert.Equal(5, audio.FrameCount);
        Assert.Equal(5 / 11025.0, clip.DurationSeconds, 9);
        Assert.Equal("DAGGER.SND record 1, sound 19: 11,025 Hz, 8-bit unsigned mono, 0.00 s", English(clip));
    }

    /// <summary>
    ///     A repeated id's second copy plays from its own index, not the first copy's (the game's lookup by id takes
    ///     the first; the record view lists both).
    /// </summary>
    [Fact]
    public void RepeatedId_EachCopyPlaysFromItsOwnIndex()
    {
        using var fileSystem = Mount(LooseInstall());

        var first = DaggerfallSoundSource.Read(fileSystem, 2, TestContext.Current.CancellationToken);
        var second = DaggerfallSoundSource.Read(fileSystem, 3, TestContext.Current.CancellationToken);

        Assert.Equal(((uint?)220, (uint?)220), (first.SoundId, second.SoundId));
        Assert.Equal(FirstSound220, Assert.NotNull(first.Audio).Riff[44..]);
        Assert.Equal(SecondSound220, Assert.NotNull(second.Audio).Riff[44..]);
    }

    /// <summary>
    ///     The 1.0 CD: DAGGER.SND exists only inside PACKED.DAT, and the mount serves it as a layer decoded in memory;
    ///     the record is read from that layer, never from a host path. Near miss: the loose-file reader, which finds no
    ///     DAGGER.SND here.
    /// </summary>
    [Fact]
    public void PackedDaggerSnd_PlaysOutOfPackedDat()
    {
        var root = PackedInstall();
        Assert.False(File.Exists(Path.Combine(root, "ARENA2", DaggerfallSoundFile.FileName)));
        using var fileSystem = Mount(root);

        var clip = DaggerfallSoundSource.Read(fileSystem, 1, TestContext.Current.CancellationToken);

        Assert.Equal(((uint?)19, DaggerfallSoundRefusal.None), (clip.SoundId, clip.Refusal));
        var audio = Assert.NotNull(clip.Audio);
        Assert.Equal(("RIFFWAVEdata", 1, 1, 11025, 11025, 1, 8, 5), Fields(audio.Riff));
        Assert.Equal(Sound19, audio.Riff[44..]);
    }

    /// <summary>
    ///     Each refusal is stated in the record player's words: an index past the directory, the empty record, a source
    ///     without DAGGER.SND, and a PACKED.DAT that does not decode (its lazy layer is mounted and empty).
    /// </summary>
    [Fact]
    public void Refusals_AreStatedByName()
    {
        var token = TestContext.Current.CancellationToken;
        using (var fileSystem = Mount(LooseInstall()))
        {
            var missing = DaggerfallSoundSource.Read(fileSystem, 9, token);
            var empty = DaggerfallSoundSource.Read(fileSystem, 4, token);

            Assert.Equal((DaggerfallSoundRefusal.NoRecord, false), (missing.Refusal, missing.Audio.HasValue));
            Assert.Equal("DAGGER.SND holds no record at index 9.", English(missing));
            Assert.Equal((DaggerfallSoundRefusal.NoSamples, (uint?)7), (empty.Refusal, empty.SoundId));
            Assert.Equal("DAGGER.SND record 4, sound 7, holds no samples.", English(empty));
        }

        var bare = Path.Combine(_folder, "BARE");
        Directory.CreateDirectory(bare);
        using (var loose = new LooseFileSystem(bare))
        {
            var none = DaggerfallSoundSource.Read(loose, 1, token);
            Assert.Equal((DaggerfallSoundRefusal.NoArchive, (uint?)null), (none.Refusal, none.SoundId));
            Assert.Equal("This source holds no DAGGER.SND that opens as a numbered sound archive, so the sound " +
                         "cannot be read.", English(none));
        }

        var junk = Path.Combine(_folder, "DAGGER-JUNK");
        var arena2 = Path.Combine(junk, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"), Arch3D());
        File.WriteAllBytes(Path.Combine(arena2, "MAPS.BSA"), DaggerfallSoundFileTests.Archive((3, [0x33])));
        File.WriteAllBytes(Path.Combine(arena2, "PACKED.DAT"), [0x56, 0x49, 0x44]);
        using (var fileSystem = Mount(junk))
        {
            Assert.Equal(DaggerfallSoundRefusal.NoArchive, DaggerfallSoundSource.Read(fileSystem, 1, token).Refusal);
        }
    }

    /// <summary>
    ///     The 1995 demos store DAGGER.SND in Arena's container, each record named by its sound id and stored in an order
    ///     of their own (the demos store 019 last). The DSND record the records analysis builds for index 1 (SOUND19)
    ///     plays that record: the 8-bit unsigned mono WAV at 11,025 Hz of its five stored samples, the status line the
    ///     same as retail's. Near misses: the refusal every demo record got before (the archive is not a numbered XnGine
    ///     one), a read by name through the mount ("019" is ARCH3D.BSA's record), and sound id = index + 1 (index 1 here
    ///     is sound 19).
    /// </summary>
    [Fact]
    public void ArenaFormDaggerSnd_PlaysTheRecordAtItsStoredIndex()
    {
        var root = ArenaFormInstall("DEMO", ("001", [0x7F, 0x7F, 0x80, 0x80], 0), ("019", Sound19, 0),
            ("002", [0x81], 0));
        var sounds = DaggerfallSoundFile.Open(Path.Combine(root, "ARENA2", DaggerfallSoundFile.FileName));
        var record = DaggerfallRecordSource.BuildSoundRecord(sounds, 1);
        using var fileSystem = Mount(root);

        Assert.Equal("SOUND19", record.EditorId);
        Assert.Equal(1, DaggerfallSoundSource.IndexOf(record));
        Assert.Equal(Arch3DRecord19, fileSystem.TryReadAllBytes("019"));

        var clip = DaggerfallSoundSource.Read(fileSystem, 1, TestContext.Current.CancellationToken);
        var last = DaggerfallSoundSource.Read(fileSystem, 2, TestContext.Current.CancellationToken);

        Assert.Equal((1, (uint?)19, DaggerfallSoundRefusal.None), (clip.Index, clip.SoundId, clip.Refusal));
        var audio = Assert.NotNull(clip.Audio);
        Assert.Equal(("RIFFWAVEdata", 1, 1, 11025, 11025, 1, 8, 5), Fields(audio.Riff));
        Assert.Equal(Sound19, audio.Riff[44..]);
        Assert.Equal("DAGGER.SND record 1, sound 19: 11,025 Hz, 8-bit unsigned mono, 0.00 s", English(clip));
        Assert.Equal((uint?)2, last.SoundId);
        Assert.Equal(new byte[] { 0x81 }, Assert.NotNull(last.Audio).Riff[44..]);
        Assert.Equal("DAGGER.SND holds no record at index 3.",
            English(DaggerfallSoundSource.Read(fileSystem, 3, TestContext.Current.CancellationToken)));
    }

    /// <summary>
    ///     An Arena-form DAGGER.SND is taken only as <see cref="DaggerfallSoundFile.Open" /> takes it: one entry named
    ///     other than a decimal id, or one with a compression flag, refuses the whole archive, so a record whose own
    ///     entry is well formed (index 0 here) is refused too, in the words retail's refusal uses. Near miss: a read by
    ///     position that ignores the rule, which would play index 0 from an archive no DSND record is built over.
    /// </summary>
    [Theory]
    [InlineData("FOO.VOC", 0)]
    [InlineData("002", 0x0100)]
    public void ArenaFormDaggerSnd_WithAnEntryOutsideTheRule_IsNoArchive(string secondName, int secondFlag)
    {
        var root = ArenaFormInstall("DEMO-" + secondName + "-" + secondFlag.ToString(CultureInfo.InvariantCulture),
            ("001", [0x7F, 0x80], 0), (secondName, [0x81], (ushort)secondFlag));
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallSoundFile.Open(Path.Combine(root, "ARENA2", DaggerfallSoundFile.FileName)));
        using var fileSystem = Mount(root);
        Assert.Equal(new byte[] { 0x7F, 0x80 }, fileSystem.TryReadAllBytes("001"));

        var clip = DaggerfallSoundSource.Read(fileSystem, 0, TestContext.Current.CancellationToken);

        Assert.Equal((DaggerfallSoundRefusal.NoArchive, (uint?)null, false),
            (clip.Refusal, clip.SoundId, clip.Audio.HasValue));
        Assert.Equal("This source holds no DAGGER.SND that opens as a numbered sound archive, so the sound " +
                     "cannot be read.", English(clip));
    }

    /// <summary>
    ///     A record one byte over the read's bound (<see cref="DaggerfallSoundSource.MaximumRecordBytes" />) is refused
    ///     by the bounded read before any byte is copied, with the archive handle's own sentence; a record exactly at
    ///     the bound is read. Near miss: an unbounded <c>Extract</c>, which would allocate whatever the directory says.
    /// </summary>
    [Fact]
    public void RecordOverTheBound_IsRefusedByTheBoundedRead()
    {
        var token = TestContext.Current.CancellationToken;
        var limit = (int)DaggerfallSoundSource.MaximumRecordBytes;
        var root = Path.Combine(_folder, "DAGGER-LARGE");
        var arena2 = Path.Combine(root, "ARENA2");
        Directory.CreateDirectory(arena2);
        // ARCH3D.BSA and MAPS.BSA, as the other installs here: detection needs both (build 51 measured: without
        // ARCH3D.BSA the folder is not recognised as Daggerfall).
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"), Arch3D());
        File.WriteAllBytes(Path.Combine(arena2, "MAPS.BSA"), DaggerfallSoundFileTests.Archive((3, [0x33])));
        File.WriteAllBytes(Path.Combine(arena2, DaggerfallSoundFile.FileName), DaggerfallSoundFileTests.Archive(
            (19, new byte[limit]), (20, new byte[limit + 1])));
        using var fileSystem = Mount(root);

        var atBound = DaggerfallSoundSource.Read(fileSystem, 0, token);
        var error = Assert.Throws<InvalidDataException>(() => DaggerfallSoundSource.Read(fileSystem, 1, token));

        Assert.Equal((DaggerfallSoundRefusal.None, 44 + limit),
            (atBound.Refusal, Assert.NotNull(atBound.Audio).Riff.Length));
        Assert.Equal("Archive entry '20' is 4194305 bytes, exceeding the 4194304-byte caller limit.", error.Message);
    }

    /// <summary>An already-cancelled token stops the read before the mount is walked.</summary>
    [Fact]
    public void CancelledToken_Throws()
    {
        using var fileSystem = Mount(LooseInstall());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => DaggerfallSoundSource.Read(fileSystem, 1, cancelled.Token));
    }

    /// <summary>
    ///     Only a DSND record names a sound: another type, a DSND record outside the sound domain, a song record, a
    ///     string and null do not.
    /// </summary>
    [Fact]
    public void IndexOf_IsForDsndRecordsOnly()
    {
        var sounds = DaggerfallSoundFile.Open(Path.Combine(LooseInstall(), "ARENA2", DaggerfallSoundFile.FileName));
        var record = DaggerfallRecordSource.BuildSoundRecord(sounds, 3);

        Assert.Equal(3, DaggerfallSoundSource.IndexOf(record));
        Assert.Null(DaggerfallSoundSource.IndexOf(record with { RecordType = DaggerfallRecordSource.MusicRecordType }));
        Assert.Null(DaggerfallSoundSource.IndexOf(record with
        {
            FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.MusicDomain, 3)
        }));
        Assert.Null(DaggerfallSoundSource.IndexOf(DaggerfallRecordSource.BuildMusicRecord(0, "OVERSNOW.HMI", null)));
        Assert.Null(DaggerfallSoundSource.IndexOf("SOUND220"));
        Assert.Null(DaggerfallSoundSource.IndexOf(null));
    }

    /// <summary>
    ///     Every key the sound player uses exists in the English resources, without an em or en dash, and formats with
    ///     the arguments <see cref="DaggerfallSoundSource.StatusOf" /> passes, each of them used.
    /// </summary>
    [Fact]
    public void Resources_AreAuthoredAndTakeTheirCallersArguments()
    {
        var arguments = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [DaggerfallSoundSource.HeadingKey] = 0,
            ["SoundRecord_Ready"] = 6,
            ["SoundRecord_NoArchive"] = 1,
            ["SoundRecord_NoRecord"] = 2,
            ["SoundRecord_NoSamples"] = 3
        };

        Assert.Equal(arguments.Keys.Order(StringComparer.Ordinal),
            DaggerfallSoundSource.ResourceKeys.Order(StringComparer.Ordinal));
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

    private static string Sentinel(int index)
    {
        return "<" + index.ToString(CultureInfo.InvariantCulture) + ">";
    }
}
