using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     <see cref="HmiPlayer" />'s loop choices and its music-start state, slice S1 of
///     TestOutput/quiet-music-investigation-20261020/DESIGN.md (package TestOutput/music-s1-hmi-loop-20261021). Once is
///     the straight play up to the global loop end, then the stop; passes plays the engine's jumps as RE13 reads them
///     (TestOutput/daggerfall-hmi-re-20261013/REPORT.md:57-63, :132: the note cut, the restore pairs, the one-tick seam
///     of the tracks below the FE 15's). Every expected line was written by hand from those rules (the package's
///     NOTES.md shows the derivation) and matched by the package's Python mirror of the staged C#
///     (receipts/scripts/synthetic_expectations.py and refusal_expectations.py); each test names the near miss its
///     assertion rules out. V-JUMP then emulated FALL.EXE 1.07's player on VECTOR, LOOP_MARKERS, LOOPVEC (at master 127
///     and 100) and LOOPCLAIM, two or three jumps each and 100 on LOOPVEC and LOOPCLAIM, and its messages equal the
///     mirror's, so the once and passes:K channel messages these tests pin for those songs are what the engine sends
///     (TestOutput/re-batch-20261022/loop-jump, REPORT-from-journal.md and VERDICT-from-journal.json; what the engine
///     does with each refusal fixture is in its out/synthetic.txt, section 4). Events read back through
///     <see cref="StandardMidiTestReader" />.
/// </summary>
public sealed class HmiLoopPlaybackTests
{
    private const string SongText =
        "0 FF01 HMI-MIDISONG061595; source test.mid; timer 120 Hz; declared PPQN 480, tempo 120 BPM, meter 4 beats per bar; master volume 127";

    private static readonly byte[] Claim = [0x00, 0xB0, 0x69, 0x01];
    private static readonly byte[] Release = [0x0A, 0xB0, 0x69, 0x00];
    private static readonly byte[] EndOfTrack = [0x00, 0xFF, 0x2F, 0x00];

    /// <summary>
    ///     The driver reset's controllers in the order it sends them on each channel: CC 123, CC 7, CC 121.
    /// </summary>
    private static readonly byte[] ResetControllers = [0x7B, 0x07, 0x79];

    /// <summary>
    ///     VECTOR.HMI's lines from its first claim through its last release before the loop end (every mode plays
    ///     them).
    /// </summary>
    private static readonly string[] VectorFirstPass =
    [
        "0 B0 79 00", "0 B0 00 00", "0 B0 07 00", "0 B0 0A 00", "0 B0 5B 00", "0 B0 5D 00", "0 C0 00", "0 E0 00 00",
        "0 FF01 HMI CC105=1", "0 FF01 HMI global loop start, counter 255, reset value 255 (forever)",
        "0 FF01 HMI branch point 0x0180, restore [program 5], beat position 0", "0 C0 05", "0 90 3C 64",
        "0 FF01 HMI CC105=1", "0 FF01 HMI branch point 0x0180, restore [], beat position 0", "0 99 24 00",
        "1 99 24 00", "129 90 3C 00", "480 90 40 50", "480 E0 00 40", "480 99 26 00", "481 99 26 00", "491 90 40 00"
    ];

    /// <summary>
    ///     LOOPVEC's lines from its first claim through note 67's strike at tick 90 (every mode plays them).
    /// </summary>
    private static readonly string[] LoopVectorFirstPass =
    [
        "0 B0 79 00", "0 FF01 HMI CC105=1", "0 C0 05", "0 B1 79 00", "0 FF01 HMI CC105=1", "0 B2 79 00",
        "0 FF01 HMI CC105=1", "0 B2 07 7F", "10 FF01 HMI branch point 0x0180, restore [program 5], beat position 0",
        "10 90 3C 64", "10 FF01 HMI global loop start, counter 255, reset value 255 (forever)",
        "10 FF01 HMI branch point 0x0180, restore [], beat position 0", "10 91 40 64",
        "10 FF01 HMI branch point 0x0180, restore [CC7=100, bend MSB 64], beat position 0", "16 91 40 00",
        "21 90 3C 00", "40 C0 07", "90 92 43 64"
    ];

    /// <summary>
    ///     LOOPVEC: VECTOR.HMI's loop (FE 14, FE 10 with a restore pair, FE 15) carried over three tracks so one jump
    ///     shows every rule. Branch point 0x180 is at tick 10 in every track and the global loop end in track 1 at tick
    ///     100.
    ///     <list type="bullet">
    ///         <item>
    ///             Track 0 (channel 2, claims output 0): program 5 at 0; branch point [program 5] at 10; note 60 at 10
    ///             held 10; program 7 at 40, so the restore CHANGES the state; CC 10 = 64 at 100, the loop end's tick,
    ///             in a track below the FE 15's (the seam case).
    ///         </item>
    ///         <item>
    ///             Track 1 (channel 3, output 1): the FE 14 (forever) and branch point [] at 10; note 64 at 10 held 5;
    ///             the FE 15 at 100; the tail note at 100.
    ///         </item>
    ///         <item>
    ///             Track 2 (channel 4, output 2): CC 7 = 127 at 0; branch point [CC 7 = 100, bend MSB 64] at 10; note
    ///             67 at 90 held 15, due at 106, so it is PENDING ACROSS the jump.
    ///         </item>
    ///     </list>
    ///     Every track releases its claim at 110 and ends there. <paramref name="reset" /> is the FE 14's reset value
    ///     (and its stored counter); <paramref name="counterShift" /> moves the FE 15's counter offset off the FE 14's
    ///     count byte (1 names its reset byte, which no FE 14 or FE 12 sets).
    /// </summary>
    internal static byte[] LoopVector(byte reset = 0xFF, int counterShift = 0)
    {
        return HmiSongFixture.Build(LoopVectorTracks(reset, counterShift));
    }

