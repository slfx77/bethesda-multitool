// BSPackedAdditionalGeometryData extraction for console (Xbox 360 and PlayStation 3) NIF files
// Extracts half-float geometry data and converts to full floats

using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;

/// <summary>
///     Extracts geometry data from BSPackedAdditionalGeometryData blocks.
///     Console (big-endian Xbox 360 and PlayStation 3) NIFs store vertex data in packed format (half-floats) that must
///     be expanded for PC compatibility. The two consoles share every packed layout and differ only in the memory order
///     of a packed vertex color (<see cref="NifPackedPlatform" />). The Oblivion Xbox 360 final stores the same static
///     layouts in little-endian files (OB-X360-PACKED-NIF); the render route reads them by the matched layout's own
///     offsets (<c>NifLittleEndianPackedGeometry</c>), not here, and a little-endian block handed here reads its
///     colors in the same memory order.
/// </summary>
internal static class NifPackedDataExtractor
{
    private const float WeightEpsilon = 0.02f;
    private const float SentinelWeightThreshold = 0.98f;
    private static readonly Logger Log = Logger.Instance;

    /// <summary>
    ///     Parse a BSPackedAdditionalGeometryData block and extract geometry, reading its packed vertex colors in the
    ///     Xbox 360 memory order (A, R, G, B) whatever the file's byte order.
    /// </summary>
    public static PackedGeometryData? Extract(byte[] data, int blockOffset, int blockSize, bool isBigEndian)
    {
        return Extract(data, blockOffset, blockSize, isBigEndian, NifPackedPlatform.X360);
    }

    /// <summary>
    ///     Parse a BSPackedAdditionalGeometryData block and extract geometry, reading its packed vertex colors in the
    ///     memory order of <paramref name="platform" /> whatever the file's byte order (a color is four bytes, never a
    ///     word). Bone indices, weights and every other stream read the same on both consoles.
    /// </summary>
    /// <param name="data">The NIF bytes.</param>
    /// <param name="blockOffset">The block's offset in <paramref name="data" />.</param>
    /// <param name="blockSize">The block's size.</param>
    /// <param name="isBigEndian">Whether the block is big-endian.</param>
    /// <param name="platform">The console the file was shipped for.</param>
    /// <returns>The extracted geometry, or null when the block cannot be read.</returns>
    public static PackedGeometryData? Extract(byte[] data, int blockOffset, int blockSize, bool isBigEndian,
        NifPackedPlatform platform)
    {
        try
        {
            if (!TryParseHeader(data, blockOffset, blockSize, isBigEndian, out var numVertices, out var streams,
                    out var pos))
            {
                return null;
            }

            if (streams.Count == 0)
            {
                return null;
            }

            var stride = (int)streams[0].Stride;
            var end = blockOffset + blockSize;

            var rawDataOffset = FindRawDataOffset(data, pos, end, isBigEndian);
            if (rawDataOffset < 0)
            {
                Log.Debug("    Failed to find raw data offset");
                return null;
            }

            var categorizedStreams = CategorizeStreams(streams);
            var result = new PackedGeometryData { NumVertices = numVertices };
            var ctx = new ExtractionContext(data, rawDataOffset, numVertices, stride, isBigEndian, platform);

            ExtractUVs(ctx, categorizedStreams.Half2Streams, result);
            var isSkinnedLayout = ExtractSkinnedOrVertexColorData(ctx, categorizedStreams, result);
            ExtractPositions(ctx, categorizedStreams.Half4Streams, result);
            ExtractNormalsTangentsBitangents(ctx, categorizedStreams.Half4Streams, result, isSkinnedLayout);
            ComputeMissingFrameArray(numVertices, result);
            CalculateBsDataFlags(result);

            LogExtractionResult(result);
            return result;
        }
        catch (Exception ex)
        {
            Log.Debug($"    Error extracting packed data: {ex.Message}");
            return null;
        }
    }

