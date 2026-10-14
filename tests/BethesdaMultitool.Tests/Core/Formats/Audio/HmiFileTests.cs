using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     HMI parsing and its strict event decode, on songs built with the layout FALL.EXE reads
///     (<see cref="HmiSongFixture" />). Every expected value was produced by running the same bytes through the
///     staged package's Python mirror (receipts/scripts/synthetic_expectations.py); each test states the near
///     miss its assertion rules out.
/// </summary>
public class HmiFileTests
{
    private static readonly byte[] Claim = [0x00, 0xB0, 0x69, 0x01];
    private static readonly byte[] EndOfTrack = [0x00, 0xFF, 0x2F, 0x00];

    /// <summary>
    ///     A decodable song: track i is on channel i, claims it (CC 105 = 1), plays <paramref name="trackNotes" />[i]
    ///     notes of pitch 60 + i, one every 12 ticks and each held 10, releases it (CC 105 = 0) 12 ticks after the
    ///     last, and ends. Its +0x61 holds the event count minus 2, as in every shipped track.
    /// </summary>
    internal static byte[] Song(string tag, params int[] trackNotes)
    {
        var tracks = new List<HmiSongFixture.Track>();
        for (var i = 0; i < trackNotes.Length; i++)
        {
            var events = new List<byte>(Claim);
            for (var n = 0; n < trackNotes[i]; n++)
            {
                events.AddRange([12, 0x90, (byte)(60 + i), 100, 10]);
            }

            events.AddRange([12, 0xB0, 0x69, 0x00, .. EndOfTrack]);
            tracks.Add(new HmiSongFixture.Track
            {
                Channel = i, Events = [.. events], EventCountField = (ushort)(trackNotes[i] + 1)
            });
        }

        return HmiSongFixture.Build(tracks, tag: tag);
    }

    /// <summary>One track on channel 0 holding <paramref name="events" /> (first delta to <c>FF 2F 00</c>).</summary>
    private static byte[] OneTrack(byte[] events, byte initialStatus = 0, string? sourceName = "test.mid")
    {
        return HmiSongFixture.Build(
            [new HmiSongFixture.Track { Channel = 0, Events = events, InitialStatus = initialStatus }], sourceName);
    }

    private static HmiTrack DecodeOne(byte[] song)
    {
        return Assert.Single(HmiFile.Parse(song, "T.HMI").Tracks);
    }

    private static byte[] Mutated(byte[] song, Action<byte[]> mutate)
    {
        var copy = (byte[])song.Clone();
        mutate(copy);
        return copy;
    }

    private static int TrackOffset(byte[] song, int index)
    {
        return (int)BinaryPrimitives.ReadUInt32LittleEndian(song.AsSpan(HmiFile.TrackTableOffset + 4 * index));
    }

