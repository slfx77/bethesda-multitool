using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of the S8 builder skinning a default draw (BoS level plan, slice S9c, <see cref="BosMeshPose" />):
///     linear blend skinning with the PS2 weights / 255 and the normals renormalized, a hidden submesh left alone, the
///     refusals (a bone past the palette, an Xbox vertex the two batches bind apart) and the Xbox second batch's bone
///     rebinding. Expected values are written out (S9c scratch/scripts for the arithmetic), never read back from the code.
/// </summary>
public sealed class BosMeshPoseTests
{
    private const float Tolerance = 1e-5f;

    /// <summary>The S9b skinned batch: four pool vertices; weights slot 0 for 0 and 1, slots 1 / 2 at 128 / 127 for 2, slot 2 for 3.</summary>
    private static readonly int[][] Positions = [[0, 0, 0], [32, 0, 0], [0, -48, 640], [32, -48, 640]];

    private static readonly int[][] Weights = [[0, 255, 0xFF, 2], [4, 128, 8, 127], [8, 255, 0xFF, 255]];

    /// <summary>
    ///     A palette of three bones: 0 the identity, 1 a quarter turn about x (y to z) raised 5, 2 moved 10 along x.
    /// </summary>
    private static readonly BosBoneMatrix[] Palette =
    [
        BosBoneMatrix.Identity,
        new(1, 0, 0, 0, 0, 0, -1, 0, 0, 1, 0, 5),
        new(1, 0, 0, 10, 0, 1, 0, 0, 0, 0, 1, 0)
    ];

    /// <summary>
    ///     ⚑ Vertices 0 and 1 (bone 0) stay at (0, 0, 0) and (2, 0, 0); vertex 2, (0, -3, 40) at 128/255 bone 1 and 127/255
    ///     bone 2, lands at (1270, -5501, 5336) / 255 = (4.980392, -21.572549, 20.925490), its normal (0, 0, 1) at
    ///     (0, -128, 127) / |.| = (0, -0.709874, 0.704328); vertex 3 (bone 2) at (12, -3, 40). The triangles and the four
    ///     vertices are the bind pose's. ⛔ The bind pose leaves vertex 2 at (0, -3, 40); weights not divided by 255 would
    ///     scale it 255 times.
    /// </summary>
    [Fact]
    public void Ps2_SkinsEachEmittedVertexAndRenormalizesItsNormal()
    {
        var mesh = BosPs2Mesh.Parse(Skinned(), "skinned");
        Assert.True(BosMeshPose.TryCreate(mesh, Palette, out var pose, out var problem), problem);
        Assert.Equal(2, pose.HighestBone);

        var posed = Assert.Single(BosMeshModelGeometry.BuildPs2(mesh, 0, 0, pose));
        var bind = Assert.Single(BosMeshModelGeometry.BuildPs2(mesh, 0, 0));
        Assert.Equal(bind.Indices, posed.Indices);
        Assert.Equal(4, posed.Vertices.Length);

        AssertNear(new Vector3(0f, 0f, 0f), ByUv(posed, 0).Position);
        AssertNear(new Vector3(2f, 0f, 0f), ByUv(posed, 1).Position);
        AssertNear(new Vector3(4.980392f, -21.572549f, 20.925490f), ByUv(posed, 2).Position);
        AssertNear(new Vector3(0f, -0.709874f, 0.704328f), ByUv(posed, 2).Normal);
        AssertNear(new Vector3(12f, -3f, 40f), ByUv(posed, 3).Position);
        AssertNear(new Vector3(0f, 0f, 1f), ByUv(posed, 3).Normal);
        AssertNear(new Vector3(0f, -3f, 40f), ByUv(bind, 2).Position);
    }

    /// <summary>
    ///     ⛔ A palette of two bones cannot pose vertex 2 (bone 2): refused with the vertex and the bone named. A submesh
    ///     hidden by default is neither checked nor posed: its bone-5 vertices stay in the bind pose.
    /// </summary>
    [Fact]
    public void Ps2_RefusesABonePastThePaletteOnlyWhereItIsDrawn()
    {
        var mesh = BosPs2Mesh.Parse(Skinned(), "skinned");
        Assert.False(BosMeshPose.TryCreate(mesh, Palette[..2], out _, out var problem));
        Assert.Equal("submesh 0 batch 0 pool vertex 2: an influence names bone 2, past the animation's 2 bones", problem);

        var visible = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(visible, BosPs2MeshFixture.Triangle(0), BosPs2MeshFixture.OpenRun(0));
        var hidden = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(hidden, BosPs2MeshFixture.Triangle(64), BosPs2MeshFixture.OpenRun(5));
        var twoParts = BosPs2Mesh.Parse(BosPs2MeshFixture.Section([visible.Build(), hidden.Build()], hidden: 0b10), "two");
        BosBoneMatrix[] moved = [new(1, 0, 0, 7, 0, 1, 0, 0, 0, 0, 1, 0)];
        Assert.True(BosMeshPose.TryCreate(twoParts, moved, out var pose, out problem), problem);
        var parts = BosMeshModelGeometry.BuildPs2(twoParts, 0, 0, pose);
        AssertNear(new Vector3(7f, 0f, 0f), ByUv(parts[0], 0).Position);
        AssertNear(new Vector3(4f, 0f, 0f), ByUv(parts[1], 0).Position);
    }