    private static bool TryParseHeader(byte[] data, int blockOffset, int blockSize, bool isBigEndian,
        out ushort numVertices, out List<DataStreamInfo> streams, out int pos)
    {
        numVertices = 0;
        streams = [];
        pos = blockOffset;
        var end = blockOffset + blockSize;

        // NumVertices (ushort)
        if (pos + 2 > end)
        {
            return false;
        }

        numVertices = BinaryUtils.ReadUInt16(data, pos, isBigEndian);
        pos += 2;

        // NumBlockInfos (uint) - number of data streams
        if (pos + 4 > end)
        {
            return false;
        }

        var numBlockInfos = BinaryUtils.ReadUInt32(data, pos, isBigEndian);
        pos += 4;

        Log.Debug($"    Packed data: {numVertices} vertices, {numBlockInfos} streams");

        // Parse stream infos (25 bytes each)
        for (var i = 0; i < numBlockInfos && pos + 25 <= end; i++)
        {
            var streamInfo = ParseStreamInfo(data, pos, isBigEndian);
            streams.Add(streamInfo);
            pos += 25;

            Log.Debug(
                $"      Stream {i}: type={streamInfo.Type}, unitSize={streamInfo.UnitSize}, stride={streamInfo.Stride}, offset={streamInfo.BlockOffset}");
        }

        // Skip past NumDataBlocks field
        if (pos + 4 > end)
        {
            return false;
        }

        pos += 4;

        return true;
    }

    private static DataStreamInfo ParseStreamInfo(byte[] data, int pos, bool isBigEndian)
    {
        return new DataStreamInfo
        {
            Type = BinaryUtils.ReadUInt32(data, pos, isBigEndian),
            UnitSize = BinaryUtils.ReadUInt32(data, pos + 4, isBigEndian),
            TotalSize = BinaryUtils.ReadUInt32(data, pos + 8, isBigEndian),
            Stride = BinaryUtils.ReadUInt32(data, pos + 12, isBigEndian),
            BlockIndex = BinaryUtils.ReadUInt32(data, pos + 16, isBigEndian),
            BlockOffset = BinaryUtils.ReadUInt32(data, pos + 20, isBigEndian),
            Flags = data[pos + 24]
        };
    }

    private static int FindRawDataOffset(byte[] data, int pos, int end, bool isBigEndian)
    {
        // Rewind to read NumDataBlocks
        pos -= 4;
        if (pos + 4 > end)
        {
            return -1;
        }

        var numDataBlocks = BinaryUtils.ReadUInt32(data, pos, isBigEndian);
        pos += 4;

        var rawDataOffset = -1;
        for (var b = 0; b < numDataBlocks && pos < end; b++)
        {
            var hasData = data[pos++];
            if (hasData == 0)
            {
                continue;
            }

            if (pos + 8 > end)
            {
                break;
            }

            var blockDataSize = BinaryUtils.ReadUInt32(data, pos, isBigEndian);
            var numInnerBlocks = BinaryUtils.ReadUInt32(data, pos + 4, isBigEndian);
            pos += 8;

            // Block offsets
            pos += (int)numInnerBlocks * 4;

            if (pos + 4 > end)
            {
                break;
            }

            var numData = BinaryUtils.ReadUInt32(data, pos, isBigEndian);
            pos += 4;

            // Data sizes
            pos += (int)numData * 4;

            rawDataOffset = pos;
            pos += (int)blockDataSize;
            pos += 8; // shaderIndex + totalSize
        }

        return rawDataOffset;
    }

    private static CategorizedStreams CategorizeStreams(List<DataStreamInfo> streams)
    {
        // Type 16 + UnitSize 8 = half4 (positions, normals, tangents, bitangents)
        // Type 14 + UnitSize 4 = half2 (UVs)
        // Type 28 + UnitSize 4 = ubyte4 (bone indices at offset 16, or vertex colors)
        // Use single iteration to categorize, then sort in-place to avoid multiple allocations
        var half4List = new List<DataStreamInfo>();
        var half2List = new List<DataStreamInfo>();
        var ubyte4List = new List<DataStreamInfo>();

        foreach (var s in streams)
        {
            if (s is { Type: 16, UnitSize: 8 })
            {
                half4List.Add(s);
            }
            else if (s is { Type: 14, UnitSize: 4 })
            {
                half2List.Add(s);
            }
            else if (s is { Type: 28, UnitSize: 4 })
            {
                ubyte4List.Add(s);
            }
        }

        half4List.Sort((a, b) => a.BlockOffset.CompareTo(b.BlockOffset));
        half2List.Sort((a, b) => a.BlockOffset.CompareTo(b.BlockOffset));
        ubyte4List.Sort((a, b) => a.BlockOffset.CompareTo(b.BlockOffset));

        return new CategorizedStreams(half4List, half2List, ubyte4List);
    }

