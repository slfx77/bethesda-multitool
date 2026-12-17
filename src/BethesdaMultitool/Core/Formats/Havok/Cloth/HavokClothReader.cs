// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>
///     Reads each cloth's Animate state from a Fallout 4 Havok 2014.1 packfile or a Fallout 76 2015.1 tag file
///     (<see cref="HavokClothLayout" />). Of the cloths both games ship (145 in Fallout 4, 533 in Fallout 76), 143 and
///     521 have an Animate state that does not simulate. Each was checked by running it on its file's skeleton in the
///     reference pose: the cloth bones land on their reference transforms, as closely as the cloth's stored pose matches
///     its skinned mesh (Fallout 76's Mrs. Claus skirt within 0.08 units, Nick Valentine's belt within 0.9). A cloth whose
///     state cannot be run is returned with the reason; a malformed one fails the file.
/// </summary>
internal static class HavokClothReader
{
    private const string AnimateState = "Animate";

    /// <summary>Reads one cloth's Animate state.</summary>
    /// <param name="file">The file's checked fields.</param>
    /// <param name="cloth">The hclClothData object.</param>
    /// <param name="skeleton">The file's skeleton: the cloth's transforms are its bones.</param>
    /// <exception cref="InvalidDataException">The cloth names an operator, buffer, vertex or bone it does not have.</exception>
    internal static HavokCloth Read(IHavok2010Fields file, Havok2010Object cloth, Havok2010Skeleton skeleton)
    {
        var layout = file.IsTagFile ? HavokClothLayout.Tag2015 : HavokClothLayout.Packfile2014;
        file.RequireClass(cloth, "hclClothData", layout.ClothData, 104);
        var at = cloth.Address;
        var name = file.StringPointer(At(at, 16));
        var bufferObjects = Objects(file, At(at, 40));
        var buffers = bufferObjects.Select(buffer => BufferVertices(file, layout, buffer)).ToImmutableArray();
        try
        {
            var operators = Objects(file, At(at, 72));
            ImmutableArray<uint>? animate = null;
            foreach (var state in Objects(file, At(at, 88)))
            {
                file.RequireClass(state, "hclClothState", layout.ClothState, 40);
                if (file.StringPointer(At(state.Address, 16)) == AnimateState)
                {
                    animate = file.ReadArray(At(state.Address, 24), 4, file.U32At);
                    break;
                }
            }
            if (animate is not { } order)
            {
                return Refused(name, buffers, "which has no Animate state");
            }
            var read = ImmutableArray.CreateBuilder<HavokClothOperator>(order.Length);
            var bones = new SkeletonBones(skeleton);
            foreach (var index in order)
            {
                var op = index < operators.Length
                    ? operators[(int)index] : throw Invalid("A cloth state names an operator the cloth does not have.");
                read.Add(op.ClassName switch
                {
                    "hclObjectSpaceSkinPNOperator" => ObjectSkin(file, layout, op, bones, buffers),
                    "hclBoneSpaceSkinPNOperator" when layout.BoneSkin != 0 => BoneSkin(file, layout, op, bones, buffers),
                    "hclCopyVerticesOperator" => Copy(file, layout, op, buffers),
                    "hclGatherAllVerticesOperator" => GatherAll(file, layout, op, buffers),
                    "hclGatherSomeVerticesOperator" when layout.GatherSome != 0 => GatherSome(file, layout, op, buffers),
                    "hclSimpleMeshBoneDeformOperator" => Deform(file, layout, op, bones, buffers, bufferObjects,
                        Objects(file, At(at, 24))),
                    "hclSimulateOperator" or "hclMoveParticlesOperator" =>
                        throw new NotSupportedException("whose Animate state simulates"),
                    _ => throw new NotSupportedException($"whose Animate state uses {op.ClassName}, which is not read")
                });
            }
            return new HavokCloth(name, buffers, read.MoveToImmutable(), null);
        }
        catch (NotSupportedException refusal)
        {
            return Refused(name, buffers, refusal.Message);
        }
    }

    private static HavokCloth Refused(string? name, ImmutableArray<int> buffers, string reason) =>
        new(name, buffers, [], reason);

