using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>Independent source fixtures and reader plumbing for the Daggerfall scene tests.</summary>
internal static class DaggerfallSceneTestSupport
{
    /// <summary>The companion name the scene asks an ARCH3D id for.</summary>
    public const string MeshName = "5090";

    /// <summary>A second mesh id.</summary>
    public const string OtherMeshName = "42536";

    /// <summary>The mesh id of <see cref="VariantMesh" />.</summary>
    public const string VariantMeshName = "6060";

    /// <summary>
    ///     A square whose three planes store the sets FALL.EXE's texture remap changes in a dungeon (B5): TEXTURE.120 record 0
    ///     (a wall set of the dungeon table), TEXTURE.168 record 0 and TEXTURE.074 record 1.
    /// </summary>
    public static byte[] VariantMesh()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 8) { Radius = 362 };
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(256, 0, 256);
        mesh.AddPoint(0, 0, 256);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(120, 0), [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)]);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(168, 0), [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024)]);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(74, 1), [(0, 0, 0), (2, 1024, 1024), (3, 0, 1024)]);
        return mesh.Build();
    }

    /// <summary>
    ///     A CLIMATE.PAK of one value everywhere, written here independently of the parser: 500 u32 row offsets, every one
    ///     pointing at the single run (u16 count 1001, u8 value) after the table.
    /// </summary>
    public static byte[] ClimatePak(byte value)
    {
        var bytes = new byte[500 * 4 + 3];
        for (var row = 0; row < 500; row++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(row * 4), 500 * 4);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(500 * 4), 1001);
        bytes[500 * 4 + 2] = value;
        return bytes;
    }

    /// <summary>The composed document's material names (each placed mesh's materials and each sprite's).</summary>
    public static HashSet<string> MaterialNames(ModelDocument document)
    {
        return document.Materials.Select(static material => material.Name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    ///     Every mesh material row of a scene (<c>bmt.xngine.material</c>, kept once per distinct mesh) with a TEXTURE key
    ///     (archive 2 and up): its stored set, record and the set it is drawn from (the row's <c>drawnArchive</c>, else the
    ///     stored set).
    /// </summary>
    public static List<(int Stored, int Record, int Drawn)> MaterialArchives(ModelDocument document)
    {
        var rows = new List<(int Stored, int Record, int Drawn)>();
        foreach (var state in document.NativeStates.Where(static row => row.Kind == XnGineModelTextures.MaterialKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            var root = json.RootElement;
            var stored = root.GetProperty("archive").GetInt32();
            if (stored < 2)
            {
                continue;
            }

            var drawn = root.TryGetProperty("drawnArchive", out var value) ? value.GetInt32() : stored;
            rows.Add((stored, root.GetProperty("record").GetInt32(), drawn));
        }

        return rows;
    }

    /// <summary>
    ///     A square in the XZ plane (native units 0..256) with one solid-color plane (TEXTURE.000 record 5, palette index 5),
    ///     8-byte plane headers and header +20 = 0: the Daggerfall shape, needing only ART_PAL.COL.
    /// </summary>
    public static byte[] SolidMesh()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 8) { Radius = 362 };
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(256, 0, 256);
        mesh.AddPoint(0, 0, 256);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(0, 5), [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)]);
        return mesh.Build();
    }

    /// <summary>The same square with one textured plane, TEXTURE.002 record 0.</summary>
    public static byte[] TexturedMesh()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 8) { Radius = 362 };
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(256, 0, 256);
        mesh.AddPoint(0, 0, 256);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(2, 0), [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)]);
        return mesh.Build();
    }

    /// <summary>A 776-byte ART_PAL.COL whose entry i is (i, 255 - i, i / 2).</summary>
    public static byte[] Palette()
    {
        return XnGineTestTextureBuilder.ColFile(XnGineTestTextureBuilder.Rgb768(static i =>
            ((byte)i, (byte)(255 - i), (byte)(i / 2))));
    }

    /// <summary>
    ///     A chiral tetrahedron (native units, Y down): points (0, 0, 0), (256, 0, 0), (0, -512, 0) and (0, 0, 128), in two
    ///     solid-color triangles (TEXTURE.000 record 5) that touch all four points. A mirror image of it is not congruent
    ///     to it by any rotation, so its placed positions tell the engine's proper image from a mirror.
    /// </summary>
    public static byte[] ChiralMesh()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 8) { Radius = 512 };
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(0, -512, 0);
        mesh.AddPoint(0, 0, 128);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(0, 5), [(0, 0, 0), (1, 1024, 0), (2, 0, 1024)]);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(0, 5), [(0, 0, 0), (3, 0, 1024), (1, 1024, 0)]);
        return mesh.Build();
    }

    /// <summary>
    ///     A TEXTURE file of single-frame records of the given sizes (indices i % 4, so index 0 appears), with each record's
    ///     descriptor scale fields (+24 and +26) set to <paramref name="scale" />.
    /// </summary>
    /// <param name="scale">The raw scale of every record.</param>
    /// <param name="sizes">Each record's width and height.</param>
    /// <returns>The file.</returns>
    public static byte[] Sprites(short scale, params (int Width, int Height)[] sizes)
    {
        return ScaledSprites(scale, scale, sizes);
    }

    /// <summary>
    ///     A TEXTURE file of single-frame records of the given sizes (indices i % 4, so index 0 appears) with each record's
    ///     descriptor scale words set apart: <paramref name="scaleX" /> at +24 and <paramref name="scaleY" /> at +26.
    /// </summary>
    /// <param name="scaleX">The raw ScaleX of every record (header +0x18, the word FALL.EXE reads).</param>
    /// <param name="scaleY">The raw ScaleY of every record (header +0x1A, which FALL.EXE never reads).</param>
    /// <param name="sizes">Each record's width and height.</param>
    /// <returns>The file.</returns>
    public static byte[] ScaledSprites(short scaleX, short scaleY, params (int Width, int Height)[] sizes)
    {
        var records = sizes.Select(static size => new XnGineTestTextureBuilder.TextureRecord(size.Width, size.Height,
            [Enumerable.Range(0, size.Width * size.Height).Select(static i => (byte)(i % 4)).ToArray()])).ToArray();
        var (bytes, ranges) = XnGineTestTextureBuilder.TextureFile("Lights", records);
        foreach (var (start, _) in ranges)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(start + 24), scaleX);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(start + 26), scaleY);
        }

        return bytes;
    }

    /// <summary>A TEXTURE file whose record 0 is a 2 by 2 three-frame record.</summary>
    public static byte[] AnimatedSprite()
    {
        var (bytes, _) = XnGineTestTextureBuilder.TextureFile("Torches",
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[0, 1, 2, 3], [1, 1, 1, 1], [2, 2, 2, 2]]));
        return bytes;
    }

    /// <summary>
    ///     A FLATS.CFG in the retail layout, written here independently of the parser: per entry "archive record", the
    ///     caption, the flag line and three value lines (25, 22, 368), CRLF line ends, a blank line after each entry.
    /// </summary>
    /// <param name="entries">The entries, in file order.</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] FlatsConfig(params (int Archive, int Record, string Caption, string Flags)[] entries)
    {
        var text = new StringBuilder();
        foreach (var (archive, record, caption, flags) in entries)
        {
            text.Append(CultureInfo.InvariantCulture, $"{archive} {record}\r\n{caption}\r\n{flags}\r\n");
            text.Append("25\r\n22\r\n368\r\n\r\n");
        }

        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>The usual companions: the two meshes, the palette, TEXTURE.002 and TEXTURE.210 (two scaled sprites).</summary>
    public static Dictionary<string, byte[]> Companions(short scale = 0)
    {
        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [MeshName] = SolidMesh(),
            [OtherMeshName] = TexturedMesh(),
            ["ART_PAL.COL"] = Palette(),
            ["TEXTURE.002"] = Sprites(0, (2, 2)),
            ["TEXTURE.210"] = Sprites(scale, (2, 4), (3, 3)),
            ["TEXTURE.199"] = Sprites(0, (4, 4))
        };
    }

    /// <summary>Reads one RDB block with in-memory sibling companions and disposes the per-read cache.</summary>
    public static ModelReadResult ReadBlock(byte[] block, IReadOnlyDictionary<string, byte[]>? companions = null,
        ModelReadPurpose purpose = ModelReadPurpose.Inspection, IXnGineTextureCodec? codec = null,
        IReadOnlyDictionary<string, string>? options = null, ModelNativeDetail detail = ModelNativeDetail.Metadata,
        ModelCompanionResolver? resolver = null, CancellationToken cancellationToken = default)
    {
        return Read(new DaggerfallRdbSceneModelReader(codec ?? XnGineTextureCodec.Instance), "N0000002.RDB", block,
            companions, purpose, options, detail, resolver, cancellationToken);
    }

    /// <summary>Reads one dungeon record with in-memory sibling companions (its blocks among them).</summary>
    public static ModelReadResult ReadDungeon(byte[] record, IReadOnlyDictionary<string, byte[]> companions,
        ModelReadPurpose purpose = ModelReadPurpose.Inspection, IXnGineTextureCodec? codec = null,
        ModelCompanionResolver? resolver = null, ModelNativeDetail detail = ModelNativeDetail.Metadata,
        CancellationToken cancellationToken = default)
    {
        return Read(new DaggerfallDungeonSceneModelReader(codec ?? XnGineTextureCodec.Instance), "Test Hold", record,
            companions, purpose, null, detail, resolver, cancellationToken);
    }

    /// <summary>The placement root a document names with an identity.</summary>
    public static SceneNode Root(ModelDocument document, string identity)
    {
        return Assert.Single(document.Nodes, node => string.Equals(node.Name, identity, StringComparison.Ordinal));
    }

    /// <summary>
    ///     One TEXTURE.199 marker of an RDB or dungeon scene (B5: the markers are rows, not nodes): the markers-row entry of
    ///     the placed block in <paramref name="slot" /> (null for a block read alone) with the object ordinal
    ///     <paramref name="ordinal" />, as its document position and role. Fails unless exactly one entry matches.
    /// </summary>
    public static (Vector3 Position, string? Role) Marker(ModelDocument document, int? slot, int ordinal)
    {
        var found = new List<(Vector3 Position, string? Role)>();
        foreach (var state in document.NativeStates.Where(static row => row.Kind == DaggerfallSceneNativeState.MarkersKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            var slotValue = json.RootElement.GetProperty("slot");
            int? rowSlot = slotValue.ValueKind == JsonValueKind.Null ? null : slotValue.GetInt32();
            if (rowSlot != slot)
            {
                continue;
            }

            foreach (var marker in json.RootElement.GetProperty("markers").EnumerateArray())
            {
                if (marker.GetProperty("ordinal").GetInt32() != ordinal)
                {
                    continue;
                }

                var position = marker.GetProperty("documentPosition").EnumerateArray()
                    .Select(static value => value.GetSingle()).ToArray();
                found.Add((new Vector3(position[0], position[1], position[2]), marker.GetProperty("role").GetString()));
            }
        }

        return Assert.Single(found);
    }

    /// <summary>The determinant of a row-vector matrix's linear part.</summary>
    public static double Determinant(System.Numerics.Matrix4x4 m)
    {
        return (double)m.M11 * ((double)m.M22 * m.M33 - (double)m.M23 * m.M32) -
               (double)m.M12 * ((double)m.M21 * m.M33 - (double)m.M23 * m.M31) +
               (double)m.M13 * ((double)m.M21 * m.M32 - (double)m.M22 * m.M31);
    }

    private static ModelReadResult Read(IModelSourceReader reader, string path, byte[] bytes,
        IReadOnlyDictionary<string, byte[]>? companions, ModelReadPurpose purpose,
        IReadOnlyDictionary<string, string>? options, ModelNativeDetail detail, ModelCompanionResolver? resolver,
        CancellationToken cancellationToken)
    {
        var source = new InMemoryAssetSource("daggerfall-scene");
        foreach (var pair in companions ?? new Dictionary<string, byte[]>())
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add(path, bytes));
        using var stream = new MemoryStream(bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, detail, options, resolver, purpose);
            var result = reader.Read(item, context, cancellationToken);
            SceneValidation.ValidateStructure(result.Document, cancellationToken);
            return result;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
