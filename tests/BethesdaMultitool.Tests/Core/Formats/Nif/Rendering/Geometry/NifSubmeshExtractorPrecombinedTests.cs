using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     The extractor's Fallout 4 precombined path (FO4-PRECOMBINE 3.14, tests 18 to 24): a Data Size 0 BS 130 shape that
///     lists a BSPackedCombinedSharedGeomDataExtra takes its geometry from the <c>.csg</c> records through a
///     <see cref="PrecombinedModelGeometry" />, under the parents' world, about the mesh origin; every other shape takes
///     exactly the inline path it took before (test 20). Scenes come from
///     <see cref="NifK6Fallout4Fixtures.PrecombinedScene" />; records are laid out here in BSVertexData order (half
///     positions, a stride of 8), so the decoder is never compared with itself.
/// </summary>
public sealed class NifSubmeshExtractorPrecombinedTests
{
    private const int VertexBit = NifK6Fallout4Fixtures.VertexBit;
    private const int ShapeAttributes = VertexBit | NifK6Fallout4Fixtures.FullPrecisionBit;
    private const uint FileHash = 0xDDF19A67;

    private static readonly ulong PositionDesc = NifK6Fallout4Fixtures.Descriptor(VertexBit);
    private static readonly float[] Identity = NifK6Fallout4Fixtures.Identity;
    private static readonly (float X, float Y, float Z)[] Triangle = [(0f, 0f, 0f), (2f, 0f, 0f), (0f, 3f, 0f)];

    /// <summary>
    ///     Test 18. The shape (own translation (100, 0, 0)) draws the instance world positions: instance 0 is (10, 20,
    ///     30) + p; instance 1 is the quarter turn F p = (-p1, p0, p2) at s = 2 plus (-10, 0, 5). Its world is
    ///     T(100, 0, 0), so the parents' world is the identity. A parent translation (0, 0, 1000) does place the
    ///     vertices. Near miss: applying the shape's own translation (the full shape world) moves every vertex by 100
    ///     in x.
    /// </summary>
    [Fact]
    public void DataSizeZero_DrawsFromTheGeometrySource()
    {
        var bytes = OneShapeScene((100f, 0f, 0f), Identity, 1f,
            Instance(Identity, (10f, 20f, 30f), 1f), Instance(NifK6Fallout4Fixtures.QuarterTurnAboutZ, (-10f, 0f, 5f), 2f));
        var nif = Parse(bytes);
        var shape = NifK6Fallout4Fixtures.PrecombinedShapeBlock(0);
        var shapeWorld = Matrix4x4.CreateTranslation(100f, 0f, 0f);
        float[] expected =
        [
            10f, 20f, 30f, 12f, 20f, 30f, 10f, 23f, 30f,
            -10f, 0f, 5f, -10f, 4f, 5f, -16f, 0f, 5f
        ];

        var model = new PrecombinedModelGeometry(TriangleSource(), bytes, nif, Vector3.Zero);
        var submesh = Extract(bytes, nif, shape, shapeWorld, model);

        Assert.Equal(expected, submesh.Positions);
        Assert.Equal([0, 1, 2, 3, 4, 5], submesh.Triangles.Select(static i => (int)i));
        Assert.NotNull(submesh.Normals);
        Assert.Equal(1, model.Shapes);
        Assert.Equal(0, model.RefusedShapes);

        // A parent above the shape places it: world = shape local x parent = T(100, 0, 1000); parents' world T(0, 0, 1000).
        var parented = Extract(bytes, nif, shape, Matrix4x4.CreateTranslation(100f, 0f, 1000f),
            new PrecombinedModelGeometry(TriangleSource(), bytes, nif, Vector3.Zero));
        Assert.Equal([10f, 20f, 1030f], parented.Positions[..3]);

        // Near miss: the full shape world (its own translation applied) moves every vertex by 100 in x.
        var geometry = new PrecombinedModelGeometry(TriangleSource(), bytes, nif, Vector3.Zero)
            .TryBuildShape(shape, out var localTranslation);
        Assert.NotNull(geometry);
        Assert.Equal(new Vector3(100f, 0f, 0f), localTranslation);
        var shifted = NifSubmeshExtractor.ExtractBsTriShape(bytes, nif.Blocks[shape], false, nif.BsVersion,
            nif.BinaryVersion, shapeWorld, null, geometry, Vector3.Zero);
        Assert.NotNull(shifted);
        Assert.Equal(110f, shifted.Positions[0]);
        Assert.NotEqual(expected, shifted.Positions);
    }