    private static int BufferVertices(IHavok2010Fields file, HavokClothLayout layout, Havok2010Object buffer)
    {
        file.RequireClass(buffer, buffer.ClassName, buffer.ClassName switch
        {
            "hclBufferDefinition" => layout.Buffer,
            "hclScratchBufferDefinition" => layout.ScratchBuffer,
            _ => throw Invalid($"A cloth buffer is a {buffer.ClassName}.")
        }, 36);
        var count = file.U32At(At(buffer.Address, 32));
        return count <= ushort.MaxValue + 1u ? (int)count : throw Invalid("A cloth buffer has more vertices than its indices reach.");
    }

    /// <summary>
    ///     An object-space skin: each block of the deformer skins sixteen vertices to one to four bones, its kind given by
    ///     its control byte (0 four, 1 three, 2 two, 3 one). A block lists the vertices, then each vertex's bones, then
    ///     (for more than one bone) their weights in 255ths; the matching block of local positions packs each position in
    ///     four 16-bit lanes, the last an exponent.
    /// </summary>
    private static HavokClothSkin ObjectSkin(IHavok2010Fields file, HavokClothLayout layout, Havok2010Object op,
        SkeletonBones bones, ImmutableArray<int> buffers)
    {
        var kinds = layout.ObjectDeformerKinds;
        var deformer = layout.OperatorBase + 40;
        var positions = deformer + 16 * kinds + 24;
        file.RequireClass(op, op.ClassName, layout.ObjectSkin, positions + 32);
        var at = op.Address;
        var fromSkin = file.ReadArray(At(at, layout.OperatorBase), 64, address => Matrix(file, address));
        var subset = bones.Subset(file, At(at, layout.OperatorBase + 16));
        var output = Buffer(file.U32At(At(at, layout.OperatorBase + 32)), buffers);
        RequireRootTransforms(file.U32At(At(at, layout.OperatorBase + 36)));
        if (fromSkin.Length != subset.Length)
        {
            throw Invalid("An object-space skin has a different number of transforms and bones.");
        }
        for (var kind = 0; kind < kinds - 4; kind++)
        {
            if (file.ReadArray(At(at, deformer + 16 * kind), 1, static address => address).Length != 0)
            {
                throw new NotSupportedException("which skins vertices to more than four bones");
            }
        }
        var blocks = new ImmutableArray<Havok2010Address>[5];
        for (var count = 1; count <= 4; count++)
        {
            blocks[count] = file.ReadArray(At(at, deformer + 16 * (kinds - count)),
                32 + 32 * count + (count > 1 ? 16 * count : 0), static address => address);
        }
        var control = file.ReadArray(At(at, deformer + 16 * kinds), 1, file.U8At);
        var local = file.ReadArray(At(at, positions), 256, static address => address);
        RequirePackedPositions(file, At(at, positions + 16), local.Length, control.Length);
        var used = new int[5];
        var vertices = ImmutableArray.CreateBuilder<HavokClothSkinnedVertex>(16 * control.Length);
        var influences = ImmutableArray.CreateBuilder<HavokClothInfluence>();
        for (var block = 0; block < control.Length; block++)
        {
            var count = BlockBones(control[block]);
            var entry = used[count] < blocks[count].Length
                ? blocks[count][used[count]++] : throw Invalid("A skin's control bytes name more blocks than it has.");
            for (var vertex = 0; vertex < 16; vertex++)
            {
                var position = Packed(file, At(local[block], 8 * vertex));
                vertices.Add(new(Vertex(file, At(entry, 2 * vertex), buffers[output]), influences.Count, (byte)count));
                for (var bone = 0; bone < count; bone++)
                {
                    var slot = vertex * count + bone;
                    var weight = count > 1 ? file.U8At(At(entry, 32 + 32 * count + slot)) / 255f : 1f;
                    influences.Add(new(Transform(file, At(entry, 32 + 2 * slot), subset.Length),
                        new Vector4(position * weight, weight)));
                }
            }
        }
        return new(OperatorName(file, op), output, subset, fromSkin, vertices.MoveToImmutable(), influences.ToImmutable());
    }

