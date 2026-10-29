using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     An independent writer of a Redguard map's animation chunks (RG-3DC, design D-1; written from the layout the design
///     measured on all 27 retail maps, not from <c>RedguardRgmAnimations</c>): <c>RAHD</c> (a u32 count, the 4-byte
///     compile word, then 165-byte object records: label +4, RAAN count +33, RAAN bytes +37, RAAN offset +41, RAGR
///     offset +49), <c>RAAN</c> (per entry u32 planes, u8 frames, u8 flag, a NUL-terminated path) and <c>RAGR</c> (per
///     object its records, u16 size = 8 + 3n, u16 id, u16 word 2, u16 word 3, u16 n, n 3-byte entries, then a u16 0).
/// </summary>
internal static class RedguardAnimationTestData
{
    /// <summary>A RAHD record's length.</summary>
    public const int ObjectRecordLength = 165;

    /// <summary>A RAGR entry: <paramref name="value" /> &lt;&lt; 4 | <paramref name="kind" /> (kind 0 a frame, kind 3 a step).</summary>
    public static int Entry(int kind, int value)
    {
        return value << 4 | kind;
    }

    /// <summary>The three chunk payloads for <paramref name="objects" />, each object's RAAN and RAGR at the running position.</summary>
    public static (byte[] Rahd, byte[] Raan, byte[] Ragr) Chunks(params AnimatedObject[] objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var rahd = new byte[8 + ObjectRecordLength * objects.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(rahd, (uint)objects.Length);
        using var raan = new MemoryStream();
        using var ragr = new MemoryStream();
        for (var i = 0; i < objects.Length; i++)
        {
            var record = rahd.AsSpan(8 + ObjectRecordLength * i, ObjectRecordLength);
            var animated = objects[i];
            Encoding.ASCII.GetBytes(animated.Label).CopyTo(record[4..]);
            var raanStart = (int)raan.Position;
            foreach (var (path, frames) in animated.Meshes)
            {
                var head = new byte[6];
                BinaryPrimitives.WriteUInt32LittleEndian(head, 1);
                head[4] = frames;
                head[5] = (byte)'N';
                raan.Write(head);
                raan.Write(Encoding.ASCII.GetBytes(path));
                raan.WriteByte(0);
            }

            BinaryPrimitives.WriteInt32LittleEndian(record[33..], animated.Meshes.Length);
            BinaryPrimitives.WriteInt32LittleEndian(record[37..], (int)raan.Position - raanStart);
            BinaryPrimitives.WriteInt32LittleEndian(record[41..], animated.Meshes.Length > 0 ? raanStart : 0);
            BinaryPrimitives.WriteInt32LittleEndian(record[49..], (int)ragr.Position);
            foreach (var group in animated.Groups)
            {
                var bytes = new byte[10 + 3 * group.Entries.Length];
                BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)(8 + 3 * group.Entries.Length));
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), group.Id);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), group.Word2);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), (ushort)group.Entries.Length);
                for (var k = 0; k < group.Entries.Length; k++)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10 + 3 * k), (ushort)(group.Entries[k] & 0xFFFF));
                    bytes[12 + 3 * k] = (byte)(group.Entries[k] >> 16);
                }

                ragr.Write(bytes);
            }

            ragr.Write([0, 0]);
        }

        return (rahd, raan.ToArray(), ragr.ToArray());
    }

    /// <summary>
    ///     A whole RGM: <c>RAHD</c> first (the probe), then <c>RAAN</c> and <c>RAGR</c> when any object owns entries, then
    ///     <paramref name="chunks" /> in order and <c>"END "</c>; chunk lengths big-endian.
    /// </summary>
    public static byte[] Rgm(AnimatedObject[] objects, params (string Tag, byte[] Bytes)[] chunks)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(chunks);
        var (rahd, raan, ragr) = Chunks(objects);
        using var output = new MemoryStream();
        Chunk(output, "RAHD", rahd);
        Chunk(output, "RAAN", raan);
        Chunk(output, "RAGR", ragr);
        foreach (var (tag, bytes) in chunks)
        {
            Chunk(output, tag, bytes);
        }

        output.Write("END "u8);
        return output.ToArray();
    }

    private static void Chunk(Stream output, string tag, byte[] payload)
    {
        output.Write(Encoding.ASCII.GetBytes(tag));
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(size, (uint)payload.Length);
        output.Write(size);
        output.Write(payload);
    }

    /// <summary>One RAHD object: its label (at most 9 bytes), its RAAN entries (path, frame count) and its RAGR records.</summary>
    internal sealed record AnimatedObject(string Label, (string Path, byte Frames)[] Meshes, Group[] Groups);

    /// <summary>One RAGR record: its id, word 2 (the delay byte in its low byte) and its entries (<see cref="Entry" />).</summary>
    internal sealed record Group(ushort Id, ushort Word2, int[] Entries);
}