    /// <summary>
    ///     ⚑ Xbox: vertices 0..3 drawn by batch 1 and 4..7 by batch 2, every lane on slot 1; the first table binds slot 1 to
    ///     bone 1 (moved 10 along x), the second rebinds it to bone 2 (moved 20 along y), so vertices 0..3 move by (10, 0, 0)
    ///     and 4..7 by (0, 20, 0). ⛔ The first table alone would move 4..7 by (10, 0, 0), the raw slot as the bone too.
    /// </summary>
    [Fact]
    public void Xbox_RebindsTheSecondBatchsSlotsThroughThe0x64Table()
    {
        var mesh = BosXboxMesh.Parse(XboxSection([0, 1, 2, 3, 4, 5, 6, 7]), "xbox");
        Assert.True(mesh.IsSecondBatchDrawn);
        BosBoneMatrix[] palette =
        [
            BosBoneMatrix.Identity, new(1, 0, 0, 10, 0, 1, 0, 0, 0, 0, 1, 0), new(1, 0, 0, 0, 0, 1, 0, 20, 0, 0, 1, 0)
        ];
        Assert.True(BosMeshPose.TryCreate(mesh, palette, out var pose, out var problem), problem);
        Assert.Equal(2, pose.HighestBone);

        var part = Assert.Single(BosMeshModelGeometry.BuildXbox(mesh, XboxSection([0, 1, 2, 3, 4, 5, 6, 7]), pose));
        for (var i = 0; i < 8; i++)
        {
            var stored = new Vector3(6.25f * (i / 2), 12.5f * (i % 2), 0f);
            var expected = stored + (i < 4 ? new Vector3(10f, 0f, 0f) : new Vector3(0f, 20f, 0f));
            AssertNear(expected, Assert.Single(part.Vertices, vertex =>
                MathF.Abs(vertex.TexCoord.X - 4096f * i / 32767f) < 1e-6f).Position);
        }
    }

    /// <summary>
    ///     ⛔ Batch 2 drawing vertex 3 too (its strip 3, 4, 5, 6): batch 1 binds its slot 1 to bone 1, batch 2 to bone 2, so
    ///     the skinning is refused rather than choose.
    /// </summary>
    [Fact]
    public void Xbox_RefusesAVertexTheTwoBatchesBindApart()
    {
        var mesh = BosXboxMesh.Parse(XboxSection([0, 1, 2, 3, 3, 4, 5, 6]), "xbox");
        BosBoneMatrix[] palette = [BosBoneMatrix.Identity, BosBoneMatrix.Identity, BosBoneMatrix.Identity];

        Assert.False(BosMeshPose.TryCreate(mesh, palette, out _, out var problem));
        Assert.Equal("vertex 3 is drawn by both batches, which bind its lanes to different bones", problem);
    }

    /// <summary>The S9b skinned mesh: one submesh, one batch of the four positions and three weight entries.</summary>
    private static byte[] Skinned()
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, Positions, Weights);
        return BosPs2MeshFixture.Section([builder.Build()]);
    }

    /// <summary>
    ///     An Xbox mesh section (spec 15.3; the loader's layout as BosXboxMeshTests writes it): N = 1, batch 1 = strip
    ///     indices 0..3, batch 2 = 4..7, eight 32-byte vertices at x = 100 (i / 2), y = 200 (i % 2) (stored / 16), U =
    ///     4096 i, every vertex's lanes (4, 1, 0, 0): slot 1 at weight 1; first table (0, 1), second (0, 2).
    /// </summary>
    private static byte[] XboxSection(ushort[] strip)
    {
        const int indexBuffer = BosXboxMesh.HeaderLength;
        var vertexBuffer = indexBuffer + 2 * strip.Length;
        var section = new byte[vertexBuffer + 4 + 8 * 32];
        section[BosXboxMesh.SegmentCountOffset] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.VertexBufferPointerOffset), vertexBuffer);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.IndexBufferPointerOffset), indexBuffer);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.VertexCountOffset), 8);
        section.AsSpan(BosXboxMesh.BonePaletteOffset, BosXboxMesh.BonePaletteLength).Fill(BosXboxMesh.BonePaletteUnused);
        section.AsSpan(BosXboxMesh.SecondBonePaletteOffset, BosXboxMesh.BonePaletteLength)
            .Fill(BosXboxMesh.BonePaletteUnused);
        section[BosXboxMesh.BonePaletteOffset] = 0;
        section[BosXboxMesh.BonePaletteOffset + 1] = 1;
        section[BosXboxMesh.SecondBonePaletteOffset] = 0;
        section[BosXboxMesh.SecondBonePaletteOffset + 1] = 2;
        int[] segments = [0, 4, 4, 8];
        for (var i = 0; i < segments.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.SegmentTableOffset + 4 * i), segments[i]);
        }

        for (var i = 0; i < strip.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(section.AsSpan(indexBuffer + 2 * i), strip[i]);
        }

        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(vertexBuffer), 8 * 32);
        for (var i = 0; i < 8; i++)
        {
            var at = vertexBuffer + 4 + 32 * i;
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at), (short)(100 * (i / 2)));
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at + 2), (short)(200 * (i % 2)));
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at + 10), 32767);
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at + 12), (short)(4096 * i));
            BinaryPrimitives.WriteSingleLittleEndian(section.AsSpan(at + 16), 4f);
            BinaryPrimitives.WriteSingleLittleEndian(section.AsSpan(at + 20), 1f);
        }

        return section;
    }

    /// <summary>The vertex of pool vertex <paramref name="slot" />: the fixture gives slot s the UV words (16 s, 32 s), (s, 2 s) in texel units.</summary>
    private static SceneVertex ByUv(BosMeshPart part, int slot)
    {
        return Assert.Single(part.Vertices, vertex => vertex.TexCoord == new Vector2(slot, 2 * slot));
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }
}
