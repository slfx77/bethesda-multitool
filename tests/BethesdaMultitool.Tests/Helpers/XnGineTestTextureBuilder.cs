using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Writes synthetic XnGine texture companions for the cut-1c slice-7 tests, restated from the layouts the plan and the
///     gate-1c oracle (<c>tools/scripts/gate1c/texture_probe.py</c>) document, sharing no code with BMT's readers: a
///     Daggerfall/Redguard <c>TEXTURE.nnn</c> (single-frame records on the 256-byte row stride, multi-frame records behind
///     an offset table of transparent-run/literal-run frames), a 776-byte <c>.COL</c> palette, a Battlespire <c>.BSI</c>
///     chunk stream (BSIF, IFHD, BHDR, HICL, HTBL, CMAP, DATA, END with big-endian chunk lengths), and the base-40
///     Battlespire texture key of a stem.
/// </summary>
internal static class XnGineTestTextureBuilder
{
    /// <summary>The base-40 alphabet of Battlespire texture keys; the last symbol terminates.</summary>
    public const string BattlespireAlphabet = "0123456789abcdefghijklmnopqrstuvwxyz~_#%";

    /// <summary>The Daggerfall/Redguard 16-bit key of (archive, record): archive in the high nine bits, record in the low seven.</summary>
    public static ushort Key(int archive, int record)
    {
        return checked((ushort)(archive * 128 + record));
    }

    /// <summary>The Battlespire 32-bit key of a stem: six base-40 places from 40^5, padded with digit 39.</summary>
    public static uint BattlespireKey(string stem)
    {
        uint key = 0;
        uint place = 40 * 40 * 40 * 40 * 40;
        for (var i = 0; i < 6; i++)
        {
            var digit = i < stem.Length ? BattlespireAlphabet.IndexOf(char.ToLowerInvariant(stem[i])) : 39;
            if (digit < 0 || (i < stem.Length && digit == 39))
            {
                throw new ArgumentException("The stem has a character outside the alphabet.", nameof(stem));
            }

            key += (uint)digit * place;
            place /= 40;
        }

        return key;
    }

    /// <summary>768 RGB bytes whose entry i is <paramref name="color" />(i).</summary>
    public static byte[] Rgb768(Func<int, (byte R, byte G, byte B)> color)
    {
        var bytes = new byte[768];
        for (var i = 0; i < 256; i++)
        {
            var (r, g, b) = color(i);
            bytes[i * 3] = r;
            bytes[i * 3 + 1] = g;
            bytes[i * 3 + 2] = b;
        }

        return bytes;
    }

