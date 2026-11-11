using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The precombined shape builder (FO4-PRECOMBINE R9 steps 4, 5, 7 and 8, R9b) over in-memory <c>.csg</c> records.
///     Each record is laid out here from the BSVertexData field order (half positions unless stated), so the vertex
///     decoder is never compared with itself.
/// </summary>
public sealed class PrecombinedShapeBuilderTests
{
    private const int VertexBit = NifK6Fallout4Fixtures.VertexBit;
    private const int UvBit = NifK6Fallout4Fixtures.UvBit;
    private const int NormalBit = NifK6Fallout4Fixtures.NormalBit;
    private const int TangentBit = NifK6Fallout4Fixtures.TangentBit;
    private const int FullPrecisionBit = NifK6Fallout4Fixtures.FullPrecisionBit;

    private static readonly float[] Identity = NifK6Fallout4Fixtures.Identity;
    private static readonly float[] QuarterTurn = NifK6Fallout4Fixtures.QuarterTurnAboutZ;
    private static readonly ulong PositionDesc = Desc(VertexBit);
    private static readonly ulong ShapeDesc = Desc(VertexBit | FullPrecisionBit);
    private static readonly HashSet<PackedInstanceTransform> NoNear = [];

    /// <summary>
    ///     Test 12. The retail vertex half bytes 23 da c7 d1 72 89 (object 0 of <c>0000e095_00000000_oc.nif</c>, vertex 0,
    ///     D8, design/m_cells.json) under that object's instance 0 (F and t as their float32 bit patterns, s = 1) give
    ///     (31022.572, -13414.010, 5752.0); a synthetic s = 2 instance gives s (F p) + t. Near misses: s (F p + t) gives
    ///     (194, 404, 601) at s = 2; F transposed gives (106, 196, 301).
    /// </summary>
    [Fact]
    public void Builder_PlacesBySFPPlusT()
    {
        // m_cells.json inst0: F rows (-0.258817, -0.965926, 0), (0.965926, -0.258817, 0), (0, 0, 1) in file order.
        uint[] retailBits = [0xBE8483B0, 0xBF7746F3, 0, 0x3F7746F3, 0xBE8483B0, 0, 0, 0, 0x3F800000];
        var retailRotation = retailBits.Select(BitConverter.UInt32BitsToSingle).ToArray();
        var retailTranslation = new Vector3(BitConverter.UInt32BitsToSingle(0x46F19E35),
            BitConverter.UInt32BitsToSingle(0xC64ED127), BitConverter.UInt32BitsToSingle(0x45B3C000));
        Assert.Equal(new Vector3(30927.103515625f, -13236.2880859375f, 5752f), retailTranslation);
        var retail = PackedInstanceTransform.Create(retailRotation, retailTranslation, 1f);
        var synthetic = PackedInstanceTransform.Create(QuarterTurn, new Vector3(100f, 200f, 300f), 2f);

        var source = new MemorySource();
        var bytes = Record(VertexBit, [(0f, 0f, 0f), (2f, 3f, 0.5f), (0f, 0f, 0f)],
            v => v == 0 ? new byte[] { 0x23, 0xDA, 0xC7, 0xD1, 0x72, 0x89, 0, 0 } : null);
        source.Add(0xA0000001, 0, PositionDesc, 3, bytes, [0, 1, 2]);
        var extra = Extra(6, 2, Obj(0xA0000001, 0, 3, [1, 0, 0], [0, 3, 3], PositionDesc, retail, synthetic));

        var geometry = Build(extra, null, source, NoNear);

        // Vertex 0 decodes to (-196.375, -46.21875, -0.00016617775) and lands where the verifier's float32 model put it.
        Assert.Equal(31022.572265625f, geometry.Positions[0]);
        Assert.Equal(-13414.009765625f, geometry.Positions[1]);
        Assert.Equal(5752f, geometry.Positions[2]);
        Assert.InRange(geometry.Positions[0], 31022.572f - 1e-3f, 31022.572f + 1e-3f);

        // Instance 1, vertex 1: F p = (-3, 2, 0.5), x 2 = (-6, 4, 1), + t = (94, 204, 301).
        Assert.Equal([94f, 204f, 301f], geometry.Positions[12..15]);
        Assert.Equal([0, 1, 2, 3, 4, 5], geometry.Triangles.Select(i => (int)i));
        Assert.Equal([2, 0, 0], geometry.LodTriangleCounts);
        Assert.Null(geometry.Normals);
        Assert.Null(geometry.Uvs);
    }