    /// <summary>LOOPVEC's three tracks (<see cref="LoopVector" />), for a song that reorders them.</summary>
    internal static HmiSongFixture.Track[] LoopVectorTracks(byte reset = 0xFF, int counterShift = 0)
    {
        var counter = (byte)(HmiSongFixture.DataOffset(7, 1, null) + 7 + counterShift);
        return
        [
            new HmiSongFixture.Track
            {
                Channel = 2, Branches = [(0x0180, 8)],
                Events =
                [
                    .. Claim, 0x00, 0xC2, 0x05,
                    0x0A, 0xFE, 0x10, 0x80, 0x01, 0x02, 0x68, 0x05, 0x00, 0x00, 0x00, 0x00,
                    0x00, 0x92, 0x3C, 0x64, 0x0A,
                    0x1E, 0xC2, 0x07,
                    0x3C, 0xB2, 0x0A, 0x40,
                    0x0A, 0xB2, 0x69, 0x00, .. EndOfTrack
                ]
            },
            new HmiSongFixture.Track
            {
                Channel = 3, Branches = [(0x0180, 10)],
                Events =
                [
                    .. Claim, 0x0A, 0xFE, 0x14, reset, reset,
                    0x00, 0xFE, 0x10, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00,
                    0x00, 0x93, 0x40, 0x64, 0x05,
                    0x5A, 0xFE, 0x15, 0x80, 0x01, counter, 0x00, 0x00, 0x00,
                    0x00, 0x93, 0x45, 0x01, 0x05,
                    0x0A, 0xB3, 0x69, 0x00, .. EndOfTrack
                ]
            },
            new HmiSongFixture.Track
            {
                Channel = 4, Branches = [(0x0180, 9)],
                Events =
                [
                    .. Claim, 0x00, 0xB4, 0x07, 0x7F,
                    0x0A, 0xFE, 0x10, 0x80, 0x01, 0x04, 0x07, 0x64, 0x69, 0x40, 0x00, 0x00, 0x00, 0x00,
                    0x50, 0x94, 0x43, 0x64, 0x0F,
                    0x14, 0xB4, 0x69, 0x00, .. EndOfTrack
                ]
            }
        ];
    }

    /// <summary>
    ///     A looping song on channel 0: the claim, <paramref name="head" />, the FE 14 (reset value
    ///     <paramref name="reset" />) and branch point 0x180 (restoring <paramref name="restore" />) at tick 10,
    ///     note 60 held 2, <paramref name="body" />, the FE 15 <paramref name="length" /> ticks later, then the
    ///     claim's release and the end 10 ticks after that; <paramref name="others" /> are the song's other tracks.
    /// </summary>
    private static byte[] LoopSong(byte[]? head = null, byte[]? body = null, byte length = 20, byte reset = 0xFF,
        byte[]? restore = null, IReadOnlyList<HmiSongFixture.Track>? others = null)
    {
        head ??= [];
        body ??= [];
        restore ??= [];
        var counter = HmiSongFixture.DataOffset(7, 1, null) + Claim.Length + head.Length + 3;
        byte[] events =
        [
            .. Claim, .. head,
            0x0A, 0xFE, 0x14, reset, reset,
            0x00, 0xFE, 0x10, 0x80, 0x01, (byte)restore.Length, .. restore, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x90, 0x3C, 0x64, 0x02,
            .. body,
            length, 0xFE, 0x15, 0x80, 0x01, (byte)counter, (byte)(counter >> 8), 0x00, 0x00,
            .. Release, .. EndOfTrack
        ];
        var branch = Claim.Length + head.Length + 6;
        return HmiSongFixture.Build([
            new HmiSongFixture.Track { Channel = 0, Branches = [(0x0180, branch)], Events = events },
            .. others ?? []
        ]);
    }

    /// <summary>
    ///     A second track on channel 1 holding branch point 0x180 at tick <paramref name="branchTick" />, then
    ///     <paramref name="after" />.
    /// </summary>
    private static HmiSongFixture.Track BranchTrack(byte branchTick, byte[] after)
    {
        return new HmiSongFixture.Track
        {
            Channel = 1, Branches = [(0x0180, 5)],
            Events = [.. Claim, branchTick, 0xFE, 0x10, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, .. after]
        };
    }

    /// <summary>
    ///     LOOPCLAIM: a one-track loop song (loop 10 to 40) whose branch point restores CC 7 = 100 over the CC 7 = 127
    ///     set at tick 0, and whose loop body lets its channel go (CC 105 = 0 at 15) and claims it again (CC 105 = 1 at
    ///     20), so each pass's claim replays the group's state.
    /// </summary>
    private static byte[] LoopClaimSong()
    {
        return LoopSong(head: [0x00, 0xB0, 0x07, 0x7F], restore: [0x07, 0x64],
            body: [0x05, 0xB0, 0x69, 0x00, 0x05, 0x69, 0x01]);
    }

    private static HmiMidiConversion Convert(byte[] song, string name, HmiLoopExport loop,
        int masterVolume = HmiPlayer.DefaultMasterVolume)
    {
        return HmiMidiConverter.Convert(HmiFile.Parse(song, name), masterVolume: masterVolume, loop: loop);
    }

    private static List<string> Lines(HmiMidiConversion conversion)
    {
        return StandardMidiTestReader.Describe(conversion.Bytes);
    }

    /// <summary>The lines at one tick, in file order.</summary>
    private static List<string> At(List<string> lines, long tick)
    {
        var prefix = tick.ToString(CultureInfo.InvariantCulture) + " ";
        return [.. lines.Where(l => l.StartsWith(prefix, StringComparison.Ordinal))];
    }

