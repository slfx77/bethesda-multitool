using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     A typed view of one strictly decoded <c>BSPackedCombinedSharedGeomDataExtra</c> (FO4-PRECOMBINE R9 steps 1 and 2;
///     F1, Read in Fallout4.exe 1.10.155 LoadBinary and the same as nif.xml:18710-18726 at BS 130): the shape's vertex
///     descriptor and totals, the two BS 0x80 values as stored (X2, not applied), and the objects in stored order. Each
///     object names one record of a <c>* - Geometry.csg</c> by (file hash, logical offset) and lists the instances that
///     place a copy of it.
/// </summary>
/// <remarks>
///     <para>
///         The view reads the decoded fields by nif.xml's names, as <c>ObjectLodInstancedBlock</c> reads its node, and
///         takes every Matrix33 as its nine floats in FIELD order, never by nif.xml's element names (m11, m21, ... name
///         a column-major reading of the same bytes). There is no byte-level parser and no version gate: the precombined
///         path is BS 130 only, and F1's BS 0x7B (LookupScale), 0x7E (NiBound) and 0x80 (two uints) gates stay
///         documented engine facts.
///     </para>
///     <para>
///         <see cref="TotalVertices" /> and <see cref="TotalPrimitives" /> are the extra's own totals; the shape builder
///         checks them against the instance-weighted object sums (R9 step 4).
///     </para>
/// </remarks>
/// <param name="VertexDesc">The extra's BSVertexDesc as stored.</param>
/// <param name="TotalVertices">The extra's total vertex count (the sum of vertices x instances, R9 step 4).</param>
/// <param name="TotalPrimitives">The extra's total triangle count (the sum of primitives x instances).</param>
/// <param name="UnknownFlags1">The first BS 0x80 uint, raw (X2; not applied, SA-7).</param>
/// <param name="UnknownFlags2">The second BS 0x80 uint, raw (X2; not applied, SA-7).</param>
/// <param name="Objects">The objects in stored order.</param>
internal sealed record PackedCombinedGeometryExtra(
    ulong VertexDesc,
    uint TotalVertices,
    uint TotalPrimitives,
    uint UnknownFlags1,
    uint UnknownFlags2,
    IReadOnlyList<PackedCombinedObject> Objects)
{
    /// <summary>The block type of the extra.</summary>
    public const string BlockType = "BSPackedCombinedSharedGeomDataExtra";

    /// <summary>Reads a strictly decoded extra block.</summary>
    /// <param name="block">The decoded block; it must be of <see cref="BlockType" /> and complete.</param>
    /// <param name="extra">The typed view when the block reads.</param>
    /// <param name="refusal">Why it does not.</param>
    /// <returns>True when every field reads.</returns>
    public static bool TryRead(NifDecodedBlock block, [NotNullWhen(true)] out PackedCombinedGeometryExtra? extra,
        [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(block);
        extra = null;
        if (!string.Equals(block.Type, BlockType, StringComparison.Ordinal))
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"block {block.Index} is a {block.Type}, not a {BlockType}");
            return false;
        }

        if (!block.IsComplete)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"the {BlockType} at block {block.Index} is incomplete: it consumed {block.ConsumedBytes} of its {block.Size} bytes{FailureText(block)}");
            return false;
        }

        try
        {
            var root = block.Root;
            var vertexDesc = ReadVertexDesc(root, block.Index);
            var totalVertices = ReadUInt32(root, "Num Vertices");
            var totalPrimitives = ReadUInt32(root, "Num Triangles");
            var flags1 = ReadUInt32(root, "Unknown Flags 1");
            var flags2 = ReadUInt32(root, "Unknown Flags 2");
            var count = ReadUInt32(root, "Num Data");
            var names = ItemsOrEmpty(root, "Object");
            var data = ItemsOrEmpty(root, "Object Data");
            if (names.Count != count || data.Count != count)
            {
                refusal = string.Create(CultureInfo.InvariantCulture,
                    $"the {BlockType} at block {block.Index} declares {count} objects but decoded {names.Count} names and {data.Count} data entries");
                return false;
            }

            var objects = new PackedCombinedObject[names.Count];
            for (var i = 0; i < objects.Length; i++)
            {
                objects[i] = ReadObject((NifStructValue)names[i], (NifStructValue)data[i], block.Index, i);
            }

            extra = new PackedCombinedGeometryExtra(vertexDesc, totalVertices, totalPrimitives, flags1, flags2,
                objects);
            refusal = null;
            return true;
        }
        catch (Exception exception) when (exception is InvalidDataException or KeyNotFoundException or
                                              InvalidCastException)
        {
            refusal = exception.Message;
            return false;
        }
    }

    private static PackedCombinedObject ReadObject(NifStructValue name, NifStructValue data, int blockIndex,
        int objectIndex)
    {
        var vertices = ReadCount(data, "Num Verts", blockIndex, objectIndex);
        var discarded = ReadUInt32(data, "LOD Levels");
        int[] primitives =
        [
            ReadCount(data, "Tri Count LOD0", blockIndex, objectIndex),
            ReadCount(data, "Tri Count LOD1", blockIndex, objectIndex),
            ReadCount(data, "Tri Count LOD2", blockIndex, objectIndex)
        ];
        int[] offsets =
        [
            ReadCount(data, "Tri Offset LOD0", blockIndex, objectIndex),
            ReadCount(data, "Tri Offset LOD1", blockIndex, objectIndex),
            ReadCount(data, "Tri Offset LOD2", blockIndex, objectIndex)
        ];
        var declared = ReadUInt32(data, "Num Combined");
        var combined = ItemsOrEmpty(data, "Combined");
        if (combined.Count != declared)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex} of block {blockIndex} declares {declared} instances but decoded {combined.Count}"));
        }

        var instances = new PackedCombinedInstance[combined.Count];
        for (var i = 0; i < instances.Length; i++)
        {
            instances[i] = ReadInstance((NifStructValue)combined[i], blockIndex, objectIndex, i);
        }

        var vertexDesc = ReadVertexDesc(data, blockIndex);
        return new PackedCombinedObject(ReadUInt32(name, "Filename Hash"), ReadUInt32(name, "Data Offset"), vertices,
            discarded, primitives, offsets, instances, vertexDesc);
    }

    private static PackedCombinedInstance ReadInstance(NifStructValue combined, int blockIndex, int objectIndex,
        int instanceIndex)
    {
        var lookupScale = combined.Get<NifFloatValue>("Grayscale to Palette Scale").Value;
        var transform = combined.Get<NifStructValue>("Transform");
        var rotation = transform.Get<NifStructValue>("Rotation").Fields;
        if (rotation.Count != 9)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"instance {instanceIndex} of object {objectIndex} of block {blockIndex}: the rotation decoded {rotation.Count} fields, not 9"));
        }

        Span<float> values = stackalloc float[PackedInstanceTransform.FloatCount];
        for (var i = 0; i < 9; i++)
        {
            // FIELD order: the nine floats as the file stores them (F2: F row c = f[3c .. 3c + 2]).
            values[i] = ((NifFloatValue)rotation[i].Value).Value;
        }

        var translation = ReadVector3(transform, "Translation");
        values[9] = translation.X;
        values[10] = translation.Y;
        values[11] = translation.Z;
        values[12] = transform.Get<NifFloatValue>("Scale").Value;

        var sphere = combined.Get<NifStructValue>("Bounding Sphere");
        var center = ReadVector3(sphere, "Center");
        var radius = sphere.Get<NifFloatValue>("Radius").Value;
        return new PackedCombinedInstance(lookupScale, new PackedInstanceTransform(values),
            new Vector4(center, radius));
    }

    private static ulong ReadVertexDesc(NifStructValue owner, int blockIndex)
    {
        return owner.Get("Vertex Desc") is NifIntegerValue { ByteWidth: 8 } descriptor
            ? descriptor.RawBits
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"block {blockIndex}: the Vertex Desc did not decode as a 64-bit BSVertexDesc"));
    }

    private static uint ReadUInt32(NifStructValue owner, string field)
    {
        return (uint)owner.Get<NifIntegerValue>(field).RawBits;
    }

    private static int ReadCount(NifStructValue owner, string field, int blockIndex, int objectIndex)
    {
        var value = ReadUInt32(owner, field);
        return value <= int.MaxValue
            ? (int)value
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"object {objectIndex} of block {blockIndex}: {field} {value} does not fit a count"));
    }

    private static Vector3 ReadVector3(NifStructValue owner, string field)
    {
        var vector = owner.Get<NifStructValue>(field);
        return new Vector3(vector.Get<NifFloatValue>("x").Value, vector.Get<NifFloatValue>("y").Value,
            vector.Get<NifFloatValue>("z").Value);
    }

    private static IReadOnlyList<NifValue> ItemsOrEmpty(NifStructValue owner, string field)
    {
        return owner.TryGet(field, out var found) && found is NifArrayValue array ? array.Items : [];
    }

    private static string FailureText(NifDecodedBlock block)
    {
        return block.Failure is { } failure ? " (" + failure.Message + ")" : string.Empty;
    }
}