    /// <summary>
    ///     Test 19 (N-01). With the mesh origin (31000, -13000, 5000), every stored position is the world position
    ///     minus the origin, and the farthest vertex lies under 100 units from the local origin. The shape's own
    ///     translation is that origin (as the engine writes the merged bound center there), which places nothing. Near
    ///     miss: without the subtraction the farthest vertex is over 30,000 units away, the sphere the reference cull
    ///     would use.
    /// </summary>
    [Fact]
    public void Positions_AreStoredAboutTheMeshOrigin()
    {
        var origin = new Vector3(31000f, -13000f, 5000f);
        var bytes = OneShapeScene((31000f, -13000f, 5000f), Identity, 1f,
            Instance(Identity, (31010f, -12990f, 5010f), 1f), Instance(Identity, (31050f, -12950f, 5040f), 1f));
        var nif = Parse(bytes);
        var shape = NifK6Fallout4Fixtures.PrecombinedShapeBlock(0);
        float[] world =
        [
            31010f, -12990f, 5010f, 31012f, -12990f, 5010f, 31010f, -12987f, 5010f,
            31050f, -12950f, 5040f, 31052f, -12950f, 5040f, 31050f, -12947f, 5040f
        ];

        var submesh = Extract(bytes, nif, shape, Matrix4x4.CreateTranslation(origin),
            new PrecombinedModelGeometry(TriangleSource(), bytes, nif, origin));

        Assert.Equal(world.Length, submesh.Positions.Length);
        for (var i = 0; i < world.Length; i += 3)
        {
            Assert.Equal(world[i] - origin.X, submesh.Positions[i]);
            Assert.Equal(world[i + 1] - origin.Y, submesh.Positions[i + 1]);
            Assert.Equal(world[i + 2] - origin.Z, submesh.Positions[i + 2]);
        }

        Assert.Equal([52f, 50f, 40f], submesh.Positions[12..15]);
        Assert.InRange(FarthestFromOrigin(submesh.Positions), 0f, 100f);

        // Near miss: the world positions themselves (no subtraction) put the farthest vertex beyond 30,000 units.
        Assert.True(FarthestFromOrigin(world) > 30_000f);
    }

