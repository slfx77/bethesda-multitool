using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Synthetic pins for <see cref="RedguardSceneAssembler" />, <see cref="RedguardTerrainMeshBuilder" />
///     and <see cref="XnGineScenePreviewRenderer" />: the placement units, the axis/order/sign
///     convention read off <c>RG.EXE</c> and settled by the retail controls, and the terrain grid.
///     <para>
///         ⚠ The expected values are LITERALS computed outside the code under test, never derived
///         from the assembler itself, since a test whose expectation comes from the constant it pins
///         cannot fail. The rotation literals are the engine's own arithmetic:
///         <c>tools/scripts/redguard/placement_rotation.py</c> ports <c>FUN_00082fc2</c> and its three
///         helpers from <c>RG.EXE</c>'s instructions, runs them on the executable's own sine table and
///         prints <c>world = M · p</c> for the probe (2026-09-28). The pitch, roll and multi-axis
///         literals pinned before that date came from a model with the X and Z helpers transposed.
///     </para>
/// </summary>
public sealed class RedguardSceneAssemblerTests
{
    private const float Tolerance = 1e-3f;

    private static readonly Vector3 Probe = new(100f, 20f, 3f);

    /// <summary>One cell's indices in RG.EXE's drawing order: (a, c, b) then (a, d, c).</summary>
    private static readonly int[] RgExeCellIndices = [0, 2, 1, 0, 3, 2];

    private static Vector3 Rotate(int x, int y, int z)
    {
        return Vector3.Transform(Probe, RedguardSceneAssembler.PlacementRotation(new RedguardRgmVector(x, y, z)));
    }

