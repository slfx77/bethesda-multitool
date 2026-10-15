using System.Text;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Synthetic vectors for XMIDI → SMF conversion, shaped after Arena's retail corpus measured
///     2026-09-06. The three facts easiest to get wrong are pinned outright: a delay is an ADDITIVE
///     RUN rather than a variable-length quantity, a NOTE ON carries its own duration and no
///     NOTE OFF exists to copy, and the source's tempo events must survive.
/// </summary>
public sealed class XmidiFileTests
{
    /// <summary>Wraps an EVNT payload in the container Arena ships: FORM XDIR + CAT XMID + FORM XMID.</summary>
    private static byte[] Container(params byte[] events)
    {
        return Assemble(null, events);
    }

    /// <summary>The same container with a TIMB chunk ahead of the EVNT, as every shipped file has.</summary>
    private static byte[] ContainerWithTimbres(byte[] timbres, params byte[] events)
    {
        return Assemble(timbres, events);
    }

    private static byte[] Assemble(byte[]? timbres, byte[] events)
    {
        var evnt = Chunk("EVNT", events);
        byte[] form;
        if (timbres is null)
        {
            form = [.. "XMID"u8, .. evnt];
        }
        else
        {
            form = [.. "XMID"u8, .. Chunk("TIMB", timbres), .. evnt];
        }

        var xmidForm = Chunk("FORM", form);
        var cat = Chunk("CAT ", [.. "XMID"u8, .. xmidForm]);
        var dir = Chunk("FORM", [.. "XDIR"u8, .. Chunk("INFO", [1, 0])]);
        return [.. dir, .. cat];
    }

    private static byte[] Chunk(string tag, byte[] body)
    {
        return
        [
            .. Encoding.ASCII.GetBytes(tag),
            (byte)(body.Length >> 24), (byte)(body.Length >> 16), (byte)(body.Length >> 8), (byte)body.Length,
            .. body
        ];
    }

    /// <summary>Splits an SMF into (delta, eventBytes) pairs, so assertions read in musical terms.</summary>
    private static List<(int Delta, byte[] Event)> ReadTrack(byte[] midi)
    {
        var events = new List<(int, byte[])>();
        var i = 22;
        while (i < midi.Length)
        {
            var delta = 0;
            while (true)
            {
                var b = midi[i++];
                delta = (delta << 7) | (b & 0x7F);
                if ((b & 0x80) == 0)
                {
                    break;
                }
            }

            var status = midi[i];
            if (status == 0xFF)
            {
                var type = midi[i + 1];
                var length = midi[i + 2];
                events.Add((delta, midi[i..(i + 3 + length)]));
                i += 3 + length;
                if (type == 0x2F)
                {
                    break;
                }
            }
            else
            {
                var size = (status & 0xF0) is 0xC0 or 0xD0 ? 2 : 3;
                events.Add((delta, midi[i..(i + size)]));
                i += size;
            }
        }

        return events;
    }

    [Fact]
    public void Parse_ReadsTheContainerAndItsSequence()
    {
        var file = XmidiFile.Parse(Container(0xFF, 0x2F, 0x00), "TEST.XMI");

        Assert.Equal("TEST.XMI", file.Name);
        Assert.Single(file.Sequences);
    }

    [Fact]
    public void Parse_RejectsBytesThatAreNotXmidi()
    {
        Assert.Throws<InvalidDataException>(() => XmidiFile.Parse("NOTXMIDI...."u8.ToArray(), "BAD.XMI"));
    }

    [Fact]
    public void ToStandardMidi_WritesAFormatZeroHeaderAtSixtyTicksPerQuarter()
    {
        var midi = XmidiFile.Parse(Container(0xFF, 0x2F, 0x00), "T.XMI").ToStandardMidi();

        Assert.Equal("MThd"u8.ToArray(), midi[..4]);
        Assert.Equal(0, (midi[8] << 8) | midi[9]); // format 0
        Assert.Equal(1, (midi[10] << 8) | midi[11]); // one track
        Assert.Equal(XmidiFile.TicksPerQuarterNote, (midi[12] << 8) | midi[13]);
        Assert.Equal("MTrk"u8.ToArray(), midi[14..18]);

        // The declared track length must match the bytes that actually follow.
        var declared = (midi[18] << 24) | (midi[19] << 16) | (midi[20] << 8) | midi[21];
        Assert.Equal(midi.Length - 22, declared);
    }