    /// <summary>
    ///     Test 13. Objects A (prims (2, 1, 0), two instances) and B (prims (1, 0, 3), one instance) give segment sizes
    ///     (5, 2, 3) in LOD-major order, each index shifted by its instance's vertex base. Near miss: object-major order
    ///     puts A's LOD1 triangle (1, 3, 2) among the first five.
    /// </summary>
    [Fact]
    public void Builder_ConcatenatesLodMajor()
    {
        var source = new MemorySource();
        source.Add(0xA0000001, 0, PositionDesc, 4,
            Record(VertexBit, [(0f, 0f, 0f), (10f, 0f, 0f), (0f, 10f, 0f), (20f, 20f, 5f)]),
            [0, 1, 2, 2, 1, 0, 1, 3, 2]);
        source.Add(0xA0000001, 100, PositionDesc, 3, Record(VertexBit, [(0f, 0f, 0f), (5f, 0f, 0f), (0f, 5f, 0f)]),
            [0, 1, 2, 0, 2, 1, 1, 2, 0, 2, 0, 1]);
        var extra = Extra(11, 10,
            Obj(0xA0000001, 0, 4, [2, 1, 0], [0, 6, 9], PositionDesc, T(Identity, 0f, 0f, 0f),
                T(Identity, 100f, 0f, 0f)),
            Obj(0xA0000001, 100, 3, [1, 0, 3], [0, 3, 3], PositionDesc, T(Identity, 0f, 100f, 0f)));

        var geometry = Build(extra, (5, 2, 3), source, NoNear);

        Assert.Equal([5, 2, 3], geometry.LodTriangleCounts);
        Assert.Equal([0, 1, 2, 2, 1, 0, 4, 5, 6, 6, 5, 4, 8, 9, 10, 1, 3, 2, 5, 7, 6, 8, 10, 9, 9, 10, 8, 10, 8, 9],
            geometry.Triangles.Select(i => (int)i));
        Assert.Equal(33, geometry.Positions.Length);
        Assert.Equal([110f, 0f, 0f], geometry.Positions[15..18]);
        Assert.Equal([5f, 100f, 0f], geometry.Positions[27..30]);
        Assert.Equal(0, geometry.ExactCopyTriangles);
        Assert.Equal(0, geometry.LeftOutFarInstances);
    }

    /// <summary>
    ///     Test 14. A normal under a quarter-turn F and s = 3 is rotated without the scale: it keeps its length, while the
    ///     position is scaled. Near miss: a scaled normal has three times the length.
    /// </summary>
    [Fact]
    public void Builder_RotatesNormalsWithoutScale()
    {
        var attributes = VertexBit | NormalBit;
        var desc = Desc(attributes);
        var source = new MemorySource();
        source.Add(0xA0000001, 0, desc, 3,
            Record(attributes, [(1f, 0f, 0f), (0f, 1f, 0f), (0f, 0f, 1f)], normal: [255, 128, 128]), [0, 1, 2]);
        var extra = Extra(3, 1,
            Obj(0xA0000001, 0, 3, [1, 0, 0], [0, 3, 3], desc, T(QuarterTurn, 0f, 0f, 0f, 3f)));

        var geometry = Build(extra, null, source, NoNear, Desc(attributes | FullPrecisionBit));

        var n0 = NifK6Fallout4Fixtures.Unit(255);
        var n1 = NifK6Fallout4Fixtures.Unit(128);
        var stored = new Vector3(n0, n1, n1).Length();
        Assert.NotNull(geometry.Normals);
        var normal = new Vector3(geometry.Normals[0], geometry.Normals[1], geometry.Normals[2]);
        Assert.Equal(new Vector3(-n1, n0, n1), normal);
        Assert.Equal(stored, normal.Length(), 6);
        Assert.Equal([0f, 3f, 0f], geometry.Positions[..3]);
        Assert.NotEqual(3f * stored, normal.Length(), 3);
    }

