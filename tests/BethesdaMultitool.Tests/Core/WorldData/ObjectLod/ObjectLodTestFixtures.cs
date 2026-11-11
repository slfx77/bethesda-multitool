using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.WorldData.ObjectLod;

/// <summary>
///     Hand-laid Fallout 76 object LOD fixtures, written from nif.xml and the BA2 layout without BMT's readers or its
///     hash: a <c>.lod</c> file (int16, int16, int32, int32, int32 little-endian), a BS 155 <c>.bto</c> whose root
///     BSMultiBoundNode holds one BSDistantObjectInstancedNode (nif.xml 18753-18783 on the BSMultiBoundNode base:
///     NiObjectNET, NiAVObject without Properties, NiNode without Effects, Multi Bound, Culling Mode, Num Instances, the
///     instances, three BSShaderTextureArray) and one BSDistantObjectExtraData, and an uncompressed version 1 GNRL BA2
///     (24-byte header, 36-byte records, data, a u16-length name table) whose hashes this file computes itself with a
///     bitwise CRC-32 (initial 0, no final complement).
/// </summary>
internal static class ObjectLodTestFixtures
{
    /// <summary>The Fallout 76 BS stream version.</summary>
    public const uint BsVersion = 155;

    /// <summary>"nif\0" as a BSResourceID stores it.</summary>
    public static readonly byte[] NifExtension = "nif\0"u8.ToArray();

    /// <summary>Appalachia's <c>.lod</c> bytes as shipped (claim A1).</summary>
    public static readonly byte[] AppalachiaLod =
        [0x42, 0xFF, 0x23, 0xFF, 0x00, 0x02, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00, 0x00];