    [Fact]
    public void ToStandardMidi_TurnsANoteOnDurationIntoANoteOff()
    {
        // NOTE ON ch0, note 60, velocity 100, duration 48 — XMIDI carries NO note-off at all.
        var midi = XmidiFile.Parse(Container(0x90, 60, 100, 48, 0xFF, 0x2F, 0x00), "N.XMI").ToStandardMidi();
        var events = ReadTrack(midi);

        Assert.Equal([0x90, 60, 100], events[0].Event);
        Assert.Equal(0, events[0].Delta);

        // The release lands 48 ticks later, on the matching channel.
        Assert.Equal([0x80, 60, XmidiSequence.ReleaseVelocity], events[1].Event);
        Assert.Equal(48, events[1].Delta);
    }

    [Fact]
    public void ToStandardMidi_TreatsADelayRunAsAdditiveNotVariableLength()
    {
        // ⚠ THE trap. Two 0x7F bytes mean 127+127 = 254 ticks. Read as a variable-length quantity
        // they would be a continuation pair meaning 16,383 — a 64x error that still "works".
        var midi = XmidiFile.Parse(
            Container(0x7F, 0x7F, 0x90, 60, 100, 1, 0xFF, 0x2F, 0x00), "D.XMI").ToStandardMidi();

        Assert.Equal(254, ReadTrack(midi)[0].Delta);
    }

    [Fact]
    public void ToStandardMidi_PreservesSourceTempoEvents()
    {
        // ⚠ The common advice — XMIDI is fixed 120 Hz, so drop tempo — would flatten a
        // tempo-mapped piece. Arena's corpus carries 209 tempo events from 30 to 240 BPM.
        var midi = XmidiFile.Parse(
            Container(0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20, 0xFF, 0x2F, 0x00), "T.XMI").ToStandardMidi();

        var tempo = ReadTrack(midi).First(e => e.Event[0] == 0xFF && e.Event[1] == 0x51);
        Assert.Equal([0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20], tempo.Event);
    }

    [Fact]
    public void ToStandardMidi_EmitsExactlyOneEndOfTrack()
    {
        // Regression: the source's own end-of-track was once emitted as an ordinary event AND a
        // second appended, because the meta TYPE was read at the wrong index.
        var midi = XmidiFile.Parse(Container(0x90, 60, 100, 4, 0xFF, 0x2F, 0x00), "E.XMI").ToStandardMidi();

        var endings = ReadTrack(midi).Count(e => e.Event[0] == 0xFF && e.Event[1] == 0x2F);
        Assert.Equal(1, endings);
    }

    [Fact]
    public void ToStandardMidi_OrdersOverlappingNotesByTime()
    {
        // Two notes started together with different durations must release in duration order.
        var midi = XmidiFile.Parse(
            Container(0x90, 60, 100, 100, 0x90, 64, 100, 10, 0xFF, 0x2F, 0x00), "O.XMI").ToStandardMidi();
        var events = ReadTrack(midi);

        var offs = events.Where(e => (e.Event[0] & 0xF0) == 0x80).Select(e => e.Event[1]).ToList();
        Assert.Equal([64, 60], offs);
    }

    [Fact]
    public void Parse_ReadsTheTimbreCount()
    {
        var file = XmidiFile.Parse(ContainerWithTimbres([3, 0, 0, 0, 1, 0, 48, 1], 0xFF, 0x2F, 0x00), "T.XMI");
        Assert.Equal(3, Assert.Single(file.Sequences).TimbreCount);

        // Without a TIMB chunk there is no count to report, which is not a count of zero.
        var bare = XmidiFile.Parse(Container(0xFF, 0x2F, 0x00), "N.XMI");
        Assert.Null(Assert.Single(bare.Sequences).TimbreCount);
    }

    [Fact]
    public void Parse_RejectsATimbreChunkThatDoesNotTile()
    {
        // Three entries declared and two present: 6 bytes where 2 + 2 x 3 = 8 are needed. All 175 shipped
        // TIMB chunks tile exactly, so a count read off this one would be a guess.
        Assert.Throws<InvalidDataException>(() =>
            XmidiFile.Parse(ContainerWithTimbres([3, 0, 0, 0, 1, 0], 0xFF, 0x2F, 0x00), "T.XMI"));
    }

