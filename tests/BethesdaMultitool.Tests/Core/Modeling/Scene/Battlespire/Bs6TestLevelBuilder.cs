using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     An independent writer of Battlespire <c>.BS6</c> levels for the scene tests (cut-2 SCENE-3D plan, slice S1): a
///     GNRL chunk tree of 4-byte ASCII tags and little-endian u32 lengths holding OBJS (LFIL names in 260-byte slots, one
///     OBJD of IDNB, IDFI, POSI, ANGS and SELE per placement, optionally followed by a STRU group), LITS (one LITD of IDNB,
///     POSI, BRIT, RADI per light), FLAS (one FLAD of IDNB, FILN, POSI, SCAL per flat, optionally followed by a STRU group
///     of one IDNB kind and one RAWD payload, as GAME.EXE's STRU loader reads it), a RADI leaf and, when
///     <see cref="Water" /> is set, a WATR leaf (the water level LoadMap reads). Written from the chunk grammar (ariscop's
///     bs6tool.py, as BMT's parser cites it), not from <c>Bs6File</c>, so a reader is never compared with its own writer.
/// </summary>
internal sealed class Bs6TestLevelBuilder
{
    /// <summary>Bytes per LFIL name slot.</summary>
    public const int NameSlot = 260;

    private readonly List<byte[]> _flats = [];
    private readonly List<byte[]> _lights = [];
    private readonly List<string> _meshNames = [];
    private readonly List<byte[]> _objects = [];
    private int _structs;

    /// <summary>The RADI leaf's value.</summary>
    public int Radius { get; set; } = 4096;

    /// <summary>The WATR leaf's value, or null to write none.</summary>
    public int? Water { get; set; }

    /// <summary>The number of chunks <see cref="Build" /> writes, GNRL included.</summary>
    public int ChunkCount =>
        1 + 1 + 1 + _objects.Count * 6 + 1 + _lights.Count * 5 + 1 + _flats.Count * 5 + _structs * 3 + 1 +
        (Water is null ? 0 : 1);

    /// <summary>Adds a mesh name to LFIL and returns its index.</summary>
    public int AddMesh(string name)
    {
        _meshNames.Add(name);
        return _meshNames.Count - 1;
    }

    /// <summary>Adds an OBJD placement.</summary>
    public Bs6TestLevelBuilder AddObject(int id, int meshIndex, (int X, int Y, int Z) position,
        (int X, int Y, int Z) angles, int selected = 0)
    {
        _objects.Add(Group("OBJD", Leaf("IDNB", Int(id)), Leaf("IDFI", Int(meshIndex)), Leaf("POSI", Vector(position)),
            Leaf("ANGS", Vector(angles)), Leaf("SELE", Int(selected))));
        return this;
    }

    /// <summary>
    ///     Adds an OBJD placement followed by one STRU record: a STRU group holding an IDNB of the record's kind and a RAWD of
    ///     the payload (kind 100 with a 30-byte payload is a door zone record).
    /// </summary>
    public Bs6TestLevelBuilder AddObjectWithStruct(int id, int meshIndex, (int X, int Y, int Z) position,
        (int X, int Y, int Z) angles, int kind, byte[] payload)
    {
        _objects.Add(Group("OBJD", Leaf("IDNB", Int(id)), Leaf("IDFI", Int(meshIndex)), Leaf("POSI", Vector(position)),
            Leaf("ANGS", Vector(angles)), Leaf("SELE", Int(0)),
            Group("STRU", Leaf("IDNB", Int(kind)), Leaf("RAWD", payload))));
        _structs++;
        return this;
    }

    /// <summary>Adds a FLAD flat.</summary>
    public Bs6TestLevelBuilder AddFlat(int id, string sprite, (int X, int Y, int Z) position, int scale = 0)
    {
        _flats.Add(Group("FLAD", Leaf("IDNB", Int(id)), Leaf("FILN", [.. Encoding.ASCII.GetBytes(sprite), 0]),
            Leaf("POSI", Vector(position)), Leaf("SCAL", Int(scale))));
        return this;
    }