    private static string[] Header(string song, string loopText, params string[] tracks)
    {
        return
        [
            "0 FF03 " + song, loopText.Length == 0 ? SongText : SongText + "; " + loopText, "0 FF 51 03 07 A1 20",
            .. tracks.Select(static t => "0 FF01 HMI track " + t + ", devices A000 A002 A00A")
        ];
    }

    private static string[] VectorHeader(string loopText)
    {
        return Header("VECTOR.HMI", loopText, "0: channel 2, output channel 0", "1: channel 9, output channel 9");
    }

    private static string[] LoopVectorHeader(string loopText)
    {
        return Header("LOOPVEC.HMI", loopText, "0: channel 2, output channel 0", "1: channel 3, output channel 1",
            "2: channel 4, output channel 2");
    }

    private static (int NoteOns, int NotesSent, int Claims, int Replayed, int DrumNotes, int DrumChanged, int AtStop,
        int NotSent, int Muted) Counts(HmiPlayback playback)
    {
        return (playback.NoteOns, playback.NotesSent, playback.Claims, playback.ReplayedMessages, playback.DrumNotes,
            playback.DrumVelocitiesChanged, playback.ReleasesAtStop, playback.ReleasesNotSent, playback.MutedEvents);
    }

    private static string Hex(byte[] bytes)
    {
        return string.Join(" ", bytes.Select(static b => b.ToString("X2", CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("stream")]
    [InlineData("once")]
    [InlineData("passes:2")]
    public void InitPhase_OpensEveryPlaybackWithTheMusicStartsDriverReset(string choice)
    {
        var song = HmiFile.Parse(HmiMidiConverterTests.Vector(), "VECTOR.HMI");

        var playback = HmiPlayer.Play(song, song.Select(HmiFile.DefaultDevice),
            loop: HmiLoopExport.From(XmidiLoopExport.Parse(choice)));

        // sub_9f3b4 sends 7B, 07 and 79 channel by channel on the 15 entries with a channel. Near misses: 48 messages
        // (the drum channel included, whose entry has no channel), or each controller sent to every channel in turn.
        var expected = Enumerable.Range(0, 16).Where(static c => c != 9)
            .SelectMany(static c => ResetControllers.Select(n => Hex([(byte)(0xB0 | c), n, 0])))
            .ToList();
        var init = playback.Messages.TakeWhile(static m => m.Phase == HmiPlayer.InitPhase).ToList();
        Assert.Equal(expected, init.Select(static m => Hex(m.Bytes)));
        Assert.Equal("B0 7B 00", expected[0]);
        Assert.Equal("BF 79 00", expected[^1]);
        Assert.All(init, static m => Assert.Equal((0L, 0L), (m.Tick, m.Sub)));
        Assert.Equal(Enumerable.Range(0, 45).Select(static i => (long)i), init.Select(static m => m.Order));
        Assert.Equal((45, 45, 45), (HmiPlayer.InitMessageCount, playback.InitMessages,
            playback.Messages.Count(static m => m.Phase == HmiPlayer.InitPhase)));

        // The song follows: the first claim's CC 121 on output 0, and no Init message anywhere after it.
        Assert.Equal("B0 79 00", Hex(playback.Messages[45].Bytes));
        Assert.Equal(HmiPlayer.TrackPhase, playback.Messages[45].Phase);

        // The assumption the Init phase rests on, the label slice S2's render receipt is to carry (S1 writes none).
        Assert.Equal(
            "the song is the first the driver plays after the music starts; in the game a later song inherits the previous song's channel state",
            HmiPlayer.InitAssumption);
    }

    [Fact]
    public void InitPhase_IsNotWrittenToTheMidiFile()
    {
        // Owner decision D3 (C6's reset choice A): the reset is the driver's start-up, not the song. Written, it would
        // put 15 CC 123 lines and a second "0 B0 79 00" at tick 0, and CC 121 on channels the song never claims (B1).
        foreach (var loop in new[] { HmiLoopExport.Stream, HmiLoopExport.Once, HmiLoopExport.ForPasses(2) })
        {
            var lines = Lines(Convert(HmiMidiConverterTests.Vector(), "VECTOR.HMI", loop));

            Assert.DoesNotContain(lines, static l => l.EndsWith(" 7B 00", StringComparison.Ordinal));
            Assert.Single(lines, static l => l == "0 B0 79 00");
            Assert.DoesNotContain("0 B1 79 00", lines);
        }
    }

    [Fact]
    public void Vector_OnceThrough_EndsAtTheGlobalLoopEnd()
    {
        var conversion = Convert(HmiMidiConverterTests.Vector(), "VECTOR.HMI", HmiLoopExport.Once);

        // Track 0 holds the FE 15 at 720 as its first event of that tick, so nothing of tick 720 plays: the stream's
        // tail notes ("720 90 45 01", "720 99 45 00", what a cut at the end of the tick would keep), the releases at
        // 726 and the CC 105 = 0 texts are gone, and so are the markers. Every earlier line is the stream's.
        Assert.Equal([.. VectorHeader("loop: once through"), .. VectorFirstPass, "720 FF 2F 00"], Lines(conversion));
        Assert.Equal(622, conversion.Bytes.Length);
        Assert.Equal((4, 4, 1, 7, 2, 2, 0, 0, 0), Counts(conversion.Playback));
        Assert.Equal((HmiStop.GlobalLoopEnd, 720L, 0, true), (conversion.Playback.Stop, conversion.Playback.EndTick,
            conversion.Playback.Jumps, conversion.Playback.LoopApplied));
    }

    [Fact]
    public void OnceThrough_IsTheDefault()
    {
        var song = HmiFile.Parse(HmiMidiConverterTests.Vector(), "VECTOR.HMI");

        var converted = HmiMidiConverter.Convert(song).Bytes;
        var standard = song.ToStandardMidi();

        // Each default is held against the hand-written once lines, not against the other or against an explicit
        // once: the stream default the base had would give the 37 stream lines (728 bytes) instead.
        string[] once = [.. VectorHeader("loop: once through"), .. VectorFirstPass, "720 FF 2F 00"];
        Assert.Equal(once, StandardMidiTestReader.Describe(converted));
        Assert.Equal(once, StandardMidiTestReader.Describe(standard));
        Assert.Equal((622, 622), (converted.Length, standard.Length));
        Assert.Equal(HmiLoopMode.Once, HmiPlayer.Play(song, song.Select(HmiFile.DefaultDevice)).Loop.Mode);
    }

    [Fact]
    public void Vector_TwoPasses_JumpBackAndPlayTheLoopAgain()
    {
        var conversion = Convert(HmiMidiConverterTests.Vector(), "VECTOR.HMI", HmiLoopExport.ForPasses(2));

        // At the FE 15 (tick 720, track 0) the jump finds no pending note and restores program 5 on output 0 (the state
        // it repeats), then every track continues after its branch point at tick 0, now 720: the loop is 720 ticks, so
        // pass 2 plays the program change, both notes and the drums again 720 ticks on, with no seam (no track is
        // below track 0). Pass 2 ends at its FE 15, 1440, before the tail notes. A jump without its restore would lack
        // the first "720 C0 05"; a pass restarted at each track's start, not after its branch point, would play the
        // CC 105, FE 14 and FE 10 again (their texts at 720).
        Assert.Equal(
        [
            .. VectorHeader("loop: 2 passes, jump rules verified against FALL.EXE 1.07 by emulation"),
            .. VectorFirstPass,
            "720 C0 05", "720 FF01 HMI global loop end to branch 0x0180, counter at 0xBE", "720 C0 05", "720 90 3C 64",
            "720 99 24 00", "721 99 24 00", "849 90 3C 00", "1200 90 40 50", "1200 E0 00 40", "1200 99 26 00",
            "1201 99 26 00", "1211 90 40 00", "1440 FF 2F 00"
        ], Lines(conversion));
        Assert.Equal((8, 8, 1, 7, 4, 4, 0, 0, 0), Counts(conversion.Playback));
        Assert.Equal((1, 0, 1, 1440L), (conversion.Playback.Jumps, conversion.Playback.ReleasesAtJumps,
            conversion.Playback.RestoredMessages, conversion.Playback.EndTick));
    }

    [Fact]
    public void LoopMarkers_OnceThrough_PlaysWhatPrecedesTheFe15OnItsTick()
    {
        var lines = Lines(Convert(HmiMidiConverterTests.LoopMarkersSong(), "T.HMI", HmiLoopExport.Once));

        // The FE 15 is track 1's at tick 100: track 0's CC 10 there plays before it (a cut at the start of the tick
        // would drop it); track 1's program change after it and track 2's CC 10 never play (a cut at the end of the
        // tick would keep "100 C1 07" and "100 B2 0A 30").
        Assert.Equal(["100 B0 0A 40", "100 FF 2F 00"], At(lines, 100));
        Assert.Equal("100 FF 2F 00", lines[^1]);
        Assert.DoesNotContain(lines, static l => l.Contains(" FF06 ", StringComparison.Ordinal));
    }

    [Fact]
    public void LoopMarkers_TwoPasses_TheSeamPutsTheLowerTracksLoopEndEventAfterTheStop()
    {
        var conversion = Convert(HmiMidiConverterTests.LoopMarkersSong(), "T.HMI", HmiLoopExport.ForPasses(2));
        var lines = Lines(conversion);

        // The loop runs 20 to 100. Pass 2 plays track 0 one tick late, so its CC 10 at 100 falls on 181, after pass 2
        // ends at 180, and never plays: without the seam it would be "180 B0 0A 40", ahead of the FE 15 on its tick.
        Assert.Equal(["100 B0 0A 40", "100 FF01 HMI global loop end to branch 0x0180, counter at 0xBE"],
            At(lines, 100));
        Assert.Equal(["180 FF 2F 00"], At(lines, 180));
        Assert.DoesNotContain("180 B0 0A 40", lines);
        Assert.DoesNotContain(lines, static l => l.StartsWith("181 ", StringComparison.Ordinal));
        Assert.Equal((1, 180L), (conversion.Playback.Jumps, conversion.Playback.EndTick));
    }

    [Fact]
    public void LoopVector_RebuiltInCSharp_IsThePackageMirrorsFile()
    {
        var bytes = LoopVector();

        Assert.Equal(1_097, bytes.Length);
        Assert.Equal("cf4cde2392350981513a7f5a98eaf0fa9ed85785dbf09451805d482578927475",
            System.Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var loop = HmiFile.Parse(bytes, "LOOPVEC.HMI").Select(HmiFile.DefaultDevice).Loop;
        Assert.NotNull(loop);
        Assert.Equal((0x0180, 10L, 100L, 1, 4), (loop.BranchId, loop.StartTick, loop.EndTick, loop.TrackIndex,
            loop.EventIndex));
    }

    [Fact]
    public void LoopVector_AsAStream_PlaysEveryStoredEvent()
    {
        var conversion = Convert(LoopVector(), "LOOPVEC.HMI", HmiLoopExport.Stream);

        // The control for the next tests: straight through, note 67 is released at its own tick, 106, and the tail
        // after the FE 15 plays; the markers stand at 10 and at the FE 15.
        Assert.Equal(
        [
            .. LoopVectorHeader(string.Empty), .. LoopVectorFirstPass[..8], "10 FF06 loopStart",
            .. LoopVectorFirstPass[8..],
            "100 B0 0A 40", "100 FF06 loopEnd", "100 FF01 HMI global loop end to branch 0x0180, counter at 0xBE",
            "100 91 45 01", "106 92 43 00", "106 91 45 00", "110 FF01 HMI CC105=0", "110 FF01 HMI CC105=0",
            "110 FF01 HMI CC105=0", "110 FF 2F 00"
        ], Lines(conversion));
        Assert.Equal((HmiStop.EndOfTrack, 110L, false), (conversion.Playback.Stop, conversion.Playback.EndTick,
            conversion.Playback.LoopApplied));
    }

    [Fact]
    public void LoopVector_OnceThrough_ReleasesTheNoteStillSoundingAtTheStop()
    {
        var conversion = Convert(LoopVector(), "LOOPVEC.HMI", HmiLoopExport.Once);

        // Note 67 (due at 106) still sounds at the FE 15: the stop releases it on tick 100, as the jump's CC 108 would.
        // Without that release the file would end with the note held.
        Assert.Equal(
        [
            .. LoopVectorHeader("loop: once through"), .. LoopVectorFirstPass, "100 B0 0A 40", "100 92 43 00",
            "100 FF 2F 00"
        ], Lines(conversion));
        Assert.Equal((3, 3, 3, 0, 0, 0, 1, 0, 0), Counts(conversion.Playback));
    }

    [Fact]
    public void LoopVector_TwoPasses_CutRestoreAndSeamAsFallExeIsRead()
    {
        var conversion = Convert(LoopVector(), "LOOPVEC.HMI", HmiLoopExport.ForPasses(2));
        var lines = Lines(conversion);

        // RE13:63, at the FE 15 (tick 100), every track in index order: track 0 has nothing pending and restores
        // program 5 over the 7 set at 40 (a state change); track 1 has nothing; track 2 cuts note 67, then restores
        // CC 7 = 100 and the bend MSB. FALL.EXE's restore (sub_abe82) sends that CC 7 scaled but with the pair's index
        // as its controller number (0xAC098), and it is the list's first pair: "B2 00 64", not the claim's shape
        // "B2 07 64". Then the loop body again 90 ticks on: track 1 (the FE 15's) and track 2 resume on time, note 64
        // at 100 right after the FE 15 and note 67 at 180; track 0 is below the FE 15's track, so it resumes one tick
        // late (RE13:132; sub_a07f7 had already run it that tick): note 60 at 101, program 7 at 131, and its CC 10
        // would fall on 191, after the stop at 190. Near misses: no seam ("100 90 3C 64", "190 B0 0A 40"), no note cut
        // ("106 92 43 00"), no restores (no "100 C0 05", so pass 2's note 60 would sound on program 7), the claim's
        // CC 7 shape ("100 B2 07 64").
        Assert.Equal(
        [
            .. LoopVectorHeader("loop: 2 passes, jump rules verified against FALL.EXE 1.07 by emulation"),
            .. LoopVectorFirstPass,
            "100 B0 0A 40", "100 C0 05", "100 92 43 00", "100 B2 00 64", "100 E2 00 40",
            "100 FF01 HMI global loop end to branch 0x0180, counter at 0xBE", "100 91 40 64", "101 90 3C 64",
            "106 91 40 00", "112 90 3C 00", "131 C0 07", "180 92 43 64", "190 92 43 00", "190 FF 2F 00"
        ], lines);
        Assert.DoesNotContain("100 90 3C 64", lines);
        Assert.DoesNotContain("106 92 43 00", lines);
        Assert.DoesNotContain("190 B0 0A 40", lines);
        Assert.DoesNotContain("100 B2 07 64", lines);
        Assert.Equal((6, 6, 3, 0, 0, 0, 1, 0, 0), Counts(conversion.Playback));
        Assert.Equal((1, 1, 3, 190L), (conversion.Playback.Jumps, conversion.Playback.ReleasesAtJumps,
            conversion.Playback.RestoredMessages, conversion.Playback.EndTick));
    }

    [Fact]
    public void LoopVector_ThreePasses_TheSeamDoesNotAccumulate()
    {
        var lines = Lines(Convert(LoopVector(), "LOOPVEC.HMI", HmiLoopExport.ForPasses(3)));

        // The second jump, at 190, cuts and restores as the first did; track 0 is again one tick late, not two (an
        // accumulating lag would strike note 60 at 192).
        Assert.Equal(
        [
            "190 C0 05", "190 92 43 00", "190 B2 00 64", "190 E2 00 40",
            "190 FF01 HMI global loop end to branch 0x0180, counter at 0xBE", "190 91 40 64"
        ], At(lines, 190));
        Assert.Equal(["191 90 3C 64"], At(lines, 191));
        Assert.DoesNotContain("192 90 3C 64", lines);
        Assert.Equal(["280 92 43 00", "280 FF 2F 00"], At(lines, 280));
    }

    [Fact]
    public void LoopVector_ARestoredVolumeIsScaledByTheMasterVolume()
    {
        var lines = Lines(Convert(LoopVector(), "LOOPVEC.HMI", HmiLoopExport.ForPasses(2), 100));

        // At master 100 the stream's CC 7 = 127 goes out as 100 and the restored CC 7 = 100 as 127 x 100 / 127 = 100,
        // x 100 / 127 = 78.7: 78 (0x4E), scaled as the claim replay scales it (0xAC018 to 0xAC090), under the pair's
        // index 0 as its controller number; restored as stored it would be "100 B2 00 64", in the claim's shape
        // "100 B2 07 4E".
        Assert.Contains("0 B2 07 64", lines);
        Assert.Contains("100 B2 00 4E", lines);
        Assert.DoesNotContain("100 B2 00 64", lines);
        Assert.DoesNotContain("100 B2 07 4E", lines);
    }

    [Fact]
    public void AJumpsRestore_IsStoredInTheGroupsState_ThatALaterClaimReplays()
    {
        var conversion = Convert(LoopClaimSong(), "LOOPCLAIM.HMI", HmiLoopExport.ForPasses(2));
        var lines = Lines(conversion);

        // sub_abe82 stores every restored value in the group's state array before it sends it (0xABEF6 to 0xABF17).
        // Pass 1's claim at 20 replays the CC 7 = 127 of tick 0; the jump at 40 restores CC 7 = 100 (sent as
        // "B0 00 64", the pair's index as the controller), and pass 2's claim at 50 replays that 100 in the claim's
        // shape. A restore that only sent its message would leave 127 there ("50 B0 07 7F").
        Assert.Equal(["20 B0 79 00", "20 B0 07 7F", "20 FF01 HMI CC105=1"], At(lines, 20));
        Assert.Equal(
            ["40 B0 00 64", "40 FF01 HMI global loop end to branch 0x0180, counter at 0xC2", "40 90 3C 64"],
            At(lines, 40));
        Assert.Equal(["50 B0 79 00", "50 B0 07 64", "50 FF01 HMI CC105=1"], At(lines, 50));
        Assert.DoesNotContain("50 B0 07 7F", lines);
        Assert.Equal((3, 2, 1, 70L), (conversion.Playback.Claims, conversion.Playback.ReplayedMessages,
            conversion.Playback.RestoredMessages, conversion.Playback.EndTick));
    }

    [Fact]
    public void ACountedGlobalLoop_PlaysOnceAsAForeverOne_AndPassesRefuseIt()
    {
        // Every shipped loop's FE 14 resets its counter to 0xFF (forever). One that resets to 3 still jumps at its
        // first FE 15 (the FE 15 falls through only at 0, 0xA8515, and counts a non-0xFF counter down, 0xA8529), so
        // once stops there exactly as for LOOPVEC; passes:K would jump three times and then run on, which is not
        // modeled. A once refusal (the reviewed package's) would throw here.
        var counted = LoopVector(3);

        Assert.Equal(
        [
            .. LoopVectorHeader("loop: once through"),
            .. LoopVectorFirstPass.Select(static l => l.Replace("counter 255, reset value 255 (forever)",
                "counter 3, reset value 3", StringComparison.Ordinal)),
            "100 B0 0A 40", "100 92 43 00", "100 FF 2F 00"
        ], Lines(Convert(counted, "LOOPVEC.HMI", HmiLoopExport.Once)));
        var refusal = Assert.Throws<NotSupportedException>(() =>
            Convert(counted, "LOOPVEC.HMI", HmiLoopExport.ForPasses(2)));
        Assert.Contains("counter resets to 3, not to 0xFF", refusal.Message, StringComparison.Ordinal);
        Assert.False(HmiPlayer.RepeatsForever(HmiFile.Parse(counted, "LOOPVEC.HMI").Select(HmiFile.DefaultDevice)));
        Assert.True(HmiPlayer.RepeatsForever(HmiFile.Parse(LoopVector(), "LOOPVEC.HMI").Select(HmiFile.DefaultDevice)));
    }

    [Fact]
    public void AGlobalLoopCounterResetTo0_FallsThrough_SoOncePlaysTheSongToItsEnd()
    {
        // At 0 the FE 15 falls through (0xA8515): the engine never jumps and plays the song to its end of track, so
        // once does too, the FE 15 passed over: the stream's file without its markers. Stopping at the FE 15 (the
        // near miss) would end the file at "100 FF 2F 00".
        var zero = LoopVector(0);

        var once = Convert(zero, "LOOPVEC.HMI", HmiLoopExport.Once);

        var stream = Lines(Convert(zero, "LOOPVEC.HMI", HmiLoopExport.Stream));
        Assert.Equal([.. stream.Where(static l => !l.Contains(" FF06 ", StringComparison.Ordinal))], Lines(once));
        Assert.Contains("10 FF01 HMI global loop start, counter 0, reset value 0", stream);
        Assert.Equal((HmiStop.EndOfTrack, 110L, false, 834), (once.Playback.Stop, once.Playback.EndTick,
            once.Playback.LoopApplied, once.Bytes.Length));
        var refusal = Assert.Throws<NotSupportedException>(() =>
            Convert(zero, "LOOPVEC.HMI", HmiLoopExport.ForPasses(2)));
        Assert.Contains("counter resets to 0, not to 0xFF", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("once")]
    [InlineData("passes:2")]
    public void AGlobalLoopCounterNoFe14AheadOfItSets_IsRefused_AndPlaysAsAStream(string choice)
    {
        // The FE 15 names the FE 14's reset byte instead of its count byte: nothing sets that counter before the first
        // test, which would read the byte as stored.
        var unlinked = LoopVector(counterShift: 1);

        var refusal = Assert.Throws<NotSupportedException>(() =>
            Convert(unlinked, "LOOPVEC.HMI", HmiLoopExport.From(XmidiLoopExport.Parse(choice))));
        Assert.Contains("no FE 14 or FE 12 ahead of it sets", refusal.Message, StringComparison.Ordinal);
        Assert.Null(HmiPlayer.FindLoopCounter(HmiFile.Parse(unlinked, "LOOPVEC.HMI").Select(HmiFile.DefaultDevice)));
        Assert.Equal("110 FF 2F 00", Lines(Convert(unlinked, "LOOPVEC.HMI", HmiLoopExport.Stream))[^1]);
    }

    [Theory]
    [InlineData("FE 11", new byte[] { 0x00, 0xFE, 0x11, 0x04, 0x00, 0x34, 0x12, 0x00, 0x00 })]
    [InlineData("FE 13", new byte[] { 0x00, 0xFE, 0x13, 0x05, 0x00, 0x00, 0x01, 0x00, 0x00, 0x02, 0x01, 0x00, 0x00 })]
    [InlineData("FE 15", new byte[] { 0x00, 0xFE, 0x15, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00 })]
    [InlineData("FE 16", new byte[] { 0x00, 0xFE, 0x16, 0x07, 0x00 })]
    public void AnFeEventALoopingPlayReaches_IsRefused_AndAStreamPassesItOver(string what, byte[] feEvent)
    {
        // A branch the engine would take, which no shipped song reaches in a looping play (TAVERN's FE 13 sits on its
        // FE 15's tick in a higher track): a once play refuses it rather than playing past it. The stream plays the
        // stored events straight through and passes each over as before: for the FE 13 and FE 15 that is the engine
        // with their counters at 0, but the engine takes an FE 11 or FE 16 whatever the counters (0xA8315, 0xA8627),
        // so for those two the stream is the stored order, not the engine's. The FE 15 here names a branch id its track
        // has no branch point for, so it is not the song's global loop.
        var song = HmiSongFixture.Build(
            [new HmiSongFixture.Track { Channel = 0, Events = [.. Claim, .. feEvent, .. Release, .. EndOfTrack] }]);

        var refusal = Assert.Throws<NotSupportedException>(() => Convert(song, "T.HMI", HmiLoopExport.Once));
        Assert.Contains("reaches an " + what, refusal.Message, StringComparison.Ordinal);
        Assert.Equal("10 FF 2F 00", Lines(Convert(song, "T.HMI", HmiLoopExport.Stream))[^1]);
    }

    [Theory]
    [InlineData("CC 103", "CC 103 changes the restore masks")]
    [InlineData("CC 104", "CC 104 changes the restore masks")]
    [InlineData("a loop of no length", "has no length")]
    [InlineData("a restore of CC 108", "restores controller 108, which FALL.EXE's restore sends to the device as a plain controller")]
    [InlineData("a restore of CC 119", "restores controller 119, which FALL.EXE's restore sends to the device as a plain controller")]
    [InlineData("a restore of poly aftertouch", "restores poly aftertouch (slot 0x6A)")]
    [InlineData("a restore value of 0x80", "restores controller 7 to 128, a byte of 0x80 or more")]
    [InlineData("a restore of an untracked controller", "restores controller 1, which has no state slot")]
    [InlineData("a track muted at the jump", "meets the track muted")]
    [InlineData("a track ended before the jump", "meets the track after its end")]
    [InlineData("a track without the branch point", "has no branch point 0x0180")]
    [InlineData("a branch point off the loop start", "is not the loop start's (tick 10)")]
    public void Passes_RefuseWhatTheJumpRulesDoNotCover_WhileOnceStillPlays(string what, string reason)
    {
        // None of these is in a shipped song. Each is a jump FALL.EXE's code would take another way than the modeled
        // one (sub_b1437, sub_b1521 and sub_abe82 read for the review: a revived or silently jumped track, a restore
        // sent raw or read a byte late, a value stored past the state array; CC 103 and 104 change the restore masks,
        // with a mask bug), a value no MIDI data byte can carry, or a loop that would hang the engine (no length). The
        // reason names the case, so one refusal cannot stand in for another.
        var song = what switch
        {
            "CC 103" => LoopSong(head: [0x00, 0xB0, 0x67, 0x73]),
            "CC 104" => LoopSong(head: [0x00, 0xB0, 0x68, 0x73]),
            "a loop of no length" => LoopSong(length: 0),
            "a restore of CC 108" => LoopSong(restore: [0x6C, 0x00]),
            "a restore of CC 119" => LoopSong(restore: [0x77, 0x00]),
            "a restore of poly aftertouch" => LoopSong(restore: [0x6A, 0x40]),
            "a restore value of 0x80" => LoopSong(restore: [0x07, 0x80]),
            "a restore of an untracked controller" => LoopSong(restore: [0x01, 0x40]),
            "a track muted at the jump" => LoopSong(others: [BranchTrack(0x0A, [.. Release, 0x14, 0xFF, 0x2F, 0x00])]),
            "a track ended before the jump" => LoopSong(others: [BranchTrack(0x0A, [0x05, 0xFF, 0x2F, 0x00])]),
            "a track without the branch point" => LoopSong(others:
                [new HmiSongFixture.Track { Channel = 1, Events = [.. Claim, 0x28, 0xB0, 0x69, 0x00, .. EndOfTrack] }]),
            _ => LoopSong(others: [BranchTrack(0x0B, [0x1E, 0xB0, 0x69, 0x00, .. EndOfTrack])])
        };

        var refusal = Assert.Throws<NotSupportedException>(() => Convert(song, "T.HMI", HmiLoopExport.ForPasses(2)));
        Assert.Contains(reason, refusal.Message, StringComparison.Ordinal);
        var once = Convert(song, "T.HMI", HmiLoopExport.Once).Playback;
        Assert.Equal((HmiStop.GlobalLoopEnd, what == "a loop of no length" ? 10L : 30L), (once.Stop, once.EndTick));
    }

    /// <summary>
    ///     Each output bound refuses a passes play of a loop that reaches it, naming the bound and the most passes
    ///     that fit, and exactly that many passes play: a 64 KiB SysEx a pass (bytes), 600 notes a tick apart, each a
    ///     note-on and a release (messages), 1,000 CC 119 events, which send nothing (events). The counts are the
    ///     package's mirror's (receipts/out/refusal_expectations.txt; passes:1000 names the same count). The near
    ///     misses: a count one too high (that play is the refused one) or one too low (the next play fits).
    /// </summary>
    [Theory]
    [InlineData("bytes", "32 MiB of message bytes", 511)]
    [InlineData("messages", "1,000,000 messages", 831)]
    [InlineData("events", "1,000,000 dispatched events", 998)]
    public void Passes_BeyondAnOutputBound_AreRefused_NamingTheMostThatFit(string bound, string named, int fit)
    {
        byte[] body = bound switch
        {
            "bytes" => [0x00, 0xF0, 0x00, 0x00, 0x01, 0x00, .. new byte[65_536]],
            "messages" => [.. Enumerable.Repeat<byte[]>([0x01, 0x40, 0x40, 0x00], 600).SelectMany(static b => b)],
            _ =>
            [
                0x00, 0xB0, 0x77, 0x00,
                .. Enumerable.Repeat<byte[]>([0x00, 0x77, 0x00], 999).SelectMany(static b => b)
            ]
        };
        var song = HmiFile.Parse(LoopSong(body: body), "T.HMI");
        var selection = song.Select(HmiFile.DefaultDevice);

        var refusal = Assert.Throws<NotSupportedException>(() =>
            HmiPlayer.Play(song, selection, loop: HmiLoopExport.ForPasses(fit + 1)));
        Assert.Contains("bounded output limit of " + named, refusal.Message, StringComparison.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"--loop passes:{fit} is the most that fits"),
            refusal.Message, StringComparison.Ordinal);
        Assert.Equal(fit - 1, HmiPlayer.Play(song, selection, loop: HmiLoopExport.ForPasses(fit)).Jumps);
    }

    [Theory]
    [InlineData("once", "FOLK3")]
    [InlineData("passes:3", "FOLK3")]
    [InlineData("once", "CC 103")]
    [InlineData("passes:3", "CC 103")]
    public void ASongWithoutAGlobalLoop_PlaysToItsEnd_InEveryMode(string choice, string song)
    {
        // FOLK3's case: nothing to repeat, so the count does not apply and the file is the stream's, with no loop text.
        // A restore-mask controller (CC 103) matters only to a jump, so passes:K takes it as once does: refusing it
        // there (the near miss: a passes-only refusal that ignores whether a jump can happen) would throw.
        byte[] masks = [.. Claim, 0x00, 0xB0, 0x67, 0x73, .. Release, .. EndOfTrack];
        var bytes = song == "FOLK3"
            ? HmiFileTests.Song(HmiSongFixture.Tag, 2, 1)
            : HmiSongFixture.Build([new HmiSongFixture.Track { Channel = 0, Events = masks }]);
        var parsed = HmiFile.Parse(bytes, song + ".HMI");

        var conversion = HmiMidiConverter.Convert(parsed, loop: HmiLoopExport.From(XmidiLoopExport.Parse(choice)));

        Assert.Equal(parsed.ToStandardMidi(loop: HmiLoopExport.Stream), conversion.Bytes);
        Assert.Equal((HmiStop.EndOfTrack, false, song == "FOLK3" ? 36L : 10L, 0), (conversion.Playback.Stop,
            conversion.Playback.LoopApplied, conversion.Playback.EndTick, conversion.Playback.Jumps));
        Assert.DoesNotContain(Lines(conversion), static l => l.Contains("loop:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("once", "once", 1)]
    [InlineData("passes:1", "once", 1)]
    [InlineData("passes:3", "passes:3", 3)]
    [InlineData("PASSES:1000", "passes:1000", 1000)]
    [InlineData("stream", "stream", 1)]
    [InlineData(null, "once", 1)]
    public void LoopExport_CarriesTheXmidiVocabularyOver(string? text, string expected, int passes)
    {
        var choice = HmiLoopExport.From(XmidiLoopExport.Parse(text));

        Assert.Equal((expected, passes), (choice.ToString(), choice.Passes));
    }

    [Fact]
    public void LoopExport_RefusesMarkers_WithItsReason()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => HmiLoopExport.From(XmidiLoopExport.Markers));

        Assert.Equal(HmiLoopExport.MarkersRefusal, refusal.Message);
        Assert.StartsWith("'markers' applies to XMIDI songs only", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LoopExport_PassCountsAndDescriptions()
    {
        Assert.Same(HmiLoopExport.Once, HmiLoopExport.ForPasses(1));
        Assert.Equal((HmiLoopMode.Passes, 3), (HmiLoopExport.ForPasses(3).Mode, HmiLoopExport.ForPasses(3).Passes));
        Assert.Throws<ArgumentOutOfRangeException>(() => HmiLoopExport.ForPasses(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => HmiLoopExport.ForPasses(1_001));
        Assert.Equal(1_000, HmiLoopExport.MaximumPasses);
        Assert.Equal("loop: once through", HmiLoopExport.Once.Describe());
        Assert.Equal("loop: 3 passes", HmiLoopExport.ForPasses(3).Describe());
        Assert.Equal("loop: the stored stream straight through", HmiLoopExport.Stream.Describe());
        Assert.Equal("loop: once through", HmiLoopExport.Once.DescribeApplied());
        Assert.Equal("loop: 3 passes, jump rules verified against FALL.EXE 1.07 by emulation",
            HmiLoopExport.ForPasses(3).DescribeApplied());
    }
}
