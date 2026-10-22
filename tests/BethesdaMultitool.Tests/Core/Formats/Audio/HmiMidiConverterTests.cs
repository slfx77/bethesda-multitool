using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     HMI to standard MIDI: one format 0 track holding what FALL.EXE's player sends the driver, in its order
///     (<see cref="HmiPlayer" />, engine-faithful). Each expected event list was produced by the engine-faithful
///     Python oracle on the same bytes (TestOutput/daggerfall-hmi-engine-faithful-20261013, scripts/
///     synthetic_expectations.py, out/synthetic_expectations.txt), whose rules reproduce the emulated FALL.EXE player
///     message for message on all 131 MIDI.BSA songs; each test states the near miss its assertion rules out.
///     Events read back through <see cref="StandardMidiTestReader" />, one line each. The two songs with a global loop
///     are converted as a stream (<see cref="HmiLoopExport.Stream" />), the emulated straight play these lists pin; the
///     default (once through) and passes are pinned by <see cref="HmiLoopPlaybackTests" />.
/// </summary>
public sealed class HmiMidiConverterTests
{
    /// <summary>The song text every fixture song carries (tag, trailer name, timer, declared PPQN, tempo, meter, master volume).</summary>
    private const string SongText =
        "0 FF01 HMI-MIDISONG061595; source test.mid; timer 120 Hz; declared PPQN 480, tempo 120 BPM, meter 4 beats per bar; master volume 127";

    private static readonly byte[] Claim = [0x00, 0xB0, 0x69, 0x01];
    private static readonly byte[] EndOfTrack = [0x00, 0xFF, 0x2F, 0x00];

    /// <summary>Tracked controllers with the poly aftertouch (0x6A) and channel pressure (0x6B) slots, in ascending order.</summary>
    private static readonly int[] AllSlots = [0, 7, 10, 91, 93, 0x68, 0x69, 0x6A, 0x6B];

    /// <summary>Tracked controllers adding CC 102, 109 and 120, which pass through, in ascending order.</summary>
    private static readonly int[] WideSlots = [0, 7, 10, 91, 93, 102, 0x68, 0x69, 0x6A, 0x6B, 109, 120];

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

    /// <summary>VECTOR.HMI track 1, channel 9: zero-length drum notes and the tail note, and no CC 7.</summary>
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

    /// <summary>
    ///     The investigator's two-track vector (TestOutput/daggerfall-hmi-re-20261013/out/vector/VECTOR.HMI). Its state
    ///     arrays are zeros, not the 0xFF every shipped track has, so the engine replays them at the channel claim.
    /// </summary>
    internal static byte[] Vector()
    {
        return HmiSongFixture.Build(
        [
            new HmiSongFixture.Track
            {
                Channel = 2, Events = VectorTrack0, Branches = [(0x0180, 10)], Programs = [5], State = new byte[7]
            },
            new HmiSongFixture.Track
            {
                Channel = 9, Events = VectorTrack1, Branches = [(0x0180, 5)], DrumNotes = [0x24, 0x26, 0x45],
                State = new byte[7]
            }
        ]);
    }

    private static List<string> Convert(byte[] song, ushort device = HmiFile.DefaultDevice)
    {
        return StandardMidiTestReader.Describe(HmiFile.Parse(song, "T.HMI").ToStandardMidi(device));
    }