    private static void ExtractUVs(ExtractionContext ctx, List<DataStreamInfo> half2Streams, PackedGeometryData result)
    {
        if (half2Streams.Count > 0)
        {
            result.UVs = ExtractHalf2Stream(ctx.Data, ctx.RawDataOffset, ctx.NumVertices, ctx.Stride, half2Streams[0],
                ctx.IsBigEndian);
        }
    }

    private static bool ExtractSkinnedOrVertexColorData(ExtractionContext ctx, CategorizedStreams streams,
        PackedGeometryData result)
    {
        var hasBoneIndicesStream = streams.Ubyte4Streams.Any(s => s.BlockOffset == 16);
        var hasBoneWeightsStream = streams.Half4Streams.Any(s => s.BlockOffset == 8);
        // Verified skinned Xbox layouts use packed weights at offset 8 plus packed indices at
        // offset 16 on 48-byte and 52-byte vertex strides. 40-byte layouts reuse offset 16 for
        // vertex colors and offset 8 for normals, so treating them as skinned detaches heads,
        // hands, and other body parts.
        var isSkinnedLayout =
            hasBoneIndicesStream &&
            hasBoneWeightsStream &&
            ctx.Stride is 48 or 52;

        if (isSkinnedLayout)
        {
            ExtractBoneData(ctx, streams, result);
            var vertexColorStream = streams.Ubyte4Streams.FirstOrDefault(s => s.BlockOffset != 16);
            if (vertexColorStream != null)
            {
                result.VertexColors = ExtractColorStream(
                    ctx.Data,
                    ctx.RawDataOffset,
                    ctx.NumVertices,
                    ctx.Stride,
                    vertexColorStream,
                    ctx.Platform);
                Log.Debug($"      Skinned mesh: extracted vertex colors from offset {vertexColorStream.BlockOffset}");
            }

            return true;
        }

        if (streams.Ubyte4Streams.Count > 0)
        {
            // Non-skinned mesh: ubyte4 (if present) is vertex colors
            result.VertexColors = ExtractColorStream(
                ctx.Data,
                ctx.RawDataOffset,
                ctx.NumVertices,
                ctx.Stride,
                streams.Ubyte4Streams[0],
                ctx.Platform);
            Log.Debug("      Non-skinned mesh: extracted vertex colors");
        }

        return false;
    }

    private static void ExtractBoneData(ExtractionContext ctx, CategorizedStreams streams, PackedGeometryData result)
    {
        // Extract bone indices from ubyte4 stream at offset 16
        var boneIndicesStream = streams.Ubyte4Streams.First(s => s.BlockOffset == 16);
        result.BoneIndices = ExtractUbyte4Stream(ctx.Data, ctx.RawDataOffset, ctx.NumVertices, ctx.Stride,
            boneIndicesStream, ctx.IsBigEndian);

        // Bone weights are at offset 8 for skinned meshes (stride 48)
        var hasBoneWeightsStream = streams.Half4Streams.Any(s => s.BlockOffset == 8);
        if (hasBoneWeightsStream)
        {
            var boneWeightsStream = streams.Half4Streams.First(s => s.BlockOffset == 8);
            result.BoneWeights = ExtractHalf4WeightsStream(ctx.Data, ctx.RawDataOffset, ctx.NumVertices, ctx.Stride,
                boneWeightsStream, ctx.IsBigEndian);
            Log.Debug("      Extracted bone weights from offset 8");
        }

        Log.Debug($"      Skinned mesh (stride {ctx.Stride}): extracted bone indices");
    }

    private static void ExtractPositions(ExtractionContext ctx, List<DataStreamInfo> half4Streams,
        PackedGeometryData result)
    {
        // Position is always the first stream (offset 0)
        if (half4Streams is [{ BlockOffset: 0 }, ..])
        {
            result.Positions = ExtractHalf4Stream(ctx.Data, ctx.RawDataOffset, ctx.NumVertices, ctx.Stride,
                half4Streams[0], ctx.IsBigEndian);
        }
    }

