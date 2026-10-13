using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     <see cref="BosXboxWorldMesh" /> on hand-built records (docs/formats/bos-level-worlds.md section 7, BoS level plan
///     slice S5): the 16-byte vertex (SHORT3 position, NORMSHORT3 normal, NORMSHORT2 UV), the one strip over the whole
///     index buffer with its stitches dropped, and the refusals. The vertex block is the S5 scene fixture's
///     (<see cref="BosLevelSceneXboxFixture.VertexBlock" />), the strip its <c>0, 1, 2, 3, 3</c>. Each rule is checked
///     against the rival reading it rules out.
/// </summary>
public sealed class BosXboxWorldMeshTests
{
    /// <summary>The vertex block at 0 (68 bytes), the index buffer at 68.</summary>
    private const int IndexBuffer = 4 + 16 * 4;

    /// <summary>
    ///     The vertices decode field by field: vertex 1 is at (64, 0, 0) with the normal (0, 0, 32767) and the UV (12288, 0),
    ///     vertex 3's v is 32767. Control: read as a 12-byte vertex (position and normal only), vertex 1 would start at byte
    ///     4 + 12 and its x would be vertex 0's u, 0.
    /// </summary>
    [Fact]
    public void TryRead_DecodesTheSixteenByteVertices()
    {
        var mesh = Read(Section(BosLevelSceneXboxFixture.Strip));

        Assert.Equal(4, mesh.Vertices.Count);
        Assert.Equal(new BosXboxWorldVertex(new BosVifInt3(64, 0, 0), new BosVifInt3(0, 0, 32767),
            BosLevelSceneXboxFixture.ProbeU, 0), mesh.Vertices[1]);
        Assert.Equal(32767, mesh.Vertices[3].V);

        // ⛔ Control: the 12-byte rival's vertex 1 x is the stored word at 4 + 12, which is vertex 0's u.
        var section = Section(BosLevelSceneXboxFixture.Strip);
        Assert.Equal(0, BinaryPrimitives.ReadInt16LittleEndian(section.AsSpan(4 + 12)));
    }

    /// <summary>
    ///     The strip 0, 1, 2, 3, 3 draws three triangles and keeps (0, 1, 2) and (1, 2, 3) in strip order; (2, 3, 3) repeats
    ///     an index and is dropped as a stitch. Control: read as a triangle LIST the same five indices give one triangle,
    ///     (0, 1, 2), and two leftover indices.
    /// </summary>
    [Fact]
    public void TryRead_KeepsTheStripMinusItsStitches()
    {
        var mesh = Read(Section(BosLevelSceneXboxFixture.Strip));

        BosXboxStripTriangle[] expected = [new(0, 1, 2), new(1, 2, 3)];
        Assert.Equal(expected, mesh.Triangles);
        Assert.Equal((3, 1), (mesh.DrawnTriangles, mesh.StitchTriangles));

        // ⛔ Control: the list reading.
        var list = BosLevelSceneXboxFixture.Strip.Chunk(3).Where(static t => t.Length == 3).ToList();
        Assert.Single(list);
        Assert.NotEqual(mesh.Triangles.Count, list.Count);
    }

    /// <summary>
    ///     An index at or past the vertex count is refused with the index named. Control: the same buffer with the index 3
    ///     (the largest valid one, count - 1) reads.
    /// </summary>
    [Fact]
    public void TryRead_RefusesAnIndexPastTheVertexCount()
    {
        Assert.False(BosXboxWorldMesh.TryRead(Section([0, 1, 4]), Record(3), out _, out var error));
        Assert.Contains("index 2 of the buffer at 68 is 4, past the 4 vertices", error, StringComparison.Ordinal);

        Assert.True(BosXboxWorldMesh.TryRead(Section([0, 1, 3]), Record(3), out _, out error), error);
    }

    /// <summary>
    ///     The vertex block's stored length must be 16 x the count: a block storing 48 for 4 vertices (the 12-byte reading)
    ///     is refused, and so is a record whose +4 and +12 are swapped (5 "vertices", whose 80 bytes the 64-byte block
    ///     does not hold). Control: the record as stored reads.
    /// </summary>
    [Fact]
    public void TryRead_RefusesAVertexBlockThatIsNotSixteenBytesPerVertex()
    {
        var section = Section(BosLevelSceneXboxFixture.Strip);
        BinaryPrimitives.WriteUInt32LittleEndian(section, 48);
        Assert.False(BosXboxWorldMesh.TryRead(section, Record(5), out _, out var error));
        Assert.Contains("stores 48 bytes, not 16 x 4", error, StringComparison.Ordinal);

        var swapped = new BosXboxWorldMeshRecord(0, 0, 5, IndexBuffer, 4);
        Assert.False(BosXboxWorldMesh.TryRead(Section(BosLevelSceneXboxFixture.Strip), swapped, out _, out _));

        Assert.True(BosXboxWorldMesh.TryRead(Section(BosLevelSceneXboxFixture.Strip), Record(5), out _, out error), error);
    }

    /// <summary>
    ///     A vertex block or index buffer that leaves the section, and an empty block, are refused rather than read out of
    ///     bounds. Control: the buffer that ends exactly at the section end reads.
    /// </summary>
    [Fact]
    public void TryRead_RefusesExtentsOutsideTheSection()
    {
        var section = Section(BosLevelSceneXboxFixture.Strip);

        Assert.False(BosXboxWorldMesh.TryRead(section, new BosXboxWorldMeshRecord(0, 0, 4, IndexBuffer, 6), out _,
            out _));
        Assert.False(BosXboxWorldMesh.TryRead(section, new BosXboxWorldMeshRecord(0, 16, 4, IndexBuffer, 5), out _,
            out _));
        Assert.False(BosXboxWorldMesh.TryRead(section, new BosXboxWorldMeshRecord(0, 0, 0, IndexBuffer, 5), out _,
            out _));
        Assert.True(BosXboxWorldMesh.TryRead(section, Record(5), out _, out var error), error);
    }

    /// <summary>Fewer than three indices draw nothing: no triangle, no stitch, not an error.</summary>
    [Fact]
    public void TryRead_KeepsNoTriangleFromTwoIndices()
    {
        var mesh = Read(Section([0, 1]), 2);

        Assert.Empty(mesh.Triangles);
        Assert.Equal((0, 0), (mesh.DrawnTriangles, mesh.StitchTriangles));
    }

    private static BosXboxWorldMesh Read(byte[] section, int indices = 5)
    {
        Assert.True(BosXboxWorldMesh.TryRead(section, Record(indices), out var mesh, out var error), error);
        return mesh;
    }

    private static BosXboxWorldMeshRecord Record(int indices)
    {
        return new BosXboxWorldMeshRecord(0, 0, 4, IndexBuffer, indices);
    }

    /// <summary>The fixture's vertex block at 0 and <paramref name="strip" /> right after it.</summary>
    private static byte[] Section(IReadOnlyList<ushort> strip)
    {
        var block = BosLevelSceneXboxFixture.VertexBlock();
        var section = new byte[block.Length + 2 * strip.Count];
        block.CopyTo(section, 0);
        for (var i = 0; i < strip.Count; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(section.AsSpan(block.Length + 2 * i), strip[i]);
        }

        return section;
    }
}
