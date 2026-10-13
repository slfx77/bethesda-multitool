using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     The native rows of the two object mesh readers (BoS level plan, slice S8): what the document does not interpret,
///     kept as JSON at every detail level (header fields and tables, weight entries, shell normals, skinning lanes, the
///     bytes between an Xbox segment table and its index buffer), with the whole section as raw bytes under full native
///     detail. Every row stays well inside Shared's 1 MiB text budget on the largest retail section (198,094 bytes).
/// </summary>
internal static class BosMeshModelNativeState
{
    /// <summary>The PS2 header row: every header field, the offset table, the header tables and the variants.</summary>
    public const string Ps2HeaderKind = "bmt.bos.mesh.ps2.header";

    /// <summary>The PS2 submesh rows: one per submesh, its batches with their weights, walks and shell normals.</summary>
    public const string Ps2SubmeshKind = "bmt.bos.mesh.ps2.submesh";

    /// <summary>The Xbox header row: fields, bone tables, segment table, draws and the bytes before the index buffer.</summary>
    public const string XboxHeaderKind = "bmt.bos.mesh.xbox.header";

    /// <summary>The Xbox vertex row: each vertex's bytes after its 16-byte position, normal and UV.</summary>
    public const string XboxVerticesKind = "bmt.bos.mesh.xbox.vertices";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    private static SceneElementRef Document => new(SceneElementKind.Document);