    private static void ExtractNormalsTangentsBitangents(
        ExtractionContext ctx,
        List<DataStreamInfo> half4Streams,
        PackedGeometryData result,
        bool isSkinnedLayout)
    {
        // Find ALL unit-length streams (including offset 8 for non-skinned meshes)
        var unitStreams = FindUnitLengthStreams(ctx, half4Streams);

        // For skinned meshes, skip offset 8 (it contains bone weights, extracted earlier)
        if (isSkinnedLayout)
        {
            unitStreams = unitStreams.Where(s => s.offset >= 20).ToList();
        }

        if (unitStreams.Count == 0)
        {
            return;
        }

        // Assign unit-length streams by the layout's frame channels, then read a frame channel the sample rejected
        var frameChannels = FindFrameChannels(half4Streams, unitStreams[0].offset);
        AssignUnitLengthStreams(unitStreams, frameChannels, result);
        ReadPartnerFrameStream(ctx, half4Streams, frameChannels, result);
    }

    /// <summary>
    ///     The layout's two tangent-frame channels: the two highest-offset half4 streams above the normal, the lower one
    ///     the Bitangent channel and the higher one the Tangent channel. Every half-precision retail layout ends with
    ///     them (<c>NifPackedGeometryLayout</c>: L1 +24/+32, L2 +20/+28, L3 +32/+40, L4 +36/+44). Null when fewer than
    ///     two half4 streams sit above the normal.
    /// </summary>
    private static (int Bitangent, int Tangent)? FindFrameChannels(List<DataStreamInfo> half4Streams, int normalOffset)
    {
        var above = half4Streams.Select(s => (int)s.BlockOffset).Where(o => o > normalOffset).Order().ToList();
        return above.Count >= 2 ? (above[^2], above[^1]) : null;
    }

    private static List<(DataStreamInfo stream, float[] data, int offset)> FindUnitLengthStreams(
        ExtractionContext ctx, List<DataStreamInfo> half4Streams)
    {
        var unitStreams = new List<(DataStreamInfo stream, float[] data, int offset)>();

        foreach (var stream in half4Streams.Where(s => s.BlockOffset >= 8))
        {
            var streamData = ExtractHalf4Stream(ctx.Data, ctx.RawDataOffset, ctx.NumVertices, ctx.Stride, stream,
                ctx.IsBigEndian);
            if (streamData == null)
            {
                continue;
            }

            var avgLen = CalculateAverageVectorLength(streamData, ctx.NumVertices);

            // Unit-length streams have avgLen ≈ 1.0 (allow some tolerance)
            if (avgLen is > 0.9 and < 1.1)
            {
                unitStreams.Add((stream, streamData, (int)stream.BlockOffset));
                Log.Debug($"      Found unit-length stream at offset {stream.BlockOffset}, avgLen={avgLen:F3}");
            }
        }

        // Sort by offset to ensure consistent assignment
        unitStreams.Sort((a, b) => a.offset.CompareTo(b.offset));
        return unitStreams;
    }

    private static double CalculateAverageVectorLength(float[] streamData, int numVertices)
    {
        var sampleCount = Math.Min(10, numVertices);
        var avgLen = 0.0;

        for (var v = 0; v < sampleCount; v++)
        {
            var x = streamData[v * 3 + 0];
            var y = streamData[v * 3 + 1];
            var z = streamData[v * 3 + 2];
            avgLen += Math.Sqrt(x * x + y * y + z * z);
        }

        return avgLen / sampleCount;
    }

    /// <summary>
    ///     Names the unit-length streams (sorted by offset; a skinned layout's bone weights already dropped): the first is
    ///     the normal and the next two are the tangent frame, non-skinned L1 (40-byte) normal +8 and frame +24/+32, L2
    ///     (36-byte) normal +8 and frame +20/+28, skinned L3 (48-byte) normal +20 and frame +32/+40, L4 (52-byte) normal
    ///     +20 and frame +36/+44.
    /// </summary>
    /// <remarks>
    ///     Retail PC NiGeometryData stores the LOWER-offset frame stream as its SECOND array, nif.xml's "Bitangents" (the
    ///     one that runs along +dP/du), and the higher-offset stream as its FIRST array, "Tangents" (along +dP/dv): the
    ///     Bitangent and Tangent channels of <c>NifPackedGeometryLayout</c>. <see cref="PackedGeometryData.Tangents" /> and
    ///     <see cref="PackedGeometryData.Bitangents" /> carry those nif.xml names and NifGeometryWriter writes Tangents
    ///     first, so this naming is what puts a converted file's arrays in retail order. Measured 2026-09-28 over every
    ///     X360 packed shape with a PC file of the same path (45,629 shapes, 23,410,745 vertices; the PS3 archive agrees):
    ///     the lower-offset stream equals PC "Bitangents" and the higher-offset one PC "Tangents" on every vertex within
    ///     binary16 rounding, while the naming used before (lower = Tangents) matched on none of the 23,350,177 vertices
    ///     whose two PC arrays differ (TestOutput/nif-tangent-frame-20260928/converter).
    /// </remarks>
    private static void AssignUnitLengthStreams(
        List<(DataStreamInfo stream, float[] data, int offset)> unitStreams, (int Bitangent, int Tangent)? frameChannels,
        PackedGeometryData result)
    {
        result.Normals = unitStreams[0].data;
        if (unitStreams.Count >= 3)
        {
            result.Bitangents = unitStreams[1].data;
            result.Tangents = unitStreams[2].data;
            return;
        }

        if (unitStreams.Count == 2)
        {
            // Only one frame stream passed the unit-length sample: name it by the channel it sits in (the lower channel,
            // or the only stream of a table without two frame channels, is the Bitangent one).
            if (frameChannels is { } channels && unitStreams[1].offset == channels.Tangent)
            {
                result.Tangents = unitStreams[1].data;
            }
            else
            {
                result.Bitangents = unitStreams[1].data;
            }
        }
    }