/// <summary>
///     One object of a packed extra: a record of a <c>.csg</c> and the instances that place it (F1). Its three LOD
///     segments are (<see cref="Primitives" />[k] triangles from index offset <see cref="IndexOffsets" />[k]) over the
///     record's own index list.
/// </summary>
/// <param name="FileHash">The BSCRC32 of the lowercased <c>&lt;name&gt; - geometry</c> (R1).</param>
/// <param name="Offset">The record's logical offset in that file's inflated stream (F4).</param>
/// <param name="Vertices">The record's vertex count.</param>
/// <param name="DiscardedLodLevels">The u32 LoadBinary reads and discards ("LOD Levels" in nif.xml), as stored.</param>
/// <param name="Primitives">The triangle count of each of the three LOD segments.</param>
/// <param name="IndexOffsets">The first index of each segment in the record's index list.</param>
/// <param name="Instances">The instances in stored order.</param>
/// <param name="VertexDesc">The object's BSVertexDesc; its record must carry the same.</param>
internal sealed record PackedCombinedObject(
    uint FileHash,
    uint Offset,
    int Vertices,
    uint DiscardedLodLevels,
    int[] Primitives,
    int[] IndexOffsets,
    PackedCombinedInstance[] Instances,
    ulong VertexDesc)
{
    /// <summary>True when the object has triangles only in LOD2 (prims[0] = prims[1] = 0, prims[2] &gt; 0; R9b).</summary>
    public bool IsFarOnly => Primitives[0] == 0 && Primitives[1] == 0 && Primitives[2] > 0;

    /// <summary>True when the object has LOD0 or LOD1 triangles (prims[0] + prims[1] &gt; 0; R9b's NEAR source).</summary>
    public bool IsNearBearing => Primitives[0] > 0 || Primitives[1] > 0;

    /// <summary>The triangle count of all three segments.</summary>
    public int TotalPrimitives => Primitives[0] + Primitives[1] + Primitives[2];
}

