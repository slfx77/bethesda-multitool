using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Reads BS130's authored four-lane bind data for a static actor preview.</summary>
internal static class Fallout4ActorSkin
{
    internal static NifExportExtractor.ExtractedSkinBinding? Read(
        byte[] data, NifInfo nif, int shapeIndex, CancellationToken token)
    {
        if (nif.BsVersion != 130)
        {
            throw new NotSupportedException("Fallout 4 actor geometry requires a BS130 NIF.");
        }
        var shapeBlock = Block(data, nif, shapeIndex);
        if (shapeBlock.TypeName is not ("BSTriShape" or "BSSubIndexTriShape" or "BSDynamicTriShape"))
        {
            throw new NotSupportedException($"Unsupported Fallout 4 actor shape: {shapeBlock.TypeName}.");
        }
        var shape = NifSceneGraphBlockReader.ParseBsTriShape(
            data, shapeBlock, nif.BsVersion, nif.BinaryVersion, nif.IsBigEndian)
            ?? throw new InvalidDataException("Malformed Fallout 4 actor shape.");
        if (shape.SkinRef < 0)
        {
            return null;
        }
        var instance = Block(data, nif, shape.SkinRef);
        if (instance.TypeName != "BSSkin::Instance" || instance.Size < 16)
        {
            throw new NotSupportedException("Fallout 4 actor skin must be a complete BSSkin::Instance.");
        }
        var start = instance.DataOffset;
        var be = nif.IsBigEndian;
        var root = Block(data, nif, BinaryUtils.ReadInt32(data, start, be));
        if (!NifSceneGraphWalker.NodeTypes.Contains(root.TypeName))
        {
            throw new InvalidDataException("Fallout 4 skin root is not a scene node.");
        }
        var dataIndex = BinaryUtils.ReadInt32(data, start + 4, be);
        var count = BinaryUtils.ReadUInt32(data, start + 8, be);
        if (count is 0 or > 256 || 16L + count * 4L > instance.Size)
        {
            throw new InvalidDataException("Invalid Fallout 4 actor bone count.");
        }
        var scaleOffset = start + 12 + (int)count * 4;
        var scales = BinaryUtils.ReadUInt32(data, scaleOffset, be);
        if (16L + count * 4L + scales * 12L != instance.Size)
        {
            throw new InvalidDataException("Malformed Fallout 4 actor scale array.");
        }
        // These are preserved native runtime inputs in the source-model reader too. A stored
        // bind-pose preview does not animate or apply those runtime scale vectors. Their presence
        // must not block the independently stored inverse-bind matrices and vertex lanes.
        for (var i = 0; i < scales * 3; i++)
        {
            token.ThrowIfCancellationRequested();
            if (!float.IsFinite(BinaryUtils.ReadFloat(data, scaleOffset + 4 + (int)i * 4, be)))
            {
                throw new InvalidDataException("Fallout 4 actor runtime scale array contains a non-finite value.");
            }
        }
        var boneData = Block(data, nif, dataIndex);
        if (boneData.TypeName != "BSSkin::BoneData" || boneData.Size != 4L + count * 68L ||
            BinaryUtils.ReadUInt32(data, boneData.DataOffset, be) != count)
        {
            throw new InvalidDataException("Fallout 4 skin bone data does not match its instance.");
        }
        var refs = new int[(int)count];
        var names = new string[(int)count];
        var inverse = new Matrix4x4[(int)count];
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < refs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            refs[i] = BinaryUtils.ReadInt32(data, start + 12 + i * 4, be);
            var bone = Block(data, nif, refs[i]);
            if (!NifSceneGraphWalker.NodeTypes.Contains(bone.TypeName))
            {
                throw new InvalidDataException("Fallout 4 actor bone is not a scene node.");
            }
            names[i] = NifBlockParsers.ReadBlockName(data, bone, nif) ?? string.Empty;
            if (string.IsNullOrEmpty(names[i]) || !unique.Add(names[i]))
            {
                throw new NotSupportedException("Fallout 4 actor skin requires uniquely named bones.");
            }
            // The native source-model reader uses this same NiTransform direction: the stored
            // transform is already inverse bind, not a matrix to invert a second time.
            inverse[i] = NifSkinBlockParser.ParseNiTransform(data, boneData.DataOffset + 20 + i * 68, be);
            RequireFinite(inverse[i]);
        }
        return new NifExportExtractor.ExtractedSkinBinding
        {
            BoneBlockIndices = refs,
            BoneNames = names,
            InverseBindMatrices = inverse,
            PerVertexInfluences = ReadInfluences(data, shape, refs.Length, be, token)
        };
    }

    internal static (int BoneIdx, float Weight)[][] ReadInfluences(
        byte[] data, NifSceneGraphBlockReader.BsTriShapeInfo shape, int boneCount, bool be,
        CancellationToken token)
    {
        var stride = (int)(shape.VertexDesc & 15) * 4;
        var offset = (int)((shape.VertexDesc >> 28) & 15) * 4;
        if (boneCount is <= 0 or > 256 || ((shape.VertexDesc >> 44) & 64) == 0 ||
            stride == 0 || offset + 12 > stride || shape.NumVertices <= 0 ||
            shape.VertexBufferOffset < 0 || (long)shape.VertexBufferOffset + (long)stride * shape.NumVertices > data.Length)
        {
            throw new InvalidDataException("Invalid Fallout 4 packed actor skin lanes.");
        }
        var result = new (int BoneIdx, float Weight)[shape.NumVertices][];
        for (var vertex = 0; vertex < result.Length; vertex++)
        {
            token.ThrowIfCancellationRequested();
            var source = shape.VertexBufferOffset + vertex * stride + offset;
            var lanes = new List<(int BoneIdx, float Weight)>(4);
            for (var lane = 0; lane < 4; lane++)
            {
                var weight = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, source + lane * 2, be));
                var joint = data[source + 8 + lane];
                if (!float.IsFinite(weight) || weight < 0 || (weight > 0 && joint >= boneCount))
                {
                    throw new InvalidDataException($"Invalid Fallout 4 skin influence at vertex {vertex}.");
                }
                if (weight > 0)
                {
                    lanes.Add((joint, weight));
                }
            }
            if (lanes.Count == 0)
            {
                throw new InvalidDataException($"Fallout 4 skinned vertex {vertex} has no positive influence.");
            }
            // All four stored half weights are retained, including their rounding error. The
            // Fallout 76 residual-fourth-lane and GLB normalization policies do not apply here.
            result[vertex] = lanes.ToArray();
        }
        return result;
    }

    private static BlockInfo Block(byte[] data, NifInfo nif, int index)
    {
        if ((uint)index >= (uint)nif.Blocks.Count)
        {
            throw new InvalidDataException("Fallout 4 actor block reference is out of range.");
        }
        var block = nif.Blocks[index];
        if (block.DataOffset < 0 || block.Size < 0 || (long)block.DataOffset + block.Size > data.Length)
        {
            throw new InvalidDataException("Fallout 4 actor block lies outside its source.");
        }
        return block;
    }

    private static void RequireFinite(Matrix4x4 matrix)
    {
        var determinant = matrix.GetDeterminant();
        if (!float.IsFinite(determinant) || determinant == 0 ||
            !float.IsFinite(matrix.M41) || !float.IsFinite(matrix.M42) || !float.IsFinite(matrix.M43))
        {
            throw new InvalidDataException("Fallout 4 actor skin contains a non-finite or singular transform.");
        }
    }
}
