using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     An independent writer of Daggerfall RMB exterior-block records for the S4 scene tests, restated from the layout the
///     slice's own census walks (TestOutput/daggerfall-rmb-scene-reader-20261008/scripts/rmb_census.py), sharing no code
///     with <c>DaggerfallRmbBlock</c>: a 6,776-byte FLD header (byte 0 sub-blocks, 1 misc models, 2 misc flats; 32 x 20-byte
///     sub-block positions from +3 with x at +8, z at +12 and yaw at +16; 32 x 26-byte buildings; 32 unknown words; 32
///     declared sizes at +1,603; an 8-byte ground header; 256 tile and 256 scenery bytes; the 64 x 64 automap; the block's
///     13-byte name at +6,347 and 32 more names; the tile grid at +1,739, all 0 unless set, and the scenery grid at +1,995,
///     all 0xFF unless set), then per sub-block an exterior and an interior set (a 17-byte header of
///     model, flat, section-3, people and door counts, then 66-byte models and 17-byte flats), then the misc models and
///     misc flats. A model writes its id as i16 id / 100 at +0 and u8 id % 100 at +2, both position triples (+24 and
///     +36), its X rotation as i32 at +48, its yaw as i16 at +52 and its Z rotation as i32 at +56 (RE-31's A, B and C at
///     +0x30, +0x34, +0x38); a flat writes x, y, z, then u16 archive &lt;&lt; 7 | record at +12 (or a raw texture word)
///     and its faction word as i16 at +14. On request a
///     sub-block's 26-byte building entry (from +643: u16 name seed at +0, u16 faction at +18, type at +24, quality at +25)
///     and automap bytes (the 64 x 64 automap at +2,251, row-major, row 0 first) are written too.
/// </summary>
internal sealed class DaggerfallTestRmbBuilder
{
    /// <summary>The FLD header's length.</summary>
    public const int FldLength = 6776;

    /// <summary>The offset of the 32 declared sub-block sizes.</summary>
    public const int SizesOffset = 1603;

    /// <summary>The offset of the block's own name.</summary>
    public const int NameOffset = 6347;

    /// <summary>The offset of the 32 building entries.</summary>
    public const int BuildingsOffset = 3 + 32 * 20;

    /// <summary>The offset of the 64 x 64 automap.</summary>
    public const int AutomapOffset = SizesOffset + 32 * 4 + 8 + 2 * 256;

    private const int BuildingLength = 26;
    private const int ModelLength = 66;
    private const int FlatLength = 17;
    private const int SetHeaderLength = 17;

    private readonly byte[] _automap = new byte[64 * 64];
    private readonly byte[] _groundTiles = new byte[256];
    private readonly byte[] _groundScenery = Enumerable.Repeat((byte)0xFF, 256).ToArray();
    private readonly Dictionary<int, (byte Type, byte Quality, ushort Faction, ushort NameSeed)> _buildings = [];
    private readonly List<TestModel> _miscModels = [];
    private readonly List<TestFlat> _miscFlats = [];
    private readonly List<TestSubBlock> _subBlocks = [];

    /// <summary>The block's own name (at most 12 characters).</summary>
    public string Name { get; init; } = "TESTAA00.RMB";

    /// <summary>Adds a sub-block at a slot position and yaw; returns its index.</summary>
    /// <param name="x">The slot's x in block units.</param>
    /// <param name="z">The slot's z in block units.</param>
    /// <param name="yaw">The slot's yaw at 2,048 units per turn.</param>
    /// <returns>The sub-block's index.</returns>
    public int AddSubBlock(int x, int z, int yaw)
    {
        _subBlocks.Add(new TestSubBlock(x, z, yaw));
        return _subBlocks.Count - 1;
    }

    /// <summary>Writes a sub-block's building entry: its type, quality, faction and name seed.</summary>
    public DaggerfallTestRmbBuilder SetBuilding(int sub, byte type, byte quality, ushort faction = 0, ushort nameSeed = 0)
    {
        _buildings[sub] = (type, quality, faction, nameSeed);
        return this;
    }

    /// <summary>Writes one automap byte at (column, row), row 0 the automap's first row.</summary>
    public DaggerfallTestRmbBuilder SetAutomap(int column, int row, byte value)
    {
        _automap[row * 64 + column] = value;
        return this;
    }

    /// <summary>
    ///     Writes one ground tile byte and its scenery byte at (row, column) of the 16 x 16 grids, row 0 the grids' first
    ///     row (tiles default to 0 and scenery to 0xFF).
    /// </summary>
    public DaggerfallTestRmbBuilder SetGround(int row, int column, byte tile, byte scenery = 0xFF)
    {
        _groundTiles[row * 16 + column] = tile;
        _groundScenery[row * 16 + column] = scenery;
        return this;
    }

    /// <summary>Fills every ground tile byte with one value.</summary>
    public DaggerfallTestRmbBuilder FillGround(byte tile)
    {
        Array.Fill(_groundTiles, tile);
        return this;
    }

    /// <summary>Adds a model to a sub-block's exterior set (rotations at 2,048 units per turn).</summary>
    public DaggerfallTestRmbBuilder AddExteriorModel(int sub, uint id, (int X, int Y, int Z) position, short yaw = 0,
        int xRotation = 0, int zRotation = 0)
    {
        _subBlocks[sub].Exterior.Add(new TestModel(id, position, yaw, xRotation, zRotation));
        return this;
    }

    /// <summary>Adds a flat to a sub-block's exterior set.</summary>
    public DaggerfallTestRmbBuilder AddExteriorFlat(int sub, (int X, int Y, int Z) position, int archive, int record)
    {
        _subBlocks[sub].ExteriorFlats.Add(new TestFlat(position, (ushort)((archive << 7) | record), 0));
        return this;
    }