    [Fact]
    public void Parse_ReadsTheSongHeaderAndEveryTrack()
    {
        var bytes = Song(HmiSongFixture.Tag, 3, 1, 2);

        var song = HmiFile.Parse(bytes, "D1.HMI");

        Assert.Equal("D1.HMI", song.Name);
        Assert.Equal("HMI-MIDISONG061595", song.Tag);
        Assert.Equal(480, song.PulsesPerQuarterNote);
        Assert.Equal(120, song.TimerRateHz);
        Assert.Equal(256, song.NoteOffSlots);
        Assert.Equal([new HmiTempoEntry(120, null)], song.TempoMap);
        Assert.Equal([new HmiMeterEntry(0, 4 << 16)], song.MeterMap);
        Assert.Equal("120 BPM", song.DescribeDeclaredTempo());
        Assert.Equal("4 beats per bar", song.DescribeDeclaredMeter());
        Assert.Equal(7, song.ControllerSlotCount);
        Assert.Equal("test.mid", song.SourceName);

        // Header, track table, run-time table, tempo map and meter map tile up to track 0 (0x172 + 12 + 12 + 9 + 9),
        // and the tracks tile to the end of the file, the 16-byte name included.
        Assert.Equal([412, 615, 808], song.TrackOffsets);
        Assert.Equal([203, 193, 214], song.Tracks.Select(static t => t.Length));
        Assert.Equal(bytes.Length, song.TrackOffsets[^1] + song.Tracks[^1].Length);

        Assert.Equal([0, 1, 2], song.Tracks.Select(static t => t.Index));
        Assert.Equal([0, 1, 2], song.Tracks.Select(static t => t.Channel));
        Assert.All(song.Tracks, static t => Assert.Equal(new ushort[] { 0xA000, 0xA002, 0xA00A }, t.Devices));
        Assert.All(song.Tracks, static t => Assert.Equal(0xB0, t.DataOffset));
        Assert.All(song.Tracks, static t => Assert.Equal(t.Events.Count - 2, t.EventCountField));
        Assert.All(song.Tracks, static t => Assert.Null(t.Name));
        Assert.All(song.Tracks, static t => Assert.Empty(t.BranchTable));

        // The state array: one byte per tracked slot, 0xFF (never set) as in every shipped track.
        Assert.All(song.Tracks, static t => Assert.Equal(Enumerable.Repeat((byte)0xFF, 7), t.InitialState));
        Assert.Equal([3, 1, 2], song.Tracks.Select(static t => t.NoteOnCount));
        Assert.Equal(new long[] { 48, 24, 36 }, song.Tracks.Select(static t => t.EndTick));
        Assert.Equal(6, song.NoteOnCount);
        Assert.Equal(48, song.EndTick);
        Assert.Null(song.LoopStartTick);
        Assert.Null(song.LoopEndTick);

        var first = song.Tracks[0].Events[0];
        Assert.Equal(HmiEventKind.Controller, first.Kind);
        Assert.Equal(0x24D, first.Offset);
        Assert.Equal(((byte)105, (byte)1), (first.Data1, first.Data2));
        Assert.Equal(HmiEventKind.EndOfTrack, song.Tracks[0].Events[^1].Kind);
    }

    [Fact]
    public void IsHmi_AndIsHmiFileName_RecognizeSongs()
    {
        Assert.True(HmiFile.IsHmi(Song(HmiSongFixture.Tag, 1)));
        Assert.False(HmiFile.IsHmi("MThd"u8));
        Assert.False(HmiFile.IsHmi([]));
        Assert.True(HmiFile.IsHmiFileName("dungeon6.hmi"));
        Assert.False(HmiFile.IsHmiFileName("DAGGER.SND"));
    }

    [Fact]
    public void Parse_RefusesAHeaderThatDoesNotTile()
    {
        var bytes = Song(HmiSongFixture.Tag, 2, 2);
        Assert.Equal(2, HmiFile.Parse(bytes, "X.HMI").Tracks.Count); // the control

        Assert.Throws<InvalidDataException>(() => HmiFile.Parse("not a song at all"u8.ToArray(), "X.HMI"));
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(bytes.AsMemory(0, 100), "X.HMI"));