    /// <summary>
    ///     Test 15 (PR-11). A record with half positions (stride 20) under a shape descriptor that adds Full_Precision
    ///     builds the pinned vertices: the record is decoded with its OWN descriptor. Near miss: the shape descriptor
    ///     reads float positions at stride 28 (vertex 0 alone shows it). A record whose descriptor or vertex count differs
    ///     from the object's is refused.
    /// </summary>
    [Fact]
    public void Builder_DecodesTheRecordWithItsOwnDesc()
    {
        var attributes = VertexBit | UvBit | NormalBit | TangentBit;
        var desc = Desc(attributes);
        var shapeDesc = Desc(attributes | FullPrecisionBit);
        Assert.Equal(20, (int)(desc & 0xF) * 4);
        var vertices = Record(attributes, [(1f, 2f, 3f), (4f, 5f, 6f), (7f, 8f, 9.5f)],
            uvs: [(0.5f, 0.25f), (0.75f, 0.125f), (1f, 0f)], normal: [128, 128, 255]);
        var source = new MemorySource();
        source.Add(0xA0000001, 0, desc, 3, vertices, [0, 1, 2]);
        var extra = Extra(3, 1, Obj(0xA0000001, 0, 3, [1, 0, 0], [0, 3, 3], desc, T(Identity, 0f, 0f, 0f)));

        var geometry = Build(extra, null, source, NoNear, shapeDesc);

        Assert.Equal([1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9.5f], geometry.Positions);
        Assert.Equal([0.5f, 0.25f, 0.75f, 0.125f, 1f, 0f], geometry.Uvs);
        Assert.NotNull(geometry.Tangents);
        Assert.NotNull(geometry.Bitangents);
        Assert.Equal(1f, geometry.Bitangents[0]);

        // Near miss: the shape descriptor decodes vertex 0's half bytes 00 3C 00 40 as the float 2.0036...
        var misread = BsVertexDataDecoder.Decode(vertices, 0, 1, shapeDesc, false, false);
        Assert.NotEqual(1f, misread.Positions[0]);

        var otherDesc = new MemorySource();
        otherDesc.Add(0xA0000001, 0, Desc(VertexBit | UvBit), 3, Record(VertexBit | UvBit,
            [(1f, 2f, 3f), (4f, 5f, 6f), (7f, 8f, 9.5f)], uvs: [(0f, 0f), (0f, 0f), (0f, 0f)]), [0, 1, 2]);
        Assert.Null(PrecombinedShapeBuilder.Build(extra, shapeDesc, null, otherDesc, NoNear, out var descRefusal));
        Assert.Contains("vertex desc", descRefusal, StringComparison.Ordinal);

        var otherCount = new MemorySource();
        otherCount.Add(0xA0000001, 0, desc, 4, Record(attributes,
                [(1f, 2f, 3f), (4f, 5f, 6f), (7f, 8f, 9.5f), (0f, 0f, 0f)],
                uvs: [(0f, 0f), (0f, 0f), (0f, 0f), (0f, 0f)], normal: [128, 128, 255]),
            [0, 1, 2]);
        Assert.Null(PrecombinedShapeBuilder.Build(extra, shapeDesc, null, otherCount, NoNear, out var countRefusal));
        Assert.Contains("4 vertices", countRefusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test 16. Object 1 (prims (4, 2, 0), one instance) and object 2 (prims (0, 0, 6), two instances) sum to
    ///     (4, 2, 12) and 10 vertices, which build. Total vertices off by one and a stored LOD tail (4, 2, 11) are refused.
    ///     Near miss: the sums without the instance count, (4, 2, 6), are refused too (D10's case), and so are a shape
    ///     whose attributes differ, more than 65,535 vertices, a segment past the record, a segment off a triangle and an
    ///     index past the record's vertices.
    /// </summary>
    [Fact]
    public void Builder_TotalsMustAgree()
    {
        var source = new MemorySource();
        source.Add(0xA0000001, 0, PositionDesc, 4,
            Record(VertexBit, [(0f, 0f, 0f), (1f, 0f, 0f), (0f, 1f, 0f), (50f, 50f, 50f)]),
            [0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 1, 3, 2, 1, 3, 2]);
        source.Add(0xA0000001, 200, PositionDesc, 3, Record(VertexBit, [(0f, 0f, 0f), (2f, 0f, 0f), (0f, 2f, 0f)]),
            [0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2]);
        PackedCombinedObject[] objects =
        [
            Obj(0xA0000001, 0, 4, [4, 2, 0], [0, 12, 18], PositionDesc, T(Identity, 0f, 0f, 0f)),
            Obj(0xA0000001, 200, 3, [0, 0, 6], [0, 0, 0], PositionDesc, T(Identity, 10f, 0f, 0f),
                T(Identity, 20f, 0f, 0f))
        ];

        var control = Build(Extra(10, 18, objects), (4, 2, 12), source, NoNear);
        Assert.Equal([4, 2, 12], control.LodTriangleCounts);

        AssertRefused(Extra(11, 18, objects), (4, 2, 12), source, "vertices");
        AssertRefused(Extra(10, 18, objects), (4, 2, 11), source, "LOD sizes");
        AssertRefused(Extra(10, 18, objects), (4, 2, 6), source, "LOD sizes");
        AssertRefused(Extra(10, 18, objects), (4, 2, 12), source, "attributes", Desc(VertexBit | UvBit));
        AssertRefused(Extra(80_000, 2, Obj(0xB0000001, 0, 40_000, [1, 0, 0], [0, 3, 3], PositionDesc,
            T(Identity, 0f, 0f, 0f), T(Identity, 1f, 0f, 0f))), null, source, "65535");

        var bad = new MemorySource();
        var triangle = Record(VertexBit, [(0f, 0f, 0f), (1f, 0f, 0f), (0f, 1f, 0f)]);
        bad.Add(0xC0000001, 0, PositionDesc, 3, triangle, [0, 1, 2, 0, 1, 2]);
        bad.Add(0xC0000001, 100, PositionDesc, 3, triangle, [0, 1, 2, 0, 1, 2]);
        bad.Add(0xC0000001, 200, PositionDesc, 3, triangle, [0, 1, 3]);
        AssertRefused(Extra(3, 2, Obj(0xC0000001, 0, 3, [2, 0, 0], [3, 6, 6], PositionDesc, T(Identity, 0f, 0f, 0f))),
            null, bad, "past the record");
        AssertRefused(Extra(3, 2, Obj(0xC0000001, 100, 3, [1, 1, 0], [0, 2, 6], PositionDesc,
            T(Identity, 0f, 0f, 0f))), null, bad, "not on a triangle");
        AssertRefused(Extra(3, 1, Obj(0xC0000001, 200, 3, [1, 0, 0], [0, 3, 3], PositionDesc,
            T(Identity, 0f, 0f, 0f))), null, bad, "names vertex 3");
    }

    /// <summary>
    ///     A missing record refuses the whole shape and is counted: no partial geometry. Near miss: dropping the object
    ///     and drawing the rest.
    /// </summary>
    [Fact]
    public void Builder_MissingRecordRefusesTheShape()
    {
        var source = new MemorySource();
        source.Add(0xA0000001, 0, PositionDesc, 3, Record(VertexBit, [(0f, 0f, 0f), (1f, 0f, 0f), (0f, 1f, 0f)]),
            [0, 1, 2]);
        var extra = Extra(6, 2,
            Obj(0xA0000001, 0, 3, [1, 0, 0], [0, 3, 3], PositionDesc, T(Identity, 0f, 0f, 0f)),
            Obj(0xA0000001, 64, 3, [1, 0, 0], [0, 3, 3], PositionDesc, T(Identity, 0f, 0f, 0f)));

        var geometry = PrecombinedShapeBuilder.Build(extra, ShapeDesc, null, source, NoNear, out var refusal,
            out var missing);

        Assert.Null(geometry);
        Assert.Equal(1, missing);
        Assert.Contains("name no record", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test 17 (R9b). A (4, 0, 0) at T1 and T2; B (0, 0, 6) at T1 and T3; C (0, 2, 0) at T4; NEAR = {T1, T2, T4}. T3
    ///     has T1's translation and a quarter-turn rotation, so it is no near instance though a translation-only test
    ///     matches it. B's T1 instance is left out, vertices included; B's T3 instance is kept: (8, 2, 6), 6 far
    ///     triangles left out, and C's indices start at 9, skipping the left-out instance. A NIF holding only B (NEAR
    ///     empty) keeps both: (0, 0, 12). Near misses: revision 2's rule (c) drops both B instances, (8, 2, 0); rule (a)
    ///     keeps both, (8, 2, 12); a twin on the translation alone (owner call 7.2 option (f)) also leaves out T3,
    ///     (8, 2, 0).
    /// </summary>
    [Fact]
    public void Builder_LeavesOutFarInstancesWithANearTwin()
    {
        var t1 = T(Identity, 10f, 0f, 0f);
        var t2 = T(Identity, 20f, 0f, 0f);
        var t3 = T(QuarterTurn, 10f, 0f, 0f);
        var t4 = T(Identity, 0f, 40f, 0f);
        var source = TwinSource();
        var a = Obj(0xA0000001, 0, 3, [4, 0, 0], [0, 12, 12], PositionDesc, t1, t2);
        var b = Obj(0xA0000001, 100, 3, [0, 0, 6], [0, 0, 0], PositionDesc, t1, t3);
        var c = Obj(0xA0000001, 200, 3, [0, 2, 0], [0, 0, 6], PositionDesc, t4);
        HashSet<PackedInstanceTransform> near = [t1, t2, t4];
        Assert.Equal(t1.Translation, t3.Translation);

        var geometry = Build(Extra(15, 22, a, b, c), (8, 2, 12), source, near);

        Assert.Equal([8, 2, 6], geometry.LodTriangleCounts);
        Assert.Equal(1, geometry.LeftOutFarInstances);
        Assert.Equal(6, geometry.LeftOutFarTriangles);
        Assert.Equal(36, geometry.Positions.Length);
        Assert.Equal([9, 10, 11], geometry.Triangles[24..27].Select(i => (int)i));
        Assert.Equal([6, 7, 8], geometry.Triangles[30..33].Select(i => (int)i));
        // B's kept vertex 1 is (2, 0, 0) under T3: (0, 2, 0) + (10, 0, 0). Under T1 it would be (12, 0, 0).
        Assert.Equal([10f, 2f, 0f], geometry.Positions[21..24]);

        var alone = Build(Extra(6, 12, b), (0, 0, 12), source, NoNear);
        Assert.Equal([0, 0, 12], alone.LodTriangleCounts);
        Assert.Equal(0, alone.LeftOutFarInstances);
    }

    /// <summary>
    ///     Test 17's last row: through <see cref="PrecombinedModelGeometry" /> on the two-shape fixture (A in shape 1, B
    ///     and C in shape 2), NEAR is built across both extras, so shape 2 leaves out B's T1 instance: (0, 2, 6). Near
    ///     miss: a twin searched in the same shape only (NEAR = {T4}) keeps it, (0, 2, 12).
    /// </summary>
    [Fact]
    public void ModelGeometry_BuildsNearAcrossTheExtrasOfTheNif()
    {
        float[] r3 = QuarterTurn;
        var bound = (0f, 0f, 0f, 1f);
        var objectA = new NifK6PrecombinedObject(0xA0000001, 0, 3, 0, (4, 0, 0), (0, 12, 12),
            [Instance(Identity, (10f, 0f, 0f), bound), Instance(Identity, (20f, 0f, 0f), bound)], PositionDesc);
        var objectB = new NifK6PrecombinedObject(0xA0000001, 100, 3, 0, (0, 0, 6), (0, 0, 0),
            [Instance(Identity, (10f, 0f, 0f), bound), Instance(r3, (10f, 0f, 0f), bound)], PositionDesc);
        var objectC = new NifK6PrecombinedObject(0xA0000001, 200, 3, 0, (0, 2, 0), (0, 0, 6),
            [Instance(Identity, (0f, 40f, 0f), bound)], PositionDesc);
        var shapeAttributes = VertexBit | FullPrecisionBit;
        var nif = NifK6Fallout4Fixtures.PrecombinedScene(
        [
            new NifK6PrecombinedShape("BSTriShape", shapeAttributes, (0f, 0f, 0f), Identity, 1f, 8, 6, null,
                [objectA]),
            new NifK6PrecombinedShape("BSMeshLODTriShape", shapeAttributes, (5f, 6f, 7f), Identity, 1f, 14, 9,
                (0, 2, 12), [objectB, objectC])
        ]);
        var info = NifParser.Parse(nif);
        Assert.NotNull(info);
        var model = new PrecombinedModelGeometry(TwinSource(), nif, info, new Vector3(1f, 2f, 3f));

        var second = model.TryBuildShape(NifK6Fallout4Fixtures.PrecombinedShapeBlock(1), out var translation);
        Assert.NotNull(second);
        Assert.Equal([0, 2, 6], second.LodTriangleCounts);
        Assert.Equal(new Vector3(5f, 6f, 7f), translation);

        var first = model.TryBuildShape(NifK6Fallout4Fixtures.PrecombinedShapeBlock(0), out _);
        Assert.NotNull(first);
        Assert.Equal([8, 0, 0], first.LodTriangleCounts);

        Assert.Equal(new Vector3(1f, 2f, 3f), model.Origin);
        Assert.Equal(2, model.Shapes);
        Assert.Equal(0, model.RefusedShapes);
        Assert.Equal(1, model.LeftOutFarInstances);
        Assert.Equal(6, model.LeftOutFarTriangles);

        // A block that is not a precombined shape is refused and counted, not thrown.
        Assert.Null(model.TryBuildShape(NifK6Fallout4Fixtures.PrecombinedShaderBlock(2), out _));
        Assert.Equal(1, model.RefusedShapes);
    }

    /// <summary>
    ///     Test 39 (C-05). P (two instances) stores a quad as LOD0 and a second quad over the same corners as LOD2 (an
    ///     exact copy); Q (one instance) stores a quad as LOD0 and a quad 500 units away as LOD2. Everything lies within
    ///     1,000 units, so 2% of the merged extent is at most 20 units. The builder drops P's LOD2 for both instances and
    ///     keeps Q's: (6, 0, 2), 4 exact-copy triangles, every vertex of P still in the buffer. Near miss "the rule on
    ///     the merged shape", computed here with the same rule over the placed union: Q's far quad moves the merged LOD2
    ///     box, so every LOD2 triangle stays, (6, 0, 6); "no exact-copy rule" gives (6, 0, 6) too. The converse (R and S
    ///     swap LOD0 and LOD2): the builder keeps everything, (4, 0, 4), where the merged rule drops all of LOD2.
    /// </summary>
    [Fact]
    public void Builder_DropsExactCopySegmentsPerObject()
    {
        (float X, float Y, float Z)[] quad = [(0f, 0f, 0f), (100f, 0f, 0f), (0f, 100f, 0f), (100f, 100f, 0f)];
        (float X, float Y, float Z)[] twoQuads =
        [
            (0f, 0f, 0f), (100f, 0f, 0f), (0f, 100f, 0f), (100f, 100f, 0f),
            (500f, 0f, 0f), (600f, 0f, 0f), (500f, 100f, 0f), (600f, 100f, 0f)
        ];
        var source = new MemorySource();
        source.Add(0xA0000001, 0, PositionDesc, 4, Record(VertexBit, quad), [0, 1, 2, 1, 3, 2, 0, 2, 1, 1, 2, 3]);
        source.Add(0xA0000001, 100, PositionDesc, 8, Record(VertexBit, twoQuads),
            [0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6]);
        source.Add(0xA0000001, 200, PositionDesc, 8, Record(VertexBit, twoQuads),
            [4, 5, 6, 5, 7, 6, 0, 1, 2, 1, 3, 2]);

        var p = Obj(0xA0000001, 0, 4, [2, 0, 2], [0, 6, 6], PositionDesc, T(Identity, 0f, 0f, 0f),
            T(Identity, 200f, 0f, 0f));
        var q = Obj(0xA0000001, 100, 8, [2, 0, 2], [0, 6, 6], PositionDesc, T(Identity, 0f, 200f, 0f));
        var geometry = Build(Extra(16, 12, p, q), (6, 0, 6), source, NoNear);

        Assert.Equal([6, 0, 2], geometry.LodTriangleCounts);
        Assert.Equal(4, geometry.ExactCopyTriangles);
        Assert.Equal(48, geometry.Positions.Length);
        Assert.Equal([300f, 100f, 0f], geometry.Positions[21..24]);
        Assert.Equal([0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6, 8, 9, 10, 9, 11, 10, 12, 13, 14, 13, 15, 14],
            geometry.Triangles.Select(i => (int)i));

        // Near miss: the rule on the merged shape (every segment of every instance, the placed union).
        ushort[] merged =
        [
            0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6, 8, 9, 10, 9, 11, 10,
            0, 2, 1, 1, 2, 3, 4, 6, 5, 5, 6, 7, 12, 13, 14, 13, 15, 14
        ];
        var mergedKept = NifSubmeshExtractor.SelectLodSegments([(0, 6), (6, 6)], merged, geometry.Positions);
        Assert.Equal([6, 6], mergedKept.Select(segment => segment.Count));

        // The converse: R and S swap LOD0 and LOD2; no object has a copy, but the merged boxes coincide.
        var r = Obj(0xA0000001, 100, 8, [2, 0, 2], [0, 6, 6], PositionDesc, T(Identity, 0f, 0f, 0f));
        var s = Obj(0xA0000001, 200, 8, [2, 0, 2], [0, 6, 6], PositionDesc, T(Identity, 0f, 0f, 0f));
        var converse = Build(Extra(16, 8, r, s), (4, 0, 4), source, NoNear);
        Assert.Equal([4, 0, 4], converse.LodTriangleCounts);
        Assert.Equal(0, converse.ExactCopyTriangles);

        ushort[] mergedConverse = [0, 1, 2, 1, 3, 2, 12, 13, 14, 13, 15, 14, 4, 5, 6, 5, 7, 6, 8, 9, 10, 9, 11, 10];
        var converseKept = NifSubmeshExtractor.SelectLodSegments([(0, 4), (4, 4)], mergedConverse,
            converse.Positions);
        Assert.Equal([(0, 4)], converseKept);
    }

    /// <summary>Malformed offsets must refuse even when the next vertex or index bytes would satisfy the read.</summary>
    [Theory]
    [InlineData(VertexBit, 4, 0, 0, "position")]
    [InlineData(VertexBit | FullPrecisionBit, 8, 0, 0, "position")]
    [InlineData(VertexBit | NormalBit | TangentBit | FullPrecisionBit, 12, 0, 0, "position")]
    [InlineData(VertexBit | UvBit, 8, 8, 15, "UV")]
    [InlineData(VertexBit | NormalBit, 8, 16, 15, "normal")]
    [InlineData(VertexBit | TangentBit, 8, 20, 15, "tangent")]
    [InlineData(VertexBit | 0x20, 8, 24, 15, "color")]
    [InlineData(VertexBit | NormalBit, 8, 16, 2, "normal")]
    public void Builder_RefusesFieldsOutsideTheirVertex(int attributes, int stride, int shift, int offsetUnits,
        string field)
    {
        var desc = ((ulong)attributes << 44) | (uint)(stride / 4) | ((ulong)offsetUnits << shift);
        var source = new MemorySource();
        source.Add(0xA0000001, 0, desc, 3, new byte[stride * 3], [0, 1, 2]);
        var extra = Extra(3, 1, Obj(0xA0000001, 0, 3, [1, 0, 0], [0, 3, 3], desc,
            T(Identity, 0f, 0f, 0f)));

        var geometry = PrecombinedShapeBuilder.Build(extra, Desc(attributes | FullPrecisionBit), null, source,
            NoNear, out var refusal, out var missing);

        Assert.Null(geometry);
        Assert.Contains(field, refusal, StringComparison.Ordinal);
        Assert.Contains("stride", refusal, StringComparison.Ordinal);
        Assert.Equal(0, missing);
    }

    /// <summary>The last four-byte tangent and the split bitangent fit exactly, for half and full positions.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Builder_AcceptsExactFitVertexFields(bool fullPrecision)
    {
        var attributes = VertexBit | NormalBit | TangentBit | (fullPrecision ? FullPrecisionBit : 0);
        var positionBytes = fullPrecision ? 16 : 8;
        var stride = positionBytes + 8;
        var desc = ((ulong)attributes << 44) | (uint)(stride / 4) |
            ((ulong)(positionBytes / 4) << 16) | ((ulong)((positionBytes + 4) / 4) << 20);
        var bytes = new byte[3 * stride];
        if (fullPrecision)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(stride), 0x3F800000);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(2 * stride + 4), 0x3F800000);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(stride), 0x3C00);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2 * stride + 2), 0x3C00);
        }
        var source = new MemorySource();
        source.Add(0xA0000001, 0, desc, 3, bytes, [0, 1, 2]);
        var extra = Extra(3, 1, Obj(0xA0000001, 0, 3, [1, 0, 0], [0, 3, 3], desc,
            T(Identity, 0f, 0f, 0f)));

        var geometry = Build(extra, null, source, NoNear, Desc(attributes | FullPrecisionBit));

        Assert.Equal([0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f], geometry.Positions);
        Assert.Equal([0, 1, 2], geometry.Triangles.Select(i => (int)i));
        Assert.NotNull(geometry.Bitangents);
        Assert.Equal([0f, -1f, -1f], geometry.Bitangents[..3]);
    }

    /// <summary>A bad record counts one refused shape without preventing a valid sibling from decoding.</summary>
    [Fact]
    public void ModelGeometry_RefusesMalformedVertexLayoutAndKeepsHealthySibling()
    {
        const int attributes = VertexBit | NormalBit;
        const ulong malformedDesc = ((ulong)attributes << 44) | 2UL | (15UL << 16);
        var bad = new NifK6PrecombinedObject(0xA0000001, 0, 3, 0, (1, 0, 0), (0, 3, 3),
            [Instance(Identity, (0f, 0f, 0f), (0f, 0f, 0f, 1f))], malformedDesc);
        var good = new NifK6PrecombinedObject(0xA0000001, 100, 3, 0, (1, 0, 0), (0, 3, 3),
            [Instance(Identity, (10f, 0f, 0f), (0f, 0f, 0f, 1f))], PositionDesc);
        var nif = NifK6Fallout4Fixtures.PrecombinedScene(
        [
            new NifK6PrecombinedShape("BSTriShape", attributes | FullPrecisionBit, (0f, 0f, 0f), Identity, 1f,
                1, 3, null, [bad]),
            new NifK6PrecombinedShape("BSTriShape", VertexBit | FullPrecisionBit, (0f, 0f, 0f), Identity, 1f,
                1, 3, null, [good])
        ]);
        var source = new MemorySource();
        source.Add(0xA0000001, 0, malformedDesc, 3, new byte[24], [0, 1, 2]);
        source.Add(0xA0000001, 100, PositionDesc, 3,
            Record(VertexBit, [(0f, 0f, 0f), (1f, 0f, 0f), (0f, 1f, 0f)]), [0, 1, 2]);
        var info = NifParser.Parse(nif);
        Assert.NotNull(info);
        var model = new PrecombinedModelGeometry(source, nif, info, Vector3.Zero);

        Assert.Null(model.TryBuildShape(NifK6Fallout4Fixtures.PrecombinedShapeBlock(0), out _));
        Assert.Equal(1, model.RefusedShapes);
        var healthy = model.TryBuildShape(NifK6Fallout4Fixtures.PrecombinedShapeBlock(1), out _);
        Assert.NotNull(healthy);
        Assert.Equal([10f, 0f, 0f, 11f, 0f, 0f, 10f, 1f, 0f], healthy.Positions);
        Assert.Equal(2, model.Shapes);
        Assert.Equal(1, model.RefusedShapes);
        Assert.Equal(0, model.MissingRecords);
    }

    private static MemorySource TwinSource()
    {
        var source = new MemorySource();
        source.Add(0xA0000001, 0, PositionDesc, 3, Record(VertexBit, [(0f, 0f, 0f), (1f, 0f, 0f), (0f, 1f, 0f)]),
            [0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2]);
        source.Add(0xA0000001, 100, PositionDesc, 3, Record(VertexBit, [(0f, 0f, 0f), (2f, 0f, 0f), (0f, 2f, 0f)]),
            [0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2]);
        source.Add(0xA0000001, 200, PositionDesc, 3, Record(VertexBit, [(0f, 0f, 0f), (3f, 0f, 0f), (0f, 3f, 0f)]),
            [0, 1, 2, 0, 1, 2]);
        return source;
    }

    private static NifK6PrecombinedInstance Instance(float[] rotation, (float X, float Y, float Z) translation,
        (float X, float Y, float Z, float R) bound)
    {
        return new NifK6PrecombinedInstance(1f, rotation, translation, 1f, bound);
    }

    private static PrecombinedShapeGeometry Build(PackedCombinedGeometryExtra extra, (int, int, int)? lod,
        MemorySource source, IReadOnlySet<PackedInstanceTransform> near, ulong? shapeDesc = null)
    {
        var geometry = PrecombinedShapeBuilder.Build(extra, shapeDesc ?? ShapeDesc, lod, source, near,
            out var refusal);
        Assert.True(geometry is not null, refusal);
        Assert.Null(refusal);
        return geometry;
    }

    private static void AssertRefused(PackedCombinedGeometryExtra extra, (int, int, int)? lod, MemorySource source,
        string reason, ulong? shapeDesc = null)
    {
        var geometry = PrecombinedShapeBuilder.Build(extra, shapeDesc ?? ShapeDesc, lod, source, NoNear,
            out var refusal);
        Assert.Null(geometry);
        Assert.Contains(reason, refusal, StringComparison.Ordinal);
    }

    private static PackedCombinedGeometryExtra Extra(uint totalVertices, uint totalPrimitives,
        params PackedCombinedObject[] objects)
    {
        return new PackedCombinedGeometryExtra(ShapeDesc, totalVertices, totalPrimitives, 0, 0, objects);
    }

    private static PackedCombinedObject Obj(uint hash, uint offset, int vertices, int[] primitives, int[] offsets,
        ulong desc, params PackedInstanceTransform[] transforms)
    {
        var instances = new PackedCombinedInstance[transforms.Length];
        for (var i = 0; i < transforms.Length; i++)
        {
            instances[i] = new PackedCombinedInstance(1f, transforms[i], Vector4.Zero);
        }

        return new PackedCombinedObject(hash, offset, vertices, 0, primitives, offsets, instances, desc);
    }

    private static PackedInstanceTransform T(float[] rotation, float x, float y, float z, float scale = 1f)
    {
        return PackedInstanceTransform.Create(rotation, new Vector3(x, y, z), scale);
    }

    private static ulong Desc(int attributes)
    {
        return NifK6Fallout4Fixtures.Descriptor(attributes);
    }

    /// <summary>
    ///     The vertices of one record in BSVertexData order at BS 130 for <paramref name="attributes" /> (Vertex, UVs,
    ///     Normals, Tangents; no colors): half x, y, z and the half bitangent X (1 with tangents, else 0), half u and v,
    ///     the normal bytes plus bitangent Y 128, the tangent bytes (128, 255, 128) plus bitangent Z 128.
    ///     <paramref name="positionBytes" /> may replace a vertex's eight position bytes.
    /// </summary>
    private static byte[] Record(int attributes, (float X, float Y, float Z)[] positions,
        Func<int, byte[]?>? positionBytes = null, (float U, float V)[]? uvs = null, byte[]? normal = null)
    {
        var stride = NifK6Fallout4Fixtures.Stride(attributes);
        var bytes = new List<byte>(stride * positions.Length);
        var tangents = (attributes & TangentBit) != 0 && (attributes & NormalBit) != 0;
        for (var v = 0; v < positions.Length; v++)
        {
            if (positionBytes?.Invoke(v) is { } raw)
            {
                bytes.AddRange(raw);
            }
            else
            {
                var (x, y, z) = positions[v];
                AddHalf(bytes, x);
                AddHalf(bytes, y);
                AddHalf(bytes, z);
                AddHalf(bytes, tangents ? 1f : 0f);
            }

            if ((attributes & UvBit) != 0)
            {
                var (u, w) = (uvs ?? throw new ArgumentException("UVs are required.", nameof(uvs)))[v];
                AddHalf(bytes, u);
                AddHalf(bytes, w);
            }

            if ((attributes & NormalBit) != 0)
            {
                bytes.AddRange(normal ?? throw new ArgumentException("A normal is required.", nameof(normal)));
                bytes.Add(128);
            }

            if (tangents)
            {
                bytes.AddRange([128, 255, 128, 128]);
            }
        }

        Assert.Equal(stride * positions.Length, bytes.Count);
        return [.. bytes];
    }

    private static void AddHalf(List<byte> bytes, float value)
    {
        Assert.Equal(value, (float)(Half)value);
        var bits = BitConverter.HalfToUInt16Bits((Half)value);
        bytes.Add((byte)bits);
        bytes.Add((byte)(bits >> 8));
    }

    /// <summary>An in-memory record source keyed by (file hash, logical offset).</summary>
    private sealed class MemorySource : ICombinedGeometryRecordSource
    {
        private readonly Dictionary<(uint Hash, uint Offset), CombinedGeometryRecord> _records = new();

        public bool TryGetRecord(uint fileHash, uint logicalOffset, out CombinedGeometryRecord record)
        {
            return _records.TryGetValue((fileHash, logicalOffset), out record);
        }

        public void Add(uint hash, uint offset, ulong desc, int vertexCount, byte[] vertexBytes, ushort[] indices)
        {
            var bytes = new byte[vertexBytes.Length + indices.Length * 2];
            vertexBytes.CopyTo(bytes, 0);
            for (var i = 0; i < indices.Length; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(vertexBytes.Length + i * 2), indices[i]);
            }

            _records[(hash, offset)] = new CombinedGeometryRecord(desc, vertexCount, indices.Length, bytes);
        }
    }
}