    /// <summary>Adds a model to a sub-block's interior set.</summary>
    public DaggerfallTestRmbBuilder AddInteriorModel(int sub, uint id, (int X, int Y, int Z) position)
    {
        _subBlocks[sub].Interior.Add(new TestModel(id, position, 0, 0, 0));
        return this;
    }

    /// <summary>Adds one of the block's own (misc) models (rotations at 2,048 units per turn).</summary>
    public DaggerfallTestRmbBuilder AddMiscModel(uint id, (int X, int Y, int Z) position, short yaw = 0,
        int xRotation = 0, int zRotation = 0)
    {
        _miscModels.Add(new TestModel(id, position, yaw, xRotation, zRotation));
        return this;
    }

    /// <summary>Adds one of the block's own (misc) flats, with an optional faction word at +14.</summary>
    public DaggerfallTestRmbBuilder AddMiscFlat((int X, int Y, int Z) position, int archive, int record,
        short faction = 0)
    {
        _miscFlats.Add(new TestFlat(position, (ushort)((archive << 7) | record), faction));
        return this;
    }

    /// <summary>
    ///     Adds one of the block's own (misc) flats with a raw texture word (0 and 0xFFFF are skipped words) and an optional
    ///     faction word at +14.
    /// </summary>
    public DaggerfallTestRmbBuilder AddMiscFlatWord((int X, int Y, int Z) position, ushort textureWord, short faction = 0)
    {
        _miscFlats.Add(new TestFlat(position, textureWord, faction));
        return this;
    }

    /// <summary>Writes the record.</summary>
    /// <returns>The bytes.</returns>
    public byte[] Build()
    {
        using var output = new MemoryStream();
        var header = new byte[FldLength];
        header[0] = (byte)_subBlocks.Count;
        header[1] = (byte)_miscModels.Count;
        header[2] = (byte)_miscFlats.Count;
        var bodies = new List<byte[]>();
        for (var i = 0; i < _subBlocks.Count; i++)
        {
            var sub = _subBlocks[i];
            var slot = header.AsSpan(3 + 20 * i, 20);
            BinaryPrimitives.WriteInt32LittleEndian(slot[8..], sub.X);
            BinaryPrimitives.WriteInt32LittleEndian(slot[12..], sub.Z);
            BinaryPrimitives.WriteInt32LittleEndian(slot[16..], sub.Yaw);
            using var body = new MemoryStream();
            WriteSet(body, sub.Exterior, sub.ExteriorFlats);
            WriteSet(body, sub.Interior, []);
            bodies.Add(body.ToArray());
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(SizesOffset + 4 * i), bodies[i].Length);
        }

        foreach (var (sub, building) in _buildings)
        {
            var entry = header.AsSpan(BuildingsOffset + BuildingLength * sub, BuildingLength);
            BinaryPrimitives.WriteUInt16LittleEndian(entry, building.NameSeed);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[18..], building.Faction);
            entry[24] = building.Type;
            entry[25] = building.Quality;
        }

        _groundTiles.CopyTo(header.AsSpan(SizesOffset + 32 * 4 + 8, 256));
        _groundScenery.CopyTo(header.AsSpan(SizesOffset + 32 * 4 + 8 + 256, 256));
        _automap.CopyTo(header.AsSpan(AutomapOffset, _automap.Length));
        var name = Encoding.ASCII.GetBytes(Name);
        name.CopyTo(header.AsSpan(NameOffset, 12));
        output.Write(header);
        foreach (var body in bodies)
        {
            output.Write(body);
        }

        foreach (var model in _miscModels)
        {
            output.Write(Model(model));
        }

        foreach (var flat in _miscFlats)
        {
            output.Write(Flat(flat));
        }

        return output.ToArray();
    }

    private static void WriteSet(MemoryStream output, List<TestModel> models, List<TestFlat> flats)
    {
        var header = new byte[SetHeaderLength];
        header[0] = (byte)models.Count;
        header[1] = (byte)flats.Count;
        output.Write(header);
        foreach (var model in models)
        {
            output.Write(Model(model));
        }

        foreach (var flat in flats)
        {
            output.Write(Flat(flat));
        }
    }

    private static byte[] Model(TestModel model)
    {
        var record = new byte[ModelLength];
        BinaryPrimitives.WriteInt16LittleEndian(record, (short)(model.Id / 100));
        record[2] = (byte)(model.Id % 100);
        for (var copy = 0; copy < 2; copy++)
        {
            var at = 24 + 12 * copy;
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(at), model.Position.X);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(at + 4), model.Position.Y);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(at + 8), model.Position.Z);
        }

        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(48), model.XRotation);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(52), model.Yaw);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(56), model.ZRotation);
        return record;
    }

    private static byte[] Flat(TestFlat flat)
    {
        var record = new byte[FlatLength];
        BinaryPrimitives.WriteInt32LittleEndian(record, flat.Position.X);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), flat.Position.Y);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(8), flat.Position.Z);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(12), flat.Texture);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(14), flat.Faction);
        return record;
    }

    private sealed record TestModel(uint Id, (int X, int Y, int Z) Position, short Yaw, int XRotation, int ZRotation);

    private sealed record TestFlat((int X, int Y, int Z) Position, ushort Texture, short Faction);

    private sealed class TestSubBlock
    {
        public TestSubBlock(int x, int z, int yaw)
        {
            X = x;
            Z = z;
            Yaw = yaw;
        }

        public int X { get; }

        public int Z { get; }

        public int Yaw { get; }

        public List<TestModel> Exterior { get; } = [];

        public List<TestFlat> ExteriorFlats { get; } = [];

        public List<TestModel> Interior { get; } = [];
    }
}