    /// <summary>
    ///     When only one frame stream passed the unit-length sample, reads its partner from the other frame channel. The
    ///     sample averages only the first ten vertices, so a few short vectors there reject a stream whose data is present:
    ///     one retail X360 shape (meshes/dungeons/vaultruined/hallsmall/vhallsm1waywinr01.nif, shape 10, whose frame
    ///     channels sample 0.9000099 and 0.8999938), where the two stored channels equal the PC arrays on 48 of 48
    ///     vertices and a partner computed from the normal on 2. A table without that channel leaves the partner to
    ///     <see cref="ComputeMissingFrameArray" />.
    /// </summary>
    private static void ReadPartnerFrameStream(ExtractionContext ctx, List<DataStreamInfo> half4Streams,
        (int Bitangent, int Tangent)? frameChannels, PackedGeometryData result)
    {
        if ((result.Tangents == null) == (result.Bitangents == null) || frameChannels is not { } channels)
        {
            return;
        }

        var missingOffset = result.Tangents == null ? channels.Tangent : channels.Bitangent;
        var partner = half4Streams.FirstOrDefault(s => s.BlockOffset == missingOffset);
        if (partner == null)
        {
            return;
        }

        var data = ExtractHalf4Stream(ctx.Data, ctx.RawDataOffset, ctx.NumVertices, ctx.Stride, partner,
            ctx.IsBigEndian);
        if (result.Tangents == null)
        {
            result.Tangents = data;
        }
        else
        {
            result.Bitangents = data;
        }

        Log.Debug($"      Read the frame channel at offset {missingOffset}, which the unit-length sample rejected");
    }

    private static void ComputeMissingFrameArray(int numVertices, PackedGeometryData result)
    {
        // Only one frame array and no stored partner (a table without two frame channels): complete the pair with the
        // retail relation of the majority handedness: where the stored frame's own w, sign(dot(cross(N, B), -T)), is +1
        // (about 63% of retail vertices), T = cross(B, N) and B = cross(N, T) for a unit, orthogonal frame; where it is
        // -1 the computed partner points the opposite way. NifGeometryWriter writes the frame only when Tangents is set.
        if (result is { Normals: not null, Tangents: not null, Bitangents: null })
        {
            result.Bitangents = Cross(result.Normals, result.Tangents, numVertices);
            Log.Debug("      Computed bitangents as cross(normal, tangent)");
        }
        else if (result is { Normals: not null, Tangents: null, Bitangents: not null })
        {
            result.Tangents = Cross(result.Bitangents, result.Normals, numVertices);
            Log.Debug("      Computed tangents as cross(bitangent, normal)");
        }
    }

    private static void CalculateBsDataFlags(PackedGeometryData result)
    {
        // Bit 0: has UVs, Bit 12 (4096): has tangents/bitangents
        ushort bsDataFlags = 0;
        if (result.UVs != null)
        {
            bsDataFlags |= 1;
        }

        if (result.Tangents != null || result.Bitangents != null)
        {
            bsDataFlags |= 4096;
        }

        result.BsDataFlags = bsDataFlags;
    }

    private static void LogExtractionResult(PackedGeometryData result)
    {
        Log.Debug(
            $"    Extracted: verts={result.Positions != null}, normals={result.Normals != null}, " +
            $"tangents={result.Tangents != null}, bitangents={result.Bitangents != null}, uvs={result.UVs != null}, " +
            $"colors={result.VertexColors != null}, boneIndices={result.BoneIndices != null}, boneWeights={result.BoneWeights != null}");
    }

