using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     HMI to standard MIDI: one format 0 track in FALL.EXE's play order (the verified brief, section B). Each
///     expected event list was produced by the staged package's Python mirror on the same bytes
///     (receipts/synthetic_expectations.txt and receipts/vector.txt); each test states the near miss its
///     assertion rules out. Events read back through <see cref="StandardMidiTestReader" />, one line each.
/// </summary>
public sealed class HmiMidiConverterTests
{
    /// <summary>The song text every fixture song carries (tag, trailer name, timer, declared PPQN, tempo, meter).</summary>
    private const string SongText =
        "0 FF01 HMI-MIDISONG061595; source test.mid; timer 120 Hz; declared PPQN 480, tempo 120 BPM, meter 4 beats per bar";

    private static readonly byte[] Claim = [0x00, 0xB0, 0x69, 0x01];
    private static readonly byte[] EndOfTrack = [0x00, 0xFF, 0x2F, 0x00];

    /// <summary>The investigator's VECTOR.HMI track 0, channel 2: global loop over a note, a bend and a tail note.</summary>
    private static readonly byte[] VectorTrack0 =
    [
        0x00, 0xB0, 0x69, 0x01, // CC 105 = 1, stream nibble 0 (the header says channel 2)
        0x00, 0xFE, 0x14, 0xFF, 0xFF, // global loop start, forever
        0x00, 0xFE, 0x10, 0x80, 0x01, 0x02, 0x68, 0x05, 0x00, 0x00, 0x00, 0x00, // branch 0x180, restore program 5
        0x00, 0xC2, 0x05, // program 5
        0x00, 0x92, 0x3C, 0x64, 0x81, 0x00, // note 60, held 128 (a two-byte VLQ)
        0x83, 0x60, 0x40, 0x50, 0x0A, // +480, running status: note 64, held 10
        0x00, 0xE2, 0x00, 0x40, // pitch bend centre
        0x81, 0x70, 0xFE, 0x15, 0x80, 0x01, 0xBE, 0x00, 0x00, 0x00, // +240: global loop end, counter = FE 14 + 2
        0x00, 0x92, 0x45, 0x01, 0x05, // the tail note, velocity 1
        0x06, 0xB0, 0x69, 0x00, // +6: CC 105 = 0
        0x00, 0xFF, 0x2F, 0x00
    ];

    /// <summary>VECTOR.HMI track 1, channel 9: zero-length drum notes and the tail note.</summary>
    private static readonly byte[] VectorTrack1 =
    [
        0x00, 0xB0, 0x69, 0x01,
        0x00, 0xFE, 0x10, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, // branch 0x180, no restore pairs
        0x00, 0x99, 0x24, 0x7F, 0x00, // kick, held 0
        0x83, 0x60, 0x26, 0x60, 0x00, // +480, running status: snare, held 0
        0x81, 0x70, 0x99, 0x45, 0x01, 0x05, // +240: the tail note
        0x06, 0xB0, 0x69, 0x00,
        0x00, 0xFF, 0x2F, 0x00
    ];

    /// <summary>The investigator's two-track vector (TestOutput/daggerfall-hmi-re-20261013/out/vector/VECTOR.HMI).</summary>
    internal static byte[] Vector()
    {
        return HmiSongFixture.Build(
        [
            new HmiSongFixture.Track { Channel = 2, Events = VectorTrack0, Branches = [(0x0180, 10)], Programs = [5] },
            new HmiSongFixture.Track
            {
                Channel = 9, Events = VectorTrack1, Branches = [(0x0180, 5)], DrumNotes = [0x24, 0x26, 0x45]
            }
        ]);
    }

    private static List<string> Convert(byte[] song, ushort device = HmiFile.DefaultDevice)
    {
        return StandardMidiTestReader.Describe(HmiFile.Parse(song, "T.HMI").ToStandardMidi(device));
    }

