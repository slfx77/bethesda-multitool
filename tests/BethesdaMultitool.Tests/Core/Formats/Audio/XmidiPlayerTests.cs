using BethesdaMultitool.Core.Formats.Audio;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Audio.XmidiTestFiles;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Arena's AIL 2 XMIDI driver as <see cref="XmidiPlayer" /> plays it, on synthetic streams whose expected output is
///     worked out by hand from the binding verifier's reading (TestOutput/arena-xmidi-loop-re-20261016-verify,
///     VERDICT sections 2, 4 and 12; its synthetic cases T1 to T11 are quoted where a test follows one, their "calls"
///     being ticks + 1). Each rule has the rival it refutes: tempo-mapped time, a duration-0 note released on its own
///     tick, a 0x00 delay that costs nothing, NEXT below 64 as a BREAK, a jump that replays the events sharing the FOR's
///     tick, a fifth FOR honored, note-offs in the order their notes were played.
/// </summary>
public sealed class XmidiPlayerTests
{
    // Note numbers, so the expected lists read as the streams do.
    private const int Intro = 40;
    private const int X = 50;
    private const int Y = 51;
    private const int Z = 52;
    private const int W = 53;
    private const int Tail = 70;

    /// <summary>
    ///     The stream several tests share: an intro note at 0; X at 10 AHEAD of the FOR (count 0, forever) on the same
    ///     tick, then Y; Z at 20, held 15 ticks so it sounds across the NEXT; W at 30 ahead of the NEXT on 30; then a tail
    ///     note the driver never reaches.
    /// </summary>
    private static readonly byte[][] Shared =
    [
        Note(Intro, 5),
        Delay(10), Note(X, 5), For(0), Note(Y, 5),
        Delay(10), Note(Z, 15),
        Delay(10), Note(W, 5), Next(127),
        Note(Tail, 5), EndOfTrack
    ];

    [Fact]
    public void ATick_IsOneHundredTwentiethOfASecond_AndASourceTempoBecomesText()
    {
        // A tempo of 1,000,000 us per quarter at tick 0, a note held 120 ticks. Read through the tempo metas at
        // division 60 (the old conversion) the note lasted 2 s; the driver sounds it for 120 calls, 1 s.
        var midi = XmidiFile.Parse(Stream(
            [0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40], Note(60, 120), Delay(120), EndOfTrack), "T.XMI").ToStandardMidi();

        Assert.Equal(XmidiFile.TicksPerQuarterNote, (midi[12] << 8) | midi[13]);
        var track = ReadTrack(midi);
        var tempo = Assert.Single(track, static e => e.Event is [0xFF, 0x51, ..]);
        Assert.Equal(0, tempo.Tick);
        Assert.Equal(new byte[] { 0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20 }, tempo.Event);
        Assert.Contains("0:text:XMIDI tempo 1000000 microseconds per quarter, not applied",
            track.Select(static e => Describe(e.Tick, e.Event)));
        Assert.Equal(["0:903C64", "120:803C00"],
            track.Where(static e => e.Event[0] < 0xF0).Select(static e => Describe(e.Tick, e.Event)));
        Assert.Equal(120, track[^1].Tick);
        Assert.Equal(new byte[] { 0xFF, 0x2F, 0x00 }, track[^1].Event);
        Assert.Equal(1.0, XmidiFile.TicksToSeconds(120), 9);
    }

    [Fact]
    public void ADurationZeroNote_IsReleasedOneTickAfterItsOnset()
    {
        // T6: durations 0, 1 and 2 release on ticks 1, 1 and 2 (the old conversion released the first on tick 0).
        var playback = Play(XmidiLoopExport.Once, Note(60, 0), Note(61, 1), Note(62, 2), Delay(10), EndOfTrack);

        Assert.Equal([On(0, 60), On(0, 61), On(0, 62), Off(1, 60), Off(1, 61), Off(2, 62)], ChannelMessages(playback));
        Assert.Equal(10, playback.EndTick);
    }