    /// <summary>
    ///     Extract a half4 stream (4 half-floats = 8 bytes per vertex) as Vector3 floats.
    /// </summary>
    private static float[] ExtractHalf4Stream(byte[] data, int rawDataOffset, int numVertices, int stride,
        DataStreamInfo stream, bool isBigEndian)
    {
        var result = new float[numVertices * 3];
        var offset = (int)stream.BlockOffset;

        for (var v = 0; v < numVertices; v++)
        {
            var vertexOffset = rawDataOffset + v * stride + offset;
            if (vertexOffset + 6 > data.Length)
            {
                break;
            }

            // Read 3 half-floats (ignore the 4th W component)
            result[v * 3 + 0] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset, isBigEndian));
            result[v * 3 + 1] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset + 2, isBigEndian));
            result[v * 3 + 2] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset + 4, isBigEndian));
        }

        return result;
    }

    /// <summary>
    ///     The per-vertex cross product a × b of two three-component arrays (unit length when a and b are unit length and
    ///     perpendicular). Used only when a frame array has no stored partner.
    /// </summary>
    private static float[] Cross(float[] a, float[] b, int numVertices)
    {
        var result = new float[numVertices * 3];

        for (var v = 0; v < numVertices; v++)
        {
            var ax = a[v * 3 + 0];
            var ay = a[v * 3 + 1];
            var az = a[v * 3 + 2];

            var bx = b[v * 3 + 0];
            var by = b[v * 3 + 1];
            var bz = b[v * 3 + 2];

            result[v * 3 + 0] = ay * bz - az * by;
            result[v * 3 + 1] = az * bx - ax * bz;
            result[v * 3 + 2] = ax * by - ay * bx;
        }

        return result;
    }

    /// <summary>
    ///     Extract a half4 stream as bone weights (4 floats per vertex).
    ///     Unlike positions/normals, we need all 4 components for bone weights.
    /// </summary>
    private static float[] ExtractHalf4WeightsStream(byte[] data, int rawDataOffset, int numVertices, int stride,
        DataStreamInfo stream, bool isBigEndian)
    {
        var result = new float[numVertices * 4];
        var offset = (int)stream.BlockOffset;

        for (var v = 0; v < numVertices; v++)
        {
            var vertexOffset = rawDataOffset + v * stride + offset;
            if (vertexOffset + 8 > data.Length)
            {
                break;
            }

            // Read all 4 half-floats for bone weights
            var x = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset, isBigEndian));
            var y = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset + 2, isBigEndian));
            var z = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset + 4, isBigEndian));
            var w = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset + 6, isBigEndian));

            NormalizeDecodedBoneWeights(ref x, ref y, ref z, ref w);

            result[v * 4 + 0] = x;
            result[v * 4 + 1] = y;
            result[v * 4 + 2] = z;
            result[v * 4 + 3] = w;
        }

        return result;
    }

    internal static void NormalizeDecodedBoneWeights(ref float x, ref float y, ref float z, ref float w)
    {
        // Some Xbox packed meshes encode the unused fourth slot as a literal 1.0 sentinel
        // while the first three weights already sum to ~1.0. Treating that value as a real
        // influence doubles the vertex weight mass and creates severe skinning spikes.
        var xyzSum = x + y + z;
        if (w >= SentinelWeightThreshold &&
            xyzSum >= 1f - WeightEpsilon &&
            xyzSum <= 1f + WeightEpsilon)
        {
            w = 0f;
        }

        var total = x + y + z + w;
        if (total <= 0.0001f || Math.Abs(total - 1f) <= 0.001f)
        {
            return;
        }

        x /= total;
        y /= total;
        z /= total;
        w /= total;
    }

    /// <summary>
    ///     Extract a half2 stream (2 half-floats = 4 bytes per vertex) as Vector2 floats.
    /// </summary>
    private static float[] ExtractHalf2Stream(byte[] data, int rawDataOffset, int numVertices, int stride,
        DataStreamInfo stream, bool isBigEndian)
    {
        var result = new float[numVertices * 2];
        var offset = (int)stream.BlockOffset;

        for (var v = 0; v < numVertices; v++)
        {
            var vertexOffset = rawDataOffset + v * stride + offset;
            if (vertexOffset + 4 > data.Length)
            {
                break;
            }

            result[v * 2 + 0] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset, isBigEndian));
            result[v * 2 + 1] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vertexOffset + 2, isBigEndian));
        }

        return result;
    }

    /// <summary>
    ///     Extract a ubyte4 stream (4 unsigned bytes per vertex).
    ///     On Xbox 360 (big-endian), ubyte4 is packed as a big-endian uint32, so the
    ///     4 component bytes are in reversed order compared to PC (little-endian).
    ///     Xbox: x=byte[3], y=byte[2], z=byte[1], w=byte[0]
    ///     PC:   x=byte[0], y=byte[1], z=byte[2], w=byte[3]
    /// </summary>
    private static byte[] ExtractUbyte4Stream(byte[] data, int rawDataOffset, int numVertices, int stride,
        DataStreamInfo stream, bool isBigEndian)
    {
        var result = new byte[numVertices * 4];
        var offset = (int)stream.BlockOffset;

        for (var v = 0; v < numVertices; v++)
        {
            var vertexOffset = rawDataOffset + v * stride + offset;
            if (vertexOffset + 4 > data.Length)
            {
                break;
            }

            if (isBigEndian)
            {
                // Reverse byte order: Xbox uint32 MSB-first → PC component order
                result[v * 4 + 0] = data[vertexOffset + 3];
                result[v * 4 + 1] = data[vertexOffset + 2];
                result[v * 4 + 2] = data[vertexOffset + 1];
                result[v * 4 + 3] = data[vertexOffset + 0];
            }
            else
            {
                result[v * 4 + 0] = data[vertexOffset + 0];
                result[v * 4 + 1] = data[vertexOffset + 1];
                result[v * 4 + 2] = data[vertexOffset + 2];
                result[v * 4 + 3] = data[vertexOffset + 3];
            }
        }

        return result;
    }

    /// <summary>
    ///     Extract a D3DCOLOR stream. On Xbox 360 the vertex color is a big-endian uint32
    ///     <c>0xAARRGGBB</c>, which lands in memory as bytes <c>[A, R, G, B]</c>; on PlayStation 3 the same
    ///     vertex color lands as <c>[A, G, B, R]</c> (measured 2026-09-24 on L1 and L4). We output
    ///     <c>[R, G, B, A]</c> so downstream consumers can treat it as RGBA without swizzling. The bytes are read in
    ///     memory order, so the file's byte order does not enter: the Oblivion Xbox 360 final's little-endian files
    ///     store <c>[A, R, G, B]</c> as well (OB-X360-MEASURE section 2.3, verified; the old reading of a
    ///     little-endian stream as stored R, G, B, A was never measured, no little-endian packed file having been
    ///     read).
    /// </summary>
    private static byte[] ExtractColorStream(byte[] data, int rawDataOffset, int numVertices, int stride,
        DataStreamInfo stream, NifPackedPlatform platform)
    {
        var result = new byte[numVertices * 4];
        var offset = (int)stream.BlockOffset;

        for (var v = 0; v < numVertices; v++)
        {
            var vertexOffset = rawDataOffset + v * stride + offset;
            if (vertexOffset + 4 > data.Length)
            {
                break;
            }

            if (platform == NifPackedPlatform.Ps3)
            {
                // PS3 D3DCOLOR in memory: [A, G, B, R] -> output as [R, G, B, A]
                result[v * 4 + 0] = data[vertexOffset + 3];
                result[v * 4 + 1] = data[vertexOffset + 1];
                result[v * 4 + 2] = data[vertexOffset + 2];
                result[v * 4 + 3] = data[vertexOffset + 0];
            }
            else
            {
                // Xbox D3DCOLOR in memory: [A, R, G, B] → output as [R, G, B, A]
                result[v * 4 + 0] = data[vertexOffset + 1];
                result[v * 4 + 1] = data[vertexOffset + 2];
                result[v * 4 + 2] = data[vertexOffset + 3];
                result[v * 4 + 3] = data[vertexOffset + 0];
            }
        }

        return result;
    }

    /// <summary>Packed data streams grouped by component layout: half4 (vec3+w), half2 (UV), and ubyte4.</summary>
    private sealed record CategorizedStreams(
        List<DataStreamInfo> Half4Streams,
        List<DataStreamInfo> Half2Streams,
        List<DataStreamInfo> Ubyte4Streams);
}