    private static void AssertVector(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, Tolerance);
        Assert.Equal(expected.Y, actual.Y, Tolerance);
        Assert.Equal(expected.Z, actual.Z, Tolerance);
    }

    [Fact]
    public void PlacementRotation_ComponentOneIsTheYaw_QuarterTurnCarriesXOntoZ()
    {
        // The engine applies component 1 about Y with its sign negated; a stored 512 sends the
        // point (100, 20, 3) to (-3, 20, 100) under world = M·p.
        AssertVector(new Vector3(-3f, 20f, 100f), Rotate(0, 512, 0));
    }

    [Fact]
    public void PlacementRotation_ComponentZeroIsThePitch()
    {
        // FUN_000b7bd0 turns about X by the negated component: a stored 512 carries +Y onto -Z, so
        // (100, 20, 3) lands on (100, 3, -20). The reading this replaced gave (100, -3, 20).
        AssertVector(new Vector3(100f, 3f, -20f), Rotate(512, 0, 0));
    }

    [Fact]
    public void PlacementRotation_ComponentTwoIsTheRoll()
    {
        // FUN_000b7ce0 turns about Z by the negated component: a stored 512 carries +X onto -Y, so
        // (100, 20, 3) lands on (20, -100, 3). The reading this replaced gave (-20, 100, 3).
        AssertVector(new Vector3(20f, -100f, 3f), Rotate(0, 0, 512));
    }

    [Fact]
    public void PlacementRotation_MultiAxis_IsAppliedYThenXThenZ()
    {
        // The engine's own M = Ry(-640)·Rx(-256)·Rz(-128) applied to a column vector. The reading
        // this replaced, Ry(-640)·Rx(+256)·Rz(+128), gave (-71.4573, 38.0041, 62.1171).
        AssertVector(new Vector3(-53.1730f, -11.8729f, 86.2593f), Rotate(256, 640, 128));
    }

    [Fact]
    public void PlacementRotation_MasksEachComponentToElevenBits_AsTheEngineDoes()
    {
        // 618 retail components lie outside [0, 2048); -512 must read as 1536.
        AssertVector(Rotate(0, 1536, 0), Rotate(0, -512, 0));
        AssertVector(new Vector3(3f, 20f, -100f), Rotate(0, -512, 0));
        AssertVector(Probe, Rotate(0, 2048, 0));
        Assert.Equal(2048f, RedguardSceneAssembler.AngleUnitsPerTurn);
    }

    [Fact]
    public void PlacementTransform_DividesThePositionBy256()
    {
        var placement = new RedguardRgmPlacement(
            0, 1, "DOOR", "DOOR.3D", true,
            new RedguardRgmVector(256 * 10, 256 * -5, 256 * 7),
            new RedguardRgmVector(0, 0, 0), 0, 0, 0);

        var placed = Vector3.Transform(new Vector3(1, 2, 3), RedguardSceneAssembler.PlacementTransform(placement));

        AssertVector(new Vector3(11f, -3f, 10f), placed);
    }

    [Fact]
    public void PlacementTransform_TruncatesThePositionAsRgExeDoes()
    {
        // RG.EXE places an MPOB at 256 (pos >> 8) native units (0x91F2E..0x91F5F), an arithmetic shift. By hand:
        // (257, -513, 769) >> 8 = (1, -3, 3) world units, -513 / 256 = -2.004 rounding DOWN. Dividing by 256 gives
        // (1.004, -2.004, 3.004). Every retail row has a zero low byte (0 of 3,147 differ), where the two agree.
        var placement = new RedguardRgmPlacement(
            0, 1, "DOOR", "DOOR.3D", true,
            new RedguardRgmVector(257, -513, 769),
            new RedguardRgmVector(0, 0, 0), 0, 0, 0);

        AssertVector(new Vector3(1f, -3f, 3f), RedguardSceneAssembler.PlacementTransform(placement).Translation);
    }

    [Fact]
    public void StaticTransform_AppliesTheStoredMatrixToColumnVectors_ThenAddsWorldUnitPosition()
    {
        // Row-major [[0,0,1],[0,1,0],[-1,0,0]] in 4.28: world = M·p sends (100,20,3) to (3,20,-100).
        // The transposed reading would give (-3,20,100); the retail corner-coincidence control
        // separates the two 1,453 to 578.
        const int one = 268_435_456;
        var staticMesh = new RedguardRgmStaticMesh(
            0, "WALL", new RedguardRgmVector(10, 20, 30), [0, 0, one, 0, one, 0, -one, 0, 0]);

        var placed = Vector3.Transform(Probe, RedguardSceneAssembler.StaticTransform(staticMesh));

        AssertVector(new Vector3(13f, 40f, -70f), placed);
        Assert.NotEqual(new Vector3(7f, 40f, 130f), placed);
    }

    [Fact]
    public void StaticTransform_RejectsAMatrixThatIsNotNineWords()
    {
        var staticMesh = new RedguardRgmStaticMesh(0, "WALL", new RedguardRgmVector(0, 0, 0), [1, 2, 3]);

        Assert.Throws<InvalidDataException>(() => RedguardSceneAssembler.StaticTransform(staticMesh));
    }

    private static XnGineTriangleMesh Mesh(params Vector3[] positions)
    {
        var vertices = positions.Select(p => new XnGineVertex(p, -Vector3.UnitY, Vector2.Zero)).ToList();
        return new XnGineTriangleMesh(0, 1f, Vector3.One,
            [new XnGineSubMesh(5, 1, vertices, [.. Enumerable.Range(0, positions.Length)])]);
    }

    private static byte[] Chunk(string tag, byte[] payload)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)payload.Length);
        return [.. Encoding.ASCII.GetBytes(tag), .. length, .. payload];
    }

    /// <summary>The smallest map that tiles: an empty object table, one static, one placement.</summary>
    private static RedguardRgmFile Map()
    {
        var objectTable = new byte[RedguardRgmFile.ObjectTableHeaderLength];

        var staticRecord = new byte[RedguardRgmFile.PlacementRecordLength];
        Encoding.ASCII.GetBytes("WALL").CopyTo(staticRecord, 4);
        BinaryPrimitives.WriteInt32LittleEndian(staticRecord.AsSpan(16), 1000);
        BinaryPrimitives.WriteInt32LittleEndian(staticRecord.AsSpan(20), -50);
        BinaryPrimitives.WriteInt32LittleEndian(staticRecord.AsSpan(24), 2000);
        BinaryPrimitives.WriteInt32LittleEndian(staticRecord.AsSpan(28), 268_435_456);
        BinaryPrimitives.WriteInt32LittleEndian(staticRecord.AsSpan(44), 268_435_456);
        BinaryPrimitives.WriteInt32LittleEndian(staticRecord.AsSpan(60), 268_435_456);

        var placementRecord = new byte[RedguardRgmFile.PlacementRecordLength];
        BinaryPrimitives.WriteUInt16LittleEndian(placementRecord.AsSpan(4), 1);
        Encoding.ASCII.GetBytes("DOORLOCK").CopyTo(placementRecord, 6);
        Encoding.ASCII.GetBytes("DOOR.3D").CopyTo(placementRecord, 15);
        BinaryPrimitives.WriteUInt16LittleEndian(placementRecord.AsSpan(24), 1);
        BinaryPrimitives.WriteInt32LittleEndian(placementRecord.AsSpan(26), 256 * 1200);
        BinaryPrimitives.WriteInt32LittleEndian(placementRecord.AsSpan(30), 0);
        BinaryPrimitives.WriteInt32LittleEndian(placementRecord.AsSpan(34), 256 * 2100);
        BinaryPrimitives.WriteInt32LittleEndian(placementRecord.AsSpan(42), 512);

        byte[] file =
        [
            .. Chunk("RAHD", objectTable),
            .. Chunk("MPOB", [.. BitConverter.GetBytes(1u), .. placementRecord]),
            .. Chunk("MPSO", [.. BitConverter.GetBytes(1u), .. staticRecord]),
            .. "END "u8.ToArray()
        ];
        return RedguardRgmFile.Parse(file, "TINY.RGM");
    }

    [Fact]
    public void Assemble_PlacesStaticsAndMeshPlacements_AndReportsWhatDidNotResolve()
    {
        var map = Map();
        var wall = Mesh(new Vector3(0, 0, 0), new Vector3(10, 0, 0), new Vector3(0, 0, 10));

        var assembly = RedguardSceneAssembler.Assemble(map,
            name => name.Equals("WALL", StringComparison.OrdinalIgnoreCase) ? wall : null);

        Assert.Equal(1, assembly.StaticsPlaced);
        Assert.Equal(1, assembly.StaticsResolved);
        Assert.Equal(1, assembly.PlacementsPlaced);
        Assert.Equal(0, assembly.PlacementsResolved);
        Assert.Equal(["DOOR"], assembly.MissingNames);
        Assert.Equal(1, assembly.Missing);

        var instance = Assert.Single(assembly.Instances);
        Assert.Equal("static_0_WALL", instance.Name);
        AssertVector(new Vector3(1010f, -50f, 2000f), Vector3.Transform(new Vector3(10, 0, 0), instance.Transform));
    }

    [Fact]
    public void Assemble_ResolvesAPlacementByItsMeshStem_AndPlacesItAtPositionOver256()
    {
        var map = Map();
        var door = Mesh(new Vector3(0, 0, 0), new Vector3(0, -100, 0), new Vector3(40, -100, 0));

        var assembly = RedguardSceneAssembler.Assemble(map, name => name == "DOOR" ? door : null);

        Assert.Equal(1, assembly.PlacementsResolved);
        Assert.Equal(["WALL"], assembly.MissingNames);
        var instance = Assert.Single(assembly.Instances);
        Assert.Equal("object_0_DOORLOCK_DOOR", instance.Name);

        // Yaw 512 turns the door's +X edge onto +Z (see the rotation pins), then the position.
        AssertVector(new Vector3(1200f, -100f, 2140f), Vector3.Transform(new Vector3(40, -100, 0), instance.Transform));
    }

    /// <summary>
    ///     RG-3DC R9, the legacy assembler's twin of the scene reader's actors: AVIK's row names no mesh and its object's
    ///     group 0 names avika001 frame 2, so the assembler asks for ("avika001", 2) and places the still as
    ///     <c>actor_0_AVIK_avika001@2</c> at the row's transform (native (2560, 0, 512) over 256 = (10, 0, 2), no
    ///     rotation). Near misses: the overload without a frame resolver places no actor and asks nothing; a resolver that
    ///     returns null counts the row as placed but unresolved.
    /// </summary>
    [Fact]
    public void Assemble_PlacesAnActorRowAsTheStillOfItsRestFrame()
    {
        AnimatedObject avik = new("AVIK", [("3dart\\avika001.3d", 3)], [new Group(0, 1, [Entry(3, 0), Entry(0, 2)])]);
        var row = new byte[4 + RedguardRgmFile.PlacementRecordLength];
        BinaryPrimitives.WriteUInt32LittleEndian(row, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(row.AsSpan(4 + 4), 1);
        Encoding.ASCII.GetBytes("AVIK").CopyTo(row, 4 + 6);
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(4 + 26), 2560);
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(4 + 34), 512);
        var map = RedguardRgmFile.Parse(Rgm([avik], ("MPOB", row)), "ACTORS.RGM");
        var still = Mesh(new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1));
        var asked = new List<(string, int)>();

        var assembly = RedguardSceneAssembler.Assemble(map, static _ => null, (stem, frame) =>
        {
            asked.Add((stem, frame));
            return still;
        });

        Assert.Equal([("avika001", 2)], asked);
        Assert.Equal((1, 1), (assembly.ActorsPlaced, assembly.ActorsResolved));
        var instance = Assert.Single(assembly.Instances);
        Assert.Equal("actor_0_AVIK_avika001@2", instance.Name);
        AssertVector(new Vector3(10, 0, 2), Vector3.Transform(Vector3.Zero, instance.Transform));
        Assert.Equal("1 of 1 actor row(s) drawn as stills of their RAGR rest frame (scripts not run)", assembly.ActorNote);

        var without = RedguardSceneAssembler.Assemble(map, static _ => null);
        Assert.Empty(without.Instances);
        Assert.Null(without.ActorNote);

        var unresolved = RedguardSceneAssembler.Assemble(map, static _ => null, static (_, _) => null);
        Assert.Equal((1, 0), (unresolved.ActorsPlaced, unresolved.ActorsResolved));
        Assert.Empty(unresolved.Instances);
    }

    [Fact]
    public void AssembleFlats_CentersAnUprightQuadOfTheEngineSizeOnTheWorldUnitPosition()
    {
        // RG.EXE (RG-F1): (256 + s) native units per texel, half extents (w u) >> 1, centered on the position. By
        // hand for a 32 x 48 record with scale word 0: u = 256, half extents 4,096 and 6,144 native units, 16 and 24
        // world units, so the quad spans x 484..516 and y -34..14 about (500, -10, 700). The former reading (one
        // world unit per texel, standing on its base) spanned y -58..-10.
        var flats = new List<RedguardRgmFlat>
        {
            new(0, new RedguardRgmVector(500, -10, 700), 352, 1),
            new(1, new RedguardRgmVector(0, 0, 0), 999, 5)
        };

        var assembly = RedguardSceneAssembler.AssembleFlats(flats,
            (archive, record) => archive == 352 && record == 1 ? new RedguardFlatTexture(32, 48, 0, 32, 48) : null);

        Assert.Equal(2, assembly.Placed);
        Assert.Equal(["TEXTURE.999#5"], assembly.MissingTextures);
        Assert.Empty(assembly.WrappedScaleTextures);
        Assert.Null(assembly.WrappedScaleNote);
        var instance = Assert.Single(assembly.Instances);
        var subMesh = Assert.Single(instance.Mesh.SubMeshes);
        Assert.Equal((352, 1), (subMesh.TextureArchive, subMesh.TextureRecord));

        var placed = subMesh.Vertices.Select(v => Vector3.Transform(v.Position, instance.Transform)).ToList();
        Assert.Equal(484f, placed.Min(p => p.X), Tolerance);
        Assert.Equal(516f, placed.Max(p => p.X), Tolerance);
        Assert.Equal(-34f, placed.Min(p => p.Y), Tolerance);
        Assert.Equal(14f, placed.Max(p => p.Y), Tolerance);
        Assert.All(placed, p => Assert.Equal(700f, p.Z, Tolerance));

        // The texel UVs span the resolved image, its origin at the top-left corner (-16, -24) in Y-down space.
        Assert.Contains(subMesh.Vertices, v => v.Position == new Vector3(-16, -24, 0) && v.TexelUv == Vector2.Zero);
        Assert.Contains(subMesh.Vertices, v => v.Position == new Vector3(16, 24, 0) && v.TexelUv == new Vector2(32, 48));
    }

    [Theory]
    [InlineData((short)-128, 41, 89, 10.25f, 22.25f)]
    [InlineData((short)-93, 33, 75, 10.50390625f, 23.875f)]
    [InlineData((short)-75, 15, 33, 5.30078125f, 11.6640625f)]
    [InlineData((short)0, 51, 39, 25.5f, 19.5f)]
    public void AssembleFlats_SizesByTheRecordScaleWordAsRgExeDoes(
        short scale, int width, int height, float halfWidth, float halfHeight)
    {
        // By hand, ((w u) >> 1) / 256 with u = 256 + s: 41 x 89 at -128 (the retail fires, 352#0) gives 2,624 and
        // 5,696 native units, 10.25 x 22.25; 33 x 75 at -93 (351#7, u = 163) gives 5,379 >> 1 = 2,689 and
        // 12,225 >> 1 = 6,112, 10.50390625 x 23.875; 15 x 33 at -75 (u = 181) gives 2,715 >> 1 = 1,357, one native
        // unit under half the odd product, and 5,973 >> 1 = 2,986. The image size (here 64 x 64) only sets the UVs.
        var flats = new List<RedguardRgmFlat> { new(0, new RedguardRgmVector(0, 0, 0), 352, 0) };

        var assembly = RedguardSceneAssembler.AssembleFlats(flats,
            (_, _) => new RedguardFlatTexture(width, height, scale, 64, 64));

        var vertices = Assert.Single(Assert.Single(assembly.Instances).Mesh.SubMeshes).Vertices;
        Assert.Equal(halfWidth, vertices.Max(v => v.Position.X), 1e-6f);
        Assert.Equal(-halfWidth, vertices.Min(v => v.Position.X), 1e-6f);
        Assert.Equal(halfHeight, vertices.Max(v => v.Position.Y), 1e-6f);
        Assert.Equal(-halfHeight, vertices.Min(v => v.Position.Y), 1e-6f);
        Assert.Contains(vertices, v => v.TexelUv == new Vector2(64, 64));
    }

    [Theory]
    [InlineData((short)-256, 0, 0f, 0f)]
    [InlineData((short)-300, 2, 255.828125f, 511.65625f)]
    public void AssembleFlats_WrapsANonPositiveScaleAsTheEngineDoes_AndSaysSo(
        short scale, int drawn, float halfWidth, float halfHeight)
    {
        // RG.EXE forms (256 + s) & 0xFFFF in 16 bits. By hand for a 2 x 4 record: s = -256 gives 0, which the engine
        // draws as nothing, so neither flat places a quad (a zero-size quad, the former output, is degenerate);
        // s = -300 gives 65,492, so 2 x 65,492 >> 1 = 65,492 and 4 x 65,492 >> 1 = 130,984 native units,
        // 255.828125 x 511.65625 world units, both flats drawn. Both are reported, once per key; retail has none.
        var flats = new List<RedguardRgmFlat>
        {
            new(0, new RedguardRgmVector(0, 0, 0), 352, 1),
            new(1, new RedguardRgmVector(9, 9, 9), 352, 1)
        };

        var assembly = RedguardSceneAssembler.AssembleFlats(flats, (_, _) => new RedguardFlatTexture(2, 4, scale, 2, 4));

        Assert.Equal(2, assembly.Placed);
        Assert.Equal(drawn, assembly.Instances.Count);
        Assert.Equal(["TEXTURE.352#1"], assembly.WrappedScaleTextures);
        Assert.Contains("TEXTURE.352#1", assembly.WrappedScaleNote, StringComparison.Ordinal);
        foreach (var instance in assembly.Instances)
        {
            var vertices = instance.Mesh.SubMeshes[0].Vertices;
            Assert.Equal(halfWidth, vertices.Max(v => v.Position.X), 1e-6f);
            Assert.Equal(halfHeight, vertices.Max(v => v.Position.Y), 1e-6f);
        }
    }

    [Fact]
    public void AssembleFlats_WindsEachCopyCounterClockwiseAboutItsOwnNormal()
    {
        // RG.EXE displays the native frame right-handed and the exporter keeps the winding, so each triangle's
        // right-hand cross product must point along its normal. The former order wound every triangle against it.
        var flats = new List<RedguardRgmFlat> { new(0, new RedguardRgmVector(0, 0, 0), 352, 1) };
        var assembly = RedguardSceneAssembler.AssembleFlats(flats, (_, _) => new RedguardFlatTexture(32, 48, 0, 32, 48));
        var sub = Assert.Single(Assert.Single(assembly.Instances).Mesh.SubMeshes);

        for (var i = 0; i + 2 < sub.Indices.Count; i += 3)
        {
            var a = sub.Vertices[sub.Indices[i]];
            var b = sub.Vertices[sub.Indices[i + 1]];
            var c = sub.Vertices[sub.Indices[i + 2]];
            var facing = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            Assert.True(Vector3.Dot(facing, a.Normal) > 0, $"triangle {i / 3} winds against its normal");
        }
    }

    /// <summary>
    ///     A minimal WLD in the retail shape: four stored tiles, one height index and one textured
    ///     cell set, everything else zero.
    /// </summary>
    private static RedguardWldFile World()
    {
        var bytes = new byte[RedguardWldFile.FileLength];
        uint[] header = [16, 2, 2, 0, 160, 1, 22, RedguardWldFile.FileLength - RedguardWldFile.TrailerLength];
        for (var i = 0; i < header.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 * i), header[i]);
        }

        const int firstTile = RedguardWldFile.HeaderLength + 16 + RedguardWldFile.LevelTableLength;
        const int tileLength = RedguardWldFile.TileRecordHeaderLength + RedguardWldFile.TilePayloadLength;
        for (var i = 0; i < 4; i++)
        {
            var at = firstTile + i * tileLength;
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(RedguardWldFile.TileTableOffset + 4 * i), (uint)at);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at + 6), 302);
            bytes[at + 9] = 1;
        }

        // Tile 0, quarter 0 (height): cell (0,0) index 5 -> 80 units; quarter 2 (surface): record 3, rotation 1.
        var payload0 = firstTile + RedguardWldFile.TileRecordHeaderLength;
        bytes[payload0] = 5;
        bytes[payload0 + 2 * RedguardWldFile.TileLayerLength] = 3 | (1 << 6);

        "TULO"u8.CopyTo(bytes.AsSpan(RedguardWldFile.FileLength - RedguardWldFile.TrailerLength));
        return RedguardWldFile.Parse(bytes, "TINY.WLD");
    }

    [Fact]
    public void TerrainMeshBuilder_PlacesCellCornersOnTheGameGrid_NegativeUp()
    {
        var world = World();

        var mesh = RedguardTerrainMeshBuilder.Build(world, (_, _) => (64, 64));

        // 255 x 255 quads, two triangles each.
        Assert.Equal(255 * 255 * 2, mesh.TriangleCount);
        Assert.Equal(RedguardTerrainMeshBuilder.TerrainObjectId, mesh.ObjectId);

        // Cell (0,0)'s own record: the only cell on record 3, four vertices, archive 302.
        var textured = Assert.Single(mesh.SubMeshes, s => s.TextureRecord == 3);
        Assert.Equal(302, textured.TextureArchive);
        Assert.Equal(4, textured.Vertices.Count);

        // Corner (0,0) at height index 5 = 80 units, negated; row 0 sits at z = 65536 and row 1 one
        // cell toward smaller z; the column runs along +x.
        AssertVector(new Vector3(0f, -80f, 65536f), textured.Vertices[0].Position);
        AssertVector(new Vector3(256f, 0f, 65536f), textured.Vertices[1].Position);
        AssertVector(new Vector3(256f, 0f, 65280f), textured.Vertices[2].Position);
        AssertVector(new Vector3(0f, 0f, 65280f), textured.Vertices[3].Position);

        // Rotation 1 turns the texel assignment by one corner, over RG.EXE's span: texels 1 and 63
        // of the 64-texel record, so corner (0,0) takes the span's (63, 1) and corner (0,1) its (1, 1).
        Assert.Equal(new Vector2(63, 1), textured.Vertices[0].TexelUv);
        Assert.Equal(new Vector2(1, 1), textured.Vertices[3].TexelUv);

        // Every normal points up (negative Y).
        Assert.All(mesh.SubMeshes.SelectMany(s => s.Vertices), v => Assert.True(v.Normal.Y < 0f));
    }

    /// <summary>
    ///     RG.EXE draws a quad as the window triangles (i, i+0x180, i+0x18C) and (i, i+0x18C, i+0xC) (FUN_003600E5),
    ///     where 0xC is one column and 0x180 one row (FUN_0035F9D6), so in the builder's corner order a = (cx, cz),
    ///     b = (cx+1, cz), c = (cx+1, cz+1), d = (cx, cz+1) they are (a, d, c) and (a, c, b). By hand, d - a = (0, *, -256),
    ///     c - a = (256, *, -256) and b - a = (256, *, 0), so the right-hand cross product of either triangle has
    ///     y = -65,536 whatever the heights: up in the Y-down frame, along the declared normal. The former order (a, b, c),
    ///     (a, c, d) gave +65,536, facing down, and fails both the index pin and the facing check.
    /// </summary>
    [Fact]
    public void TerrainMeshBuilder_WindsEveryTriangleUpAsRgExeDrawsIt()
    {
        var mesh = RedguardTerrainMeshBuilder.Build(World(), (_, _) => (64, 64));

        // Cell (0,0) alone on record 3: (a, c, b) then (a, d, c).
        var textured = Assert.Single(mesh.SubMeshes, s => s.TextureRecord == 3);
        Assert.Equal(RgExeCellIndices, textured.Indices);

        foreach (var sub in mesh.SubMeshes)
        {
            for (var i = 0; i + 2 < sub.Indices.Count; i += 3)
            {
                var a = sub.Vertices[sub.Indices[i]];
                var b = sub.Vertices[sub.Indices[i + 1]];
                var c = sub.Vertices[sub.Indices[i + 2]];
                var facing = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
                Assert.Equal(-65536f, facing.Y);
                Assert.True(Vector3.Dot(facing, a.Normal) > 0,
                    $"record {sub.TextureRecord} triangle {i / 3} winds against its normal");
            }
        }
    }

    /// <summary>
    ///     RG.EXE starts each cell one texel in and steps 62 texels of its 64-texel record (start +0x100 at 0x360532 and
    ///     0x360564, step 0x3E00 at 0x3604A1 and 0x3604BC, 8.8 fixed point), so a corner sits at size (1 + 62 t) / 64.
    ///     By hand: 64 gives 1 and 63; 128 gives 2 and 126; 32 gives 0.5 and 31.5; 1 (the scene reader's size) gives
    ///     1/64 = 0.015625 and 63/64 = 0.984375, the values the cut-2 reader pins, exact in float32. The former span
    ///     (0 and the size) fails every row.
    /// </summary>
    [Theory]
    [InlineData(64, 64, 1f, 63f, 1f, 63f)]
    [InlineData(128, 32, 2f, 126f, 0.5f, 31.5f)]
    [InlineData(1, 1, 0.015625f, 0.984375f, 0.015625f, 0.984375f)]
    public void TerrainMeshBuilder_SpansTexelsOneToSixtyThreeAsRgExeSteps(
        int width, int height, float uStart, float uEnd, float vStart, float vEnd)
    {
        var mesh = RedguardTerrainMeshBuilder.Build(World(), (_, _) => (width, height));
        var vertices = mesh.SubMeshes.SelectMany(s => s.Vertices).ToList();
        float[] us = [uStart, uEnd];
        float[] vs = [vStart, vEnd];

        Assert.All(vertices, v =>
        {
            Assert.Contains(v.TexelUv.X, us);
            Assert.Contains(v.TexelUv.Y, vs);
        });
        Assert.Contains(vertices, v => v.TexelUv == new Vector2(uStart, vStart));
        Assert.Contains(vertices, v => v.TexelUv == new Vector2(uEnd, vEnd));

        // Cell (0,0) turns by one corner (rotation 1): its corner (0,0) takes the span's (end, start).
        var textured = Assert.Single(mesh.SubMeshes, s => s.TextureRecord == 3);
        Assert.Equal(new Vector2(uEnd, vStart), textured.Vertices[0].TexelUv);
    }

    [Fact]
    public void TerrainMeshBuilder_ChunksASubMeshUnderTheSixteenBitIndexLimit()
    {
        var mesh = RedguardTerrainMeshBuilder.Build(World());

        // Record 0 holds 65,024 cells: five chunks of at most 16,000 quads, plus record 3's one.
        Assert.Equal(6, mesh.SubMeshes.Count);
        Assert.All(mesh.SubMeshes, s => Assert.True(s.Vertices.Count <= ushort.MaxValue));
        Assert.All(mesh.SubMeshes.Where(s => s.TextureRecord == 0),
            s => Assert.True(s.Vertices.Count <= 4 * RedguardTerrainMeshBuilder.MaxQuadsPerSubMesh));
        // No size supplied: the default 64-texel record, so corner (cx+1, cz) of an unturned cell sits at texel (63, 1).
        Assert.Equal(new Vector2(63, 1), mesh.SubMeshes[0].Vertices[1].TexelUv);
    }

    [Fact]
    public void ScenePreviewRenderer_BakesInstancesIntoTheViewersZUpSpace()
    {
        var mesh = Mesh(new Vector3(1, 2, 3), new Vector3(4, 2, 3), new Vector3(1, 5, 3));
        var instance = new XnGineMeshInstance(mesh, Matrix4x4.CreateTranslation(10, 0, 0), "probe");

        var model = XnGineScenePreviewRenderer.Bake([instance]);

        var baked = Assert.Single(model.Submeshes);
        // Y-down (11, 2, 3) becomes viewer (x, z, -y) = (11, 3, -2).
        Assert.Equal([11f, 3f, -2f], baked.Positions.Take(3));
        Assert.Equal(3, baked.Triangles.Length);
        Assert.Equal(11f, model.MinX);
        Assert.Equal(14f, model.MaxX);

        var sprite = XnGineScenePreviewRenderer.Render([instance], 0f, 90f, 64);
        Assert.NotNull(sprite);
        Assert.True(sprite.Width is > 0 and <= 64);
    }
}