    /// <summary>
    ///     A bone-space skin (Fallout 76 hair and some clothes): a block holds four vertices of four bones, five of three,
    ///     eight of two or sixteen of one, and the matching block keeps one local position per vertex and bone, in the
    ///     bone's space, scaled by the weight that is its fourth lane.
    /// </summary>
    private static HavokClothSkin BoneSkin(IHavok2010Fields file, HavokClothLayout layout, Havok2010Object op,
        SkeletonBones bones, ImmutableArray<int> buffers)
    {
        var deformer = layout.OperatorBase + 24;
        var positions = layout.OperatorBase + 112;
        file.RequireClass(op, op.ClassName, layout.BoneSkin, positions + 32);
        var at = op.Address;
        var subset = bones.Subset(file, At(at, layout.OperatorBase));
        var output = Buffer(file.U32At(At(at, layout.OperatorBase + 16)), buffers);
        RequireRootTransforms(file.U32At(At(at, layout.OperatorBase + 20)));
        var blocks = new ImmutableArray<Havok2010Address>[5];
        for (var count = 1; count <= 4; count++)
        {
            blocks[count] = file.ReadArray(At(at, deformer + 16 * (4 - count)), count == 1 ? 64 : 48,
                static address => address);
        }
        var control = file.ReadArray(At(at, deformer + 64), 1, file.U8At);
        var local = file.ReadArray(At(at, positions), 384, static address => address);
        if (file.ReadArray(At(at, positions + 16), 512, static address => address).Length != 0)
        {
            throw new NotSupportedException("which keeps its local positions unpacked");
        }
        if (local.Length != control.Length)
        {
            throw Invalid("A skin has a different number of position blocks and control bytes.");
        }
        var used = new int[5];
        var vertices = ImmutableArray.CreateBuilder<HavokClothSkinnedVertex>();
        var influences = ImmutableArray.CreateBuilder<HavokClothInfluence>();
        for (var block = 0; block < control.Length; block++)
        {
            var count = BlockBones(control[block]);
            var (perBlock, boneIndices) = count switch { 4 => (4, 8), 3 => (5, 10), 2 => (8, 16), _ => (16, 32) };
            var entry = used[count] < blocks[count].Length
                ? blocks[count][used[count]++] : throw Invalid("A skin's control bytes name more blocks than it has.");
            for (var vertex = 0; vertex < perBlock; vertex++)
            {
                vertices.Add(new(Vertex(file, At(entry, 2 * vertex), buffers[output]), influences.Count, (byte)count));
                for (var bone = 0; bone < count; bone++)
                {
                    var slot = vertex * count + bone;
                    var position = At(local[block], 16 * slot);
                    influences.Add(new(Transform(file, At(entry, boneIndices + 2 * slot), subset.Length),
                        new Vector4(file.FloatAt(position), file.FloatAt(At(position, 4)), file.FloatAt(At(position, 8)),
                            file.FloatAt(At(position, 12)))));
                }
            }
        }
        return new(OperatorName(file, op), output, subset, [], vertices.ToImmutable(), influences.ToImmutable());
    }

    private static HavokClothGather Copy(IHavok2010Fields file, HavokClothLayout layout, Havok2010Object op,
        ImmutableArray<int> buffers)
    {
        var b = layout.OperatorBase;
        file.RequireClass(op, op.ClassName, layout.Copy, b + 20);
        var at = op.Address;
        var input = Buffer(file.U32At(At(at, b)), buffers);
        var output = Buffer(file.U32At(At(at, b + 4)), buffers);
        var (count, from, to) = (file.U32At(At(at, b + 8)), file.U32At(At(at, b + 12)), file.U32At(At(at, b + 16)));
        if ((ulong)from + count > (ulong)buffers[input] || (ulong)to + count > (ulong)buffers[output])
        {
            throw Invalid("A cloth copies vertices its buffers do not have.");
        }
        var pairs = Enumerable.Range(0, (int)count).Select(index =>
            new HavokClothVertexPair((ushort)(from + index), (ushort)(to + index)));
        return new(OperatorName(file, op), input, output, [.. pairs]);
    }

