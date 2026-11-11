using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     Bucket-B pin of the inline BSTriShape decode refactor (FO4-PRECOMBINE design 3.10, 3.14 and 4.2 B8; N-1, R4R-03,
///     R4R-04). The refactor keeps <c>DecoderVersion</c> 105 on the claim that the inline decode's output did not change,
///     and the stored decodes of every Fallout 4, Skyrim Special Edition and Fallout 76 inline BSTriShape come from that
///     loop. This file holds a private copy of HEAD's loop and segment rule (<see cref="HeadInlineDecode" />, transcribed
///     once from f68ef0d42 and never edited) and compares, on every BSTriShape-family block of six retail models, its
///     positions, normals, tangents, bitangents, UVs and colors with <see cref="BsVertexDataDecoder.Decode" /> bit for
///     bit, and its kept triangle list with <see cref="NifSubmeshExtractor.ExtractBsTriShape" />'s index for index.
///     <para>
///         The models, each read as one entry of its archive and checked by SHA-256 first (the hashes are the K6 and K5
///         oracles' rows in tests/.../Modeling/Samples/cut2-nif-k6-expectations.jsonl and cut2-nif-k5-expectations.jsonl,
///         and, for the ceiling panel, the stager's own read of the entry): from Fallout4 - Meshes.ba2 a half-precision
///         static (attributes 0x1B), a Full_Precision static collection (0x43B and 0x41B, with BSMeshLODTriShape
///         blocks), the <c>MetalIntCeiling</c> ceiling panel whose BSMeshLODTriShape (block 4, LOD sizes (8, 0, 8))
///         HEAD's exact-copy rule was written for, and a BSSubIndexTriShape body part; two Skyrim Special Edition statics
///         from <c>Data\Skyrim - Meshes0.bsa</c> of the staged build, resolved through
///         <see cref="RealAssetPaths.SampleDirectory" /> (the original Skyrim of <c>RealAssetPaths.Masters.Skyrim()</c>
///         holds no BSTriShape). The Skyrim rows skip when that archive is absent.
///     </para>
///     <para>
///         Near misses, so the comparison is not vacuous: the private loop run with the precision flag flipped differs on
///         every model; on the ceiling panel the copy's kept list is one segment (8 triangles) shorter than the full
///         stored list, so an extractor that kept every segment, or a refactored segment rule that matched nothing,
///         fails.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BsVertexDataDecoderRetailTests
{
    private const string Fallout4Meshes = "Fallout4 - Meshes.ba2";
    private const string SkyrimSeMeshes = "Skyrim - Meshes0.bsa";

    private const string SkyrimSeData =
        @"Builds\The Elder Scrolls V - Skyrim Special Edition (2026-8-31, Steam - Final)\Data";

    private static readonly HashSet<string> ShapeTypes = new(StringComparer.Ordinal)
    {
        "BSTriShape", "BSMeshLODTriShape", "BSSubIndexTriShape"
    };

    /// <summary>B8: the refactored decode equals HEAD's loop, array by array and bit for bit (see the type summary).</summary>
    /// <param name="skyrimSpecialEdition">True for a Skyrim SE row (the staged build's archive), else Fallout 4.</param>
    /// <param name="entry">The archive entry.</param>
    /// <param name="sha256">The entry's SHA-256.</param>
    /// <param name="exactCopyBlock">The block whose kept list must be one segment shorter, or -1.</param>
    /// <param name="exactCopyTriangles">The triangles of that segment.</param>
    [Theory]
    [InlineData(false, "meshes/props/nukacolabottleempty.nif",
        "be92e46de65a899ee7bbe9eab22f35b07e11b1b3945748a60fe7d4346cf937da", -1, 0)]
    [InlineData(false, "meshes/scol/fallout4.esm/cm00077e56.nif",
        "2da3b486634f7f641a7c624a955e9909617184cddbb64b9e7ad56d68393a2c4c", -1, 0)]
    [InlineData(false, "meshes/architecture/buildings/metal/metalintceilinga1x1mid01.nif",
        "214cb3936550b2b153909d148e2ae196d17c07d68f58cf4445ff64a0781feb00", 4, 8)]
    [InlineData(false, "meshes/actors/character/characterassets/malehands.nif",
        "337ef2df53c3252718d76764f68dc2667c3fc35698f5f2a71fdbb724228e7e45", -1, 0)]
    [InlineData(true, "meshes/architecture/farmhouse/farmhouse01.nif",
        "e43d9a80bc60b05289c3fb3da6dcb3c6d2f6892d5b91dfacf457145158b5b836", -1, 0)]
    [InlineData(true, "meshes/dungeons/caves/ice/clutter/caveiiciclemed01.nif",
        "fa226f105ec2ae8c808fd2ef9f796aa778d2febf7932fa5e0a59df735c3a1558", -1, 0)]
    public void InlineDecode_EqualsTheLoopItReplaced(bool skyrimSpecialEdition, string entry, string sha256,
        int exactCopyBlock, int exactCopyTriangles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bytes = ReadEntry(skyrimSpecialEdition ? RequireSkyrimSeArchive() : RequireFallout4Archive(), entry);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var be = nif.IsBigEndian;

        var compared = 0;
        var precisionFlipDiffers = false;
        var exactCopyChecked = false;
        for (var i = 0; i < nif.Blocks.Count; i++)
        {
            var block = nif.Blocks[i];
            if (!ShapeTypes.Contains(block.TypeName) ||
                NifSceneGraphBlockReader.ParseBsTriShape(bytes, block, nif.BsVersion, nif.BinaryVersion, be) is not
                    { } info || info.NumVertices == 0 || info.NumTriangles == 0)
            {
                continue;
            }

            compared++;
            var expected = HeadInlineDecode.Decode(bytes, info, nif.BsVersion, be, false);
            var actual = BsVertexDataDecoder.Decode(bytes, info.VertexBufferOffset, info.NumVertices, info.VertexDesc,
                nif.BsVersion < 130, be);
            AssertSameBits(expected.Positions, actual.Positions);
            AssertSameBits(expected.Normals, actual.Normals);
            AssertSameBits(expected.Tangents, actual.Tangents);
            AssertSameBits(expected.Bitangents, actual.Bitangents);
            AssertSameBits(expected.Uvs, actual.Uvs);
            Assert.Equal(expected.Colors, actual.Colors);

            // Near miss: the precision flag flipped decodes other positions.
            var flipped = HeadInlineDecode.Decode(bytes, info, nif.BsVersion, be, true);
            precisionFlipDiffers |= !Bits(flipped.Positions).SequenceEqual(Bits(expected.Positions));

            var kept = HeadInlineDecode.KeptTriangles(bytes, block, info, be, expected.Positions);
            var submesh = NifSubmeshExtractor.ExtractBsTriShape(bytes, block, be, nif.BsVersion, nif.BinaryVersion,
                Matrix4x4.Identity);
            Assert.NotNull(submesh);
            Assert.Equal(kept, submesh.Triangles);

            if (i == exactCopyBlock)
            {
                Assert.Equal("BSMeshLODTriShape", block.TypeName);
                Assert.Equal((info.NumTriangles - exactCopyTriangles) * 3, kept.Length);
                exactCopyChecked = true;
            }
        }

        Assert.True(compared > 0, entry + " holds no BSTriShape-family block with geometry");
        Assert.True(precisionFlipDiffers);
        Assert.Equal(exactCopyBlock >= 0, exactCopyChecked);
    }

    private static void AssertSameBits(float[]? expected, float[]? actual)
    {
        if (expected is null)
        {
            Assert.Null(actual);
            return;
        }

        Assert.NotNull(actual);
        Assert.Equal(expected.Length, actual.Length);
        Assert.True(Bits(expected).SequenceEqual(Bits(actual)));
    }

    private static ReadOnlySpan<int> Bits(float[] values)
    {
        return MemoryMarshal.Cast<float, int>(values.AsSpan());
    }

    private static string RequireFallout4Archive()
    {
        var master = RealAssetPaths.Masters.Fallout4();
        Assert.SkipUnless(master is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));
        var path = Path.Combine(Path.GetDirectoryName(master) ?? string.Empty, Fallout4Meshes);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(Fallout4Meshes));
        return path;
    }

    private static string RequireSkyrimSeArchive()
    {
        var data = RealAssetPaths.SampleDirectory(SkyrimSeData);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("The Skyrim Special Edition 2026-8-31 build"));
        var path = Path.Combine(data, SkyrimSeMeshes);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(SkyrimSeMeshes));
        return path;
    }

    private static byte[] ReadEntry(string archivePath, string entry)
    {
        using var archive = ArchiveReader.Open(archivePath);
        return Assert.IsType<byte[]>(archive.ReadFile(entry));
    }

    /// <summary>
    ///     A private copy of HEAD's inline BSTriShape decode (f68ef0d42, NifSubmeshExtractor.cs: the vertex loop of
    ///     ExtractBsTriShape at :1082-1138, the segment cut from the stored LOD sizes and the triangle copy that follow it,
    ///     <c>SelectLodSegments</c> at :1361, <c>SegmentBounds</c> at :1393 and <c>BoundsMatch</c> at :1416), over HEAD's
    ///     <c>(byte[] data, int offset, bool be)</c> reads. Transcribed once; never edited to follow the production code.
    ///     The one addition is <c>flipPrecision</c>, the near miss, which inverts <c>fullPrecisionPos</c> after HEAD's
    ///     line computes it.
    /// </summary>
    private static class HeadInlineDecode
    {
        internal static HeadBuffers Decode(byte[] data, NifSceneGraphBlockReader.BsTriShapeInfo info, uint bsVersion,
            bool be, bool flipPrecision)
        {
            var vertexSize = (int)(info.VertexDesc & 0xF) * 4;

            // Vertex Attributes occupy the high 12 bits of the descriptor (see nif.xml BSVertexDesc).
            var attributes = (info.VertexDesc >> 44) & 0xFFF;
            var hasNormal = (attributes & 0x8) != 0;
            var hasTangent = (attributes & 0x10) != 0;
            var hasUv = (attributes & 0x2) != 0;
            var hasColor = (attributes & 0x20) != 0;

            // Skyrim SE stores full-precision float3 positions; Fallout 4 uses half3 unless the
            // Full_Precision attribute (0x400) is set.
            var fullPrecisionPos = bsVersion < 130 || (attributes & 0x400) != 0;
            if (flipPrecision)
            {
                fullPrecisionPos = !fullPrecisionPos;
            }

            // Per-attribute byte offsets within the vertex (descriptor nibbles, in 4-byte units).
            var uvOffset = (int)((info.VertexDesc >> 8) & 0xF) * 4;
            var normalOffset = (int)((info.VertexDesc >> 16) & 0xF) * 4;
            var tangentOffset = (int)((info.VertexDesc >> 20) & 0xF) * 4;
            var colorOffset = (int)((info.VertexDesc >> 24) & 0xF) * 4;

            var positions = new float[info.NumVertices * 3];
            var normals = hasNormal ? new float[info.NumVertices * 3] : null;
            var tangents = hasTangent ? new float[info.NumVertices * 3] : null;
            var bitangents = hasTangent && hasNormal ? new float[info.NumVertices * 3] : null;
            var uvs = hasUv ? new float[info.NumVertices * 2] : null;
            var colors = hasColor ? new byte[info.NumVertices * 4] : null;

            for (var v = 0; v < info.NumVertices; v++)
            {
                var vbase = info.VertexBufferOffset + v * vertexSize;

                if (fullPrecisionPos)
                {
                    positions[v * 3] = BinaryUtils.ReadFloat(data, vbase, be);
                    positions[v * 3 + 1] = BinaryUtils.ReadFloat(data, vbase + 4, be);
                    positions[v * 3 + 2] = BinaryUtils.ReadFloat(data, vbase + 8, be);
                }
                else
                {
                    positions[v * 3] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vbase, be));
                    positions[v * 3 + 1] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vbase + 2, be));
                    positions[v * 3 + 2] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vbase + 4, be));
                }

                if (normals != null)
                {
                    // ByteVector3, [0,255] mapped to [-1,1].
                    var n = vbase + normalOffset;
                    normals[v * 3] = data[n] / 127.5f - 1f;
                    normals[v * 3 + 1] = data[n + 1] / 127.5f - 1f;
                    normals[v * 3 + 2] = data[n + 2] / 127.5f - 1f;
                }

                if (tangents != null)
                {
                    var t = vbase + tangentOffset;
                    tangents[v * 3] = data[t] / 127.5f - 1f;
                    tangents[v * 3 + 1] = data[t + 1] / 127.5f - 1f;
                    tangents[v * 3 + 2] = data[t + 2] / 127.5f - 1f;
                    if (bitangents != null)
                    {
                        bitangents[v * 3] = fullPrecisionPos
                            ? BinaryUtils.ReadFloat(data, vbase + 12, be)
                            : BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vbase + 6, be));
                        bitangents[v * 3 + 1] = data[vbase + normalOffset + 3] / 127.5f - 1f;
                        bitangents[v * 3 + 2] = data[t + 3] / 127.5f - 1f;
                    }
                }

                if (uvs != null)
                {
                    var u = vbase + uvOffset;
                    uvs[v * 2] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, u, be));
                    uvs[v * 2 + 1] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, u + 2, be));
                }

                if (colors != null)
                {
                    // ByteColor4: already RGBA bytes, matching RenderableSubmesh.VertexColors.
                    var c = vbase + colorOffset;
                    colors[v * 4] = data[c];
                    colors[v * 4 + 1] = data[c + 1];
                    colors[v * 4 + 2] = data[c + 2];
                    colors[v * 4 + 3] = data[c + 3];
                }
            }

            return new HeadBuffers(positions, normals, tangents, bitangents, uvs, colors);
        }

        internal static ushort[] KeptTriangles(byte[] data, BlockInfo block, NifSceneGraphBlockReader.BsTriShapeInfo info,
            bool be, float[] positions)
        {
            var triangleRanges = new List<(int First, int Count)> { (0, info.NumTriangles) };
            if (block.TypeName == "BSMeshLODTriShape" && block.Size >= 12)
            {
                var lodOffset = block.DataOffset + block.Size - 12;
                var lod0 = (int)BinaryUtils.ReadUInt32(data, lodOffset, be);
                var lod1 = (int)BinaryUtils.ReadUInt32(data, lodOffset + 4, be);
                var lod2 = (int)BinaryUtils.ReadUInt32(data, lodOffset + 8, be);
                var lodSum = lod0 + lod1 + lod2;
                // A malformed partition (sizes exceeding the buffer) falls back to the full buffer.
                if ((lod0 > 0 || lod1 > 0 || lod2 > 0) && lodSum <= info.NumTriangles)
                {
                    var segments = new List<(int First, int Count)>(4);
                    var start = 0;
                    foreach (var count in new[] { lod0, lod1, lod2 })
                    {
                        if (count > 0)
                        {
                            segments.Add((start, count));
                        }

                        start += count;
                    }

                    // An unpartitioned tail beyond the LOD sum is real geometry: treat as one more segment.
                    if (lodSum < info.NumTriangles)
                    {
                        segments.Add((lodSum, info.NumTriangles - lodSum));
                    }

                    triangleRanges = SelectLodSegments(segments, data, info.TriangleBufferOffset, be, positions);
                }
            }

            var triangleCount = 0;
            foreach (var (_, count) in triangleRanges)
            {
                triangleCount += count;
            }

            var triangles = new ushort[triangleCount * 3];
            var w = 0;
            foreach (var (first, count) in triangleRanges)
            {
                for (var i = 0; i < count * 3; i++)
                {
                    triangles[w++] = BinaryUtils.ReadUInt16(data, info.TriangleBufferOffset + (first * 3 + i) * 2, be);
                }
            }

            return triangles;
        }

        private static List<(int First, int Count)> SelectLodSegments(
            List<(int First, int Count)> segments,
            byte[] data,
            int triangleBufferOffset,
            bool be,
            float[] positions)
        {
            var kept = new List<(int First, int Count)>(segments.Count);
            var keptBounds = new List<(Vector3 Min, Vector3 Max)>(segments.Count);
            foreach (var segment in segments)
            {
                var bounds = SegmentBounds(segment, data, triangleBufferOffset, be, positions);
                var isExactCopy = false;
                for (var k = 0; k < kept.Count; k++)
                {
                    if (segment.Count <= kept[k].Count && BoundsMatch(bounds, keptBounds[k]))
                    {
                        isExactCopy = true;
                        break;
                    }
                }

                if (!isExactCopy)
                {
                    kept.Add(segment);
                    keptBounds.Add(bounds);
                }
            }

            return kept;
        }

        private static (Vector3 Min, Vector3 Max) SegmentBounds(
            (int First, int Count) segment, byte[] data, int triangleBufferOffset, bool be, float[] positions)
        {
            var min = new Vector3(float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity);
            for (var i = 0; i < segment.Count * 3; i++)
            {
                var vi = BinaryUtils.ReadUInt16(data, triangleBufferOffset + (segment.First * 3 + i) * 2, be);
                if (vi * 3 + 2 >= positions.Length)
                {
                    continue; // malformed index: bounds stay conservative
                }

                var p = new Vector3(positions[vi * 3], positions[vi * 3 + 1], positions[vi * 3 + 2]);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }

            return (min, max);
        }

        // AABBs "match" when every face lies within 2% of the reference's largest extent, tight enough
        // that only true re-tessellations of the same surface qualify (ceiling LOD2 differs by 0.5%).
        private static bool BoundsMatch((Vector3 Min, Vector3 Max) a, (Vector3 Min, Vector3 Max) b)
        {
            var extent = Vector3.Max(b.Max - b.Min, a.Max - a.Min);
            var tolerance = MathF.Max(MathF.Max(extent.X, extent.Y), MathF.Max(extent.Z, 1f)) * 0.02f;
            return (a.Min - b.Min).Length() <= tolerance && (a.Max - b.Max).Length() <= tolerance;
        }
    }

    private sealed record HeadBuffers(
        float[] Positions,
        float[]? Normals,
        float[]? Tangents,
        float[]? Bitangents,
        float[]? Uvs,
        byte[]? Colors);
}
