using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     One node of a <see cref="NifPackedStructLayout" />, learned from one decoded element: a struct (its fields in
///     decoded order, each with its name, ordinal and declaration index), a short list (a literal-length array that does
///     not decode in bulk), or a leaf (an integer, float, half float or bulk array) at a fixed byte offset of the element.
///     <see cref="Materialize" /> rebuilds the value the walker decodes from an element's bytes.
/// </summary>
/// <remarks>
///     Leaves sit in decoded order, each starting where the previous one ends: the walker reads fields in order and
///     reads nothing a leaf does not hold. Every leaf is read little-endian, as the walker reads it in a little-endian
///     file; packing is never used in a big-endian file.
/// </remarks>
internal sealed class NifPackedStructNode
{
    private readonly Member[] _fields;
    private readonly NifPackedStructNode[] _items;

    private NifPackedStructNode(NifValueKind kind, string typeName, int offset, int width, string storageType,
        bool isSigned, int componentsPerElement, Member[] fields, NifPackedStructNode[] items)
    {
        Kind = kind;
        TypeName = typeName;
        Offset = offset;
        Width = width;
        StorageType = storageType;
        IsSigned = isSigned;
        ComponentsPerElement = componentsPerElement;
        _fields = fields;
        _items = items;
    }

    /// <summary>The value shape the node materializes as.</summary>
    public NifValueKind Kind { get; }

    /// <summary>The nif.xml type of the value.</summary>
    public string TypeName { get; }

    /// <summary>The node's first byte in the element (a container's is its first leaf's).</summary>
    public int Offset { get; }

    /// <summary>The bytes the node covers.</summary>
    public int Width { get; }

    /// <summary>An integer leaf's storage type (the type name for every other node).</summary>
    public string StorageType { get; }

    /// <summary>Whether an integer leaf is signed.</summary>
    public bool IsSigned { get; }

    /// <summary>A bulk float or ushort leaf's components per element (1 otherwise).</summary>
    public int ComponentsPerElement { get; }

    /// <summary>A struct node's fields in decoded order (empty otherwise).</summary>
    public IReadOnlyList<Member> Fields => _fields;

    /// <summary>A list node's items (empty otherwise).</summary>
    public IReadOnlyList<NifPackedStructNode> Items => _items;

    /// <summary>
    ///     Finds a struct node's field by name and ordinal, as <see cref="NifStructValue.TryGet" /> finds a decoded one.
    /// </summary>
    public bool TryGetField(string name, [MaybeNullWhen(false)] out NifPackedStructNode node, int ordinal = 0)
    {
        foreach (var field in _fields)
        {
            if (field.Ordinal == ordinal && string.Equals(field.Name, name, StringComparison.Ordinal))
            {
                node = field.Node;
                return true;
            }
        }

        node = null;
        return false;
    }

    /// <summary>Rebuilds the decoded value from one element's bytes.</summary>
    /// <param name="element">The element, at least <see cref="Offset" /> plus <see cref="Width" /> bytes long.</param>
    public NifValue Materialize(ReadOnlySpan<byte> element)
    {
        switch (Kind)
        {
            case NifValueKind.Struct:
                var fields = new NifField[_fields.Length];
                for (var i = 0; i < fields.Length; i++)
                {
                    var field = _fields[i];
                    fields[i] = new NifField(field.Name, field.Ordinal, field.DeclarationIndex,
                        field.Node.Materialize(element));
                }

                return new NifStructValue(TypeName, fields);
            case NifValueKind.Array:
                var items = new NifValue[_items.Length];
                for (var i = 0; i < items.Length; i++)
                {
                    items[i] = _items[i].Materialize(element);
                }

                return new NifArrayValue(TypeName, items, false);
            case NifValueKind.Integer:
                return new NifIntegerValue(TypeName, StorageType, Width, IsSigned,
                    ReadInteger(element.Slice(Offset, Width)));
            case NifValueKind.Float:
                return new NifFloatValue(TypeName, BinaryPrimitives.ReadUInt32LittleEndian(element.Slice(Offset, 4)));
            case NifValueKind.HalfFloat:
                return new NifHalfFloatValue(TypeName,
                    BinaryPrimitives.ReadUInt16LittleEndian(element.Slice(Offset, 2)));
            case NifValueKind.ByteArray:
                return new NifByteArrayValue(TypeName, element.Slice(Offset, Width).ToArray());
            case NifValueKind.FloatArray:
                var bits = new uint[Width / 4];
                for (var i = 0; i < bits.Length; i++)
                {
                    bits[i] = BinaryPrimitives.ReadUInt32LittleEndian(element.Slice(Offset + i * 4, 4));
                }

                return new NifFloatArrayValue(TypeName, ComponentsPerElement, bits);
            case NifValueKind.UInt16Array:
                var values = new ushort[Width / 2];
                for (var i = 0; i < values.Length; i++)
                {
                    values[i] = BinaryPrimitives.ReadUInt16LittleEndian(element.Slice(Offset + i * 2, 2));
                }

                return new NifUInt16ArrayValue(TypeName, ComponentsPerElement, values);
            default:
                throw new InvalidOperationException($"A packed layout holds no {Kind} node.");
        }
    }

    /// <summary>
    ///     Learns the node of one decoded value whose leaves start at <paramref name="offset" /> of
    ///     <paramref name="element" />, advancing the offset past them. Null when the value holds a shape no layout can
    ///     rebuild (a reference, a string, rows, a packed array) or a leaf whose bits are not the bytes at its offset.
    /// </summary>
    internal static NifPackedStructNode? Learn(NifValue value, ReadOnlySpan<byte> element,
        List<NifPackedStructNode> leaves, ref int offset)
    {
        var start = offset;
        switch (value)
        {
            case NifStructValue structure:
                var fields = new Member[structure.Fields.Count];
                for (var i = 0; i < fields.Length; i++)
                {
                    var field = structure.Fields[i];
                    if (Learn(field.Value, element, leaves, ref offset) is not { } child)
                    {
                        return null;
                    }

                    fields[i] = new Member(field.Name, field.Ordinal, field.DeclarationIndex, child);
                }

                return new NifPackedStructNode(NifValueKind.Struct, structure.TypeName, start, offset - start,
                    structure.TypeName, false, 1, fields, []);
            case NifArrayValue { IsRows: false } array when array.Items is not NifPackedStructArray:
                var items = new NifPackedStructNode[array.Count];
                for (var i = 0; i < items.Length; i++)
                {
                    if (Learn(array.Items[i], element, leaves, ref offset) is not { } item)
                    {
                        return null;
                    }

                    items[i] = item;
                }

                return new NifPackedStructNode(NifValueKind.Array, array.TypeName, start, offset - start,
                    array.TypeName, false, 1, [], items);
            case NifIntegerValue integer:
                return Fits(element, offset, integer.ByteWidth) &&
                       ReadInteger(element.Slice(offset, integer.ByteWidth)) == integer.RawBits
                    ? Add(new NifPackedStructNode(NifValueKind.Integer, integer.TypeName, offset, integer.ByteWidth,
                        integer.StorageType, integer.IsSigned, 1, [], []), leaves, ref offset)
                    : null;
            case NifFloatValue single:
                return Fits(element, offset, 4) &&
                       BinaryPrimitives.ReadUInt32LittleEndian(element.Slice(offset, 4)) == single.RawBits
                    ? Add(Leaf(NifValueKind.Float, single.TypeName, offset, 4, 1), leaves, ref offset)
                    : null;
            case NifHalfFloatValue half:
                return Fits(element, offset, 2) &&
                       BinaryPrimitives.ReadUInt16LittleEndian(element.Slice(offset, 2)) == half.RawBits
                    ? Add(Leaf(NifValueKind.HalfFloat, half.TypeName, offset, 2, 1), leaves, ref offset)
                    : null;
            case NifByteArrayValue bytes:
                return Fits(element, offset, bytes.Count) &&
                       element.Slice(offset, bytes.Count).SequenceEqual(bytes.Bytes.Span)
                    ? Add(Leaf(NifValueKind.ByteArray, bytes.TypeName, offset, bytes.Count, 1), leaves, ref offset)
                    : null;
            case NifFloatArrayValue floats:
                return SameFloats(element, offset, floats.Bits)
                    ? Add(Leaf(NifValueKind.FloatArray, floats.TypeName, offset, floats.Bits.Length * 4,
                        floats.ComponentsPerElement), leaves, ref offset)
                    : null;
            case NifUInt16ArrayValue shorts:
                return SameShorts(element, offset, shorts.Values)
                    ? Add(Leaf(NifValueKind.UInt16Array, shorts.TypeName, offset, shorts.Values.Length * 2,
                        shorts.ComponentsPerElement), leaves, ref offset)
                    : null;
            default:
                return null;
        }
    }

    private static NifPackedStructNode Leaf(NifValueKind kind, string typeName, int offset, int width,
        int componentsPerElement)
    {
        return new NifPackedStructNode(kind, typeName, offset, width, typeName, false, componentsPerElement, [], []);
    }

    private static NifPackedStructNode Add(NifPackedStructNode leaf, List<NifPackedStructNode> leaves, ref int offset)
    {
        leaves.Add(leaf);
        offset += leaf.Width;
        return leaf;
    }

    private static bool Fits(ReadOnlySpan<byte> element, int offset, int width)
    {
        return width >= 0 && offset <= element.Length - width;
    }

    private static bool SameFloats(ReadOnlySpan<byte> element, int offset, ReadOnlySpan<uint> bits)
    {
        if (!Fits(element, offset, bits.Length * 4))
        {
            return false;
        }

        for (var i = 0; i < bits.Length; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(element.Slice(offset + i * 4, 4)) != bits[i])
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameShorts(ReadOnlySpan<byte> element, int offset, ReadOnlySpan<ushort> values)
    {
        if (!Fits(element, offset, values.Length * 2))
        {
            return false;
        }

        for (var i = 0; i < values.Length; i++)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(element.Slice(offset + i * 2, 2)) != values[i])
            {
                return false;
            }
        }

        return true;
    }

    private static ulong ReadInteger(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length switch
        {
            1 => bytes[0],
            2 => BinaryPrimitives.ReadUInt16LittleEndian(bytes),
            4 => BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            8 => BinaryPrimitives.ReadUInt64LittleEndian(bytes),
            _ => throw new ArgumentOutOfRangeException(nameof(bytes), bytes.Length, "Integer width must be 1, 2, 4 or 8.")
        };
    }

    /// <summary>One field of a struct node.</summary>
    /// <param name="Name">The nif.xml field name.</param>
    /// <param name="Ordinal">The count of earlier decoded fields with the same name in the struct.</param>
    /// <param name="DeclarationIndex">The field's position in the definition's field list.</param>
    /// <param name="Node">The field's value node.</param>
    public sealed record Member(string Name, int Ordinal, int DeclarationIndex, NifPackedStructNode Node);
}