    /// <summary>
    ///     Test 20. Inline shapes are unchanged by the refactor onto <see cref="BsVertexDataDecoder" />: the K6 scene
    ///     decodes to the fixture's own positions, normals, tangents, bitangents, UVs, colors and triangle, also through
    ///     <see cref="NifSubmeshExtractor.ExtractSubmesh" /> with a precombined object supplied (which it never consults:
    ///     its shape count stays 0). FO4-MESHLOD (design 6.1 test 2): the first LOD scene stores a 100-unit quad as LOD0
    ///     and a second quad over the same corners as LOD2 (sizes (2, 0, 2)); Fallout4.exe draws both steps at level 3,
    ///     so all four triangles come out. Near miss: the old 2% box-copy rule dropped the LOD2 quad and gave two. The
    ///     second LOD scene, its LOD2 quad moved 3 units, gives four as before.
    /// </summary>
    [Fact]
    public void InlineShapes_AreUnchanged()
    {
        var bytes = NifK6Fallout4Fixtures.Scene();
        var nif = Parse(bytes);
        var shape = NifK6Fallout4Fixtures.ShapeBlock;
        var n128 = NifK6Fallout4Fixtures.Unit(128);
        var n255 = NifK6Fallout4Fixtures.Unit(255);

        var submesh = NifSubmeshExtractor.ExtractBsTriShape(bytes, nif.Blocks[shape], false, nif.BsVersion,
            nif.BinaryVersion, Matrix4x4.Identity);
        Assert.NotNull(submesh);
        Assert.Equal([0f, 0f, 0f, 2f, 0f, 0f, 0f, 3f, 0f], submesh.Positions);
        Assert.Equal([n128, n128, n255, n128, n128, n255, n128, n128, n255], submesh.Normals);

        // The fixture's U grows along X and its V along Y, as the stored directions do.
        Assert.Equal([1f, n128, n128, 1f, n128, n128, 1f, n128, n128], submesh.Tangents!);
        Assert.Equal([n128, n255, n128, n128, n255, n128, n128, n255, n128], submesh.Bitangents!);
        Assert.Equal([0f, 0f, 1f, 0f, 0f, 1f], submesh.UVs);
        Assert.Equal(new byte[] { 255, 0, 0, 128, 0, 255, 0, 128, 0, 0, 255, 128 }, submesh.VertexColors);
        Assert.Equal([0, 1, 2], submesh.Triangles.Select(static i => (int)i));

        var unused = new PrecombinedModelGeometry(TriangleSource(), bytes, nif, Vector3.Zero);
        var throughArm = Assert.IsType<RenderableSubmesh>(NifSubmeshExtractor.ExtractSubmesh(bytes, nif, shape, shape,
            new Dictionary<int, Matrix4x4> { [shape] = Matrix4x4.Identity }, precombinedGeometry: unused));
        Assert.Equal(submesh.Positions, throughArm.Positions);
        Assert.Equal(submesh.Triangles, throughArm.Triangles);
        Assert.Equal(0, unused.Shapes);

        (float X, float Y, float Z)[] quad = [(0f, 0f, 0f), (100f, 0f, 0f), (0f, 100f, 0f), (100f, 100f, 0f)];
        var copy = DecodeLodScene(NifK6Fallout4Fixtures.MeshLodGeometryScene(quad,
            [0, 1, 2, 1, 3, 2, 0, 2, 1, 1, 2, 3], 2, 0, 2));
        Assert.Equal([0f, 0f, 0f, 100f, 0f, 0f, 0f, 100f, 0f, 100f, 100f, 0f], copy.Positions);
        Assert.Equal([0, 1, 2, 1, 3, 2, 0, 2, 1, 1, 2, 3], copy.Triangles.Select(static i => (int)i));
        // Near miss: the old box-copy rule kept the LOD0 quad alone, two triangles.
        Assert.NotEqual(2, copy.TriangleCount);

        (float X, float Y, float Z)[] moved =
        [
            (0f, 0f, 0f), (100f, 0f, 0f), (0f, 100f, 0f), (100f, 100f, 0f),
            (3f, 0f, 0f), (103f, 0f, 0f), (3f, 100f, 0f), (103f, 100f, 0f)
        ];
        var kept = DecodeLodScene(NifK6Fallout4Fixtures.MeshLodGeometryScene(moved,
            [0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6], 2, 0, 2));
        Assert.Equal([0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6], kept.Triangles.Select(static i => (int)i));
    }

    /// <summary>
    ///     FO4-MESHLOD (design 6.1 test 1). Four triangles over eight distinct vertices with sizes (1, 1, 2): Fallout4.exe's
    ///     level 3 draws the first 1 + 1 + 2 stored triangles, all twelve indices in stored order. Near misses: "level 1
    ///     is the finest" draws one triangle (indices 0 to 2, [0, 1, 2]); "each level draws only its own range" draws
    ///     two at level 3 (indices 6 to 11, [4, 5, 6, 6, 7, 0]).
    /// </summary>
    [Fact]
    public void MeshLodShape_DrawsEveryStep()
    {
        (float X, float Y, float Z)[] ring =
        [
            (0f, 0f, 0f), (1f, 0f, 0f), (1f, 1f, 0f), (2f, 1f, 0f),
            (2f, 2f, 0f), (3f, 2f, 0f), (3f, 3f, 0f), (0f, 3f, 0f)
        ];
        ushort[] stored = [0, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 0];

        var submesh = DecodeLodScene(NifK6Fallout4Fixtures.MeshLodGeometryScene(ring, stored, 1, 1, 2));

        Assert.Equal([0, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 0], submesh.Triangles.Select(static i => (int)i));
        Assert.Equal(24, submesh.Positions.Length);
        // The near misses' counts: level 1 alone draws one triangle, level 3's own range two.
        Assert.Equal(4, submesh.TriangleCount);
        Assert.NotEqual(1, submesh.TriangleCount);
        Assert.NotEqual(2, submesh.TriangleCount);
    }