/// <summary>One stored instance of a packed object (BSPackedGeomDataCombined, 72 bytes at BS 130).</summary>
/// <param name="LookupScale">The "Grayscale to Palette Scale" float, as stored (X1; not applied, SA-7).</param>
/// <param name="Transform">The NiTransform's 13 floats in file order.</param>
/// <param name="Bound">The NiBound: center in X, Y, Z and radius in W, as stored.</param>
internal readonly record struct PackedCombinedInstance(
    float LookupScale,
    PackedInstanceTransform Transform,
    Vector4 Bound);

/// <summary>
///     One stored NiTransform as its 13 floats in file order: the nine Matrix33 floats (F2: F row c = f[3c .. 3c + 2],
///     so a placed position is s (F p) + t), the translation and the scale. Equality and hashing compare the bit patterns
///     (R9b compares transforms bit for bit): +0 and -0 differ, and a NaN equals the same NaN.
/// </summary>
internal readonly struct PackedInstanceTransform : IEquatable<PackedInstanceTransform>
{
    /// <summary>The stored floats: nine rotation, three translation, one scale.</summary>
    public const int FloatCount = 13;

    private static readonly uint[] ZeroBits = new uint[FloatCount];
    private readonly uint[]? _bits;

    /// <summary>Creates a transform from its 13 floats in file order.</summary>
    /// <param name="fileOrder">Nine rotation floats, the translation, then the scale.</param>
    public PackedInstanceTransform(ReadOnlySpan<float> fileOrder)
    {
        if (fileOrder.Length != FloatCount)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A stored NiTransform has {FloatCount} floats, not {fileOrder.Length}."), nameof(fileOrder));
        }

        var bits = new uint[FloatCount];
        for (var i = 0; i < FloatCount; i++)
        {
            bits[i] = BitConverter.SingleToUInt32Bits(fileOrder[i]);
        }

        _bits = bits;
    }

    /// <summary>The translation (floats 9 to 11).</summary>
    public Vector3 Translation => new(this[9], this[10], this[11]);

    /// <summary>The uniform scale (float 12).</summary>
    public float Scale => this[12];

    private ReadOnlySpan<uint> Bits => _bits ?? ZeroBits;

    /// <summary>One stored float: 0 to 8 the rotation in file order, 9 to 11 the translation, 12 the scale.</summary>
    /// <param name="index">The float's index in file order.</param>
    public float this[int index] => BitConverter.UInt32BitsToSingle(Bits[index]);

    /// <summary>Creates a transform from a rotation in file order, a translation and a scale.</summary>
    /// <param name="rotation">The nine Matrix33 floats in file order.</param>
    /// <param name="translation">The translation.</param>
    /// <param name="scale">The scale.</param>
    /// <returns>The transform.</returns>
    public static PackedInstanceTransform Create(ReadOnlySpan<float> rotation, Vector3 translation, float scale)
    {
        if (rotation.Length != 9)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A Matrix33 has 9 floats, not {rotation.Length}."), nameof(rotation));
        }

        Span<float> values = stackalloc float[FloatCount];
        rotation.CopyTo(values);
        values[9] = translation.X;
        values[10] = translation.Y;
        values[11] = translation.Z;
        values[12] = scale;
        return new PackedInstanceTransform(values);
    }

    /// <summary>The 13 floats in file order (a copy).</summary>
    /// <returns>The floats.</returns>
    public float[] ToArray()
    {
        var values = new float[FloatCount];
        for (var i = 0; i < FloatCount; i++)
        {
            values[i] = this[i];
        }

        return values;
    }

    /// <inheritdoc />
    public bool Equals(PackedInstanceTransform other)
    {
        return Bits.SequenceEqual(other.Bits);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is PackedInstanceTransform other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var bits in Bits)
        {
            hash.Add(bits);
        }

        return hash.ToHashCode();
    }

    /// <summary>Bitwise equality.</summary>
    public static bool operator ==(PackedInstanceTransform left, PackedInstanceTransform right)
    {
        return left.Equals(right);
    }

    /// <summary>Bitwise inequality.</summary>
    public static bool operator !=(PackedInstanceTransform left, PackedInstanceTransform right)
    {
        return !left.Equals(right);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"F [{this[0]:R}, {this[1]:R}, {this[2]:R}; {this[3]:R}, {this[4]:R}, {this[5]:R}; {this[6]:R}, {this[7]:R}, {this[8]:R}] t ({this[9]:R}, {this[10]:R}, {this[11]:R}) s {this[12]:R}");
    }
}