    private static HmiSongFixture.Track Track(int channel, params byte[] events)
    {
        return new HmiSongFixture.Track { Channel = channel, Events = events };
    }

    /// <summary>The lines at one tick, in file order.</summary>
    private static List<string> At(List<string> lines, long tick)
    {
        var prefix = tick.ToString(CultureInfo.InvariantCulture) + " ";
        return [.. lines.Where(l => l.StartsWith(prefix, StringComparison.Ordinal))];
    }

    [Fact]
    public void TwoTrackVector_RebuiltInCSharp_IsTheInvestigatorsFile()
    {
        var bytes = Vector();

        Assert.Equal(886, bytes.Length);
        Assert.Equal("7368d7c032824944397f27a339c3b57c35b79afa3dd6641a8b1ea57dd8e26440",
            System.Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [Fact]
    public void TwoTrackVector_DecodesAsTheEngineReadsIt()
    {
        var song = HmiFile.Parse(Vector(), "VECTOR.HMI");

        Assert.Equal(
        [
            (0L, HmiEventKind.Controller), (0L, HmiEventKind.GlobalLoopStart), (0L, HmiEventKind.BranchPoint),
            (0L, HmiEventKind.ProgramChange), (0L, HmiEventKind.NoteOn), (480L, HmiEventKind.NoteOn),
            (480L, HmiEventKind.PitchBend), (720L, HmiEventKind.GlobalLoopEnd), (720L, HmiEventKind.NoteOn),
            (726L, HmiEventKind.Controller), (726L, HmiEventKind.EndOfTrack)
        ], song.Tracks[0].Events.Select(static e => (e.Tick, e.Kind)));
        Assert.Equal(
        [
            (0L, HmiEventKind.Controller), (0L, HmiEventKind.BranchPoint), (0L, HmiEventKind.NoteOn),
            (480L, HmiEventKind.NoteOn), (720L, HmiEventKind.NoteOn), (726L, HmiEventKind.Controller),
            (726L, HmiEventKind.EndOfTrack)
        ], song.Tracks[1].Events.Select(static e => (e.Tick, e.Kind)));

        // Durations 128, 10, 5 and 0, 0, 5; the second note of each track rides on running status.
        Assert.Equal([128, 10, 5], song.Tracks[0].Events.Where(static e => e.Kind == HmiEventKind.NoteOn)
            .Select(static e => e.Duration));
        Assert.Equal([0, 0, 5], song.Tracks[1].Events.Where(static e => e.Kind == HmiEventKind.NoteOn)
            .Select(static e => e.Duration));
        Assert.False(song.Tracks[0].Events[5].HasStatusByte);
        Assert.False(song.Tracks[1].Events[3].HasStatusByte);

        // The stream writes CC 105 with nibble 0; the header's channel is 2.
        Assert.Equal((0, 2), (song.Tracks[0].Events[0].StreamChannel, song.Tracks[0].Channel));

        Assert.Equal(0, song.LoopStartTick);
        Assert.Equal(720, song.LoopEndTick);
        Assert.Equal(726, song.EndTick);
        Assert.Equal("test.mid", song.SourceName);
    }

    [Fact]
    public void TwoTrackVector_ConvertsInTheEnginesOrder()
    {
        var song = HmiFile.Parse(Vector(), "VECTOR.HMI");

        var conversion = HmiMidiConverter.Convert(song);

        // The brief's order: header items; loopStart before every track event of its tick; track 0 then track 1,
        // CC 121 ahead of the group's first claim and none for the drums; at each tick the releases first, keyed by
        // note-on tick then track; loopEnd at the FE 15's own place; the end of track at the last FF 2F (726).
        // Releases land at T + D + 1: 129, 491 and 726 on track 0, 1, 481 and 726 on track 1.
        Assert.Equal(
        [
            "0 FF03 VECTOR.HMI",
            SongText,
            "0 FF 51 03 07 A1 20",
            "0 FF01 HMI track 0: channel 2, devices A000 A002 A00A",
            "0 FF01 HMI track 1: channel 9, devices A000 A002 A00A",
            "0 FF06 loopStart",
            "0 B2 79 00",
            "0 FF01 HMI CC105=1",
            "0 FF01 HMI global loop start, counter 255, reset value 255 (forever)",
            "0 FF01 HMI branch point 0x0180, restore [program 5], beat position 0",
            "0 C2 05",
            "0 92 3C 64",
            "0 FF01 HMI CC105=1",
            "0 FF01 HMI branch point 0x0180, restore [], beat position 0",
            "0 99 24 7F",
            "1 99 24 00",
            "129 92 3C 00",
            "480 92 40 50",
            "480 E2 00 40",
            "480 99 26 60",
            "481 99 26 00",
            "491 92 40 00",
            "720 FF06 loopEnd",
            "720 FF01 HMI global loop end to branch 0x0180, counter at 0xBE",
            "720 92 45 01",
            "720 99 45 01",
            "726 92 45 00",
            "726 99 45 00",
            "726 FF01 HMI CC105=0",
            "726 FF01 HMI CC105=0",
            "726 FF 2F 00"
        ], StandardMidiTestReader.Describe(conversion.Bytes));
        Assert.Equal(646, conversion.Bytes.Length);
        Assert.Equal(60, StandardMidiTestReader.Read(conversion.Bytes).Division);
        Assert.Equal((6, 0, 0, 1), (conversion.NoteOns, conversion.ClampedReleases, conversion.ReleasesAfterMute,
            conversion.ResetAllControllers));
        Assert.Empty(conversion.Selection.DroppedTracks);
    }

    [Fact]
    public void Releases_FireBeforeASameTickReStrikeOfTheSameNote()
    {
        // Note 60 at 0 held 9 is released at 10, the tick it is struck again. The engine's note-off countdown runs
        // before any track event, so the release comes first; the other order would cut the new note at once.
        var lines = Convert(HmiSongFixture.Build([
            Track(0, [.. Claim, 0x00, 0x90, 0x3C, 0x64, 0x09, 0x0A, 0x90, 0x3C, 0x50, 0x05, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]));

        Assert.Equal(["10 90 3C 00", "10 90 3C 50"], At(lines, 10));
        Assert.Equal(["16 90 3C 00"], At(lines, 16));
    }

    [Fact]
    public void Releases_DueOnOneTick_FireInNoteOnOrder()
    {
        // A (track 0, T 0), B (track 1, T 0) and C (track 0, T 5) all release at 10. The engine appends each
        // release to its list when the note plays, so the order is A, B, C; sorting by track first gives A, C, B.
        var lines = Convert(HmiSongFixture.Build([
            Track(0, [.. Claim, 0x00, 0x90, 0x3C, 0x64, 0x09, 0x05, 0x90, 0x3E, 0x64, 0x04, 0x0F, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(1, [.. Claim, 0x00, 0x90, 0x40, 0x64, 0x09, 0x14, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]));

        Assert.Equal(["10 90 3C 00", "10 91 40 00", "10 90 3E 00"], At(lines, 10));
    }

    [Fact]
    public void SameTickEvents_OfTracksSharingAChannel_PlayInTrackIndexOrder()
    {
        // Both tracks are on channel 3 and set CC 7 at tick 0: track 0 to 100 (its third event), track 1 to 50
        // (its first). The engine runs track 0 entirely before track 1, so 50 wins; ordering by stream position
        // first would leave 100.
        var lines = Convert(HmiSongFixture.Build([
            Track(3, [.. Claim, 0x00, 0xB0, 0x0A, 0x40, 0x00, 0xB0, 0x07, 0x64, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(3, [0x00, 0xB0, 0x07, 0x32, .. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]));

        Assert.Equal(["0 B3 07 64", "0 B3 07 32"], At(lines, 0).Where(static l => l.StartsWith("0 B3 07", StringComparison.Ordinal)));
    }

    [Fact]
    public void ConsumedControllers_BecomeText_AndEachNonDrumChannelGetsOneResetAllControllers()
    {
        // Track 0 (channel 3) carries every consumed controller and three neighbours that pass; track 1 shares
        // channel 3; track 2 is the drums; track 3 claims channel 4 at tick 5. CC 121 goes to channel 3 once, at the
        // group's first claim, and to channel 4 at tick 5; never to channel 9. One per track would write four.
        var song = HmiFile.Parse(HmiSongFixture.Build([
            Track(3, [
                .. Claim, 0x00, 0xB0, 0x67, 0x73, 0x00, 0xB0, 0x68, 0x05, 0x00, 0xB0, 0x6A, 0x01, 0x00, 0xB0, 0x6B, 0x09,
                0x00, 0xB0, 0x6C, 0x00, 0x00, 0xB0, 0x77, 0x00, 0x00, 0xB0, 0x66, 0x10, 0x00, 0xB0, 0x6D, 0x01,
                0x00, 0xB0, 0x78, 0x00, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack
            ]),
            Track(3, [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(9, [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(4, [0x05, 0xB0, 0x69, 0x01, 0x05, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]), "T.HMI");

        var conversion = HmiMidiConverter.Convert(song);
        var lines = StandardMidiTestReader.Describe(conversion.Bytes);

        Assert.Equal(
        [
            "0 B3 79 00",
            "0 FF01 HMI CC105=1",
            "0 FF01 HMI CC103=115",
            "0 FF01 HMI CC104=5",
            "0 FF01 HMI CC106=1",
            "0 FF01 HMI CC107=9",
            "0 FF01 HMI CC108=0",
            "0 FF01 HMI CC119=0",
            "0 B3 66 10",
            "0 B3 6D 01",
            "0 B3 78 00",
            "0 FF01 HMI CC105=1",
            "0 FF01 HMI CC105=1"
        ], At(lines, 0).Skip(7));
        Assert.Equal(["5 B4 79 00", "5 FF01 HMI CC105=1"], At(lines, 5));
        Assert.Equal(2, conversion.ResetAllControllers);
        Assert.Equal(2, lines.Count(static l => l.EndsWith(" 79 00", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, static l => l.Contains(" B9 ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, static l => l.Contains(" B3 69 ", StringComparison.Ordinal));
        Assert.True(HmiMidiConverter.IsConsumedController(103));
        Assert.True(HmiMidiConverter.IsConsumedController(119));
        Assert.False(HmiMidiConverter.IsConsumedController(109));
    }

    [Fact]
    public void ChannelMessages_PlayOnTheHeadersChannel_NotTheStreamsNibble()
    {
        // Every status in the stream says channel 0; the track header says 5, and FALL.EXE ORs that in.
        var lines = Convert(HmiSongFixture.Build([
            Track(5, [
                .. Claim, 0x00, 0xB0, 0x07, 0x64, 0x00, 0x90, 0x3C, 0x64, 0x01, 0x00, 0xC0, 0x05, 0x00, 0xE0, 0x00, 0x40,
                0x00, 0xA0, 0x3C, 0x10, 0x00, 0xD0, 0x20, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack
            ])
        ]));

        Assert.Equal(["0 B5 07 64", "0 95 3C 64", "0 C5 05", "0 E5 00 40", "0 A5 3C 10", "0 D5 20"],
            At(lines, 0).Skip(6));
        Assert.Equal(["2 95 3C 00"], At(lines, 2));
        Assert.DoesNotContain(lines, static l => l.Contains(" B0 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Tracks_AreChosenByDevice_AndTheEndFollowsTheChosenTracks()
    {
        // Track 1 lists A002 alone (an FM track, named as TEST.HMI names them) and ends latest; track 2 lists A000
        // alone. Without the device filter the A000 file would carry track 1's note and end at 50.
        var bytes = HmiSongFixture.Build([
            Track(0, [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            new HmiSongFixture.Track
            {
                Channel = 1, Devices = [0xA002], Name = "[F]FM ONLY",
                Events = [.. Claim, 0x00, 0x91, 0x3C, 0x64, 0x05, 0x32, 0xB0, 0x69, 0x00, .. EndOfTrack]
            },
            new HmiSongFixture.Track { Channel = 2, Devices = [0xA000], Events = [.. Claim, 0x14, 0xB0, 0x69, 0x00, .. EndOfTrack] }
        ]);
        var song = HmiFile.Parse(bytes, "T.HMI");

        var general = HmiMidiConverter.Convert(song, 0xA000);
        Assert.Equal([0, 2], general.Selection.Tracks.Select(static t => t.Index));
        Assert.Equal([1], general.Selection.DroppedTracks.Select(static t => t.Index));
        Assert.Equal(20, general.Selection.EndTick);
        Assert.Equal(20, song.EndTick);
        var lines = StandardMidiTestReader.Describe(general.Bytes);
        Assert.DoesNotContain(lines, static l => l.Contains(" 91 ", StringComparison.Ordinal));
        Assert.Contains("0 FF01 HMI track 2: channel 2, devices A000", lines);
        Assert.Equal("20 FF 2F 00", lines[^1]);

        var fm = HmiMidiConverter.Convert(song, 0xA002);
        Assert.Equal([0, 1], fm.Selection.Tracks.Select(static t => t.Index));
        Assert.Equal(50, fm.Selection.EndTick);
        Assert.Contains("0 FF01 HMI track 1: channel 1, devices A002, name '[F]FM ONLY'",
            StandardMidiTestReader.Describe(fm.Bytes));

        Assert.Equal([0], HmiMidiConverter.Convert(song, 0xA00A).Selection.Tracks.Select(static t => t.Index));
        Assert.Throws<InvalidOperationException>(() => HmiMidiConverter.Convert(song, 0xA001));
    }

    [Fact]
    public void LoopMarkers_SitWhereTheEngineJumps()
    {
        // Every track has branch point 0x180 at tick 20; track 1 holds the global loop end at tick 100. At 20 a
        // release falls due, and the engine's releases come first, so loopStart follows it and precedes every
        // track event. At 100, track 0 plays before the jump, track 1's program change and track 2's controller
        // after it: loopEnd sits at the FE 15 itself, not at the start or the end of its tick.
        var data = HmiSongFixture.DataOffset(7, 1, null);
        var counter = (byte)(data + 5 + 2);
        var song = HmiFile.Parse(HmiSongFixture.Build([
            new HmiSongFixture.Track
            {
                Channel = 0, Branches = [(0x0180, 10)],
                Events =
                [
                    .. Claim, 0x0A, 0x90, 0x3C, 0x64, 0x09, 0x0A, 0xFE, 0x10, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00,
                    0x50, 0xB0, 0x0A, 0x40, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack
                ]
            },
            new HmiSongFixture.Track
            {
                Channel = 1, Branches = [(0x0180, 10)],
                Events =
                [
                    .. Claim, 0x14, 0xFE, 0x14, 0xFF, 0xFF, 0x00, 0xFE, 0x10, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00,
                    0x50, 0xFE, 0x15, 0x80, 0x01, counter, 0x00, 0x00, 0x00, 0x00, 0xC1, 0x07, 0x0A, 0xB0, 0x69, 0x00,
                    .. EndOfTrack
                ]
            },
            new HmiSongFixture.Track
            {
                Channel = 2, Branches = [(0x0180, 5)],
                Events =
                [
                    .. Claim, 0x14, 0xFE, 0x10, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x50, 0xB0, 0x0A, 0x30, 0x0A,
                    0xB0, 0x69, 0x00, .. EndOfTrack
                ]
            }
        ]), "T.HMI");

        Assert.Equal(0xBE, counter);
        Assert.Equal((20L, 100L), (song.LoopStartTick, song.LoopEndTick));
        var loop = song.Select(HmiFile.DefaultDevice).Loop;
        Assert.NotNull(loop);
        Assert.Equal((0x0180, 1, 3), (loop.BranchId, loop.TrackIndex, loop.EventIndex));

        var lines = StandardMidiTestReader.Describe(song.ToStandardMidi());
        Assert.Equal(
        [
            "20 90 3C 00",
            "20 FF06 loopStart",
            "20 FF01 HMI branch point 0x0180, restore [], beat position 0",
            "20 FF01 HMI global loop start, counter 255, reset value 255 (forever)",
            "20 FF01 HMI branch point 0x0180, restore [], beat position 0",
            "20 FF01 HMI branch point 0x0180, restore [], beat position 0"
        ], At(lines, 20));
        Assert.Equal(
        [
            "100 B0 0A 40",
            "100 FF06 loopEnd",
            "100 FF01 HMI global loop end to branch 0x0180, counter at 0xBE",
            "100 C1 07",
            "100 B2 0A 30"
        ], At(lines, 100));
    }

    [Fact]
    public void ASongWithoutAGlobalLoopEnd_HasNoMarkers()
    {
        var song = HmiFile.Parse(HmiFileTests.Song(HmiSongFixture.Tag, 2, 1), "FOLK3.HMI");

        Assert.Null(song.LoopStartTick);
        Assert.Null(song.LoopEndTick);
        Assert.DoesNotContain(StandardMidiTestReader.Describe(song.ToStandardMidi()),
            static l => l.Contains(" FF06 ", StringComparison.Ordinal));
    }

    [Fact]
    public void SysEx_IsWrittenAsAnF7EscapeOfItsPayload()
    {
        // FALL.EXE hands the driver the payload without the F0; F7 writes exactly those bytes.
        var lines = Convert(HmiSongFixture.Build([
            Track(0, [.. Claim, 0x00, 0xF0, 0x03, 0x00, 0x00, 0x00, 0x7E, 0x7F, 0x09, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]));

        Assert.Contains("0 F7 03 7E 7F 09", lines);
        Assert.DoesNotContain(lines, static l => l.Contains(" F0 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Releases_PastTheEndAreClamped_AndThoseAfterAMuteAreKept_BothCounted()
    {
        // Track 0's note (T 15, held 50) is due at 66, past the song's end (40): written at 40 and counted. Both
        // notes fall due after their track's CC 105 = 0, which FALL.EXE would not send: written and counted.
        var song = HmiFile.Parse(HmiSongFixture.Build([
            Track(0, [.. Claim, 0x0F, 0x90, 0x3C, 0x64, 0x32, 0x05, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(1, [.. Claim, 0x00, 0x91, 0x40, 0x64, 0x1E, 0x0A, 0xB0, 0x69, 0x00, 0x1E, 0xFF, 0x2F, 0x00])
        ]), "T.HMI");

        var conversion = HmiMidiConverter.Convert(song);
        var lines = StandardMidiTestReader.Describe(conversion.Bytes);

        Assert.Equal((1, 2), (conversion.ClampedReleases, conversion.ReleasesAfterMute));
        Assert.Equal(["31 91 40 00"], At(lines, 31));
        Assert.Equal(["40 90 3C 00", "40 FF 2F 00"], At(lines, 40));
    }

    [Fact]
    public void Convert_RefusesATimerRateItCannotMapOneToOne()
    {
        var bytes = HmiFileTests.Song(HmiSongFixture.Tag, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0xD4), 60);
        var song = HmiFile.Parse(bytes, "T.HMI");

        Assert.Equal(60, song.TimerRateHz);
        Assert.Throws<NotSupportedException>(() => HmiMidiConverter.Convert(song));
    }
}