    [Fact]
    public void Summarize_ReadsNotesTemposAndTheTempoMappedDuration()
    {
        // Tempo 500,000 us per quarter (120 BPM) at tick 0; a note held 60 ticks; a 60-tick rest; tempo
        // 1,000,000 (60 BPM); a note held 120 ticks, so the last release lands on tick 180.
        var file = XmidiFile.Parse(Container(
            0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20,
            0x90, 60, 100, 60,
            60,
            0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40,
            0x90, 64, 100, 120,
            0xFF, 0x2F, 0x00), "S.XMI");

        var summary = Assert.Single(file.Sequences).Summarize(file.Name);

        Assert.Equal(2, summary.NoteCount);
        Assert.Equal(new (long, int)[] { (0, 500_000), (60, 1_000_000) }, summary.Tempos);
        Assert.Equal(180, summary.LengthTicks);

        // 60 ticks at 120 BPM (0.5 s), then 120 ticks at 60 BPM (2 s). A fixed 120 BPM would give 1.5 s, a
        // fixed 60 BPM 3 s, and a length that stopped at the last NOTE ON (tick 60) 0.5 s.
        Assert.Equal(2.5, summary.DurationSeconds, 9);
    }

    [Fact]
    public void Summarize_WithoutTempoEvents_RunsAtTheDefault120Bpm()
    {
        var file = XmidiFile.Parse(Container(0x90, 60, 100, 120, 0xFF, 0x2F, 0x00), "D.XMI");

        var summary = Assert.Single(file.Sequences).Summarize(file.Name);

        Assert.Empty(summary.Tempos);
        Assert.Equal(120, summary.LengthTicks);
        Assert.Equal(1.0, summary.DurationSeconds, 9);
    }

    [Fact]
    public void Summarize_LengthIsTheConvertedTracksLength()
    {
        // Note 60 from tick 0 for 100 ticks; an additive 254-tick rest; note 64 from tick 254 for 10 ticks.
        // The summary describes the file decode writes, so its length is where that track ends: 264.
        var file = XmidiFile.Parse(
            Container(0x90, 60, 100, 100, 0x7F, 0x7F, 0x90, 64, 100, 10, 0xFF, 0x2F, 0x00), "L.XMI");

        var summary = file.Sequences[0].Summarize(file.Name);

        Assert.Equal(2, summary.NoteCount);
        Assert.Equal(264, summary.LengthTicks);
        Assert.Equal(264, ReadTrack(file.ToStandardMidi()).Sum(e => e.Delta));
    }

    [Fact]
    public void EncodeVariableLength_MatchesTheMidiSpecForMultiByteValues()
    {
        Assert.Equal([0x00], XmidiSequence.EncodeVariableLength(0));
        Assert.Equal([0x7F], XmidiSequence.EncodeVariableLength(127));
        Assert.Equal([0x81, 0x00], XmidiSequence.EncodeVariableLength(128));
        Assert.Equal([0xFF, 0x7F], XmidiSequence.EncodeVariableLength(16383));
    }

    [Fact]
    public void IsXmidiFileName_CoversBothArrangements()
    {
        // .XMI is the General-MIDI arrangement, .XFM the FM-synth one — same track, both shipped.
        Assert.True(XmidiFile.IsXmidiFileName("COMBAT.XMI"));
        Assert.True(XmidiFile.IsXmidiFileName("combat.xfm"));
        Assert.False(XmidiFile.IsXmidiFileName("SOUND.VOC"));
    }

    [Fact]
    public void Summarize_NotesEnd_SeparatesTheLastNoteFromATrailingRest()
    {
        // SUNNYDAY.XMI in miniature: a note held 60 ticks, then a 508-tick rest and one controller (CC 123). The
        // converted track runs to that controller, 508 ticks, but the music stops when the note does, on tick 60.
        // Neither the length (508) nor the last NOTE ON (tick 0) is where the notes end.
        var file = XmidiFile.Parse(
            Container(0x90, 60, 100, 60, 0x7F, 0x7F, 0x7F, 0x7F, 0xB0, 0x7B, 0x00, 0xFF, 0x2F, 0x00), "R.XMI");

        var summary = Assert.Single(file.Sequences).Summarize(file.Name);

        Assert.Equal(508, summary.LengthTicks);
        Assert.Equal(508 / 120.0, summary.DurationSeconds, 9);
        Assert.Equal(60, summary.NotesEndTick);
        Assert.Equal(0.5, summary.NotesEndSeconds ?? double.NaN, 9);
        Assert.Empty(summary.Loops);
        Assert.Equal(0, summary.UnmatchedLoopControllers);
    }

