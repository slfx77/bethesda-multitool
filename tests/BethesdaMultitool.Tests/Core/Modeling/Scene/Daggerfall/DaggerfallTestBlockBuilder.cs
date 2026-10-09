using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     An independent writer of Daggerfall RDB dungeon-block records for the S3 scene tests, restated from the layout the
///     scene oracle documents (tools/scripts/daggerfall_scene_oracle.py), sharing no code with <c>DaggerfallRdbBlock</c>:
///     a 20-byte header (u32, i32 width, i32 height, i32 object-root offset 9,532, u32), 750 eight-byte reference slots
///     (five id characters, three description characters), 750 model data words, a 512-byte object header whose first
///     word points at one ten-byte node of its linked list, the root table, then per list a chain of 25-byte object nodes,
///     each followed by its resource (model 23 bytes, flat 11, light 10) and a model's optional 10-byte action.
/// </summary>
internal sealed class DaggerfallTestBlockBuilder
{
    /// <summary>The object-root offset every RDB states at +12: the fixed part's length.</summary>
    public const int FixedLength = 9532;

    private readonly string[] _descriptions = new string[750];
    private readonly string[] _ids = new string[750];
    private readonly List<TestObject> _objects = [];

    /// <summary>Creates a builder with <paramref name="width" /> x <paramref name="height" /> object lists.</summary>
    /// <param name="width">Lists across (1 to 64).</param>
    /// <param name="height">Lists down (1 to 64).</param>
    public DaggerfallTestBlockBuilder(int width = 1, int height = 1)
    {
        Width = width;
        Height = height;
        Array.Fill(_ids, string.Empty);
        Array.Fill(_descriptions, string.Empty);
    }

    /// <summary>Lists across.</summary>
    public int Width { get; }

    /// <summary>Lists down.</summary>
    public int Height { get; }

    /// <summary>Writes a reference slot: up to five id characters and up to three description characters.</summary>
    /// <param name="slot">The slot (0 to 749).</param>
    /// <param name="id">The id text, for example <c>05090</c>.</param>
    /// <param name="description">The description text.</param>
    /// <returns>This builder.</returns>
    public DaggerfallTestBlockBuilder Reference(int slot, string id, string description = "OBJ")
    {
        _ids[slot] = id;
        _descriptions[slot] = description;
        return this;
    }

    /// <summary>Adds a model object to a list; returns its index among all added objects.</summary>
    /// <param name="list">The object list.</param>
    /// <param name="position">X, Y, Z in block units.</param>
    /// <param name="rotation">X, Y, Z rotations at 2,048 units per turn.</param>
    /// <param name="slot">The reference slot the model names.</param>
    /// <param name="action">An optional chained action (axis, duration, magnitude).</param>
    /// <returns>The object's insertion index.</returns>
    public int AddModel(int list, (int X, int Y, int Z) position, (int X, int Y, int Z) rotation, int slot,
        (byte Axis, ushort Duration, ushort Magnitude)? action = null)
    {
        _objects.Add(new TestObject(list, position, 1, rotation, slot, action, 0, 0, 0));
        return _objects.Count - 1;
    }

    /// <summary>Adds a flat object to a list; returns its index among all added objects.</summary>
    /// <param name="list">The object list.</param>
    /// <param name="position">X, Y, Z in block units.</param>
    /// <param name="archive">The TEXTURE file number.</param>
    /// <param name="record">The record.</param>
    /// <returns>The object's insertion index.</returns>
    public int AddFlat(int list, (int X, int Y, int Z) position, int archive, int record)
    {
        _objects.Add(new TestObject(list, position, 3, default, 0, null, (ushort)(archive * 128 + record), 0, 0));
        return _objects.Count - 1;
    }

    /// <summary>
    ///     Adds a flat object whose resource bytes after the texture word are set: the u16 at +2, the bytes at +4 and +5 and
    ///     the byte at +10 (the next-object link at +6 stays -1); returns its index among all added objects.
    /// </summary>
    /// <param name="list">The object list.</param>
    /// <param name="position">X, Y, Z in block units.</param>
    /// <param name="archive">The TEXTURE file number.</param>
    /// <param name="record">The record.</param>
    /// <param name="word2">The u16 at +2.</param>
    /// <param name="byte4">The byte at +4.</param>
    /// <param name="byte5">The byte at +5.</param>
    /// <param name="byte10">The byte at +10.</param>
    /// <returns>The object's insertion index.</returns>
    public int AddFlat(int list, (int X, int Y, int Z) position, int archive, int record, ushort word2, byte byte4,
        byte byte5, byte byte10)
    {
        _objects.Add(new TestObject(list, position, 3, default, 0, null, (ushort)(archive * 128 + record), 0, 0)
        {
            FlatBytes = (word2, byte4, byte5, byte10)
        });
        return _objects.Count - 1;
    }

    /// <summary>Adds a light object to a list; returns its index among all added objects.</summary>
    /// <param name="list">The object list.</param>
    /// <param name="position">X, Y, Z in block units.</param>
    /// <param name="radius">The light's radius word.</param>
    /// <param name="unknown1">The light's first word.</param>
    /// <returns>The object's insertion index.</returns>
    public int AddLight(int list, (int X, int Y, int Z) position, ushort radius, uint unknown1 = 0)
    {
        _objects.Add(new TestObject(list, position, 2, default, 0, null, 0, radius, unknown1));
        return _objects.Count - 1;
    }