    /// <summary>The PS2 rows: the header (raw section under full detail), then one row per submesh.</summary>
    public static List<SceneNativeState> Ps2(BosPs2Mesh mesh, byte[] bytes, string sha256,
        IReadOnlyList<BosMeshPart> parts, AssetReference reference, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(parts);
        var variants = new JsonArray();
        foreach (var variant in mesh.Variants)
        {
            variants.Add((JsonNode)new JsonArray(Hex(variant.Show), Hex(variant.Hide)));
        }

        var tablesLength = mesh.SubmeshOffsets[0] - mesh.TableEnd;
        var header = new JsonObject
        {
            ["length"] = mesh.Length,
            ["sha256"] = sha256,
            ["wearerMask"] = Hex(mesh.WearerMask),
            ["hiddenMask"] = Hex(mesh.HiddenMask),
            ["defaultVisibleMask"] = Hex(mesh.DefaultVisibleMask),
            ["flags"] = mesh.Flags,
            ["submeshes"] = mesh.SubmeshCount,
            ["hardpoint"] = mesh.Hardpoint,
            ["word14"] = mesh.Word14,
            ["alpha1"] = Hex(mesh.Alpha1),
            ["alpha2Fix"] = mesh.Alpha2Fix,
            ["variantTableQword"] = mesh.VariantTableQword,
            ["hardpointTableQword"] = mesh.HardpointTableQword,
            ["extraTableQword"] = mesh.ExtraTableQword,
            ["word24"] = mesh.Word24,
            ["offsets"] = new JsonArray(mesh.SubmeshOffsets.Select(static offset => (JsonNode?)offset).ToArray()),
            ["headerTables"] = new JsonObject
            {
                ["offset"] = mesh.TableEnd,
                ["length"] = tablesLength,
                ["hex"] = Convert.ToHexString(bytes, mesh.TableEnd, tablesLength),
                ["note"] = "the bytes between the offset table and the first span: the variant table (flag 0x02) and " +
                           "the hardpoint table at +0x22 x 16 among others; not decoded"
            },
            ["variants"] = variants
        };
        var rows = new List<SceneNativeState>(parts.Count + 1)
        {
            Row(Document, Ps2HeaderKind, header, reference, "object mesh section", bytes, detail)
        };
        foreach (var submesh in mesh.Submeshes)
        {
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Node,
                    BosMeshModelDocument.SubmeshNode(submesh.Index)), Ps2SubmeshKind, PayloadVersion,
                Ps2Submesh(submesh, parts[submesh.Index]).ToJsonString(),
                new SceneSourceLocation(reference.ToString(), BosMeshModelDocument.SubmeshName(submesh.Index),
                    submesh.Offset, submesh.Length, reference)));
        }

        return rows;
    }

    /// <summary>The Xbox rows: the header (raw section under full detail) and the vertex row.</summary>
    public static List<SceneNativeState> Xbox(BosXboxMesh mesh, byte[] bytes, string sha256,
        IReadOnlyList<BosMeshPart> parts, AssetReference reference, ModelNativeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(parts);
        var draws = new JsonArray();
        foreach (var draw in mesh.DefaultDraws)
        {
            draws.Add((JsonNode)new JsonArray(draw.Batch, draw.FirstSegment, draw.SegmentEnd, draw.Start, draw.End));
        }

        var unreadLength = mesh.IndexBufferOffset - mesh.SegmentTableEnd;
        var header = new JsonObject
        {
            ["length"] = bytes.Length,
            ["sha256"] = sha256,
            ["stride"] = mesh.Stride,
            ["renderFlags"] = mesh.RenderFlags,
            ["byte11"] = bytes[0x11],
            ["byte13"] = bytes[0x13],
            ["wearerMask"] = Hex(mesh.WearerMask),
            ["hiddenMask"] = Hex(mesh.HiddenMask),
            ["defaultVisibleMask"] = Hex(mesh.DefaultVisibleMask),
            ["segmentCount"] = mesh.SegmentCount,
            ["segmentOffsets"] = new JsonArray(mesh.SegmentOffsets.Select(static offset => (JsonNode?)offset).ToArray()),
            ["gapIndices"] = mesh.GapIndexCount,
            ["secondBatchIndices"] = mesh.SecondBatchIndexCount,
            ["secondBatchDrawn"] = mesh.IsSecondBatchDrawn,
            ["rebindsBones"] = mesh.RebindsBones,
            ["boneTable"] = Convert.ToHexString(mesh.BonePaletteEntries.ToArray()),
            ["secondBoneTable"] = Convert.ToHexString(mesh.SecondBonePaletteEntries.ToArray()),
            ["bonePaletteRun"] = mesh.BonePalette.Count,
            ["indexBuffer"] = new JsonArray(mesh.IndexBufferOffset, mesh.StripIndices.Count),
            ["vertexBuffer"] = new JsonArray(mesh.VertexBufferOffset, mesh.Vertices.Count),
            ["shadow"] = new JsonArray(mesh.ShadowSlot, mesh.ShadowVertexCount),
            ["defaultDraws"] = draws,
            ["beforeIndexBuffer"] = new JsonObject
            {
                ["offset"] = mesh.SegmentTableEnd,
                ["length"] = unreadLength,
                ["hex"] = Convert.ToHexString(bytes, mesh.SegmentTableEnd, unreadLength),
                ["note"] = "the bytes between the segment table and the index buffer (the shadow volume when +0xA7 is " +
                           "not 0); not decoded"
            },
            ["parts"] = Parts(parts)
        };
        var lanes = Math.Max(0, mesh.Stride - 16);
        var laneBytes = new byte[lanes * mesh.Vertices.Count];
        for (var i = 0; i < mesh.Vertices.Count; i++)
        {
            bytes.AsSpan(mesh.VertexBufferOffset + 4 + i * mesh.Stride + 16, lanes).CopyTo(laneBytes.AsSpan(i * lanes));
        }

        var vertices = new JsonObject
        {
            ["stride"] = mesh.Stride,
            ["laneBytesPerVertex"] = lanes,
            ["lanes"] = Convert.ToHexString(laneBytes),
            ["note"] = "each vertex's bytes after its SHORT3 position, NORMSHORT3 normal and NORMSHORT2 UV: the FLOAT4 " +
                       "(bone x 4, weight, bone x 4, weight) and, at stride 38, the NORMSHORT3 halo vector"
        };
        return
        [
            Row(Document, XboxHeaderKind, header, reference, "object mesh section", bytes, detail),
            new SceneNativeState(Document, XboxVerticesKind, PayloadVersion, vertices.ToJsonString(),
                new SceneSourceLocation(reference.ToString(), "vertex buffer", mesh.VertexBufferOffset,
                    bytes.Length - mesh.VertexBufferOffset, reference))
        ];
    }

    private static JsonObject Ps2Submesh(BosPs2MeshSubmesh submesh, BosMeshPart part)
    {
        var batches = new JsonArray();
        foreach (var batch in submesh.Batches)
        {
            var read = batch.Batch;
            var weights = new byte[4 * read.Weights.Count];
            for (var i = 0; i < read.Weights.Count; i++)
            {
                var entry = read.Weights[i];
                weights[4 * i] = (byte)entry.X;
                weights[4 * i + 1] = (byte)entry.Y;
                weights[4 * i + 2] = (byte)entry.Z;
                weights[4 * i + 3] = (byte)entry.W;
            }

            var shell = new byte[3 * read.ShellNormals.Count];
            for (var i = 0; i < read.ShellNormals.Count; i++)
            {
                var normal = read.ShellNormals[i];
                shell[3 * i] = unchecked((byte)normal.X);
                shell[3 * i + 1] = unchecked((byte)normal.Y);
                shell[3 * i + 2] = unchecked((byte)normal.Z);
            }

            var walk = batch.Skin;
            batches.Add((JsonNode)new JsonObject
            {
                ["program"] = read.Program,
                ["pool"] = read.PoolCount,
                ["loops"] = read.LoopCount,
                ["registers"] = read.RegisterCount,
                ["prim"] = read.GifTags[0].Prim,
                ["uvWrites"] = read.UvWrites,
                ["drawn"] = batch.Strip.DrawnTriangles,
                ["kept"] = batch.Strip.Triangles.Count,
                ["indexRepeats"] = batch.Strip.IndexRepeatTriangles,
                ["undefinedSlots"] = batch.Strip.UndefinedSlots,
                ["weights"] = Convert.ToHexString(weights),
                ["weightWalk"] = new JsonObject
                {
                    ["exact"] = walk.IsExact,
                    ["entriesRead"] = walk.EntriesRead,
                    ["multiBoneVertices"] = walk.MultiBoneVertices,
                    ["summingTo255"] = walk.MultiBoneVerticesSummingToFull,
                    ["mostBones"] = walk.MostBones,
                    ["problem"] = walk.Problem
                },
                ["shellNormals"] = shell.Length == 0 ? null : Convert.ToHexString(shell)
            });
        }

        return new JsonObject
        {
            ["index"] = submesh.Index,
            ["offset"] = submesh.Offset,
            ["length"] = submesh.Length,
            ["visibleByDefault"] = part.VisibleByDefault,
            ["directs"] = submesh.Directs,
            ["vertices"] = part.Vertices.Length,
            ["triangles"] = part.Triangles,
            ["counts"] = Counts(part.Counts),
            ["batches"] = batches
        };
    }

    private static JsonArray Parts(IReadOnlyList<BosMeshPart> parts)
    {
        var array = new JsonArray();
        foreach (var part in parts)
        {
            array.Add((JsonNode)new JsonObject
            {
                ["index"] = part.Index,
                ["visibleByDefault"] = part.VisibleByDefault,
                ["vertices"] = part.Vertices.Length,
                ["triangles"] = part.Triangles,
                ["counts"] = Counts(part.Counts)
            });
        }

        return array;
    }

    private static JsonObject Counts(BosMeshGeometryCounts counts)
    {
        return new JsonObject
        {
            ["agreed"] = counts.Agreed,
            ["flipped"] = counts.Flipped,
            ["zeroArea"] = counts.ZeroArea,
            ["zeroNormalSum"] = counts.ZeroNormalSum,
            ["perpendicular"] = counts.Perpendicular,
            ["zeroNormals"] = counts.ZeroNormals,
            ["shortNormals"] = counts.ShortNormals,
            ["repairedNormals"] = counts.RepairedNormals,
            ["fallbackNormals"] = counts.FallbackNormals,
            ["cornersWithoutUv"] = counts.CornersWithoutUv,
            ["seamTriangles"] = counts.SeamTriangles
        };
    }

    private static SceneNativeState Row(SceneElementRef target, string kind, JsonObject payload,
        AssetReference reference, string element, byte[] bytes, ModelNativeDetail detail)
    {
        var location = new SceneSourceLocation(reference.ToString(), element, 0, bytes.Length, reference);
        return detail == ModelNativeDetail.Full
            ? new SceneNativeState(target, kind, PayloadVersion, payload.ToJsonString(), location,
                new ReadOnlyMemory<byte>(bytes))
            : new SceneNativeState(target, kind, PayloadVersion, payload.ToJsonString(), location);
    }

    private static string Hex(ulong value)
    {
        return "0x" + value.ToString("X16", CultureInfo.InvariantCulture);
    }
}