    [Fact]
    public void AZeroDelayByte_CostsOneTick()
    {
        // T5: the countdown takes the byte and the serve decrements before testing, so 0x00 waits one call, and two of
        // them two. Summed as plain values they would cost nothing.
        var playback = Play(XmidiLoopExport.Once, Note(60, 5), [0x00], Note(61, 5), [0x00, 0x00], Note(62, 5),
            EndOfTrack);

        Assert.Equal([On(0, 60), On(1, 61), On(3, 62), Off(5, 60), Off(6, 61), Off(8, 62)], ChannelMessages(playback));
    }

    [Fact]
    public void ANoteOffEvent_PlaysAsANoteOnWithADuration()
    {
        // T10: 8n is read like 9n (note, velocity, VLQ duration) and sent as 9n, released 5 ticks later.
        var playback = Play(XmidiLoopExport.Once, [0x80, 60, XmidiTestFiles.Velocity, 5], Delay(10), EndOfTrack);

        Assert.Equal([On(0, 60), Off(5, 60)], ChannelMessages(playback));
    }

    [Fact]
    public void DueNoteOffs_GoOutInQueueSlotOrder()
    {
        // A (60) takes slot 0 until 20, B (61) slot 1 until 5, C (62) slot 2 until 20; D (63) at 10 takes the slot B
        // freed. On tick 20 the driver ages slots 0, 1, 2: A, D, C. The order the notes were played gives A, C, D.
        var playback = Play(XmidiLoopExport.Once, Note(60, 20), Note(61, 5), Delay(2), Note(62, 18), Delay(8),
            Note(63, 10), Delay(20), EndOfTrack);

        Assert.Equal(
            [On(0, 60), On(0, 61), On(2, 62), Off(5, 61), On(10, 63), Off(20, 60), Off(20, 63), Off(20, 62)],
            ChannelMessages(playback));
        Assert.Equal(30, playback.EndTick);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AForCount_GivesThatManyPasses_ThenTheStreamGoesOn(int count)
    {
        // T1: FOR c plays its body c times in all (c - 1 jumps), then the NEXT frees the slot and the tail plays once.
        var playback = Play(XmidiLoopExport.Once, For(count), Note(60, 5), Delay(10), Next(127), Note(Tail, 5),
            EndOfTrack);

        Assert.Equal(Enumerable.Range(0, count).Select(static pass => 10L * pass), OnTicks(playback, 60));
        Assert.Equal([10L * count], OnTicks(playback, Tail));
        Assert.Equal(XmidiStop.EndOfTrack, playback.Stop);
        Assert.Equal(count - 1, playback.Jumps);
    }

    [Fact]
    public void ANextBelow64_DoesNothing_ThereIsNoBreak()
    {
        // T2: FOR 0 {60, NEXT 0, 61, NEXT 127} 70. A BREAK reading would end the loop at the NEXT 0 and play 70 on
        // tick 20; the driver ignores it, so 60 and 61 alternate and the export stops at the NEXT 127.
        var playback = Play(XmidiLoopExport.Once, For(0), Note(60, 5), Delay(10), Next(0), Note(61, 5), Delay(10),
            Next(127), Note(Tail, 5), EndOfTrack);

        Assert.Equal(
        [
            "0:text:XMIDI CC116=0", On(0, 60), Off(5, 60), "10:text:XMIDI CC117=0", On(10, 61), Off(15, 61)
        ], Items(playback));
        Assert.Equal(20, playback.EndTick);
        Assert.Equal(XmidiStop.Loop, playback.Stop);
        Assert.Equal(new XmidiLoop(0, 20, 0), playback.RepeatingLoop);
    }

    [Fact]
    public void ANext63_IsIgnored_ButANext64_Jumps()
    {
        // T2b inside FOR 2. NEXT 63: both halves twice, then 70 on tick 40.
        var ignored = Play(XmidiLoopExport.Once, For(2), Note(60, 5), Delay(10), Next(63), Note(61, 5), Delay(10),
            Next(127), Note(Tail, 5), EndOfTrack);
        Assert.Equal(
        [
            On(0, 60), Off(5, 60), On(10, 61), Off(15, 61), On(20, 60), Off(25, 60), On(30, 61), Off(35, 61),
            On(40, Tail), Off(45, Tail)
        ], ChannelMessages(ignored));

        // NEXT 64: 60 twice, 61 once, the NEXT 127 then finds no loop open, and 70 plays on tick 30.
        var jumped = Play(XmidiLoopExport.Once, For(2), Note(60, 5), Delay(10), Next(64), Note(61, 5), Delay(10),
            Next(127), Note(Tail, 5), EndOfTrack);
        Assert.Equal(
            [On(0, 60), Off(5, 60), On(10, 60), Off(15, 60), On(20, 61), Off(25, 61), On(30, Tail), Off(35, Tail)],
            ChannelMessages(jumped));
    }

    [Fact]
    public void Loops_Nest_AndANextClosesTheInnermost()
    {
        // T3: FOR 2 {61, FOR 3 {62}, 63} 70: 61 twice, 62 six times, 63 twice, the tail once.
        var playback = Play(XmidiLoopExport.Once, For(2), Note(61, 5), Delay(10), For(3), Note(62, 5), Delay(10),
            Next(127), Note(63, 5), Delay(10), Next(127), Note(Tail, 5), EndOfTrack);

        Assert.Equal([0L, 50], OnTicks(playback, 61));
        Assert.Equal([10L, 20, 30, 60, 70, 80], OnTicks(playback, 62));
        Assert.Equal([40L, 90], OnTicks(playback, 63));
        Assert.Equal([100L], OnTicks(playback, Tail));
        Assert.Equal(105, playback.EndTick);
    }

    [Fact]
    public void EventsOnTheForsTickAheadOfIt_PlayOnce_AndAPassResumesAfterTheFor()
    {
        // T4: X, FOR 3 and Y on tick 10, Z on 20, NEXT on 30. The jump resumes after the FOR with no time lost: X once,
        // Y on 10, 30, 50, Z on 20, 40, 60. A jump to the FOR's TICK would replay X on 30 and 50.
        var playback = Play(XmidiLoopExport.Once, Delay(10), Note(X, 5), For(3), Note(Y, 5), Delay(10), Note(Z, 5),
            Delay(10), Next(127), Note(Tail, 5), EndOfTrack);

        Assert.Equal([10L], OnTicks(playback, X));
        Assert.Equal([10L, 30, 50], OnTicks(playback, Y));
        Assert.Equal([20L, 40, 60], OnTicks(playback, Z));
        Assert.Equal([70L], OnTicks(playback, Tail));
    }

    [Fact]
    public void AFifthFor_IsDropped()
    {
        // T7: four FOR 0, then a FOR 2 that finds no free slot. The NEXT takes the fourth FOR 0, so it loops forever:
        // three passes play 60 on 0, 10 and 20 and never reach 70 (the FOR 2 honored would give 60 twice, then 70).
        var playback = Play(XmidiLoopExport.ForPasses(3), For(0), For(0), For(0), For(0), For(2), Note(60, 5),
            Delay(10), Next(127), Note(Tail, 5), EndOfTrack);

        Assert.Equal([0L, 10, 20], OnTicks(playback, 60));
        Assert.Empty(OnTicks(playback, Tail));
        Assert.Equal(30, playback.EndTick);

        var summary = Assert.Single(XmidiFile.Parse(Stream(For(0), For(0), For(0), For(0), For(2), Note(60, 5),
            Delay(10), Next(127), EndOfTrack), "F.XMI").Sequences).Summarize("F.XMI");
        Assert.Equal([new XmidiLoop(0, 10, 0)], summary.Loops);
        Assert.Equal(
        [
            new XmidiUnpairedController(0, XmidiSequence.ForController, 2, XmidiUnpairedReason.ForDropped),
            new XmidiUnpairedController(0, XmidiSequence.ForController, 0, XmidiUnpairedReason.ForNeverClosed),
            new XmidiUnpairedController(0, XmidiSequence.ForController, 0, XmidiUnpairedReason.ForNeverClosed),
            new XmidiUnpairedController(0, XmidiSequence.ForController, 0, XmidiUnpairedReason.ForNeverClosed)
        ], summary.UnpairedLoopControllers);
    }

    [Fact]
    public void ANextWithNoForOpen_IsIgnored()
    {
        // T9, VILLAGE.XMI's shape: a NEXT before any FOR does nothing; the FOR 2 after it loops normally.
        var playback = Play(XmidiLoopExport.Once, Next(127), Note(60, 5), For(2), Note(61, 5), Delay(10), Next(127),
            Note(Tail, 5), EndOfTrack);

        Assert.Equal(
        [
            On(0, 60), On(0, 61), Off(5, 60), Off(5, 61), On(10, 61), Off(15, 61), On(20, Tail), Off(25, Tail)
        ], ChannelMessages(playback));
    }

    [Fact]
    public void ANoteLongerThanThePass_IsReleasedAtItsOwnTime()
    {
        // T8: a 30-tick note in a 10-tick body (FOR 3): on 0, 10, 20; off 30, 40, 50, past the end of track on 30.
        var playback = Play(XmidiLoopExport.Once, For(3), Note(60, 30), Delay(10), Next(127), EndOfTrack);

        Assert.Equal([On(0, 60), On(10, 60), On(20, 60), Off(30, 60), Off(40, 60), Off(50, 60)],
            ChannelMessages(playback));
        Assert.Equal(50, playback.EndTick);
    }

    [Fact]
    public void Once_IsTheIntroAndOnePass_EndingAtTheLaterOfTheNextAndTheLastRelease()
    {
        // The NEXT on 30 and everything after it are left out (the tail note); Z, held across the NEXT, is released at
        // its own time, 35, and so are W's 5 ticks: the export ends on 35, not 30.
        var playback = Play(XmidiLoopExport.Once, Shared);

        Assert.Equal(
        [
            On(0, Intro), Off(5, Intro), On(10, X), On(10, Y), Off(15, X), Off(15, Y), On(20, Z), On(30, W), Off(35, Z),
            Off(35, W)
        ], ChannelMessages(playback));
        Assert.Equal(35, playback.EndTick);
        Assert.Equal(30, playback.StopTick);
        Assert.Equal(XmidiStop.Loop, playback.Stop);
        Assert.Equal(new XmidiLoop(10, 30, 0), playback.RepeatingLoop);
    }

    [Fact]
    public void Passes_ShiftEachPassByTheLoopSpan_AndKeepTheSeamOrder()
    {
        // Pass 2 starts after the FOR on tick 30 (= 10 + the 20-tick span): W, the first pass's last event on 30, goes
        // out before Y, the second pass's first. X and the intro play once. The note-offs on 35 go by queue slot: Z
        // (slot 0), W (slot 1), Y (slot 2, taken on 30).
        var playback = Play(XmidiLoopExport.ForPasses(2), Shared);

        Assert.Equal(
        [
            On(0, Intro), Off(5, Intro), On(10, X), On(10, Y), Off(15, X), Off(15, Y), On(20, Z), On(30, W), On(30, Y),
            Off(35, Z), Off(35, W), Off(35, Y), On(40, Z), On(50, W), Off(55, Z), Off(55, W)
        ], ChannelMessages(playback));
        Assert.Equal(55, playback.EndTick);
        Assert.Equal(1, playback.Jumps);
        Assert.Equal(new XmidiLoop(10, 30, 0), playback.RepeatingLoop);
        Assert.Equal(75, Play(XmidiLoopExport.ForPasses(3), Shared).EndTick);
    }

    [Fact]
    public void Markers_PutLoopStartAfterTheFor_AndLoopEndWhereTheNextWas()
    {
        // The loop resumes after the FOR, so loopStart follows X and the FOR on tick 10 (a player looping to the TICK
        // would replay X); loopEnd sits after W on tick 30, before the releases that fall later.
        var playback = Play(XmidiLoopExport.Markers, Shared);

        Assert.Equal(
        [
            On(0, Intro), Off(5, Intro), On(10, X), "10:text:XMIDI CC116=0", "10:marker:loopStart", On(10, Y),
            Off(15, X), Off(15, Y), On(20, Z), On(30, W), "30:marker:loopEnd", Off(35, Z), Off(35, W)
        ], Items(playback));
        Assert.Equal(35, playback.EndTick);
    }

    [Fact]
    public void Stream_PlaysTheStoredStreamOnce_WithForAndNextAsControllers()
    {
        // Nothing jumps; the tail note plays and the end of track on 30 ends it, its notes released on 35.
        var playback = Play(XmidiLoopExport.Stream, Shared);

        Assert.Equal(
        [
            On(0, Intro), Off(5, Intro), On(10, X), "10:B07400", On(10, Y), Off(15, X), Off(15, Y), On(20, Z),
            On(30, W), "30:B0757F", On(30, Tail), Off(35, Z), Off(35, W), Off(35, Tail)
        ], Items(playback));
        Assert.Equal(XmidiStop.EndOfTrack, playback.Stop);
        Assert.Equal(35, playback.EndTick);
    }

    [Fact]
    public void AStreamWithoutALoop_PlaysToItsEndOfTrack()
    {
        // Arena's twelve jingles: no loop, so the export is the whole stream, ending on its end of track.
        var playback = Play(XmidiLoopExport.Once, Note(60, 5), Delay(20), EndOfTrack);

        Assert.Equal([On(0, 60), Off(5, 60)], ChannelMessages(playback));
        Assert.Equal(20, playback.EndTick);
        Assert.Equal(XmidiStop.EndOfTrack, playback.Stop);
        Assert.Null(playback.RepeatingLoop);
    }

    [Fact]
    public void TheEndOfTrack_ResetsSustainAndVoiceProtectionLeftOn()
    {
        // 0x0857 on FF 2F: CC 64 = 0 on each channel whose last CC 64 was 64 or more, CC 112 = 0 likewise, channel by
        // channel. Channel 2's sustain of 63 is off already.
        var playback = Play(XmidiLoopExport.Once, [0xB0, 64, 127], [0xB1, 64, 64], [0xB2, 64, 63], [0xB1, 112, 64],
            [0xB3, 112, 100], Note(60, 5), Delay(10), EndOfTrack);

        Assert.Equal(
        [
            "0:B0407F", "0:B14040", "0:B2403F", "0:B17040", "0:B37064", On(0, 60), Off(5, 60), "10:B04000",
            "10:B14000", "10:B17000", "10:B37000"
        ], Items(playback));
    }

    [Fact]
    public void TheDriversOwnControllers_BecomeText_AndNeverReachTheFile()
    {
        // 110, 111, 115, 118 and 119 are consumed like FOR and NEXT (their effects are not modeled); 112 is sent.
        var playback = Play(XmidiLoopExport.Once, [0xB0, 110, 0], [0xB0, 111, 0], [0xB0, 115, 0], [0xB0, 118, 0],
            [0xB0, 119, 0], [0xB0, 112, 0], EndOfTrack);

        Assert.Equal(
        [
            "0:text:XMIDI CC110=0", "0:text:XMIDI CC111=0", "0:text:XMIDI CC115=0", "0:text:XMIDI CC118=0",
            "0:text:XMIDI CC119=0", "0:B07000"
        ], Items(playback));
        Assert.True(XmidiPlayer.IsDriverController(116));
        Assert.False(XmidiPlayer.IsDriverController(112));
    }

    [Fact]
    public void Summarize_ReadsTheStoredStream_TheLoopAndTheOnceThroughEnd()
    {
        var summary = Assert.Single(XmidiFile.Parse(Stream(Shared), "S.XMI").Sequences).Summarize("S.XMI");

        Assert.Equal(6, summary.NoteCount);
        Assert.Equal(35, summary.LengthTicks);
        Assert.Equal(35, summary.NotesEndTick);
        Assert.Equal([new XmidiLoop(10, 30, 0)], summary.Loops);
        Assert.Empty(summary.UnpairedLoopControllers);
        Assert.Equal(35, summary.OnceThroughTicks);
        Assert.Equal(35 / 120.0, summary.OnceThroughSeconds, 9);
        Assert.Equal(XmidiStop.Loop, summary.OnceThroughStop);
        Assert.Equal(new XmidiLoop(10, 30, 0), summary.RepeatingLoop);
    }

    [Theory]
    [InlineData(null, "once")]
    [InlineData("", "once")]
    [InlineData("once", "once")]
    [InlineData("ONCE", "once")]
    [InlineData(" markers ", "markers")]
    [InlineData("Stream", "stream")]
    [InlineData("passes:1", "once")]
    [InlineData("passes:3", "passes:3")]
    [InlineData("PASSES:1000", "passes:1000")]
    public void LoopExport_ParsesEveryChoice(string? text, string expected)
    {
        Assert.Equal(expected, XmidiLoopExport.Parse(text).ToString());
        Assert.Equal(XmidiLoopExport.Parse(expected), XmidiLoopExport.Parse(text));
    }

    [Theory]
    [InlineData("twice")]
    [InlineData("passes:0")]
    [InlineData("passes:1001")]
    [InlineData("passes:")]
    [InlineData("passes:-2")]
    [InlineData("passes:2.5")]
    public void LoopExport_RefusesAnythingElse(string text)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => XmidiLoopExport.Parse(text));
        Assert.Contains("passes:K", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LoopExport_PassCountsAndDescriptions()
    {
        Assert.Equal(3, XmidiLoopExport.ForPasses(3).Passes);
        Assert.Equal(XmidiLoopMode.Passes, XmidiLoopExport.ForPasses(3).Mode);
        Assert.Same(XmidiLoopExport.Once, XmidiLoopExport.ForPasses(1));
        Assert.Equal(1, XmidiLoopExport.Markers.Passes);
        Assert.Throws<ArgumentOutOfRangeException>(() => XmidiLoopExport.ForPasses(0));
        Assert.Equal("loop: once through", XmidiLoopExport.Once.Describe());
        Assert.Equal("loop: 3 passes", XmidiLoopExport.ForPasses(3).Describe());
        Assert.Equal("loop: once through, with loopStart and loopEnd markers", XmidiLoopExport.Markers.Describe());
        Assert.Equal("loop: the stored stream, FOR and NEXT kept as controllers", XmidiLoopExport.Stream.Describe());
    }

    [Fact]
    public void FullNoteQueue_ReusesSlotZeroWithoutReleasingItsOldNote()
    {
        var parts = Enumerable.Range(0, 33).Select(static note => Note(note, 10))
            .Append(Delay(11)).Append(EndOfTrack).ToArray();
        var playback = Play(XmidiLoopExport.Once, parts);

        Assert.Equal(1, playback.QueueOverflows);
        Assert.Equal(65, ChannelMessages(playback).Length);
        Assert.DoesNotContain(Off(10, 0), ChannelMessages(playback));
        Assert.Equal(Enumerable.Range(1, 31).Prepend(32), playback.Items
            .Where(static item => item.Bytes[0] == 0x80).Select(static item => (int)item.Bytes[1]));
    }

    [Theory]
    [InlineData("90")]
    [InlineData("903C64")]
    [InlineData("903C6480")]
    [InlineData("903C648080808000")]
    [InlineData("90FF6401")]
    [InlineData("B007FF")]
    [InlineData("F001")]
    [InlineData("F780")]
    [InlineData("FF")]
    [InlineData("FF01")]
    [InlineData("FF0180")]
    [InlineData("FF010241")]
    [InlineData("FF2F0100")]
    [InlineData("FF8000")]
    [InlineData("F10000")]
    public void TruncatedOrInvalidEvents_AreRejectedBeforePlayback(string hex)
    {
        var sequence = new XmidiSequence(System.Convert.FromHexString(hex));
        Assert.Throws<InvalidDataException>(() => sequence.ReadEvents("BAD.XMI"));
    }

    [Theory]
    [InlineData(4)] // FORM XDIR length
    [InlineData(26)] // CAT length
    [InlineData(38)] // FORM XMID length
    [InlineData(50)] // EVNT length
    public void UnsignedContainerLengths_AreRejectedWithoutArithmeticOverflow(int offset)
    {
        var bytes = Stream(EndOfTrack);
        bytes.AsSpan(offset, 4).Fill(0xFF);
        Assert.Throws<InvalidDataException>(() => XmidiFile.Parse(bytes, "BAD.XMI"));
    }

    [Fact]
    public void LoopExpansion_RefusesOversizedOutputBeforeBuildingTheMidiBody()
    {
        // Four small counted loops would otherwise expand a 64 KiB meta many millions of times.
        // The byte limit fires after about 512 events, without allocating the expanded SMF body.
        byte[] largeMeta = [0xFF, 0x01, 0x84, 0x80, 0x00, .. new byte[65_536]];
        var file = XmidiFile.Parse(Stream(For(127), For(127), For(127), For(127), largeMeta,
            Next(127), Next(127), Next(127), Next(127), EndOfTrack), "BOUNDED.XMI");

        var error = Assert.Throws<NotSupportedException>(() => file.ToStandardMidi());
        Assert.Contains("bounded output limit", error.Message, StringComparison.Ordinal);
    }
}