    /// <summary>
    ///     FO4-MESHLOD (design 6.1 test 3). The engine's count is the sum of the sizes, clamped to the stored count: sizes
    ///     (1, 0, 0) over two stored triangles draw one, [0, 1, 2] (near miss, the old rule drew the stored tail as one
    ///     more segment: two); sizes (0, 0, 0) draw nothing and give no submesh (near miss, the old rule drew the whole
    ///     buffer: two). Neither case occurs on retail data: 0 tails and 0 all-zero partitions over every
    ///     BSMeshLODTriShape with its own data in Fallout 4's archives (FO4-PRECOMBINE2 design d_meshlod.json).
    /// </summary>
    [Fact]
    public void MeshLodShape_TailAndEmpty()
    {
        (float X, float Y, float Z)[] quad = [(0f, 0f, 0f), (2f, 0f, 0f), (0f, 3f, 0f), (2f, 3f, 0f)];
        ushort[] stored = [0, 1, 2, 1, 3, 2];

        var tail = DecodeLodScene(NifK6Fallout4Fixtures.MeshLodGeometryScene(quad, stored, 1, 0, 0));
        Assert.Equal([0, 1, 2], tail.Triangles.Select(static i => (int)i));
        Assert.Equal(12, tail.Positions.Length);

        var emptyBytes = NifK6Fallout4Fixtures.MeshLodGeometryScene(quad, stored, 0, 0, 0);
        var emptyNif = Parse(emptyBytes);
        Assert.Null(NifSubmeshExtractor.ExtractBsTriShape(emptyBytes, emptyNif.Blocks[NifK6Fallout4Fixtures.ShapeBlock],
            false, emptyNif.BsVersion, emptyNif.BinaryVersion, Matrix4x4.Identity));

        // A sum above the stored count is clamped to it: sizes (2, 1, 0) over two stored triangles draw both.
        var over = DecodeLodScene(NifK6Fallout4Fixtures.MeshLodGeometryScene(quad, stored, 2, 1, 0));
        Assert.Equal([0, 1, 2, 1, 3, 2], over.Triangles.Select(static i => (int)i));
    }