    /// <summary>A 776-byte COL palette: u32 776, u16 0xB123, u16 0, then the 768 RGB bytes.</summary>
    public static byte[] ColFile(byte[] rgb768)
    {
        var bytes = new byte[776];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 776);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 0xB123);
        rgb768.CopyTo(bytes.AsSpan(8));
        return bytes;
    }

    /// <summary>
    ///     A TEXTURE file (see <see cref="TextureRecord" />): the 26-byte header, 20-byte record headers pointing at each
    ///     record's 28-byte descriptor, then the records one after another. A single-frame record's rows start right after
    ///     its descriptor, 256 bytes apart; a multi-frame record's data is an i32 offset table then per frame i16 width,
    ///     i16 height and per row a zero skip byte, a literal count and the literal bytes.
    /// </summary>
    /// <returns>The file and, per record, its byte range [descriptor, end), the span a reader's Original must equal.</returns>
    public static (byte[] Bytes, (int Start, int End)[] Ranges) TextureFile(string setName,
        params TextureRecord[] records)
    {
        var headerEnd = 26 + 20 * records.Length;
        var bodies = new List<byte[]>();
        var ranges = new (int, int)[records.Length];
        var position = headerEnd;
        for (var r = 0; r < records.Length; r++)
        {
            var body = RecordBody(records[r]);
            ranges[r] = (position, position + body.Length);
            bodies.Add(body);
            position += body.Length;
        }

        var bytes = new byte[position];
        BinaryPrimitives.WriteInt16LittleEndian(bytes, (short)records.Length);
        Encoding.ASCII.GetBytes(setName, bytes.AsSpan(2, Math.Min(setName.Length, 23)));
        for (var r = 0; r < records.Length; r++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(26 + 20 * r + 2), ranges[r].Item1);
            bodies[r].CopyTo(bytes.AsSpan(ranges[r].Item1));
        }

        return (bytes, ranges);
    }

    /// <summary>
    ///     A BSI chunk stream: an optional leading BSIF, then per image IFHD (4 zero bytes), BHDR (26 bytes: x/y offsets 0,
    ///     width at +4, height at +6, the flags at +8, frames at +14, the frame period at +16, the tint slot at +18, the draw
    ///     scale at +22, compression 0 at +24), HICL, HTBL (when given), CMAP and DATA (the raw frames), then END. Chunk
    ///     lengths are big-endian. The draw scale is 256 unless the image says otherwise: the value every retail fire sprite
    ///     carries, one texel per world unit when GAME.EXE draws a FLAT. Flags, period and tint slot are 0 unless the image
    ///     says otherwise (the retail skies hold 2, 71 and 0, WATER2.BSI 2, 142 and 1).
    /// </summary>
    public static byte[] Bsi(bool leadingBsif, params BsiImage[] images)
    {
        using var stream = new MemoryStream();
        if (leadingBsif)
        {
            Chunk(stream, "BSIF", []);
        }

        foreach (var image in images)
        {
            Chunk(stream, "IFHD", new byte[4]);
            var header = new byte[26];
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(4), (short)image.Width);
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(6), (short)image.Height);
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(14), (short)image.Frames.Count);
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(22), image.DrawScale);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), image.Flags);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(16), image.Period);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(18), image.Tint);
            Chunk(stream, "BHDR", header);
            Chunk(stream, "HICL", image.HighColor);
            if (image.LightRamp is not null)
            {
                Chunk(stream, "HTBL", image.LightRamp);
            }

            Chunk(stream, "CMAP", image.ColorMap);
            Chunk(stream, "DATA", image.Frames.SelectMany(static frame => frame).ToArray());
        }

        stream.Write("END "u8);
        stream.Write(new byte[4]);
        return stream.ToArray();
    }

    private static void Chunk(Stream stream, string tag, byte[] payload)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(tag, header.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)payload.Length);
        stream.Write(header);
        stream.Write(payload);
    }

    private static byte[] RecordBody(TextureRecord record)
    {
        var width = record.Width;
        var height = record.Height;
        byte[] data;
        uint declaredSize;
        if (record.Frames.Count == 1)
        {
            data = new byte[(height - 1) * 256 + width];
            for (var y = 0; y < height; y++)
            {
                record.Frames[0].AsSpan(y * width, width).CopyTo(data.AsSpan(y * 256));
            }

            declaredSize = (uint)(28 + width * height);
        }
        else
        {
            var frames = new List<byte[]>();
            foreach (var frame in record.Frames)
            {
                var encoded = new List<byte>();
                encoded.AddRange(BitConverter.GetBytes((short)width));
                encoded.AddRange(BitConverter.GetBytes((short)height));
                for (var y = 0; y < height; y++)
                {
                    encoded.Add(0);
                    encoded.Add((byte)width);
                    encoded.AddRange(frame.AsSpan(y * width, width).ToArray());
                }

                frames.Add(encoded.ToArray());
            }

            var table = 4 * frames.Count;
            data = new byte[table + frames.Sum(static f => f.Length)];
            var at = table;
            for (var f = 0; f < frames.Count; f++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4 * f), at);
                frames[f].CopyTo(data.AsSpan(at));
                at += frames[f].Length;
            }

            declaredSize = (uint)(28 + data.Length);
        }

        var body = new byte[28 + data.Length];
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(0), record.OffsetX);
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(4), (short)width);
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(6), (short)height);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(10), declaredSize);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(14), 28);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(20), (ushort)record.Frames.Count);
        data.CopyTo(body.AsSpan(28));
        return body;
    }

    /// <summary>One TEXTURE record: its size and its frames' row-major indices (one frame is the single-frame form).</summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    /// <param name="Frames">Each frame's width x height indices.</param>
    /// <param name="OffsetX">The descriptor's horizontal draw offset.</param>
    internal sealed record TextureRecord(int Width, int Height, IReadOnlyList<byte[]> Frames, short OffsetX = 0);

    /// <summary>One BSI image: its size, raw frames, 768-byte CMAP, 256-byte HICL and optional HTBL.</summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    /// <param name="Frames">Each frame's width x height indices.</param>
    /// <param name="ColorMap">The 768-byte 6-bit CMAP.</param>
    /// <param name="HighColor">The 256-byte HICL.</param>
    /// <param name="LightRamp">The HTBL bytes, or null for none.</param>
    /// <param name="DrawScale">The BHDR +22 word (256 by default).</param>
    /// <param name="Flags">The BHDR +8 word (0 by default).</param>
    /// <param name="Period">The BHDR +16 word, the frame period in milliseconds (0 by default).</param>
    /// <param name="Tint">The BHDR +18 word, the tint slot (0 by default).</param>
    internal sealed record BsiImage(int Width, int Height, IReadOnlyList<byte[]> Frames, byte[] ColorMap,
        byte[] HighColor, byte[]? LightRamp, short DrawScale = 256, ushort Flags = 0, ushort Period = 0,
        ushort Tint = 0);
}
