using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>Literal byte-layout fixtures; no production parser or transform produces expected test values.</summary>
internal static class RedguardSceneTestData
{
    /// <summary>Wraps literal chunks in an empty script table and the bare final terminator.</summary>
    internal static byte[] Rgm(params (string Tag, byte[] Bytes)[] chunks)
    {
        using var output = new MemoryStream();
        Chunk(output, "RAHD", new byte[8]);
        foreach (var (tag, bytes) in chunks)
        {
            Chunk(output, tag, bytes);
        }

        output.Write("END "u8);
        return output.ToArray();
    }

    /// <summary>One MPOB row with fractional-world translation and three independently distinguishable angle words.</summary>
    internal static byte[] Object(string mesh = "DOOR.3D", bool hasMesh = true)
    {
        var payload = new byte[70];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 1);
        var row = payload.AsSpan(4);
        BinaryPrimitives.WriteUInt16LittleEndian(row[4..], 1);
        Encoding.ASCII.GetBytes("DOORLOCK").CopyTo(row[6..]);
        Encoding.ASCII.GetBytes(mesh).CopyTo(row[15..]);
        BinaryPrimitives.WriteUInt16LittleEndian(row[24..], hasMesh ? (ushort)1 : (ushort)0);
        Vector(row[26..], 257, -513, 769);
        Vector(row[38..], 256, 640, 128);
        return payload;
    }

    /// <summary>One MPSO row with a positive 90-degree column-vector Y turn and plain-world translation.</summary>
    internal static byte[] Static(string mesh = "WALL")
    {
        var payload = new byte[70];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 1);
        var row = payload.AsSpan(4);
        Encoding.ASCII.GetBytes(mesh).CopyTo(row[4..]);
        Vector(row[16..], 10, 20, 30);
        BinaryPrimitives.WriteInt32LittleEndian(row[36..], 268435456);
        BinaryPrimitives.WriteInt32LittleEndian(row[44..], 268435456);
        BinaryPrimitives.WriteInt32LittleEndian(row[52..], -268435456);
        return payload;
    }

    /// <summary>One flat with nonzero position and archive/record values that reject a swapped packing.</summary>
    internal static byte[] Flat()
    {
        var payload = new byte[28];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 1);
        Vector(payload.AsSpan(12), 500, -10, 700);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), (352 << 7) | 17);
        return payload;
    }

    /// <summary>ROB entries with literal mixed-endian headers; empty payloads are source placeholders.</summary>
    internal static byte[] Rob(params (string Name, uint Type, byte[] Payload)[] entries)
    {
        using var output = new MemoryStream();
        var prologue = new byte[20];
        "OARC"u8.CopyTo(prologue);
        BinaryPrimitives.WriteUInt32BigEndian(prologue.AsSpan(4), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(prologue.AsSpan(8), (uint)entries.Length);
        "OARD"u8.CopyTo(prologue.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(prologue.AsSpan(16), (uint)entries.Sum(static e => 80 + e.Payload.Length));
        output.Write(prologue);
        foreach (var (name, type, payload) in entries)
        {
            var header = new byte[80];
            BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)(80 + payload.Length));
            Encoding.ASCII.GetBytes(name).CopyTo(header, 4);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), type);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(76), (uint)payload.Length);
            output.Write(header);
            output.Write(payload);
        }

        output.Write("END "u8);
        return output.ToArray();
    }

    /// <summary>Literal stored WLD layout, with distinct values for every tile and attribute quarter.</summary>
    internal static byte[] Wld()
    {
        var bytes = new byte[263432];
        uint[] header = [16, 2, 2, 0, 160, 1, 22, 263416];
        for (var i = 0; i < header.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 * i), header[i]);
        }

        for (var tile = 0; tile < 4; tile++)
        {
            var at = 1184 + tile * 65558;
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(144 + 4 * tile), (uint)at);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at + 6), 302);
            bytes[at + 9] = 1;
            for (var quarter = 0; quarter < 4; quarter++)
            {
                bytes.AsSpan(at + 22 + 16384 * quarter, 16384).Fill((byte)(1 + 16 * tile + quarter));
            }
        }

        "TULO"u8.CopyTo(bytes.AsSpan(263416));
        return bytes;
    }

    /// <summary>The 4.28 identity matrix words, row-major.</summary>
    internal static readonly int[] IdentityMatrix = [268435456, 0, 0, 0, 268435456, 0, 0, 0, 268435456];

    /// <summary>The 4.28 words of the engine matrix [[0, 0, 1], [0, 1, 0], [-1, 0, 0]]: world = (z, y, -x).</summary>
    internal static readonly int[] QuarterTurnMatrix = [0, 0, 268435456, 0, 268435456, 0, -268435456, 0, 0];

    /// <summary>MPOB rows at the 66-byte layout: type +4, object name +6, mesh name +15, has-mesh +24, position +26, angles +38.</summary>
    internal static byte[] Objects(params ObjectRow[] rows)
    {
        var payload = new byte[4 + 66 * rows.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(4 + 66 * i, 66);
            BinaryPrimitives.WriteUInt16LittleEndian(row[4..], rows[i].Type);
            Encoding.ASCII.GetBytes(rows[i].Name).CopyTo(row[6..]);
            Encoding.ASCII.GetBytes(rows[i].Mesh).CopyTo(row[15..]);
            BinaryPrimitives.WriteUInt16LittleEndian(row[24..], rows[i].HasMesh ? (ushort)1 : (ushort)0);
            Vector(row[26..], rows[i].Position.X, rows[i].Position.Y, rows[i].Position.Z);
            Vector(row[38..], rows[i].Angles.X, rows[i].Angles.Y, rows[i].Angles.Z);
            BinaryPrimitives.WriteInt16LittleEndian(row[56..], -1);
        }

        return payload;
    }

    /// <summary>MPSO rows at the 66-byte layout: 12-byte name +4, world position +16, nine 4.28 words +28.</summary>
    internal static byte[] Statics(params StaticRow[] rows)
    {
        var payload = new byte[4 + 66 * rows.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(4 + 66 * i, 66);
            Encoding.ASCII.GetBytes(rows[i].Mesh).CopyTo(row[4..]);
            Vector(row[16..], rows[i].Position.X, rows[i].Position.Y, rows[i].Position.Z);
            for (var k = 0; k < 9; k++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(row[(28 + 4 * k)..], rows[i].Matrix[k]);
            }
        }

        return payload;
    }

    /// <summary>MPSF rows at the 24-byte layout: world position +8, texture word (archive x 128 + record) +20.</summary>
    internal static byte[] Flats(params ((int X, int Y, int Z) Position, int Archive, int Record)[] rows)
    {
        var payload = new byte[4 + 24 * rows.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(4 + 24 * i, 24);
            Vector(row[8..], rows[i].Position.X, rows[i].Position.Y, rows[i].Position.Z);
            BinaryPrimitives.WriteUInt16LittleEndian(row[20..], (ushort)((rows[i].Archive << 7) | rows[i].Record));
        }

        return payload;
    }

    /// <summary>MPSL rows at the 42-byte layout: world +4, position +8, radius +20, kind word +22, color +24.</summary>
    internal static byte[] Lights(params (int World, (int X, int Y, int Z) Position, ushort Radius)[] rows)
    {
        var payload = new byte[4 + 42 * rows.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(4 + 42 * i, 42);
            BinaryPrimitives.WriteInt32LittleEndian(row[4..], rows[i].World);
            Vector(row[8..], rows[i].Position.X, rows[i].Position.Y, rows[i].Position.Z);
            BinaryPrimitives.WriteUInt16LittleEndian(row[20..], rows[i].Radius);
            BinaryPrimitives.WriteInt16LittleEndian(row[22..], 7);
            BinaryPrimitives.WriteInt16LittleEndian(row[24..], 255);
            BinaryPrimitives.WriteInt16LittleEndian(row[26..], 128);
            BinaryPrimitives.WriteInt16LittleEndian(row[28..], 64);
        }

        return payload;
    }

    /// <summary>MPMK: a count, then every 12-byte position, then one used byte per marker (13n bytes, not 13-byte records).</summary>
    internal static byte[] Markers(params ((int X, int Y, int Z) Position, bool Used)[] rows)
    {
        var payload = new byte[4 + 13 * rows.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            Vector(payload.AsSpan(4 + 12 * i), rows[i].Position.X, rows[i].Position.Y, rows[i].Position.Z);
            payload[4 + 12 * rows.Length + i] = rows[i].Used ? (byte)1 : (byte)0;
        }

        return payload;
    }

    /// <summary>One MPOB row's literal fields.</summary>
    /// <param name="Type">The type word (1 object, 2 point marker, 257 flagged object).</param>
    /// <param name="Name">The object name, at most 9 bytes.</param>
    /// <param name="Mesh">The mesh name, at most 9 bytes (<c>NAME.3D</c> or a bare stem).</param>
    /// <param name="HasMesh">The has-mesh word.</param>
    /// <param name="Position">The native position (world units x 256).</param>
    /// <param name="Angles">The three 2,048-per-turn angle words.</param>
    internal sealed record ObjectRow(ushort Type, string Name, string Mesh, bool HasMesh, (int X, int Y, int Z) Position,
        (int X, int Y, int Z) Angles);

    /// <summary>One MPSO row's literal fields.</summary>
    /// <param name="Mesh">The segment name, at most 12 bytes.</param>
    /// <param name="Position">The world position.</param>
    /// <param name="Matrix">The nine 4.28 words, row-major.</param>
    internal sealed record StaticRow(string Mesh, (int X, int Y, int Z) Position, int[] Matrix);

    private static void Chunk(Stream output, string tag, byte[] payload)
    {
        output.Write(Encoding.ASCII.GetBytes(tag));
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(size, (uint)payload.Length);
        output.Write(size);
        output.Write(payload);
    }

    private static void Vector(Span<byte> target, int x, int y, int z)
    {
        BinaryPrimitives.WriteInt32LittleEndian(target, x);
        BinaryPrimitives.WriteInt32LittleEndian(target[4..], y);
        BinaryPrimitives.WriteInt32LittleEndian(target[8..], z);
    }
}
