using System.Text;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     The shared format 0 writer's framing, ordering and VLQ rules, plus an XMIDI conversion whose clock,
///     channel ordering and SysEx payload are hand-pinned. The retail sibling checks 177 serialized schedules
///     against independently verified driver predictions; the old pre-refactor byte pins are superseded.
/// </summary>
public sealed class StandardMidiWriterTests
{
    private static readonly string[] ExpectedXmidiMessages =
    [
        "0:903C64", "60:803C00", "60:904064", "60:F0027E7F", "60:B00764", "60:C005", "180:804000"
    ];
    [Fact]
    public void EncodeVariableLength_SevenBitsPerByte_MostSignificantFirst()
    {
        Assert.Equal([0x00], StandardMidiWriter.EncodeVariableLength(0));
        Assert.Equal([0x7F], StandardMidiWriter.EncodeVariableLength(127));
        Assert.Equal([0x81, 0x00], StandardMidiWriter.EncodeVariableLength(128));
        Assert.Equal([0xFF, 0x7F], StandardMidiWriter.EncodeVariableLength(16_383));
        Assert.Equal([0x81, 0x80, 0x00], StandardMidiWriter.EncodeVariableLength(16_384));
        Assert.Equal([0xFF, 0xFF, 0xFF, 0x7F], StandardMidiWriter.EncodeVariableLength(0x0FFF_FFFF));
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardMidiWriter.EncodeVariableLength(-1));

        // XmidiFileTests still reaches the encoding through XmidiSequence, which forwards here: 200 = 1 x 128 + 72.
        Assert.Equal([0x81, 0x48], XmidiSequence.EncodeVariableLength(200));
    }

    [Fact]
    public void BuildTrackBody_WritesDeltasThenTheEndOfTrackAtItsTick()
    {
        var body = StandardMidiWriter.BuildTrackBody([(0L, [0x90, 0x3C, 0x64]), (10L, [0x90, 0x3C, 0x00])], 12);

        Assert.Equal([0x00, 0x90, 0x3C, 0x64, 0x0A, 0x90, 0x3C, 0x00, 0x02, 0xFF, 0x2F, 0x00], body);
    }

    [Fact]
    public void BuildTrackBody_RefusesEventsOutOfOrder_AndAnEndBeforeTheLastEvent()
    {
        Assert.Throws<ArgumentException>(() =>
            StandardMidiWriter.BuildTrackBody([(10L, [0x90, 0x3C, 0x64]), (9L, [0x90, 0x3C, 0x00])], 20));
        Assert.Throws<ArgumentException>(() => StandardMidiWriter.BuildTrackBody([(10L, [0x90, 0x3C, 0x64])], 9));

        // Equal ticks are in order.
        Assert.Equal(10, StandardMidiWriter.BuildTrackBody([(5L, [0xC0, 0x01]), (5L, [0xC0, 0x02])], 5).Count);
    }

    [Fact]
    public void WriteFormat0_WritesTheHeaderAndOneTrackChunk()
    {
        var midi = StandardMidiWriter.WriteFormat0(60, [0x00, 0xFF, 0x2F, 0x00]);

        Assert.Equal(
        [
            0x4D, 0x54, 0x68, 0x64, 0x00, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00, 0x01, 0x00, 0x3C,
            0x4D, 0x54, 0x72, 0x6B, 0x00, 0x00, 0x00, 0x04, 0x00, 0xFF, 0x2F, 0x00
        ], midi);
        Assert.Throws<ArgumentOutOfRangeException>(() => StandardMidiWriter.WriteFormat0(0, []));
    }

    [Fact]
    public void XmidiConversion_WritesFixedClockChannelOrderAndSysexThroughTheSharedWriter()
    {
        // Source tempos become text; same-tick releases precede events, at release velocity zero.
        byte[] events =
        [
            0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20, 0x90, 0x3C, 0x64, 0x3C, 0x3C, 0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40,
            0x90, 0x40, 0x64, 0x78, 0xF0, 0x02, 0x7E, 0x7F, 0xB0, 0x07, 0x64, 0xC0, 0x05, 0xFF, 0x2F, 0x00
        ];
        var form = Chunk("FORM", [.. "XMID"u8, .. Chunk("EVNT", events)]);
        byte[] container = [.. Chunk("FORM", [.. "XDIR"u8, .. Chunk("INFO", [1, 0])]), .. Chunk("CAT ", [.. "XMID"u8, .. form])];

        var midi = XmidiFile.Parse(container, "PIN.XMI").ToStandardMidi();

        var track = XmidiTestFiles.ReadTrack(midi);
        Assert.Equal(ExpectedXmidiMessages, track.Where(static e => e.Event[0] != 0xFF)
            .Select(static e => XmidiTestFiles.Describe(e.Tick, e.Event)));
        Assert.Equal(new byte[] { 0xFF, 0x51, 3, 7, 0xA1, 0x20 },
            Assert.Single(track, static e => e.Event is [0xFF, 0x51, ..]).Event);
        Assert.Equal(180, track[^1].Tick);
        Assert.Equal(new byte[] { 0xFF, 0x2F, 0 }, track[^1].Event);
    }

    private static byte[] Chunk(string tag, byte[] body)
    {
        return
        [
            .. Encoding.ASCII.GetBytes(tag),
            (byte)(body.Length >> 24), (byte)(body.Length >> 16), (byte)(body.Length >> 8), (byte)body.Length,
            .. body, .. new byte[body.Length & 1]
        ];
    }
}
