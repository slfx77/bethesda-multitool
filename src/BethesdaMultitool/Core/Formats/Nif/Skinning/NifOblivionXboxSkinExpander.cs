using System.Diagnostics.CodeAnalysis;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;

namespace BethesdaMultitool.Core.Formats.Nif.Skinning;

/// <summary>
///     Gives a skinned model of Oblivion's Xbox 360 disc the form the PC game's models have, so every reader of skinned
///     models takes it: the creatures, clothes, armor, heads, banners and ropes of the disc.
/// </summary>
/// <remarks>
///     <para>
///         The disc keeps a skinned shape's vertices, weights and bone indices in a BSPackedAdditionalGeometryData, in
///         the order of its skin partitions, which store only bones and faces; NiTriShapeData holds no vertices and no
///         triangles and NiSkinData no weights. Here the packed rows become the shape's vertices in their own order and
///         the partitions' faces its triangles, NiSkinData and NiSkinPartition get the weights, and the packed block
///         makes way for the "Tangent space" extra data a PC model has. No other block changes, and no block moves.
///     </para>
///     <para>
///         Measured on December 16, 2026 over the 1,583 packed skins of the disc's 730 files: the rows are as many as
///         the partitions' vertices on every one; against the Steam game's models (1,573 pairs) the weights equal the
///         partitions' within 0.00025 on all but one, whose shape differs, and the oriented triangles are the same on
///         1,543, the others being shapes whose vertices pair only by position. Weight k belongs to byte 3 - k of the
///         bone indices, which name the partition's bones. With one partition the rows are in the PC file's vertex
///         order, so a head's .egm fits as it does there.
///     </para>
/// </remarks>
internal static class NifOblivionXboxSkinExpander
{
    private const string TangentSpaceType = "NiBinaryExtraData";
    private const string TangentSpaceName = "Tangent space (binormal & tangent vectors)";
    private const string RefusalStem = "The skin of this Oblivion Xbox 360 model cannot be read: ";

    /// <summary>The header's export strings: author, process script and export script.</summary>
    private const int ExportStrings = 3;

    /// <summary>A bone's transform and bounding sphere in NiSkinData.</summary>
    private const int BoneBytes = 68;

