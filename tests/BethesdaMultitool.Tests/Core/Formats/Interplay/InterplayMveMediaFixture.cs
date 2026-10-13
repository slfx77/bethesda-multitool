// ORIGINAL CLEAN-ROOM TEST FIXTURE for the ORIGINAL CLEAN-ROOM Interplay MVE decoder, laid down from the container and
// opcode layout InterplayMveFile and InterplayMveDecoder document. NO FFmpeg- or libav-derived code or other
// third-party MVE implementation was consulted.

using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Interplay;

/// <summary>
///     Builds tiny Interplay MVE movies: a 16x8 buffer (two 8x8 blocks) whose frames are fill blocks (encoding 14) in
///     palette indices 1 to 3, a timer, and optional 8-bit mono audio at 1,000 Hz shaped like retail: a preroll chunk
///     before the first display, start-audio (0x04) just before each display, one audio frame per display chunk.
/// </summary>
/// <remarks>
///     The palette's 6-bit entries 1, 2 and 3 are (63, 0, 0), (0, 63, 0) and (0, 0, 32), which the VGA promotion
///     (v &lt;&lt; 2) | (v &gt;&gt; 4) shows as (255, 0, 0), (0, 255, 0) and (0, 0, 130).
/// </remarks>
internal static class InterplayMveMediaFixture
{
    /// <summary>Opcode: init audio buffers.</summary>
    internal const byte AudioInit = 0x03;

    /// <summary>Opcode: create timer.</summary>
    internal const byte Timer = 0x02;

    /// <summary>Opcode: set palette.</summary>
    internal const byte Palette = 0x0C;

    /// <summary>Opcode: send the buffer to the screen.</summary>
    internal const byte Display = 0x07;

    // The 18-character signature, then the eight bytes every retail header carries after it.
    private static readonly byte[] Signature =
        [.. Encoding.ASCII.GetBytes("Interplay MVE File"), 0x1A, 0x00, 0x1A, 0x00, 0x00, 0x01, 0x33, 0x11];

    // Six-bit entries 0 to 3: black, red, green, dark blue.
    private static readonly byte[] PaletteEntries = [0, 0, 0, 63, 0, 0, 0, 63, 0, 0, 0, 32];

    // One map byte for the one pair of blocks: encoding 14 (fill) in both nibbles.
    private static readonly byte[] FillBothBlocks = [0xEE];

    /// <summary>Builds the movie from its chunks, each a list of opcodes, and the end-of-stream opcode.</summary>
    /// <param name="chunks">The chunks in file order.</param>
    /// <returns>The whole file.</returns>
    internal static byte[] Movie(params byte[][][] chunks)
    {
        var file = new List<byte>(Signature);
        foreach (var opcodes in chunks)
        {
            var payload = opcodes.SelectMany(opcode => opcode).ToArray();
            file.AddRange(U16((ushort)payload.Length));
            file.AddRange(U16(3));
            file.AddRange(payload);
        }

        file.AddRange(U16(4));
        file.AddRange(U16(5));
        file.AddRange(Opcode(0x00, 0));
        return [.. file];
    }

    /// <summary>The retail-shaped movie: preroll, three displays (two decodes, the third repeating the second).</summary>
    /// <param name="timerRate">The timer's rate word.</param>
    /// <param name="secondTimerRate">A second timer opcode's rate in the first display chunk, or null for none.</param>
    /// <param name="audio">Whether to declare and carry audio.</param>
    /// <param name="secondAudioInit">Whether a second audio-init opcode follows the first display.</param>
    /// <param name="paletteBeforeRepeat">Whether a palette opcode lands between the last decode and its repeat.</param>
    /// <param name="displays">Whether the display chunks send the buffer to the screen.</param>
    /// <returns>The whole file.</returns>
    internal static byte[] Standard(uint timerRate = 1000, uint? secondTimerRate = null, bool audio = true,
        bool secondAudioInit = false, bool paletteBeforeRepeat = false, bool displays = true)
    {
        var chunks = new List<byte[][]>
        {
            new[] { Opcode(0x05, 0, U16(2), U16(1)), PaletteOpcode(), Opcode(0x01, 0) }
        };
        if (audio)
        {
            chunks.Add([Opcode(AudioInit, 1, U16(0), U16(0), U16(1000), U32(100)), Opcode(0x01, 0)]);
            chunks.Add([AudioFrame(0, 0xC0), Opcode(0x01, 0)]);
        }

        var first = new List<byte[]> { Opcode(Timer, 0, U32(timerRate), U16(100)) };
        if (secondTimerRate is { } rate)
        {
            first.Add(Opcode(Timer, 0, U32(rate), U16(100)));
        }

        first.AddRange(DisplayChunk(audio, 1, 0x40, 0, 1, 2, displays));
        chunks.Add([.. first]);
        if (secondAudioInit)
        {
            chunks.Add([Opcode(AudioInit, 1, U16(0), U16(0), U16(1000), U32(100)), Opcode(0x01, 0)]);
        }

        chunks.Add([.. DisplayChunk(audio, 2, 0x80, 1, 3, 1, displays)]);
        var repeat = new List<byte[]>();
        if (paletteBeforeRepeat)
        {
            repeat.Add(PaletteOpcode());
        }

        if (audio)
        {
            repeat.Add(AudioFrame(3, 0xC0));
        }

        repeat.Add(Opcode(0x04, 0));
        if (displays)
        {
            repeat.Add(Opcode(Display, 0, U16(0), U16(0)));
        }

        repeat.Add(Opcode(0x01, 0));
        chunks.Add([.. repeat]);
        return Movie([.. chunks]);
    }

    /// <summary>One opcode: u16 data length, the opcode, its version and the data.</summary>
    internal static byte[] Opcode(byte opcode, byte version, params byte[][] fields)
    {
        var data = fields.SelectMany(field => field).ToArray();
        return [.. U16((ushort)data.Length), opcode, version, .. data];
    }

    /// <summary>A little-endian u16.</summary>
    internal static byte[] U16(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    /// <summary>A little-endian u32.</summary>
    internal static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    /// <summary>Palette entries 0 to 3 at 6-bit: black, red, green and a dark blue (0, 0, 32).</summary>
    private static byte[] PaletteOpcode() =>
        Opcode(Palette, 0, U16(0), U16(4), PaletteEntries);

    /// <summary>One audio frame on stream 0: 100 raw unsigned 8-bit samples of one value.</summary>
    private static byte[] AudioFrame(ushort sequence, byte value)
    {
        var samples = new byte[100];
        Array.Fill(samples, value);
        return Opcode(0x08, 0, U16(sequence), U16(1), U16(100), samples);
    }

    /// <summary>A display chunk: map, audio, a decode of two fill blocks, start-audio and the display.</summary>
    private static List<byte[]> DisplayChunk(bool audio, ushort sequence, byte sample, ushort flags, byte left, byte right,
        bool display)
    {
        var opcodes = new List<byte[]> { Opcode(0x0F, 0, FillBothBlocks) };
        if (audio)
        {
            opcodes.Add(AudioFrame(sequence, sample));
        }

        opcodes.Add(Opcode(0x11, 3, U16(0), U16(0), U16(0), U16(0), U16(2), U16(1), U16(flags), [left, right]));
        opcodes.Add(Opcode(0x04, 0));
        if (display)
        {
            opcodes.Add(Opcode(Display, 0, U16(0), U16(0)));
        }

        opcodes.Add(Opcode(0x01, 0));
        return opcodes;
    }
}