    private static HavokClothGather GatherAll(IHavok2010Fields file, HavokClothLayout layout, Havok2010Object op,
        ImmutableArray<int> buffers)
    {
        var b = layout.OperatorBase;
        file.RequireClass(op, op.ClassName, layout.GatherAll, b + 24);
        var at = op.Address;
        var sources = file.ReadArray(At(at, b), 2, file.I16At);
        var input = Buffer(file.U32At(At(at, b + 16)), buffers);
        var output = Buffer(file.U32At(At(at, b + 20)), buffers);
        if (sources.Length > buffers[output])
        {
            throw Invalid("A cloth gathers into vertices its buffer does not have.");
        }
        // A negative source leaves the vertex to another operator: the lab coat's partial gather fills those.
        var pairs = ImmutableArray.CreateBuilder<HavokClothVertexPair>();
        for (var vertex = 0; vertex < sources.Length; vertex++)
        {
            if (sources[vertex] >= 0)
            {
                pairs.Add(new(Index(sources[vertex], buffers[input]), (ushort)vertex));
            }
        }
        return new(OperatorName(file, op), input, output, pairs.ToImmutable());
    }

    private static HavokClothGather GatherSome(IHavok2010Fields file, HavokClothLayout layout, Havok2010Object op,
        ImmutableArray<int> buffers)
    {
        var b = layout.OperatorBase;
        file.RequireClass(op, op.ClassName, layout.GatherSome, b + 24);
        var at = op.Address;
        var input = Buffer(file.U32At(At(at, b + 16)), buffers);
        var output = Buffer(file.U32At(At(at, b + 20)), buffers);
        var pairs = file.ReadArray(At(at, b), 4, address => new HavokClothVertexPair(
            Index(file.I16At(address), buffers[input]), Index(file.I16At(At(address, 2)), buffers[output])));
        return new(OperatorName(file, op), input, output, pairs);
    }

    /// <summary>
    ///     A bone deform: each pair holds the bone's place in the transform set (a byte offset of 64-byte transforms) and
    ///     its triangle's place in the simulated cloth's triangle indices (a byte offset of 16-bit indices).
    /// </summary>
    private static HavokClothBoneDeform Deform(IHavok2010Fields file, HavokClothLayout layout, Havok2010Object op,
        SkeletonBones bones, ImmutableArray<int> buffers, ImmutableArray<Havok2010Object> bufferObjects,
        ImmutableArray<Havok2010Object> simCloths)
    {
        var b = layout.OperatorBase;
        file.RequireClass(op, op.ClassName, layout.Deform, b + 40);
        var at = op.Address;
        var input = Buffer(file.U32At(At(at, b)), buffers);
        RequireRootTransforms(file.U32At(At(at, b + 4)));
        if (bufferObjects[input].ClassName != "hclBufferDefinition" || simCloths.Length != 1)
        {
            throw new NotSupportedException("which sets its bones from a buffer other than its simulated cloth's");
        }
        file.RequireClass(simCloths[0], "hclSimClothData", layout.SimCloth, layout.SimClothTriangles + 16);
        var triangles = file.ReadArray(At(simCloths[0].Address, layout.SimClothTriangles), 2, file.I16At);
        var pairs = file.ReadArray(At(at, b + 8), 4, address => (Bone: (ushort)file.I16At(address),
            Triangle: (ushort)file.I16At(At(address, 2))));
        var locals = file.ReadArray(At(at, b + 24), 64, address => Matrix(file, address));
        if (pairs.Length != locals.Length)
        {
            throw Invalid("A bone deform has a different number of bones and transforms.");
        }
        var frames = ImmutableArray.CreateBuilder<HavokClothBoneFrame>(pairs.Length);
        for (var index = 0; index < pairs.Length; index++)
        {
            var (bone, triangle) = pairs[index];
            var first = triangle / 2;
            if (bone % 64 != 0 || triangle % 2 != 0 || first + 3 > triangles.Length)
            {
                throw Invalid("A bone deform names a bone or triangle out of place.");
            }
            frames.Add(new(bones.Name(bone / 64), Index(triangles[first], buffers[input]),
                Index(triangles[first + 1], buffers[input]), Index(triangles[first + 2], buffers[input]), locals[index]));
        }
        return new(OperatorName(file, op), input, frames.MoveToImmutable());
    }