    /// <summary>
    ///     Replaces a model that holds packed skins by its PC form; every other model stays as it is, the same array
    ///     and the same block list.
    /// </summary>
    /// <param name="data">The model's bytes.</param>
    /// <param name="nif">Its block list.</param>
    /// <param name="refusal">Why a packed skin cannot be read; null on success.</param>
    /// <returns>False when the model holds a packed skin of another form than the disc's.</returns>
    public static bool TryExpand(ref byte[] data, ref NifInfo nif, [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        refusal = null;
        if (!NifLittleEndianPackedGeometry.HoldsPackedGeometry(nif) || !nif.BlockTypeNames.Contains("NiSkinInstance"))
        {
            return true;
        }

        try
        {
            if (Expand(data, nif) is { } expanded)
            {
                nif = NifParser.Parse(expanded) ?? throw new InvalidDataException("its PC form does not parse");
                data = expanded;
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or OverflowException)
        {
            refusal = RefusalStem + exception.Message + ".";
            return false;
        }
    }

    private static byte[]? Expand(byte[] data, NifInfo nif)
    {
        var blocks = new Dictionary<int, byte[]>();
        var tangentSpaces = new HashSet<int>();
        foreach (var shape in nif.Blocks.Where(block => block.TypeName is "NiTriShape" or "NiTriStrips"))
        {
            var (geometry, skin, extraData) = ReadShape(data, nif, shape.Index);
            if (skin < 0 || ReadGeometry(data, nif, geometry) is not { } header ||
                NifLittleEndianPackedGeometry.ReadSkinned(data, nif, header.Packed) is not { } rows)
            {
                continue;
            }

            if (shape.TypeName != "NiTriShape")
            {
                throw new InvalidDataException($"shape {shape.Index} is an NiTriStrips, which no skin of the disc is");
            }

            var (skinData, partition, bones) = ReadInstance(data, nif, skin);
            List<NifOblivionXboxSkinPartition> partitions;
            using (var reader = Open(data, nif, partition, "NiSkinPartition"))
            {
                partitions = NifOblivionXboxSkinPartition.ReadAll(reader, bones);
            }

            if (partitions.Sum(static part => part.VertexCount) != rows.VertexCount)
            {
                throw new InvalidDataException(
                    $"shape {shape.Index} has {rows.VertexCount} packed vertices, and its partitions another number");
            }

            Add(blocks, shape.Index, WithExtraData(data, shape, extraData, header.Packed));
            Add(blocks, geometry, Geometry(header, rows, partitions));
            Add(blocks, skinData, SkinData(data, nif, skinData, rows, partitions));
            Add(blocks, partition, Partition(rows, partitions));
            Add(blocks, header.Packed, TangentSpace(rows));
            tangentSpaces.Add(header.Packed);
        }

        return blocks.Count == 0 ? null : WriteFile(data, nif, blocks, tangentSpaces);
    }

    private static void Add(Dictionary<int, byte[]> blocks, int index, byte[] bytes)
    {
        if (!blocks.TryAdd(index, bytes))
        {
            throw new InvalidDataException($"two skinned shapes share block {index}");
        }
    }

    /// <summary>A shape's data and skin refs, and the offset of its extra data count inside the block.</summary>
    private static (int Geometry, int Skin, int ExtraData) ReadShape(byte[] data, NifInfo nif, int index)
    {
        using var reader = Open(data, nif, index, null);
        Skip(reader, reader.ReadUInt32());
        var extraData = (int)reader.BaseStream.Position;

        // The extra data refs, then Controller, Flags, Translation, Rotation and Scale; then the property refs and the
        // Collision Object.
        Skip(reader, 4L * reader.ReadUInt32() + 4 + 2 + 12 + 36 + 4);
        Skip(reader, 4L * reader.ReadUInt32() + 4);
        var geometry = reader.ReadInt32();
        return (geometry, reader.ReadInt32(), extraData);
    }

    /// <summary>The fields of an NiTriShapeData the PC form keeps, or null when it names no packed block.</summary>
    private static GeometryHeader? ReadGeometry(byte[] data, NifInfo nif, int index)
    {
        using var reader = Open(data, nif, index, null);
        var group = reader.ReadInt32();
        var vertices = reader.ReadUInt16();
        var keepAndCompress = reader.ReadUInt16();
        Skip(reader, reader.ReadByte() != 0 ? 12L * vertices : 0);
        var flags = reader.ReadUInt16();
        if (reader.ReadByte() != 0)
        {
            Skip(reader, ((flags & 0x1000) != 0 ? 36L : 12L) * vertices);
        }

        var bound = reader.ReadBytes(16);
        Skip(reader, reader.ReadByte() != 0 ? 16L * vertices : 0);
        Skip(reader, 8L * vertices * (flags & 0x3F));
        var consistency = reader.ReadUInt16();
        var packed = reader.ReadInt32();
        return packed >= 0 && packed < nif.Blocks.Count &&
               nif.Blocks[packed].TypeName == NifLittleEndianPackedGeometry.PackedBlockType
            ? new GeometryHeader(group, keepAndCompress, flags, bound, consistency, packed)
            : null;
    }

    private static (int SkinData, int Partition, int Bones) ReadInstance(byte[] data, NifInfo nif, int index)
    {
        using var reader = Open(data, nif, index, "NiSkinInstance");
        var skinData = reader.ReadInt32();
        var partition = reader.ReadInt32();
        Skip(reader, 4); // Skeleton Root.
        return (skinData, partition, checked((int)reader.ReadUInt32()));
    }

    private static byte[] WithExtraData(byte[] data, BlockInfo shape, int countOffset, int added)
    {
        var old = data.AsSpan(shape.DataOffset, shape.Size);
        var count = BitConverter.ToUInt32(old[countOffset..]);
        var end = countOffset + 4 + (int)count * 4;
        return Write(writer =>
        {
            writer.Write(data, shape.DataOffset, countOffset);
            writer.Write(count + 1);
            writer.Write(data, shape.DataOffset + countOffset + 4, (int)count * 4);
            writer.Write(added);
            writer.Write(data, shape.DataOffset + end, shape.Size - end);
        });
    }

    private static byte[] Geometry(GeometryHeader header, NifLittleEndianPackedSkin rows,
        List<NifOblivionXboxSkinPartition> partitions)
    {
        var triangles = new List<ushort>();
        var first = 0;
        foreach (var partition in partitions)
        {
            foreach (var vertex in partition.Triangles())
            {
                triangles.Add((ushort)(first + vertex));
            }

            first += partition.VertexCount;
        }

        return Write(writer =>
        {
            writer.Write(header.GroupId);
            writer.Write((ushort)rows.VertexCount);
            writer.Write(header.KeepAndCompress);
            writer.Write((byte)1);
            Floats(writer, rows.Channels.Positions);

            // One UV set, and no tangents here: they are extra data on the PC.
            writer.Write((ushort)((header.Flags & ~0x103F) | 1));
            writer.Write((byte)1);
            Floats(writer, rows.Channels.Normals!);
            writer.Write(header.Bound);
            writer.Write((byte)(rows.Channels.VertexColors is null ? 0 : 1));
            foreach (var component in rows.Channels.VertexColors ?? [])
            {
                writer.Write(component / 255f);
            }

            Floats(writer, rows.Channels.UVs!);
            writer.Write(header.Consistency);
            writer.Write(-1); // Additional Data.
            writer.Write(checked((ushort)(triangles.Count / 3)));
            writer.Write((uint)triangles.Count);
            writer.Write((byte)1);
            Numbers(writer, triangles);
            writer.Write((ushort)0); // Num Match Groups.
        });
    }

    private static byte[] SkinData(byte[] data, NifInfo nif, int index, NifLittleEndianPackedSkin rows,
        List<NifOblivionXboxSkinPartition> partitions)
    {
        using var reader = Open(data, nif, index, "NiSkinData");
        var transform = reader.ReadBytes(52);
        var count = checked((int)reader.ReadUInt32());
        var stored = reader.ReadByte() != 0;
        var weights = new List<(ushort Vertex, float Weight)>?[count];
        var row = 0;
        foreach (var partition in partitions)
        {
            for (var end = row + partition.VertexCount; row < end; row++)
            {
                for (var k = 0; k < NifOblivionXboxSkinPartition.WeightsPerVertex; k++)
                {
                    var weight = rows.Weights[row * NifOblivionXboxSkinPartition.WeightsPerVertex + k];
                    if (weight == 0f)
                    {
                        continue;
                    }

                    var local = rows.BoneIndices[row * NifOblivionXboxSkinPartition.WeightsPerVertex + k];
                    if (local >= partition.Bones.Length || partition.Bones[local] >= count)
                    {
                        throw new InvalidDataException(
                            $"packed vertex {row} hangs on a bone its partition does not name");
                    }

                    (weights[partition.Bones[local]] ??= []).Add(((ushort)row, weight));
                }
            }
        }

        return Write(writer =>
        {
            writer.Write(transform);
            writer.Write(count);
            writer.Write((byte)1);
            foreach (var bone in weights)
            {
                var head = reader.ReadBytes(BoneBytes);
                if (head.Length != BoneBytes)
                {
                    throw new EndOfStreamException("NiSkinData ends inside its bones");
                }

                var skipped = reader.ReadUInt16();
                Skip(reader, stored ? 6L * skipped : 0);
                writer.Write(head);
                writer.Write((ushort)(bone?.Count ?? 0));
                foreach (var (vertex, weight) in bone ?? [])
                {
                    writer.Write(vertex);
                    writer.Write(weight);
                }
            }
        });
    }

    private static byte[] Partition(NifLittleEndianPackedSkin rows, List<NifOblivionXboxSkinPartition> partitions)
    {
        return Write(writer =>
        {
            writer.Write(partitions.Count);
            var first = 0;
            foreach (var partition in partitions)
            {
                var slots = partition.VertexCount * NifOblivionXboxSkinPartition.WeightsPerVertex;
                var slot = first * NifOblivionXboxSkinPartition.WeightsPerVertex;
                writer.Write(partition.VertexCount);
                writer.Write(partition.TriangleCount);
                writer.Write((ushort)partition.Bones.Length);
                writer.Write((ushort)partition.StripLengths.Length);
                writer.Write((ushort)NifOblivionXboxSkinPartition.WeightsPerVertex);
                Numbers(writer, partition.Bones);
                writer.Write((byte)1);
                Numbers(writer, Enumerable.Range(first, partition.VertexCount).Select(static row => (ushort)row));
                writer.Write((byte)1);
                Floats(writer, rows.Weights.AsSpan(slot, slots));
                Numbers(writer, partition.StripLengths);
                writer.Write((byte)(partition.Faces.Length > 0 ? 1 : 0));
                Numbers(writer, partition.Faces);
                writer.Write((byte)1);
                writer.Write(rows.BoneIndices.AsSpan(slot, slots));
                first += partition.VertexCount;
            }
        });
    }

    /// <summary>
    ///     The extra data as the Steam game's models have it: the vectors along V, then those along U (207 of 207
    ///     compared shapes; the other order is a quarter turn off).
    /// </summary>
    private static byte[] TangentSpace(NifLittleEndianPackedSkin rows)
    {
        return Write(writer =>
        {
            SizedString(writer, TangentSpaceName);
            writer.Write(rows.VertexCount * 24);
            Floats(writer, rows.Channels.Bitangents!);
            Floats(writer, rows.Channels.Tangents!);
        });
    }

    /// <summary>
    ///     The file with the given blocks in place of its own. A 20.0.0.5 header lists a type per block and no block
    ///     sizes, so only the replaced packed blocks' types change in it.
    /// </summary>
    private static byte[] WriteFile(byte[] data, NifInfo nif, Dictionary<int, byte[]> blocks,
        HashSet<int> tangentSpaces)
    {
        using var reader = new BinaryReader(new MemoryStream(data, false));
        while (reader.ReadByte() != '\n')
        {
            // The header's text line.
        }

        // Version, byte order, User Version and Num Blocks; then the BS version and its export strings.
        Skip(reader, 4 + 1 + 4 + 4 + 4);
        for (var i = 0; i < ExportStrings; i++)
        {
            Skip(reader, reader.ReadByte());
        }

        var head = (int)reader.BaseStream.Position;
        var types = new List<byte[]>();
        for (var count = reader.ReadUInt16(); count > 0; count--)
        {
            types.Add(reader.ReadBytes(checked((int)reader.ReadUInt32())));
        }

        var added = Encoding.ASCII.GetBytes(TangentSpaceType);
        var tangentType = types.FindIndex(type => type.AsSpan().SequenceEqual(added));
        if (tangentType < 0)
        {
            tangentType = types.Count;
            types.Add(added);
        }

        var typeOf = nif.Blocks.Select(_ => reader.ReadUInt16()).ToArray();
        var tail = (int)reader.BaseStream.Position;
        return Write(writer =>
        {
            writer.Write(data, 0, head);
            writer.Write((ushort)types.Count);
            foreach (var type in types)
            {
                writer.Write(type.Length);
                writer.Write(type);
            }

            for (var i = 0; i < typeOf.Length; i++)
            {
                writer.Write(tangentSpaces.Contains(i) ? (ushort)tangentType : typeOf[i]);
            }

            writer.Write(data, tail, nif.Blocks[0].DataOffset - tail);
            var at = nif.Blocks[0].DataOffset;
            foreach (var block in nif.Blocks)
            {
                if (block.DataOffset != at)
                {
                    throw new InvalidDataException($"block {block.Index} does not follow the one before it");
                }

                at += block.Size;
                if (blocks.TryGetValue(block.Index, out var bytes))
                {
                    writer.Write(bytes);
                }
                else
                {
                    writer.Write(data, block.DataOffset, block.Size);
                }
            }

            writer.Write(data, at, data.Length - at); // The footer.
        });
    }

    private static BinaryReader Open(byte[] data, NifInfo nif, int index, string? type)
    {
        if (index < 0 || index >= nif.Blocks.Count || (type is not null && nif.Blocks[index].TypeName != type))
        {
            throw new InvalidDataException($"block {index} is not the {type ?? "geometry data"} a shape names");
        }

        var block = nif.Blocks[index];
        if (block.DataOffset < 0 || block.Size < 0 || block.DataOffset > data.Length - block.Size)
        {
            throw new InvalidDataException($"block {index} lies outside the file");
        }

        return new BinaryReader(new MemoryStream(data, block.DataOffset, block.Size, false));
    }

    private static void Skip(BinaryReader reader, long count)
    {
        if (count > reader.BaseStream.Length - reader.BaseStream.Position)
        {
            throw new EndOfStreamException("a block ends early");
        }

        reader.BaseStream.Position += count;
    }

    private static byte[] Write(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            write(writer);
        }

        return stream.ToArray();
    }

    private static void SizedString(BinaryWriter writer, string text)
    {
        writer.Write(text.Length);
        writer.Write(Encoding.ASCII.GetBytes(text));
    }

    private static void Floats(BinaryWriter writer, ReadOnlySpan<float> values)
    {
        foreach (var value in values)
        {
            writer.Write(value);
        }
    }

    private static void Numbers(BinaryWriter writer, IEnumerable<ushort> values)
    {
        foreach (var value in values)
        {
            writer.Write(value);
        }
    }

    /// <summary>What the PC form keeps of a shape's geometry data.</summary>
    private sealed record GeometryHeader(
        int GroupId,
        ushort KeepAndCompress,
        ushort Flags,
        byte[] Bound,
        ushort Consistency,
        int Packed);
}