    /// <summary>
    ///     FO4-MESHLOD (review S3). The size rule is for BSMeshLODTriShape only: a plain BSTriShape of four stored
    ///     triangles whose last six indices are (1, 0, 2, 0, 0, 0), so that its last 12 bytes read as the small uints
    ///     (1, 2, 0), draws all four. Near miss: a type-blind rule that read every BSTriShape-family block's last 12
    ///     bytes as three sizes would cut it to 1 + 2 + 0 = 3 triangles, [0, 1, 2, 1, 3, 2, 1, 0, 2].
    /// </summary>
    [Fact]
    public void PlainShape_IgnoresTrailingBytesThatReadAsSmallSizes()
    {
        (float X, float Y, float Z)[] quad = [(0f, 0f, 0f), (2f, 0f, 0f), (0f, 3f, 0f), (2f, 3f, 0f)];
        ushort[] stored = [0, 1, 2, 1, 3, 2, 1, 0, 2, 0, 0, 0];
        var bytes = NifK6Fallout4Fixtures.MeshLodGeometryScene(quad, stored, 0, 0, 0, "BSTriShape");
        var nif = Parse(bytes);
        var block = nif.Blocks[NifK6Fallout4Fixtures.ShapeBlock];

        // The precondition the near miss needs: the block ends at its last index, whose bytes read as (1, 2, 0).
        Assert.Equal("BSTriShape", block.TypeName);
        var tail = bytes.AsSpan(block.DataOffset + block.Size - 12, 12);
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(tail));
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(tail[4..]));
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(tail[8..]));

        var submesh = DecodeLodScene(bytes);
        Assert.Equal([0, 1, 2, 1, 3, 2, 1, 0, 2, 0, 0, 0], submesh.Triangles.Select(static i => (int)i));
        Assert.Equal(4, submesh.TriangleCount);
        // Near miss: the type-blind rule's three triangles.
        Assert.NotEqual(3, submesh.TriangleCount);
    }

    /// <summary>
    ///     FO4-MESHLOD (design 6.1 test 4). A plain BSTriShape of one triangle and a BSMeshLODTriShape whose two triangles
    ///     are all in LOD2, sizes (0, 0, 2), under one node (<see cref="NifK6Fallout4Fixtures.MeshLodBesideNearScene" />):
    ///     both are drawn, two submeshes and three triangles, since a (0, 0, n) shape is the finest step, which
    ///     Fallout4.exe draws at level 3. Near miss: the old sibling drop removed the mesh LOD shape beside a near one,
    ///     one submesh and one triangle. The second scene, sizes (2, 0, 0), is the control the old rule also kept.
    /// </summary>
    [Fact]
    public void NifGeometryExtractor_KeepsFarOnlyShapeBesideNearShape()
    {
        var bytes = NifK6Fallout4Fixtures.MeshLodBesideNearScene();
        var extracted = NifGeometryExtractor.Extract(bytes, Parse(bytes));

        Assert.NotNull(extracted);
        var submeshes = extracted.Submeshes.OrderBy(static s => s.SourceBlockIndex).ToList();
        Assert.Equal([NifK6Fallout4Fixtures.ShapeBlock, NifK6Fallout4Fixtures.MeshLodBesideNearLodBlock],
            submeshes.Select(static s => s.SourceBlockIndex));
        Assert.Equal([0, 1, 2], submeshes[0].Triangles.Select(static i => (int)i));
        Assert.Equal([0, 1, 2, 1, 3, 2], submeshes[1].Triangles.Select(static i => (int)i));
        Assert.Equal(3, submeshes.Sum(static s => s.TriangleCount));
        Assert.NotEqual(1, submeshes.Count);

        var nearLod = NifK6Fallout4Fixtures.MeshLodBesideNearScene(2, 0, 0);
        var control = NifGeometryExtractor.Extract(nearLod, Parse(nearLod));
        Assert.NotNull(control);
        Assert.Equal(3, control.Submeshes.Sum(static s => s.TriangleCount));
    }

    /// <summary>
    ///     Test 21. Without a geometry object a precombined shape stays empty, today's behavior: the predicate holds,
    ///     but <see cref="NifSceneGraphBlockReader.ParseBsTriShape" /> finds no buffers. Near miss: the same shape with
    ///     the object draws.
    /// </summary>
    [Fact]
    public void DataSizeZero_WithoutAGeometryObjectStaysEmpty()
    {
        var bytes = OneShapeScene((100f, 0f, 0f), Identity, 1f, Instance(Identity, (10f, 20f, 30f), 1f));
        var nif = Parse(bytes);
        var shape = NifK6Fallout4Fixtures.PrecombinedShapeBlock(0);
        var world = new Dictionary<int, Matrix4x4> { [shape] = Matrix4x4.CreateTranslation(100f, 0f, 0f) };

        Assert.True(NifSceneGraphBlockReader.IsPackedCombinedShape(bytes, nif, shape, out _));
        Assert.Null(NifSceneGraphBlockReader.ParseBsTriShape(bytes, nif.Blocks[shape], nif.BsVersion,
            nif.BinaryVersion, false));
        Assert.Null(NifSubmeshExtractor.ExtractSubmesh(bytes, nif, shape, shape, world));
        Assert.Null(NifSubmeshExtractor.ExtractBsTriShape(bytes, nif.Blocks[shape], false, nif.BsVersion,
            nif.BinaryVersion, Matrix4x4.Identity));

        var drawn = NifSubmeshExtractor.ExtractSubmesh(bytes, nif, shape, shape, world,
            precombinedGeometry: new PrecombinedModelGeometry(TriangleSource(), bytes, nif, Vector3.Zero));
        Assert.NotNull(drawn);
        Assert.Equal([10f, 20f, 30f, 12f, 20f, 30f, 10f, 23f, 30f], drawn.Positions);
    }

    /// <summary>
    ///     Test 22 (PR-05, FO4-PRECOMBINE2). A BSMeshLODTriShape whose header says 18 triangles and 14 vertices and whose
    ///     stored sizes are (4, 2, 12): object A (prims (2, 1, 0), two instances) and the far-only object B (prims
    ///     (0, 0, 6)) at A's two transforms. Every instance and segment is drawn, as Fallout4.exe draws level 3: the
    ///     builder returns (4, 2, 12), and the extractor draws all 18 triangles LOD-major, the header's count. Vertex
    ///     bases: A 0 and 4, B 8 and 11. LOD0: A's [0, 1, 2, 2, 1, 0] at 0 and 4; LOD1: A's [1, 3, 2] at 0 and 4; LOD2:
    ///     B's six [0, 1, 2] at 8, then at 11. Near miss: R9b left out both B instances (B's transforms are A's), so the
    ///     old builder returned (4, 2, 0), six triangles and 24 position floats.
    /// </summary>
    [Fact]
    public void PrecombinedSegments_FollowTheBuilder()
    {
        var t1 = Instance(Identity, (10f, 0f, 0f), 1f);
        var t2 = Instance(Identity, (20f, 0f, 0f), 1f);
        var objectA = new NifK6PrecombinedObject(FileHash, 0, 4, 0, (2, 1, 0), (0, 6, 9), [t1, t2], PositionDesc);
        var objectB = new NifK6PrecombinedObject(FileHash, 100, 3, 0, (0, 0, 6), (0, 0, 0), [t1, t2], PositionDesc);
        var bytes = NifK6Fallout4Fixtures.PrecombinedScene(
        [
            new NifK6PrecombinedShape("BSMeshLODTriShape", ShapeAttributes, (0f, 0f, 0f), Identity, 1f, 18, 14,
                (4, 2, 12), [objectA, objectB])
        ]);
        var nif = Parse(bytes);
        var shape = NifK6Fallout4Fixtures.PrecombinedShapeBlock(0);
        var source = new MemorySource();
        source.Add(FileHash, 0, PositionDesc, Record([(0f, 0f, 0f), (1f, 0f, 0f), (0f, 1f, 0f), (5f, 5f, 0f)]),
            [0, 1, 2, 2, 1, 0, 1, 3, 2]);
        source.Add(FileHash, 100, PositionDesc, Record([(0f, 0f, 0f), (1f, 0f, 0f), (0f, 1f, 0f)]),
            [0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2]);
        var model = new PrecombinedModelGeometry(source, bytes, nif, Vector3.Zero);

        var submesh = Extract(bytes, nif, shape, Matrix4x4.Identity, model);

        Assert.Equal(
        [
            0, 1, 2, 2, 1, 0, 4, 5, 6, 6, 5, 4,
            1, 3, 2, 5, 7, 6,
            8, 9, 10, 8, 9, 10, 8, 9, 10, 8, 9, 10, 8, 9, 10, 8, 9, 10,
            11, 12, 13, 11, 12, 13, 11, 12, 13, 11, 12, 13, 11, 12, 13, 11, 12, 13
        ], submesh.Triangles.Select(static i => (int)i));
        Assert.Equal(42, submesh.Positions.Length);
        Assert.Equal([25f, 5f, 0f], submesh.Positions[21..24]);
        Assert.Equal([10f, 0f, 0f], submesh.Positions[24..27]);
        Assert.Equal([20f, 1f, 0f], submesh.Positions[39..42]);
        Assert.Equal(0, model.RefusedShapes);

        // The header's counts are what is drawn: 18 triangles over 14 vertices.
        var header = NifSceneGraphBlockReader.ParseBsTriShapeHeader(bytes, nif.Blocks[shape], nif.BsVersion,
            nif.BinaryVersion, false);
        Assert.NotNull(header);
        Assert.Equal(18, header.Value.NumTriangles);
        Assert.Equal(14, header.Value.NumVertices);
        Assert.Equal(0u, header.Value.DataSize);
        Assert.Equal(header.Value.NumTriangles, submesh.Triangles.Length / 3);
        Assert.Equal(header.Value.NumVertices, submesh.Positions.Length / 3);
    }

    /// <summary>
    ///     Test 23. The two-shape fixture through <see cref="NifGeometryExtractor.Extract" />: shape 1 near (object A,
    ///     one LOD0 triangle), shape 2 a BSMeshLODTriShape whose content is all LOD2 (a far-only object, the finest
    ///     step, which Fallout4.exe draws at level 3). Both submeshes come out, one triangle each. Near miss: the old
    ///     per-model far-slice rule (NifGeometryExtractor's sibling drop, removed by FO4-MESHLOD) would have removed
    ///     shape 2, whose builder sizes are (0, 0, 1), beside the near shape 1.
    /// </summary>
    [Fact]
    public void PrecombinedShapes_DrawEveryStep()
    {
        var objectA = new NifK6PrecombinedObject(FileHash, 0, 3, 0, (1, 0, 0), (0, 3, 3),
            [Instance(Identity, (10f, 0f, 0f), 1f)], PositionDesc);
        var objectB = new NifK6PrecombinedObject(FileHash, 100, 3, 0, (0, 0, 1), (0, 0, 0),
            [Instance(Identity, (0f, 50f, 0f), 1f)], PositionDesc);
        var bytes = NifK6Fallout4Fixtures.PrecombinedScene(
        [
            new NifK6PrecombinedShape("BSTriShape", ShapeAttributes, (0f, 0f, 0f), Identity, 1f, 1, 3, null,
                [objectA]),
            new NifK6PrecombinedShape("BSMeshLODTriShape", ShapeAttributes, (0f, 0f, 0f), Identity, 1f, 1, 3,
                (0, 0, 1), [objectB])
        ]);
        var nif = Parse(bytes);
        var source = new MemorySource();
        source.Add(FileHash, 0, PositionDesc, Record(Triangle), [0, 1, 2]);
        source.Add(FileHash, 100, PositionDesc, Record(Triangle), [0, 1, 2]);
        var model = new PrecombinedModelGeometry(source, bytes, nif, Vector3.Zero);

        var extracted = NifGeometryExtractor.Extract(bytes, nif, precombinedGeometry: model);

        Assert.NotNull(extracted);
        var submeshes = extracted.Submeshes.OrderBy(static s => s.SourceBlockIndex).ToList();
        Assert.Equal(
            [NifK6Fallout4Fixtures.PrecombinedShapeBlock(0), NifK6Fallout4Fixtures.PrecombinedShapeBlock(1)],
            submeshes.Select(static s => s.SourceBlockIndex));
        Assert.All(submeshes, static s => Assert.Equal(1, s.TriangleCount));
        Assert.Equal([0f, 50f, 0f, 2f, 50f, 0f, 0f, 53f, 0f], submeshes[1].Positions);
        Assert.Equal(2, model.Shapes);
        Assert.Equal(0, model.RefusedShapes);

        // The near miss's input: the builder's sizes for shape 2 put everything in LOD2.
        var far = new PrecombinedModelGeometry(source, bytes, nif, Vector3.Zero)
            .TryBuildShape(NifK6Fallout4Fixtures.PrecombinedShapeBlock(1), out _);
        Assert.NotNull(far);
        Assert.Equal([0, 0, 1], far.LodTriangleCounts);
    }

    /// <summary>
    ///     Test 24 (PR-09). A shape whose own rotation is a quarter turn, or whose own scale is 2, is refused and
    ///     counted: no submesh. Near miss: the same shape with the identity rotation and scale 1 draws.
    /// </summary>
    [Fact]
    public void RotatedOrScaledShape_IsRefused()
    {
        var shape = NifK6Fallout4Fixtures.PrecombinedShapeBlock(0);
        var instance = Instance(Identity, (10f, 20f, 30f), 1f);
        foreach (var (rotation, scale) in new[] { (NifK6Fallout4Fixtures.QuarterTurnAboutZ, 1f), (Identity, 2f) })
        {
            var bytes = OneShapeScene((0f, 0f, 0f), rotation, scale, instance);
            var nif = Parse(bytes);
            var model = new PrecombinedModelGeometry(TriangleSource(), bytes, nif, Vector3.Zero);

            Assert.Null(NifSubmeshExtractor.ExtractSubmesh(bytes, nif, shape, shape,
                new Dictionary<int, Matrix4x4> { [shape] = Matrix4x4.Identity }, precombinedGeometry: model));
            Assert.Equal(1, model.Shapes);
            Assert.Equal(1, model.RefusedShapes);
        }

        var controlBytes = OneShapeScene((0f, 0f, 0f), Identity, 1f, instance);
        var controlNif = Parse(controlBytes);
        var control = new PrecombinedModelGeometry(TriangleSource(), controlBytes, controlNif, Vector3.Zero);
        var drawn = Extract(controlBytes, controlNif, shape, Matrix4x4.Identity, control);
        Assert.Equal([10f, 20f, 30f, 12f, 20f, 30f, 10f, 23f, 30f], drawn.Positions);
        Assert.Equal(0, control.RefusedShapes);
    }

    private static RenderableSubmesh Extract(byte[] bytes, NifInfo nif, int shape, Matrix4x4 shapeWorld,
        PrecombinedModelGeometry model)
    {
        return Assert.IsType<RenderableSubmesh>(NifSubmeshExtractor.ExtractSubmesh(bytes, nif, shape, shape,
            new Dictionary<int, Matrix4x4> { [shape] = shapeWorld }, precombinedGeometry: model));
    }

    private static RenderableSubmesh DecodeLodScene(byte[] bytes)
    {
        var nif = Parse(bytes);
        var submesh = NifSubmeshExtractor.ExtractBsTriShape(bytes, nif.Blocks[NifK6Fallout4Fixtures.ShapeBlock], false,
            nif.BsVersion, nif.BinaryVersion, Matrix4x4.Identity);
        return Assert.IsType<RenderableSubmesh>(submesh);
    }

    /// <summary>
    ///     One BSTriShape (header 3 vertices and 1 triangle per instance) with one object over the record of
    ///     <see cref="TriangleSource" /> at the given instances.
    /// </summary>
    private static byte[] OneShapeScene((float X, float Y, float Z) translation, float[] rotation, float scale,
        params NifK6PrecombinedInstance[] instances)
    {
        var item = new NifK6PrecombinedObject(FileHash, 0, 3, 0, (1, 0, 0), (0, 3, 3), instances, PositionDesc);
        return NifK6Fallout4Fixtures.PrecombinedScene(
        [
            new NifK6PrecombinedShape("BSTriShape", ShapeAttributes, translation, rotation, scale,
                (uint)instances.Length, (ushort)(3 * instances.Length), null, [item])
        ]);
    }

    private static MemorySource TriangleSource()
    {
        var source = new MemorySource();
        source.Add(FileHash, 0, PositionDesc, Record(Triangle), [0, 1, 2]);
        return source;
    }

    private static NifK6PrecombinedInstance Instance(float[] rotation, (float X, float Y, float Z) translation,
        float scale)
    {
        return new NifK6PrecombinedInstance(1f, rotation, translation, scale, (0f, 0f, 0f, 1f));
    }

    private static NifInfo Parse(byte[] bytes)
    {
        return Assert.IsType<NifInfo>(NifParser.Parse(bytes));
    }

    private static float FarthestFromOrigin(float[] positions)
    {
        var farthest = 0f;
        for (var i = 0; i < positions.Length; i += 3)
        {
            farthest = MathF.Max(farthest, new Vector3(positions[i], positions[i + 1], positions[i + 2]).Length());
        }

        return farthest;
    }

    /// <summary>
    ///     The vertices of one record with only the Vertex attribute at BS 130: half x, y and z and a zero half (the
    ///     bitangent X slot), eight bytes a vertex.
    /// </summary>
    private static byte[] Record((float X, float Y, float Z)[] positions)
    {
        var bytes = new byte[positions.Length * 8];
        for (var v = 0; v < positions.Length; v++)
        {
            var (x, y, z) = positions[v];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(v * 8), NifK6Fallout4Fixtures.Half(x));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(v * 8 + 2), NifK6Fallout4Fixtures.Half(y));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(v * 8 + 4), NifK6Fallout4Fixtures.Half(z));
        }

        Assert.Equal(8, NifK6Fallout4Fixtures.Stride(VertexBit));
        return bytes;
    }

    /// <summary>An in-memory record source keyed by (file hash, logical offset).</summary>
    private sealed class MemorySource : ICombinedGeometryRecordSource
    {
        private readonly Dictionary<(uint Hash, uint Offset), CombinedGeometryRecord> _records = new();

        public bool TryGetRecord(uint fileHash, uint logicalOffset, CombinedRecordBuffer buffer,
            out CombinedGeometryRecord record)
        {
            return _records.TryGetValue((fileHash, logicalOffset), out record);
        }

        public void Add(uint hash, uint offset, ulong desc, byte[] vertexBytes, ushort[] indices)
        {
            var bytes = new byte[vertexBytes.Length + indices.Length * 2];
            vertexBytes.CopyTo(bytes, 0);
            for (var i = 0; i < indices.Length; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(vertexBytes.Length + i * 2), indices[i]);
            }

            _records[(hash, offset)] = new CombinedGeometryRecord(desc, vertexBytes.Length / 8, indices.Length, bytes);
        }
    }
}
