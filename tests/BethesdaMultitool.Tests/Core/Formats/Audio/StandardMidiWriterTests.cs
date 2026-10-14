using System.Text;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     The shared format 0 writer, and the proof that moving XMIDI onto it changed no byte: a synthetic XMIDI
///     conversion pinned to the bytes the converter wrote before the refactor (computed by the staged package's
///     line-for-line mirror of it, receipts/xmi_pin.txt). The 33 Arena .XMI files are pinned the same way in
///     <see cref="StandardMidiWriterArenaRetailTests" /> (Bucket B).
/// </summary>
public sealed class StandardMidiWriterTests
{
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
    public void XmidiConversion_IsTheWritersOwnBytesBeforeTheRefactor()
    {
        // Two tempos, two notes (one releasing on the tick of the second tempo), a SysEx, a controller and a
        // program change. The release velocity 64, the release ahead of the same-tick tempo (it was queued first)
        // and the closing 00 FF 2F 00 on the last event's tick are all the old writer's.
        byte[] events =
        [
            0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20, 0x90, 0x3C, 0x64, 0x3C, 0x3C, 0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40,
            0x90, 0x40, 0x64, 0x78, 0xF0, 0x02, 0x7E, 0x7F, 0xB0, 0x07, 0x64, 0xC0, 0x05, 0xFF, 0x2F, 0x00
        ];
        var form = Chunk("FORM", [.. "XMID"u8, .. Chunk("EVNT", events)]);
        byte[] container = [.. Chunk("FORM", [.. "XDIR"u8, .. Chunk("INFO", [1, 0])]), .. Chunk("CAT ", [.. "XMID"u8, .. form])];

        var midi = XmidiFile.Parse(container, "PIN.XMI").ToStandardMidi();

        Assert.Equal(
        [
            0x4D, 0x54, 0x68, 0x64, 0x00, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00, 0x01, 0x00, 0x3C, 0x4D, 0x54, 0x72, 0x6B,
            0x00, 0x00, 0x00, 0x2E, 0x00, 0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20, 0x00, 0x90, 0x3C, 0x64, 0x3C, 0x80, 0x3C,
            0x40, 0x00, 0xFF, 0x51, 0x03, 0x0F, 0x42, 0x40, 0x00, 0x90, 0x40, 0x64, 0x00, 0xF0, 0x02, 0x7E, 0x7F, 0x00,
            0xB0, 0x07, 0x64, 0x00, 0xC0, 0x05, 0x78, 0x80, 0x40, 0x40, 0x00, 0xFF, 0x2F, 0x00
        ], midi);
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
}