    private static HmiMidiConversion Conversion(byte[] song, ushort device = HmiFile.DefaultDevice,
        int masterVolume = HmiPlayer.DefaultMasterVolume)
    {
        return HmiMidiConverter.Convert(HmiFile.Parse(song, "T.HMI"), device, masterVolume);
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

    /// <summary>Every line after the header items (the song name, its text, the tempo and one text per track).</summary>
    private static List<string> Body(List<string> lines, int tracks)
    {
        return [.. lines.Skip(3 + tracks)];
    }

    private static (int NoteOns, int NotesSent, int Claims, int Replayed, int DrumNotes, int DrumChanged, int AtStop,
        int NotSent, int Muted) Counts(HmiPlayback playback)
    {
        return (playback.NoteOns, playback.NotesSent, playback.Claims, playback.ReplayedMessages, playback.DrumNotes,
            playback.DrumVelocitiesChanged, playback.ReleasesAtStop, playback.ReleasesNotSent, playback.MutedEvents);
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

        // The stream writes CC 105 with nibble 0; the header's channel is 2; the state arrays are zeros.
        Assert.Equal((0, 2), (song.Tracks[0].Events[0].StreamChannel, song.Tracks[0].Channel));
        Assert.All(song.Tracks, static t => Assert.Equal(new byte[7], t.InitialState));

        Assert.Equal(0, song.LoopStartTick);
        Assert.Equal(720, song.LoopEndTick);
        Assert.Equal(726, song.EndTick);
        Assert.Equal("test.mid", song.SourceName);
    }

    [Fact]
    public void TwoTrackVector_ConvertsToWhatTheEngineSends()
    {
        var song = HmiFile.Parse(Vector(), "VECTOR.HMI");

        // The stored stream, as the engine plays it with every loop counter at 0 (the default stops at the loop end).
        var conversion = HmiMidiConverter.Convert(song, loop: HmiLoopExport.Stream);

        // Channel 2 is the first group to claim, so it plays on channel 0 (the header's B2/92 would be the near miss);
        // the claim sends CC 121 and replays the zero state array in controller order (CC 0, 7, 10, 91, 93, then the
        // program and pitch-bend slots); the drum track has no CC 7, so a fresh driver's drum volume (0) scales every
        // drum velocity to 0 (the file's 7F, 60 and 01 would be the near miss). Releases land at T + D + 1.
        Assert.Equal(
        [
            "0 FF03 VECTOR.HMI",
            SongText,
            "0 FF 51 03 07 A1 20",
            "0 FF01 HMI track 0: channel 2, output channel 0, devices A000 A002 A00A",
            "0 FF01 HMI track 1: channel 9, output channel 9, devices A000 A002 A00A",
            "0 FF06 loopStart",
            "0 B0 79 00",
            "0 B0 00 00",
            "0 B0 07 00",
            "0 B0 0A 00",
            "0 B0 5B 00",
            "0 B0 5D 00",
            "0 C0 00",
            "0 E0 00 00",
            "0 FF01 HMI CC105=1",
            "0 FF01 HMI global loop start, counter 255, reset value 255 (forever)",
            "0 FF01 HMI branch point 0x0180, restore [program 5], beat position 0",
            "0 C0 05",
            "0 90 3C 64",
            "0 FF01 HMI CC105=1",
            "0 FF01 HMI branch point 0x0180, restore [], beat position 0",
            "0 99 24 00",
            "1 99 24 00",
            "129 90 3C 00",
            "480 90 40 50",
            "480 E0 00 40",
            "480 99 26 00",
            "481 99 26 00",
            "491 90 40 00",
            "720 FF06 loopEnd",
            "720 FF01 HMI global loop end to branch 0x0180, counter at 0xBE",
            "720 90 45 01",
            "720 99 45 00",
            "726 90 45 00",
            "726 99 45 00",
            "726 FF01 HMI CC105=0",
            "726 FF01 HMI CC105=0",
            "726 FF 2F 00"
        ], StandardMidiTestReader.Describe(conversion.Bytes));
        Assert.Equal(728, conversion.Bytes.Length);
        Assert.Equal(60, StandardMidiTestReader.Read(conversion.Bytes).Division);
        Assert.Equal((6, 6, 1, 7, 3, 3, 0, 0, 0), Counts(conversion.Playback));
        Assert.Equal((2, 0, 9), (conversion.Playback.OutputChannels.Count, conversion.Playback.OutputChannels[0],
            conversion.Playback.OutputChannels[1]));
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
        // Both tracks are on channel 3, one group, which claims output channel 0. At tick 0 track 0 sets CC 7 to 100
        // (its third event) and track 1 to 50 (its first, sent because track 0's claim unmuted the whole group). The
        // engine runs track 0 entirely before track 1, so 50 wins; ordering by stream position first would leave 100.
        var lines = Convert(HmiSongFixture.Build([
            Track(3, [.. Claim, 0x00, 0xB0, 0x0A, 0x40, 0x00, 0xB0, 0x07, 0x64, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(3, [0x00, 0xB0, 0x07, 0x32, .. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]));

        Assert.Equal(["0 B0 79 00", "0 FF01 HMI CC105=1", "0 B0 0A 40", "0 B0 07 64", "0 B0 07 32", "0 FF01 HMI CC105=1"],
            Body(At(lines, 0), 2));
    }

    [Fact]
    public void ConsumedControllers_BecomeText_AndEachGroupClaimSendsOneResetAllControllers()
    {
        // Track 0 (channel 3) carries consumed controllers (103, 104, 119) and three neighbours that pass; track 1
        // shares channel 3; track 2 is the drums; track 3 claims channel 4 at tick 5, the second free channel, 1. CC 121
        // goes once to each claim; one per track would write four, and the drums never claim.
        var song = HmiFile.Parse(HmiSongFixture.Build([
            Track(3, [
                .. Claim, 0x00, 0xB0, 0x67, 0x73, 0x00, 0xB0, 0x68, 0x05, 0x00, 0xB0, 0x77, 0x00,
                0x00, 0xB0, 0x66, 0x10, 0x00, 0xB0, 0x6D, 0x01, 0x00, 0xB0, 0x78, 0x00, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack
            ]),
            Track(3, [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(9, [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(4, [0x05, 0xB0, 0x69, 0x01, 0x05, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ], controllers: WideSlots), "T.HMI");

        var conversion = HmiMidiConverter.Convert(song);
        var lines = StandardMidiTestReader.Describe(conversion.Bytes);

        Assert.Equal(
        [
            "0 B0 79 00",
            "0 FF01 HMI CC105=1",
            "0 FF01 HMI CC103=115",
            "0 FF01 HMI CC104=5",
            "0 FF01 HMI CC119=0",
            "0 B0 66 10",
            "0 B0 6D 01",
            "0 B0 78 00",
            "0 FF01 HMI CC105=1",
            "0 FF01 HMI CC105=1"
        ], Body(At(lines, 0), 4));
        Assert.Equal(["5 B1 79 00", "5 FF01 HMI CC105=1"], At(lines, 5));
        Assert.Equal(2, conversion.Playback.Claims);
        Assert.Equal(2, lines.Count(static l => l.EndsWith(" 79 00", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, static l => l.Contains(" B9 ", StringComparison.Ordinal));
        Assert.True(HmiMidiConverter.IsConsumedController(103));
        Assert.True(HmiMidiConverter.IsConsumedController(119));
        Assert.False(HmiMidiConverter.IsConsumedController(109));
    }

    [Fact]
    public void WhatThePlayerDoesNotModel_IsRefused()
    {
        // CC 106 (channel lock) and CC 107 (priority) take part in the engine's channel stealing; a controller without
        // a state slot makes the engine write past the state array; MT-32 (A004) has a 7-channel table. No shipped
        // song has any of them.
        Assert.Throws<NotSupportedException>(() => Conversion(HmiSongFixture.Build(
            [Track(0, [.. Claim, 0x00, 0xB0, 0x6A, 0x01, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])], controllers: WideSlots)));
        Assert.Throws<NotSupportedException>(() => Conversion(HmiSongFixture.Build(
            [Track(0, [.. Claim, 0x00, 0xB0, 0x6B, 0x05, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])], controllers: WideSlots)));
        Assert.Throws<NotSupportedException>(() => Conversion(HmiSongFixture.Build(
            [Track(0, [.. Claim, 0x00, 0xB0, 0x14, 0x01, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])])));
        Assert.Throws<NotSupportedException>(() => Conversion(HmiSongFixture.Build(
        [
            new HmiSongFixture.Track { Channel = 0, Devices = [0xA004], Events = [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack] }
        ]), 0xA004));
        Assert.Throws<ArgumentOutOfRangeException>(() => Conversion(HmiFileTests.Song(HmiSongFixture.Tag, 1),
            masterVolume: 128));
    }

    [Fact]
    public void ChannelMessages_PlayOnTheClaimedOutputChannel_NotTheHeadersOrTheNibbles()
    {
        // Track 0 (channel 7) claims output channel 0 first; track 1's header says 5 and every status in its stream
        // says 0, and it plays on 1, the next free channel.
        var lines = Convert(HmiSongFixture.Build([
            Track(7, [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(5, [
                .. Claim, 0x00, 0xB0, 0x07, 0x64, 0x00, 0x90, 0x3C, 0x64, 0x01, 0x00, 0xC0, 0x05, 0x00, 0xE0, 0x00, 0x40,
                0x00, 0xA0, 0x3C, 0x10, 0x00, 0xD0, 0x20, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack
            ])
        ], controllers: AllSlots));

        Assert.Equal(["0 B1 79 00", "0 FF01 HMI CC105=1", "0 B1 07 64", "0 91 3C 64", "0 C1 05", "0 E1 00 40",
            "0 A1 3C 10", "0 D1 20"], At(lines, 0).TakeLast(8));
        Assert.Equal(["2 91 3C 00"], At(lines, 2));
        Assert.DoesNotContain(lines, static l => l.Contains(" B5 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Channels_AreClaimedInPlayOrder_PassingOverTheDrumEntry()
    {
        // Eleven groups on channels 15 down to 4 (no 9) claim at tick 0 in track order: outputs 0 to 8, then 10 and
        // 11, because driver entry 9 is the drums' (channel -1, taken from the start). The drum track plays on 9. A
        // reading that kept the headers' channels, or that handed out entry 9, would put track 9's note elsewhere.
        int[] logical = [15, 14, 13, 12, 11, 10, 8, 7, 6, 5, 4];
        var tracks = logical.Select((channel, i) => Track(channel,
            [.. Claim, 0x00, 0x90, (byte)(0x30 + i), 0x64, 0x00, 0x05, 0xB0, 0x69, 0x00, .. EndOfTrack])).ToList();
        tracks.Add(Track(9, [.. Claim, 0x00, 0x90, 0x24, 0x64, 0x00, 0x05, 0xB0, 0x69, 0x00, .. EndOfTrack]));

        var conversion = Conversion(HmiSongFixture.Build(tracks));
        var lines = StandardMidiTestReader.Describe(conversion.Bytes);

        Assert.Equal(
        [
            "0 90 30 64", "0 91 31 64", "0 92 32 64", "0 93 33 64", "0 94 34 64", "0 95 35 64", "0 96 36 64",
            "0 97 37 64", "0 98 38 64", "0 9A 39 64", "0 9B 3A 64", "0 99 24 00"
        ], At(lines, 0).Where(static l => l[2] == '9'));
        Assert.Contains("0 FF01 HMI track 9: channel 5, output channel 10, devices A000 A002 A00A", lines);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 9],
            Enumerable.Range(0, 12).Select(i => conversion.Playback.OutputChannels[i]));
        Assert.Equal(11, conversion.Playback.Claims);
    }

    [Fact]
    public void Drums_PlayAtTheVelocityTheirVolumeScales_Truncated()
    {
        // Track 0, channel 9: a kick before any CC 7 (a fresh driver's drum volume is 0, so velocity 0), CC 7 = 90
        // (sent: the engine's test is on the entry's channel field, -1 for the drums), a snare at 100 (100 x 90 / 127 =
        // 70.9: 70, where rounding gives 71) and a hit at 127 (90). Track 1, channel 0: a note at 100 under CC 7 = 90
        // stays 100: only channel 9 scales.
        var conversion = Conversion(HmiSongFixture.Build([
            Track(9, [
                .. Claim, 0x00, 0x99, 0x24, 0x64, 0x00, 0x0A, 0xB9, 0x07, 0x5A, 0x0A, 0x99, 0x26, 0x64, 0x00,
                0x0A, 0x99, 0x28, 0x7F, 0x00, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack
            ]),
            Track(0, [.. Claim, 0x00, 0xB0, 0x07, 0x5A, 0x14, 0x90, 0x3C, 0x64, 0x00, 0x14, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]));

        Assert.Equal(
        [
            "0 FF01 HMI CC105=1",
            "0 99 24 00",
            "0 B0 79 00",
            "0 FF01 HMI CC105=1",
            "0 B0 07 5A",
            "1 99 24 00",
            "10 B9 07 5A",
            "20 99 26 46",
            "20 90 3C 64",
            "21 99 26 00",
            "21 90 3C 00",
            "30 99 28 5A",
            "31 99 28 00",
            "40 FF01 HMI CC105=0",
            "40 FF01 HMI CC105=0",
            "40 FF 2F 00"
        ], Body(StandardMidiTestReader.Describe(conversion.Bytes), 2));
        Assert.Equal((4, 4, 1, 0, 3, 3, 0, 0, 0), Counts(conversion.Playback));
    }

    [Fact]
    public void Drums_ChannelNineTracksShareOneVolume_AndNeverMute()
    {
        // Track 0 sets the drum volume to 50; track 1 has no CC 7 of its own and its notes at 127 play at 50: one
        // driver entry serves every channel-9 track (a volume per track would give 0). Track 1's CC 105 = 0 at tick
        // 10 does nothing on the drum entry, so its note at 12 is still sent.
        var conversion = Conversion(HmiSongFixture.Build([
            Track(9, [.. Claim, 0x00, 0xB0, 0x07, 0x32, 0x14, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(9, [.. Claim, 0x05, 0x99, 0x24, 0x7F, 0x00, 0x05, 0xB0, 0x69, 0x00, 0x02, 0x99, 0x26, 0x7F, 0x00, 0x08, 0xFF, 0x2F, 0x00])
        ]));

        Assert.Equal(
        [
            "0 FF01 HMI CC105=1",
            "0 B9 07 32",
            "0 FF01 HMI CC105=1",
            "5 99 24 32",
            "6 99 24 00",
            "10 FF01 HMI CC105=0",
            "12 99 26 32",
            "13 99 26 00",
            "20 FF01 HMI CC105=0",
            "20 FF 2F 00"
        ], Body(StandardMidiTestReader.Describe(conversion.Bytes), 2));
        Assert.Equal(0, conversion.Playback.Claims);
    }

    [Fact]
    public void MasterVolume_ScalesEveryVolume_InTheEnginesOrder()
    {
        // At master 100: CC 7 = 100 on channel 0 goes out as 127 x 100 / 127 = 100, x 100 / 127 = 78.7: 78 (79 if it
        // rounded); the drums' CC 7 = 127 as 100, and a drum hit at 127 as 127 x 100 / 127 = 100.
        var conversion = Conversion(HmiSongFixture.Build([
            Track(0, [.. Claim, 0x00, 0xB0, 0x07, 0x64, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            Track(9, [.. Claim, 0x00, 0xB0, 0x07, 0x7F, 0x00, 0x99, 0x24, 0x7F, 0x00, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]), masterVolume: 100);
        var lines = StandardMidiTestReader.Describe(conversion.Bytes);

        Assert.Contains(
            "0 FF01 HMI-MIDISONG061595; source test.mid; timer 120 Hz; declared PPQN 480, tempo 120 BPM, meter 4 beats per bar; master volume 100",
            lines);
        Assert.Equal(
        [
            "0 B0 79 00",
            "0 FF01 HMI CC105=1",
            "0 B0 07 4E",
            "0 FF01 HMI CC105=1",
            "0 B9 07 64",
            "0 99 24 64",
            "1 99 24 00",
            "10 FF01 HMI CC105=0",
            "10 FF01 HMI CC105=0",
            "10 FF 2F 00"
        ], Body(lines, 2));
    }

    [Fact]
    public void Claims_ReplayTheGroupsState_IncludingWhatAMutedTrackStored()
    {
        // Track 0 (channel 3) ships a state array holding CC 7 = 100, program 5 and pitch-bend MSB 0x40: its claim
        // sends CC 121, then those in controller order (7, then the 0x68 and 0x69 slots). Track 1 (channel 2) sets
        // CC 10 = 33 while still muted (stored, not sent) and claims at tick 5: the replay sends it then. A reader
        // that ignored the state would send neither; one that sent muted events would put CC 10 at tick 0.
        var conversion = Conversion(HmiSongFixture.Build([
            new HmiSongFixture.Track
            {
                Channel = 3, Events = [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack],
                State = [0xFF, 0x64, 0xFF, 0xFF, 0xFF, 0x05, 0x40]
            },
            Track(2, [0x00, 0xB0, 0x0A, 0x21, 0x05, 0xB0, 0x69, 0x01, 0x05, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]));

        Assert.Equal(
        [
            "0 B0 79 00",
            "0 B0 07 64",
            "0 C0 05",
            "0 E0 00 40",
            "0 FF01 HMI CC105=1",
            "5 B1 79 00",
            "5 B1 0A 21",
            "5 FF01 HMI CC105=1",
            "10 FF01 HMI CC105=0",
            "10 FF01 HMI CC105=0",
            "10 FF 2F 00"
        ], Body(StandardMidiTestReader.Describe(conversion.Bytes), 2));
        Assert.Equal((2, 4, 1), (conversion.Playback.Claims, conversion.Playback.ReplayedMessages,
            conversion.Playback.MutedEvents));
    }

    [Fact]
    public void MutedTracks_SendNothing_AndTheirChannelGoesToTheNextClaim()
    {
        // Track 0 (channel 0) plays note 60 held 20 at tick 0, lets its channel go at 10 (CC 105 = 0) and plays note 62
        // at 15: muted, the note is not sent and note 60's release at 21 is dropped. Track 1 (channel 1) claims at 12
        // and gets the freed channel 0. Writing what the file holds would add "15 90 3E 64" and "21 90 3C 00"; handing
        // out channels by header would put track 1 on 1.
        var conversion = Conversion(HmiSongFixture.Build([
            Track(0, [.. Claim, 0x00, 0x90, 0x3C, 0x64, 0x14, 0x0A, 0xB0, 0x69, 0x00, 0x05, 0x90, 0x3E, 0x64, 0x01, 0x0F, 0xFF, 0x2F, 0x00]),
            Track(1, [0x0C, 0xB0, 0x69, 0x01, 0x00, 0x91, 0x40, 0x64, 0x01, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack])
        ]));

        Assert.Equal(
        [
            "0 B0 79 00",
            "0 FF01 HMI CC105=1",
            "0 90 3C 64",
            "10 FF01 HMI CC105=0",
            "12 B0 79 00",
            "12 FF01 HMI CC105=1",
            "12 90 40 64",
            "14 90 40 00",
            "22 FF01 HMI CC105=0",
            "30 FF 2F 00"
        ], Body(StandardMidiTestReader.Describe(conversion.Bytes), 2));
        Assert.Equal((3, 2, 2, 0, 0, 0, 0, 1, 1), Counts(conversion.Playback));
        Assert.Equal((2, 0, 0), (conversion.Playback.OutputChannels.Count, conversion.Playback.OutputChannels[0],
            conversion.Playback.OutputChannels[1]));
    }

    [Fact]
    public void Releases_PendingAtTheEnd_GoOutAtTheStop_OnlyForUnmutedTracks()
    {
        // Every track holds a note past the end (20). When the last track ends, the engine walks the groups: the drums
        // (never muted) and track 1 (which never lets its channel go) release theirs at 20, after the tick's events;
        // track 2 let its channel go at 10, so its note is never released. Clamping every release to the end would
        // add "20 91 3E 00".
        var conversion = Conversion(HmiSongFixture.Build([
            Track(9, [.. Claim, 0x00, 0xB0, 0x07, 0x7F, 0x00, 0x99, 0x24, 0x64, 0x32, 0x14, 0xFF, 0x2F, 0x00]),
            Track(0, [.. Claim, 0x00, 0x90, 0x3C, 0x64, 0x32, 0x14, 0xFF, 0x2F, 0x00]),
            Track(1, [.. Claim, 0x00, 0x91, 0x3E, 0x64, 0x32, 0x0A, 0xB0, 0x69, 0x00, 0x0A, 0xFF, 0x2F, 0x00])
        ]));
        var lines = StandardMidiTestReader.Describe(conversion.Bytes);

        Assert.Equal(["20 99 24 00", "20 90 3C 00", "20 FF 2F 00"], At(lines, 20));
        Assert.Equal((3, 3, 2, 0, 1, 0, 2, 1, 0), Counts(conversion.Playback));
    }

    [Fact]
    public void ReleaseNotesInTheStream_IsRefused_BecauseTheEngineLosesSyncOnIt()
    {
        // CC 108 at tick 5 would release the two held notes there and then, but FALL.EXE's handler returns without
        // advancing past the event (0xA7B6A): the next delta is read from B0 6C (6,252 ticks) and the track loses
        // sync. The emulated player does exactly that (out/emu_synthetic.txt); writing the releases and carrying on
        // would be a song the engine never plays.
        var song = HmiFile.Parse(HmiSongFixture.Build([
            Track(0, [
                .. Claim, 0x00, 0x90, 0x3C, 0x64, 0x64, 0x02, 0x90, 0x40, 0x64, 0x64, 0x03, 0xB0, 0x6C, 0x00, 0x69, 0xB0,
                0x69, 0x00, 0x0A, 0xFF, 0x2F, 0x00
            ])
        ], controllers: WideSlots), "T.HMI");

        Assert.Equal(120, song.EndTick);
        var refusal = Assert.Throws<NotSupportedException>(() => HmiMidiConverter.Convert(song));
        Assert.Contains("CC 108", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Tracks_AreChosenByTheEnginesDeviceRule()
    {
        // Track 0 lists every class; track 1 only A002 (an FM track, named as TEST.HMI names them); track 2 only
        // A000; track 3 only A001; track 4 only A004. A listed A000 plays on A000, A001 and A008, a listed A002 on
        // A002 and A009, anything else on itself alone: matching ids exactly would leave A001 with track 3 alone and
        // refuse A008 and A009 outright.
        var bytes = HmiSongFixture.Build([
            Track(0, [.. Claim, 0x0A, 0xB0, 0x69, 0x00, .. EndOfTrack]),
            new HmiSongFixture.Track
            {
                Channel = 1, Devices = [0xA002], Name = "[F]FM ONLY",
                Events = [.. Claim, 0x00, 0x91, 0x3C, 0x64, 0x05, 0x32, 0xB0, 0x69, 0x00, .. EndOfTrack]
            },
            new HmiSongFixture.Track { Channel = 2, Devices = [0xA000], Events = [.. Claim, 0x14, 0xB0, 0x69, 0x00, .. EndOfTrack] },
            new HmiSongFixture.Track { Channel = 3, Devices = [0xA001], Events = [.. Claim, 0x1E, 0xB0, 0x69, 0x00, .. EndOfTrack] },
            new HmiSongFixture.Track { Channel = 4, Devices = [0xA004], Events = [.. Claim, 0x28, 0xB0, 0x69, 0x00, .. EndOfTrack] }
        ]);
        var song = HmiFile.Parse(bytes, "T.HMI");

        int[] Kept(ushort device)
        {
            return [.. song.Select(device).Tracks.Select(static t => t.Index)];
        }

        Assert.Equal([0, 2], Kept(0xA000));
        Assert.Equal([0, 2, 3], Kept(0xA001));
        Assert.Equal([0, 2], Kept(0xA008));
        Assert.Equal([0, 1], Kept(0xA002));
        Assert.Equal([0, 1], Kept(0xA009));
        Assert.Equal([0], Kept(0xA00A));
        Assert.Equal([4], Kept(0xA004));
        Assert.Equal(20, song.EndTick);

        var general = HmiMidiConverter.Convert(song, 0xA001);
        Assert.Equal(30, general.Selection.EndTick);
        Assert.Equal([1, 4], general.Selection.DroppedTracks.Select(static t => t.Index));
        var lines = StandardMidiTestReader.Describe(general.Bytes);
        Assert.DoesNotContain(lines, static l => l.Contains(" 91 3C", StringComparison.Ordinal));
        Assert.Contains("0 FF01 HMI track 3: channel 3, output channel 2, devices A001", lines);
        Assert.Equal("30 FF 2F 00", lines[^1]);

        var fm = HmiMidiConverter.Convert(song, 0xA009);
        Assert.Equal(50, fm.Selection.EndTick);
        Assert.Contains("0 FF01 HMI track 1: channel 1, output channel 1, devices A002, name '[F]FM ONLY'",
            StandardMidiTestReader.Describe(fm.Bytes));

        Assert.Throws<InvalidOperationException>(() => HmiMidiConverter.Convert(song, 0xA005));
        Assert.Throws<NotSupportedException>(() => HmiMidiConverter.Convert(song, 0xA004));
    }

    /// <summary>
    ///     Three tracks with branch point 0x180 at tick 20 and the global loop end in track 1 at tick 100: track 0
    ///     strikes a note at 10 (released at 20) and sets CC 10 = 64 at 100; track 1 changes its program at 100, after
    ///     the FE 15; track 2 sets CC 10 = 48 at 100. Every track releases its claim at 110.
    /// </summary>
    internal static byte[] LoopMarkersSong()
    {
        var data = HmiSongFixture.DataOffset(7, 1, null);
        var counter = (byte)(data + 5 + 2);
        return HmiSongFixture.Build([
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
        ]);
    }

    [Fact]
    public void LoopMarkers_SitWhereTheEngineJumps()
    {
        // Every track has branch point 0x180 at tick 20; track 1 holds the global loop end at tick 100. At 20 a
        // release falls due, and the engine's releases come first, so loopStart follows it and precedes every
        // track event. At 100, track 0 plays before the jump, track 1's program change and track 2's controller
        // after it: loopEnd sits at the FE 15 itself, not at the start or the end of its tick. The markers are a
        // stream's (the default stops at the FE 15 and writes none).
        var song = HmiFile.Parse(LoopMarkersSong(), "T.HMI");

        Assert.Equal(0xBE, HmiSongFixture.DataOffset(7, 1, null) + 5 + 2);
        Assert.Equal((20L, 100L), (song.LoopStartTick, song.LoopEndTick));
        var loop = song.Select(HmiFile.DefaultDevice).Loop;
        Assert.NotNull(loop);
        Assert.Equal((0x0180, 1, 3), (loop.BranchId, loop.TrackIndex, loop.EventIndex));

        var lines = StandardMidiTestReader.Describe(song.ToStandardMidi(loop: HmiLoopExport.Stream));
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
    public void Convert_RefusesATimerRateItCannotMapOneToOne()
    {
        var bytes = HmiFileTests.Song(HmiSongFixture.Tag, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0xD4), 60);
        var song = HmiFile.Parse(bytes, "T.HMI");

        Assert.Equal(60, song.TimerRateHz);
        Assert.Throws<NotSupportedException>(() => HmiMidiConverter.Convert(song));
    }
}