    /// <summary>
    ///     Adds a FLAD flat followed by one STRU record: a STRU group holding an IDNB of the record's kind and a RAWD of the
    ///     payload (kind 0x65 with the i32 0 or 666 makes GAME.EXE start the player at this FLAD).
    /// </summary>
    public Bs6TestLevelBuilder AddFlatWithStruct(int id, string sprite, (int X, int Y, int Z) position, int kind,
        byte[] payload)
    {
        _flats.Add(Group("FLAD", Leaf("IDNB", Int(id)), Leaf("FILN", [.. Encoding.ASCII.GetBytes(sprite), 0]),
            Leaf("POSI", Vector(position)), Leaf("SCAL", Int(0)),
            Group("STRU", Leaf("IDNB", Int(kind)), Leaf("RAWD", payload))));
        _structs++;
        return this;
    }

    /// <summary>
    ///     Adds a FLAD flat followed by one STRU record per entry, in the order given, each a STRU group of one IDNB
    ///     kind and one RAWD payload (a spawn marker's STRU 0x6C talk prefix beside its STRU 0x6A monster kind).
    /// </summary>
    public Bs6TestLevelBuilder AddFlatWithStructs(int id, string sprite, (int X, int Y, int Z) position,
        params (int Kind, byte[] Payload)[] records)
    {
        ArgumentNullException.ThrowIfNull(records);
        byte[][] children =
        [
            Leaf("IDNB", Int(id)), Leaf("FILN", [.. Encoding.ASCII.GetBytes(sprite), 0]),
            Leaf("POSI", Vector(position)), Leaf("SCAL", Int(0)),
            .. records.Select(static record =>
                Group("STRU", Leaf("IDNB", Int(record.Kind)), Leaf("RAWD", record.Payload)))
        ];
        _flats.Add(Group("FLAD", children));
        _structs += records.Length;
        return this;
    }

    /// <summary>A RAWD payload of one little-endian i32.</summary>
    public static byte[] Value(int value)
    {
        return Int(value);
    }

    /// <summary>Adds a LITD light.</summary>
    public Bs6TestLevelBuilder AddLight(int id, (int X, int Y, int Z) position, int brightness, int radius)
    {
        _lights.Add(Group("LITD", Leaf("IDNB", Int(id)), Leaf("POSI", Vector(position)), Leaf("BRIT", Int(brightness)),
            Leaf("RADI", Int(radius))));
        return this;
    }

    /// <summary>Writes the level.</summary>
    public byte[] Build()
    {
        var names = new byte[_meshNames.Count * NameSlot];
        for (var i = 0; i < _meshNames.Count; i++)
        {
            Encoding.ASCII.GetBytes(_meshNames[i], names.AsSpan(i * NameSlot, NameSlot - 1));
        }

        var objs = Group("OBJS", [Leaf("LFIL", names), .. _objects]);
        var lits = Group("LITS", [.. _lights]);
        var flas = Group("FLAS", [.. _flats]);
        return Water is { } water
            ? Group("GNRL", objs, lits, flas, Leaf("RADI", Int(Radius)), Leaf("WATR", Int(water)))
            : Group("GNRL", objs, lits, flas, Leaf("RADI", Int(Radius)));
    }

    private static byte[] Group(string tag, params byte[][] children)
    {
        return Leaf(tag, children.SelectMany(static child => child).ToArray());
    }

    private static byte[] Leaf(string tag, byte[] payload)
    {
        var chunk = new byte[8 + payload.Length];
        Encoding.ASCII.GetBytes(tag, chunk.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(chunk, 8);
        return chunk;
    }

    private static byte[] Int(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Vector((int X, int Y, int Z) value)
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value.X);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), value.Y);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), value.Z);
        return bytes;
    }
}