    /// <summary>A <c>.lod</c> file.</summary>
    public static byte[] Lod(short swX, short swY, int gridCells, int minLevel, int maxLevel)
    {
        var bytes = new byte[16];
        BinaryPrimitives.WriteInt16LittleEndian(bytes, swX);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2), swY);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), gridCells);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), minLevel);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), maxLevel);
        return bytes;
    }

    /// <summary>
    ///     An instanced block: 0 BSMultiBoundNode "DistantLOD_x_y_DIM_L" (identity, child 1, plus child 2 when
    ///     <paramref name="secondInstancedNode" />), 1 BSDistantObjectInstancedNode "InstancedShapes" at
    ///     <paramref name="translation" /> (identity rotation, scale 1, no children, cull mode 1, extra data the last
    ///     block), an optional second instanced node, and a BSDistantObjectExtraData (flags 16). Optional parent, flags
    ///     and transform overrides exercise model-expansion refusal without changing the normal retail-layout fixture.
    ///     <paramref name="trailingNodeBytes" /> appends bytes to the node's body, which its Block Size then counts.
    /// </summary>
    public static byte[] InstancedBto(int level, int x, int y, (float X, float Y, float Z) translation,
        IReadOnlyList<FixtureInstance> instances, IReadOnlyList<int[]> textureWidths, int trailingNodeBytes = 0,
        bool secondInstancedNode = false, (float X, float Y, float Z)? rootTranslation = null,
        float[]? nodeRotation = null, float nodeScale = 1f, bool indirectParent = false,
        bool repeatedChild = false, uint rootFlags = 0x0E, uint nodeFlags = 0x0E)
    {
        var builder = new NifTestFileBuilder(false, BsVersion, 12);
        var rootName = builder.AddString(string.Create(CultureInfo.InvariantCulture, $"DistantLOD_{x}_{y}_DIM_{level}"));
        var nodeName = builder.AddString("InstancedShapes");
        var bridgeIndex = secondInstancedNode ? 3 : 2;
        var extraIndex = bridgeIndex + (indirectParent ? 1 : 0);
        int[] directChildren = secondInstancedNode ? [1, 2] : repeatedChild ? [1, 1] : [1];
        int[] children = indirectParent ? [bridgeIndex] : directChildren;
        builder.AddBlock("BSMultiBoundNode", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, rootName);
            AvObject(w, rootTranslation ?? (0f, 0f, 0f), flags: rootFlags);
            w.U32((uint)children.Length);
            foreach (var child in children)
            {
                w.Ref(child);
            }

            w.Ref(-1).U32(0);
        });
        builder.AddBlock("BSDistantObjectInstancedNode",
            w => InstancedNode(w, nodeName, extraIndex, translation, instances, textureWidths, trailingNodeBytes,
                nodeRotation, nodeScale, nodeFlags));
        if (secondInstancedNode)
        {
            builder.AddBlock("BSDistantObjectInstancedNode",
                w => InstancedNode(w, nodeName, extraIndex, translation, instances, textureWidths, 0));
        }

        if (indirectParent)
        {
            builder.AddBlock("NiNode", w =>
            {
                NifTestBlockLayouts.ObjectNet(w, -1);
                AvObject(w, (0f, 0f, 0f));
                w.U32((uint)directChildren.Length);
                foreach (var child in directChildren)
                {
                    w.Ref(child);
                }
            });
        }

        builder.AddBlock("BSDistantObjectExtraData", w => w.StringIndex(-1).U32(16));
        return builder.Build();
    }

    /// <summary>A merged-only block: a BS 155 scene with one BSSubIndexTriShape and no instanced node.</summary>
    public static byte[] MergedBto()
    {
        return NifK7Fallout76Fixtures.Scene(shapeType: "BSSubIndexTriShape");
    }

    /// <summary>CRC-32, reflected 0xEDB88320, initial 0, no final complement, bit by bit over the folded ASCII text.</summary>
    public static uint Crc32InitZero(string text)
    {
        var crc = 0u;
        foreach (var raw in text)
        {
            var c = raw == '/' ? '\\' : char.ToLowerInvariant(raw);
            crc ^= (byte)c;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return crc;
    }

    /// <summary>The triple a GNRL record stores for a path (directory, stem, extension), by <see cref="Crc32InitZero" />.</summary>
    public static (uint FileHash, string Extension, uint DirectoryHash) Triple(string path)
    {
        var normalized = path.Replace('/', '\\');
        var slash = normalized.LastIndexOf('\\');
        var dot = normalized.LastIndexOf('.');
        return (Crc32InitZero(normalized[(slash + 1)..dot]), normalized[(dot + 1)..].ToLowerInvariant(),
            Crc32InitZero(normalized[..slash]));
    }

    /// <summary>Writes an uncompressed version 1 GNRL BA2 holding the entries in order.</summary>
    public static void WriteGeneralArchive(string path, IReadOnlyList<(string Name, byte[] Data)> entries)
    {
        const int headerSize = 24;
        const int recordSize = 36;
        var offset = (ulong)(headerSize + recordSize * entries.Count);
        var offsets = new List<ulong>();
        foreach (var (_, data) in entries)
        {
            offsets.Add(offset);
            offset += (ulong)data.Length;
        }

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            writer.Write("BTDX"u8.ToArray());
            writer.Write(1u);
            writer.Write("GNRL"u8.ToArray());
            writer.Write((uint)entries.Count);
            writer.Write(offset);
            for (var i = 0; i < entries.Count; i++)
            {
                var (fileHash, extension, directoryHash) = Triple(entries[i].Name);
                var extensionBytes = new byte[4];
                Encoding.ASCII.GetBytes(extension).CopyTo(extensionBytes, 0);
                writer.Write(fileHash);
                writer.Write(extensionBytes);
                writer.Write(directoryHash);
                writer.Write(0u);
                writer.Write(offsets[i]);
                writer.Write(0u);
                writer.Write((uint)entries[i].Data.Length);
                writer.Write(0xBAADF00Du);
            }

            foreach (var (_, data) in entries)
            {
                writer.Write(data);
            }

            foreach (var (name, _) in entries)
            {
                var bytes = Encoding.UTF8.GetBytes(name);
                writer.Write((ushort)bytes.Length);
                writer.Write(bytes);
            }
        }

        File.WriteAllBytes(path, stream.ToArray());
    }

    private static void InstancedNode(NifTestBlockWriter w, int name, int extraIndex,
        (float X, float Y, float Z) translation, IReadOnlyList<FixtureInstance> instances,
        IReadOnlyList<int[]> textureWidths, int trailingBytes, float[]? rotation = null, float scale = 1f,
        uint flags = 0x0E)
    {
        NifTestBlockLayouts.ObjectNet(w, name, [extraIndex]);
        AvObject(w, translation, rotation, scale, flags);
        w.U32(0); // Num Children
        w.Ref(-1).U32(1); // Multi Bound, Culling Mode
        w.U32((uint)instances.Count);
        foreach (var instance in instances)
        {
            w.U32(instance.FileHash).Bytes(instance.Extension).U32(instance.DirectoryHash);
            w.U32((uint)instance.UnknownData.Count);
            foreach (var (unknown1, unknown2) in instance.UnknownData)
            {
                w.U32((uint)unknown1).U32((uint)(unknown1 >> 32)).U32(unknown2);
            }

            w.U32((uint)instance.Transforms.Count);
            foreach (var transform in instance.Transforms)
            {
                w.F32s(transform);
            }
        }

        for (var a = 0; a < 3; a++)
        {
            var widths = a < textureWidths.Count ? textureWidths[a] : [];
            w.U8(1).U32((uint)widths.Length);
            for (var s = 0; s < widths.Length; s++)
            {
                w.U32((uint)widths[s]);
                for (var p = 0; p < widths[s]; p++)
                {
                    w.SizedString(string.Create(CultureInfo.InvariantCulture,
                        $"textures\\lod\\generated\\array{a}\\layer{s}_{p}_d.dds"));
                }
            }
        }

        w.Bytes(new byte[trailingBytes]);
    }

    private static void AvObject(NifTestBlockWriter w, (float X, float Y, float Z) translation,
        float[]? rotation = null, float scale = 1f, uint flags = 0x0E)
    {
        w.U32(flags).F32s(translation.X, translation.Y, translation.Z);
        w.F32s(rotation ?? NifTestBlockLayouts.Identity);
        w.F32(scale).Ref(-1);
    }
}

/// <summary>One fixture instance.</summary>
/// <param name="FileHash">The stored File Hash.</param>
/// <param name="Extension">The four stored Extension bytes.</param>
/// <param name="DirectoryHash">The stored Directory Hash.</param>
/// <param name="UnknownData">The Unknown Data rows (uint64, uint).</param>
/// <param name="Transforms">The transforms, 16 floats each in file order.</param>
internal sealed record FixtureInstance(
    uint FileHash,
    byte[] Extension,
    uint DirectoryHash,
    IReadOnlyList<(ulong Unknown1, uint Unknown2)> UnknownData,
    IReadOnlyList<float[]> Transforms);