    private static void RequirePackedPositions(IHavok2010Fields file, Havok2010Address unpacked, int packed, int blocks)
    {
        if (file.ReadArray(unpacked, 512, static address => address).Length != 0)
        {
            throw new NotSupportedException("which keeps its local positions unpacked");
        }
        if (packed != blocks)
        {
            throw Invalid("A skin has a different number of position blocks and control bytes.");
        }
    }

    private static void RequireRootTransforms(uint set)
    {
        if (set != 0)
        {
            throw new NotSupportedException("which moves a transform set other than the skeleton's");
        }
    }

    private static int BlockBones(byte control) => control switch
    {
        0 => 4,
        1 => 3,
        2 => 2,
        3 => 1,
        _ => throw new NotSupportedException("which skins vertices to more than four bones")
    };

    /// <summary>A packed position: three 16-bit lanes widened to the top of 32 bits, scaled by the float whose top bits are the fourth.</summary>
    private static Vector3 Packed(IHavok2010Fields file, Havok2010Address address)
    {
        var scale = BitConverter.Int32BitsToSingle((ushort)file.I16At(At(address, 6)) << 16);
        return new Vector3(file.I16At(address) << 16, file.I16At(At(address, 2)) << 16,
            file.I16At(At(address, 4)) << 16) * scale;
    }

    /// <summary>A Havok matrix: four columns, which System.Numerics holds as rows.</summary>
    private static Matrix4x4 Matrix(IHavok2010Fields file, Havok2010Address address)
    {
        Span<float> lanes = stackalloc float[16];
        for (var lane = 0; lane < 16; lane++)
        {
            lanes[lane] = file.FloatAt(At(address, 4 * lane));
        }
        return new Matrix4x4(lanes[0], lanes[1], lanes[2], lanes[3], lanes[4], lanes[5], lanes[6], lanes[7], lanes[8],
            lanes[9], lanes[10], lanes[11], lanes[12], lanes[13], lanes[14], lanes[15]);
    }

    private static ImmutableArray<Havok2010Object> Objects(IHavok2010Fields file, Havok2010Address field) =>
        file.ReadArray(field, 8, address => file.ObjectPointer(address) is { } target
            ? file.Object(target) : throw Invalid("A cloth list holds a null object."));

    private static string? OperatorName(IHavok2010Fields file, Havok2010Object op) => file.StringPointer(At(op.Address, 16));

    private static int Buffer(uint index, ImmutableArray<int> buffers) =>
        index < buffers.Length ? (int)index : throw Invalid("A cloth operator names a buffer the cloth does not have.");

    private static ushort Vertex(IHavok2010Fields file, Havok2010Address address, int count) =>
        Index(file.I16At(address), count);

    private static ushort Index(short stored, int count) => (ushort)stored < count
        ? (ushort)stored : throw Invalid("A cloth names a vertex its buffer does not have.");

    private static ushort Transform(IHavok2010Fields file, Havok2010Address address, int count) =>
        (ushort)file.I16At(address) < count
            ? (ushort)file.I16At(address) : throw Invalid("A skin names a transform it does not have.");

    private static Havok2010Address At(Havok2010Address address, int offset) =>
        address with { Offset = checked(address.Offset + offset) };

    private static InvalidDataException Invalid(string message) => new(message);

    /// <summary>The skeleton's bone names, which the cloth's transforms index.</summary>
    private sealed class SkeletonBones(Havok2010Skeleton skeleton)
    {
        internal string Name(int index) => index < skeleton.Bones.Length && skeleton.Bones[index].Name is { Length: > 0 } name
            ? name : throw Invalid("A cloth names a bone its skeleton does not have.");

        internal ImmutableArray<string> Subset(IHavok2010Fields file, Havok2010Address field) =>
            file.ReadArray(field, 2, address => Name((ushort)file.I16At(address)));
    }
}