    /// <summary>Writes the record.</summary>
    /// <returns>The bytes.</returns>
    public byte[] Build()
    {
        var lists = Width * Height;
        var rootTable = FixedLength;
        var unknownNode = rootTable + lists * 4;
        var position = unknownNode + 10;
        var nodes = new int[_objects.Count];
        var resources = new int[_objects.Count];
        var actions = new int[_objects.Count];
        for (var k = 0; k < _objects.Count; k++)
        {
            var value = _objects[k];
            nodes[k] = position;
            resources[k] = position + 25;
            position = resources[k] + (value.Type switch { 1 => 23, 3 => 11, _ => 10 });
            actions[k] = value.Action is null ? 0 : position;
            position += value.Action is null ? 0 : 10;
        }

        var bytes = new byte[position];
        var span = bytes.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], Width);
        BinaryPrimitives.WriteInt32LittleEndian(span[8..], Height);
        BinaryPrimitives.WriteInt32LittleEndian(span[12..], FixedLength);
        for (var slot = 0; slot < 750; slot++)
        {
            var id = _ids[slot].Length > 5 ? _ids[slot][..5] : _ids[slot];
            var description = _descriptions[slot].Length > 3 ? _descriptions[slot][..3] : _descriptions[slot];
            Encoding.ASCII.GetBytes(id, span.Slice(20 + slot * 8, id.Length));
            Encoding.ASCII.GetBytes(description, span.Slice(25 + slot * 8, description.Length));
        }

        const int objectHeader = 20 + 750 * 8 + 750 * 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[objectHeader..], (uint)unknownNode);
        Encoding.ASCII.GetBytes("DAGR", span.Slice(objectHeader + 52, 4));
        BinaryPrimitives.WriteInt32LittleEndian(span[unknownNode..], -1);
        for (var list = 0; list < lists; list++)
        {
            var members = Enumerable.Range(0, _objects.Count).Where(k => _objects[k].List == list).ToList();
            BinaryPrimitives.WriteInt32LittleEndian(span[(rootTable + list * 4)..],
                members.Count == 0 ? -1 : nodes[members[0]]);
            for (var m = 0; m < members.Count; m++)
            {
                var k = members[m];
                var value = _objects[k];
                var node = span[nodes[k]..];
                BinaryPrimitives.WriteInt32LittleEndian(node, m + 1 < members.Count ? nodes[members[m + 1]] : -1);
                BinaryPrimitives.WriteInt32LittleEndian(node[4..], m > 0 ? nodes[members[m - 1]] : -1);
                BinaryPrimitives.WriteInt32LittleEndian(node[8..], value.Position.X);
                BinaryPrimitives.WriteInt32LittleEndian(node[12..], value.Position.Y);
                BinaryPrimitives.WriteInt32LittleEndian(node[16..], value.Position.Z);
                node[20] = value.Type;
                BinaryPrimitives.WriteInt32LittleEndian(node[21..], resources[k]);
                var resource = span[resources[k]..];
                switch (value.Type)
                {
                    case 1:
                        BinaryPrimitives.WriteInt32LittleEndian(resource, value.Rotation.X);
                        BinaryPrimitives.WriteInt32LittleEndian(resource[4..], value.Rotation.Y);
                        BinaryPrimitives.WriteInt32LittleEndian(resource[8..], value.Rotation.Z);
                        BinaryPrimitives.WriteUInt16LittleEndian(resource[12..], (ushort)value.Slot);
                        BinaryPrimitives.WriteInt32LittleEndian(resource[19..], actions[k]);
                        if (value.Action is { } action)
                        {
                            var chained = span[actions[k]..];
                            chained[0] = action.Axis;
                            BinaryPrimitives.WriteUInt16LittleEndian(chained[1..], action.Duration);
                            BinaryPrimitives.WriteUInt16LittleEndian(chained[3..], action.Magnitude);
                            BinaryPrimitives.WriteInt32LittleEndian(chained[5..], -1);
                        }

                        break;
                    case 3:
                        BinaryPrimitives.WriteUInt16LittleEndian(resource, value.Texture);
                        BinaryPrimitives.WriteUInt16LittleEndian(resource[2..], value.FlatBytes.Word2);
                        resource[4] = value.FlatBytes.Byte4;
                        resource[5] = value.FlatBytes.Byte5;
                        BinaryPrimitives.WriteInt32LittleEndian(resource[6..], -1);
                        resource[10] = value.FlatBytes.Byte10;
                        break;
                    default:
                        BinaryPrimitives.WriteUInt32LittleEndian(resource, value.LightWord);
                        BinaryPrimitives.WriteUInt16LittleEndian(resource[8..], value.Radius);
                        break;
                }
            }
        }

        return bytes;
    }

    /// <summary>One object as added.</summary>
    private sealed record TestObject(
        int List,
        (int X, int Y, int Z) Position,
        byte Type,
        (int X, int Y, int Z) Rotation,
        int Slot,
        (byte Axis, ushort Duration, ushort Magnitude)? Action,
        ushort Texture,
        ushort Radius,
        uint LightWord)
    {
        /// <summary>A flat resource's u16 at +2, bytes at +4 and +5 and byte at +10 (all 0 unless set).</summary>
        public (ushort Word2, byte Byte4, byte Byte5, byte Byte10) FlatBytes { get; init; }
    }
}