        // FALL.EXE strcmp's the whole NUL-terminated tag, so another build stamp, or none, is refused.
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Song("HMI-MIDISONG061596", 2, 2), "X.HMI"));
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Song("HMI-MIDISONG061595X", 2, 2), "X.HMI"));

        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, static b =>
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(HmiFile.TrackCountOffset), 0)), "X.HMI"));
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, static b =>
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(HmiFile.TrackCountOffset), 4096)), "X.HMI"));

        // A table entry off its marker; the table field at +0xE8; the run-time table at +0xF4; the tempo map at +0xD6.
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, static b =>
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(HmiFile.TrackTableOffset + 4), 0x200)), "X.HMI"));
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, static b =>
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0xE8), 0x174)), "X.HMI"));
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, static b =>
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0xF4), 0x172 + 4)), "X.HMI"));
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, static b =>
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0xD6), 0x182 + 1)), "X.HMI"));

        // A meter map that claims two entries would run into track 0, so track 0 no longer starts where it ends.
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, static b => b[0x18B] = 2), "X.HMI"));

        // A timer rate of 0 Hz cannot time anything.
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, static b =>
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0xD4), 0)), "X.HMI"));
    }

    [Fact]
    public void Parse_RefusesATrackHeaderThatDoesNotMatchItsTrack()
    {
        var bytes = HmiMidiConverterTests.Vector();
        Assert.Equal(2, HmiFile.Parse(bytes, "V.HMI").Tracks.Count); // the control
        var track0 = TrackOffset(bytes, 0);

        // The index (+0x47) must equal the table position; the channel (+0x79) must be a MIDI channel.
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, b =>
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(track0 + 0x47), 1)), "V.HMI"));
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, b =>
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(track0 + 0x79), 16)), "V.HMI"));

        // The data (+0x57) must start where the branch table ends (0xB7 here).
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, b =>
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(track0 + 0x57), 0xB8)), "V.HMI"));

        // The branch table entry (at +0xB0: count, i16 id, u32 offset) must land on an FE 10 with its id.
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, b =>
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(track0 + 0xB1), 0x0181)), "V.HMI"));
        Assert.Throws<InvalidDataException>(() => HmiFile.Parse(Mutated(bytes, b =>
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(track0 + 0xB3), 0xC2)), "V.HMI"));
    }

    [Fact]
    public void Parse_ReadsTheBranchTableAndTheInstrumentBitmap()
    {
        var song = HmiFile.Parse(HmiMidiConverterTests.Vector(), "VECTOR.HMI");

        // Track 0: one entry, 0x180 at its FE 10 (+0xC1 = data 0xB7 + 10). Program 5 sets dword 5 >> 5 = 0.
        Assert.Equal([new HmiBranchEntry(0x0180, 0xC1)], song.Tracks[0].BranchTable);
        Assert.Equal(new uint[] { 1, 0, 0, 0, 0, 0, 0, 0 }, song.Tracks[0].InstrumentBitmap);

        // Track 1, the drums: notes 36 and 38 set dword 4 + 1, note 69 dword 4 + 2.
        Assert.Equal([new HmiBranchEntry(0x0180, 0xBC)], song.Tracks[1].BranchTable);
        Assert.Equal(new uint[] { 0, 0, 0, 0, 0, 1, 1, 0 }, song.Tracks[1].InstrumentBitmap);
        Assert.All(song.Tracks, static t => Assert.Equal(0xB7, t.DataOffset));
    }

    [Fact]
    public void Parse_ReadsTheNameBlock_AsTestHmiCarriesIt()
    {
        // TEST.HMI's shape: a name block at the end of the state array (+0x4B = 0xB0), no branch table, and a file
        // that ends at the last track's 00 with no source name.
        var bytes = HmiSongFixture.Build(
            [new HmiSongFixture.Track { Channel = 4, Name = "[FGU]SYN BASS 1", Events = [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack] }],
            null);

        var song = HmiFile.Parse(bytes, "TEST.HMI");

        var track = Assert.Single(song.Tracks);
        Assert.Equal("[FGU]SYN BASS 1", track.Name);
        Assert.Equal(0xC1, track.DataOffset);
        Assert.Empty(track.BranchTable);
        Assert.Null(song.SourceName);
    }

    [Fact]
    public void Decode_ReadsAMultiByteDuration_AndReleasesAtTPlusDPlusOne()
    {
        // Note 60 held 128 (VLQ 81 00) and note 62 held 0, both at tick 0. A one-byte duration would read 0x81 and
        // lose sync; releasing at T + D would put the releases at 128 and 0.
        var bytes = OneTrack([
            .. Claim, 0x00, 0x90, 0x3C, 0x64, 0x81, 0x00, 0x00, 0x90, 0x3E, 0x64, 0x00, 0x83, 0x00, 0xB0, 0x69, 0x00,
            .. EndOfTrack
        ]);

        var track = DecodeOne(bytes);

        Assert.Equal((HmiEventKind.NoteOn, 128, 5, 0x241), (track.Events[1].Kind, track.Events[1].Duration,
            track.Events[1].Length, track.Events[1].Offset));
        Assert.Equal((HmiEventKind.NoteOn, 0, 4, 0x247), (track.Events[2].Kind, track.Events[2].Duration,
            track.Events[2].Length, track.Events[2].Offset));
        Assert.Equal(384, track.EndTick);

        var midi = StandardMidiTestReader.Describe(HmiFile.Parse(bytes, "T.HMI").ToStandardMidi());
        Assert.Contains("1 90 3E 00", midi);
        Assert.Contains("129 90 3C 00", midi);
    }

    [Fact]
    public void Decode_RunningStatusRepeatsANoteOnWithItsDuration()
    {
        // 0A 40 50 81 00: tick 10, under running status 92, note 64 velocity 80 held 128.
        var track = DecodeOne(HmiSongFixture.Build([
            new HmiSongFixture.Track
            {
                Channel = 2,
                Events =
                [
                    .. Claim, 0x00, 0x92, 0x3C, 0x64, 0x05, 0x0A, 0x40, 0x50, 0x81, 0x00, 0x05, 0xB0, 0x69, 0x00,
                    .. EndOfTrack
                ]
            }
        ]));

        var repeated = track.Events[2];
        Assert.Equal(HmiEventKind.NoteOn, repeated.Kind);
        Assert.False(repeated.HasStatusByte);
        Assert.Equal(0x92, repeated.Status);
        Assert.Equal((10L, (byte)64, (byte)80, 128, 4), (repeated.Tick, repeated.Data1, repeated.Data2,
            repeated.Duration, repeated.Length));
        Assert.Equal(15, track.EndTick);
    }

    [Fact]
    public void Decode_SysExSetsTheRunningStatus()
    {
        // F0 01 00 00 00 7E, then 01 00 00 00 7D with no status byte: a second SysEx under running status F0.
        // Were the running status still B0 (from the claim), those bytes would read as controllers.
        var bytes = OneTrack([
            .. Claim, 0x00, 0xF0, 0x01, 0x00, 0x00, 0x00, 0x7E, 0x00, 0x01, 0x00, 0x00, 0x00, 0x7D, 0x00, 0xB0, 0x69,
            0x00, .. EndOfTrack
        ]);

        var track = DecodeOne(bytes);

        Assert.Equal([HmiEventKind.Controller, HmiEventKind.SysEx, HmiEventKind.SysEx, HmiEventKind.Controller,
            HmiEventKind.EndOfTrack], track.Events.Select(static e => e.Kind));
        Assert.True(track.Events[1].HasStatusByte);
        Assert.False(track.Events[2].HasStatusByte);
        Assert.Equal([0x7E], track.Events[1].Payload.ToArray());
        Assert.Equal([0x7D], track.Events[2].Payload.ToArray());
        Assert.Equal((6, 5), (track.Events[1].Length, track.Events[2].Length));
    }

    [Fact]
    public void Decode_AnFeEventSetsTheRunningStatus_SoADataByteAfterItIsRefused()
    {
        // The control: after the claim, 07 64 repeats B0 (CC 7 = 100).
        var control = DecodeOne(OneTrack([.. Claim, 0x00, 0x07, 0x64, 0x00, 0xB0, 0x69, 0x00, .. EndOfTrack]));
        Assert.Equal((HmiEventKind.Controller, (byte)7, (byte)100), (control.Events[1].Kind, control.Events[1].Data1,
            control.Events[1].Data2));

        // After an FE event the running status is FE, and FALL.EXE reads an FE's fields from its status byte.
        Assert.Throws<InvalidDataException>(() => DecodeOne(OneTrack([
            .. Claim, 0x00, 0xFE, 0x14, 0xFF, 0xFF, 0x00, 0x07, 0x64, 0x00, 0xB0, 0x69, 0x00, .. EndOfTrack
        ])));
    }

    [Fact]
    public void Decode_TheInitialRunningStatusIsTheHeaderByte()
    {
        byte[] events = [0x00, 0x69, 0x01, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack];

        var track = DecodeOne(OneTrack(events, 0xB3));

        Assert.Equal((HmiEventKind.Controller, (byte)0xB3, false), (track.Events[0].Kind, track.Events[0].Status,
            track.Events[0].HasStatusByte));
        Assert.Equal(3, track.Events[0].StreamChannel);

        // With +0x42 = 0, as in every shipped track, the same first event has no status.
        Assert.Throws<InvalidDataException>(() => DecodeOne(OneTrack(events)));
    }

    [Fact]
    public void Decode_ReadsEveryFeEventAtItsLength()
    {
        var track = DecodeOne(OneTrack([
            .. Claim,
            0x00, 0xFE, 0x10, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // FE 10, no restore pairs: 9 bytes
            0x00, 0xFE, 0x10, 0x02, 0x00, 0x02, 0x68, 0x05, 0x10, 0x00, 0x00, 0x00, // one pair: 11
            0x00, 0xFE, 0x10, 0x03, 0x00, 0x04, 0x68, 0x07, 0x69, 0x40, 0xE0, 0x01, 0x00, 0x00, // two pairs: 13
            0x00, 0xFE, 0x11, 0x04, 0x00, 0x34, 0x12, 0x00, 0x00, // local branch: 8
            0x00, 0xFE, 0x12, 0xFF, 0xFF, // loop start: 4
            0x00, 0xFE, 0x13, 0x05, 0x00, 0x00, 0x01, 0x00, 0x00, 0x02, 0x01, 0x00, 0x00, // loop end: 12
            0x00, 0xFE, 0x14, 0x03, 0x03, // global loop start: 4
            0x00, 0xFE, 0x15, 0x06, 0x00, 0x03, 0x01, 0x00, 0x00, // global loop end: 8
            0x00, 0xFE, 0x16, 0x07, 0x00, // global branch: 4
            0x00, 0x92, 0x3C, 0x64, 0x00, // a note after them all: still in step
            0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack
        ]));

        Assert.Equal(
        [
            HmiEventKind.Controller, HmiEventKind.BranchPoint, HmiEventKind.BranchPoint, HmiEventKind.BranchPoint,
            HmiEventKind.LocalBranch, HmiEventKind.LoopStart, HmiEventKind.LoopEnd, HmiEventKind.GlobalLoopStart,
            HmiEventKind.GlobalLoopEnd, HmiEventKind.GlobalBranch, HmiEventKind.NoteOn, HmiEventKind.Controller,
            HmiEventKind.EndOfTrack
        ], track.Events.Select(static e => e.Kind));
        Assert.Equal([3, 9, 11, 13, 8, 4, 12, 4, 8, 4, 4, 3, 2], track.Events.Select(static e => e.Length));

        Assert.Empty(track.Events[1].GetRestorePairs());
        Assert.Equal([((byte)0x68, (byte)5)], track.Events[2].GetRestorePairs());
        Assert.Equal(16u, track.Events[2].BeatPosition);
        Assert.Equal([((byte)0x68, (byte)7), ((byte)0x69, (byte)64)], track.Events[3].GetRestorePairs());
        Assert.Equal((3, 480u), (track.Events[3].BranchId, track.Events[3].BeatPosition));
        Assert.Equal((4, 0x1234u), (track.Events[4].BranchId, track.Events[4].Target));
        Assert.Equal(((byte)0xFF, (byte)0xFF), (track.Events[5].Counter, track.Events[5].InitialCount));
        Assert.Equal((5, 0x100u, 0x102u), (track.Events[6].BranchId, track.Events[6].Target,
            track.Events[6].CounterOffset));
        Assert.Equal(((byte)3, (byte)3), (track.Events[7].Counter, track.Events[7].InitialCount));
        Assert.Equal((6, 0x103u), (track.Events[8].BranchId, track.Events[8].CounterOffset));
        Assert.Equal(7, track.Events[9].BranchId);
        Assert.Equal(0x293, track.Events[10].Offset);
    }

    [Fact]
    public void Decode_FeTenIsNinePlusItsRestoreCount_EvenWhereTheNearMissAlsoTiles()
    {
        // These bytes tile under BOTH readings of FE 10's length. FALL.EXE's 9 + p[4] (11 here) reads a global loop
        // start at tick 48; the near miss 9 + 2 x p[4] (13) skips "30 FE" and reads a program change 34 at tick 20
        // instead, and still reaches FF 2F 00. So the test asserts the events, not the tiling.
        var track = DecodeOne(OneTrack([
            .. Claim, 0x00, 0xFE, 0x10, 0x01, 0x00, 0x02, 0x68, 0x05, 0x00, 0x00, 0x00, 0x00,
            0x30, 0xFE, 0x14, 0xC2, 0x22, 0x00, 0xB0, 0x69, 0x00, .. EndOfTrack
        ], sourceName: null));

        Assert.Equal(
        [
            (0L, HmiEventKind.Controller), (0L, HmiEventKind.BranchPoint), (48L, HmiEventKind.GlobalLoopStart),
            (48L, HmiEventKind.Controller), (48L, HmiEventKind.EndOfTrack)
        ], track.Events.Select(static e => (e.Tick, e.Kind)));
        Assert.Equal(11, track.Events[1].Length);
        Assert.Equal(((byte)0xC2, (byte)0x22), (track.Events[2].Counter, track.Events[2].InitialCount));
        Assert.DoesNotContain(track.Events, static e => e.Kind == HmiEventKind.ProgramChange);
    }

    [Theory]
    [InlineData("an 8n note-off")]
    [InlineData("a meta event other than FF 2F")]
    [InlineData("status F1")]
    [InlineData("FE subtype 17")]
    [InlineData("a VLQ past 4 bytes")]
    [InlineData("a truncated note-on")]
    [InlineData("FF 2F without its 00")]
    [InlineData("bytes after the last 00 that are not a 16-byte name")]
    public void Decode_RefusesWhatTheEngineWouldFreezeOrLoseSyncOn(string what)
    {
        byte[] release = [0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack];
        Assert.Equal(3, DecodeOne(OneTrack([.. Claim, .. release])).Events.Count); // the control

        byte[] events = what switch
        {
            "an 8n note-off" => [.. Claim, 0x00, 0x80, 0x3C, 0x40, .. release],
            "a meta event other than FF 2F" => [.. Claim, 0x00, 0xFF, 0x01, 0x00, .. release],
            "status F1" => [.. Claim, 0x00, 0xF1, 0x00, .. release],
            "FE subtype 17" => [.. Claim, 0x00, 0xFE, 0x17, 0x00, 0x00, .. release],
            "a VLQ past 4 bytes" => [0x80, 0x80, 0x80, 0x80, 0x00, 0xB0, 0x69, 0x01, .. release],
            "a truncated note-on" => [.. Claim, 0x00, 0x90, 0x3C],
            "FF 2F without its 00" => [.. Claim, 0x0A, 0xB0, 0x69, 0x00, 0x00, 0xFF, 0x2F, 0x01],
            _ => [.. Claim, .. release, 0x00, 0x00, 0x00]
        };

        Assert.Throws<InvalidDataException>(() => DecodeOne(OneTrack(events, sourceName: null)));
    }
}