    [Fact]
    public void Summarize_WithoutNotes_HasNoNotesEnd()
    {
        var summary = Assert.Single(XmidiFile.Parse(Container(0x3C, 0xB0, 0x7B, 0x00, 0xFF, 0x2F, 0x00), "Q.XMI")
            .Sequences).Summarize("Q.XMI");

        Assert.Equal(60, summary.LengthTicks);
        Assert.Null(summary.NotesEndTick);
        Assert.Null(summary.NotesEndSeconds);
    }

    [Fact]
    public void Summarize_ReadsTheForNextLoop_ThroughTheTempoMap()
    {
        // SUNNYDAY.XMI's shape: FOR (CC 116, count 0) at tick 30, a note to tick 80, a tempo change to 60 BPM at tick
        // 60, NEXT (CC 117 = 127) at tick 90, then a 254-tick rest and a CC 91. The loop runs 0.25 s to 1.0 s: 60 ticks
        // at 120 BPM, then 30 at 60 BPM (120 BPM throughout would end it at 0.75 s).
        var file = XmidiFile.Parse(Container(
            0x1E, 0xBF, 0x74, 0x00,
            0x90, 60, 100, 50,
            0x1E, 0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40,
            0x1E, 0xBF, 0x75, 0x7F,
            0x7F, 0x7F, 0xB5, 0x5B, 0x4C,
            0xFF, 0x2F, 0x00), "S.XMI");

        var summary = Assert.Single(file.Sequences).Summarize(file.Name);

        var loop = Assert.Single(summary.Loops);
        Assert.Equal((30L, 90L, 0), (loop.StartTick, loop.EndTick, loop.Count));
        Assert.Equal(0.25, loop.StartSeconds, 9);
        Assert.Equal(1.0, loop.EndSeconds, 9);
        Assert.Equal(80, summary.NotesEndTick);
        Assert.Equal(0.5 + 20 / 60.0, summary.NotesEndSeconds ?? double.NaN, 9);
        Assert.Equal(344, summary.LengthTicks);
        Assert.Equal(0.5 + 284 / 60.0, summary.DurationSeconds, 9);
        Assert.Equal(0, summary.UnmatchedLoopControllers);
    }

    [Fact]
    public void Summarize_PairsForAndNextInStreamOrder()
    {
        // VILLAGE.XMI's shape: a NEXT, then a FOR, on the same tick. The NEXT closes nothing and the FOR is never
        // closed, so there is no loop and two controllers pair with nothing.
        var village = Assert.Single(XmidiFile.Parse(
                Container(0x25, 0xBF, 0x75, 0x7F, 0xBF, 0x74, 0x00, 0x90, 60, 100, 10, 0xFF, 0x2F, 0x00), "V.XMI")
            .Sequences).Summarize("V.XMI");
        Assert.Empty(village.Loops);
        Assert.Equal(2, village.UnmatchedLoopControllers);

        // A BREAK (CC 117 below 64) closes its FOR without a loop.
        var broken = Assert.Single(XmidiFile.Parse(
                Container(0xBF, 0x74, 0x00, 0x90, 60, 100, 10, 0x0A, 0xBF, 0x75, 0x00, 0xFF, 0x2F, 0x00), "B.XMI")
            .Sequences).Summarize("B.XMI");
        Assert.Empty(broken.Loops);
        Assert.Equal(0, broken.UnmatchedLoopControllers);

        // Nested loops close inner first: FOR count 2 at 0, FOR at 5, NEXT at 10 (the inner), NEXT at 20 (the outer).
        var nested = Assert.Single(XmidiFile.Parse(
                Container(0xBF, 0x74, 0x02, 0x05, 0xBF, 0x74, 0x00, 0x05, 0xBF, 0x75, 0x7F, 0x0A, 0xBF, 0x75, 0x7F,
                    0xFF, 0x2F, 0x00), "N.XMI")
            .Sequences).Summarize("N.XMI");
        Assert.Equal([(5L, 10L, 0), (0L, 20L, 2)], nested.Loops.Select(static l => (l.StartTick, l.EndTick, l.Count)));
    }
}