using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     v3 Phase 2a — verifies <see cref="TerrainMeshBuilder" /> produces the expected mesh
///     topology, vertex positions, and normals for synthetic heightmaps. Pure CPU, no GPU,
///     no Bucket B real-data load.
/// </summary>
public sealed class TerrainMeshBuilderTests
{
    [Fact]
    public void Build_FlatHeightmap_ProducesExpectedTopologyAndPositions()
    {
        var cell = new CellRecord
        {
            FormId = 0x12345678,
            GridX = 5,
            GridY = 7,
            Heightmap = new LandHeightmap
            {
                HeightOffset = 100f, // rowStart = 800 (HeightOffset * 8)
                HeightDeltas = new sbyte[33 * 33] // all zeros → every vertex Z = 800
            }
        };

        var mesh = TerrainMeshBuilder.Build(cell);

        Assert.NotNull(mesh);
        Assert.Equal(1089, mesh.Value.Vertices.Length); // 33×33
        Assert.Equal(6144, mesh.Value.Indices.Length); // 32×32 quads × 6 indices

        var verts = mesh.Value.Vertices;

        // Positions are now the grid plus the stored height, exactly as the vertex shader rebuilds
        // them — the vertex itself carries no X or Y. Expected values are the world coordinates,
        // unchanged from when they were stored per-vertex.
        // (0, 0) → cell origin at world (gx*4096, gy*4096) at Z = HeightOffset*8.
        Assert.Equal(new Vector3(5 * 4096f, 7 * 4096f, 800f), mesh.Value.PositionOf(0));

        // (32, 32) → opposite corner at world ((gx+1)*4096, (gy+1)*4096).
        var lastIdx = 33 * 33 - 1;
        Assert.Equal(new Vector3(6 * 4096f, 8 * 4096f, 800f), mesh.Value.PositionOf(lastIdx));

        // Mid-edge sanity: (16, 0) → +x midpoint of south edge.
        Assert.Equal(new Vector3(5 * 4096f + 16 * 128f, 7 * 4096f, 800f), mesh.Value.PositionOf(16));

        // All normals point ≈ +Z on a flat surface.
        foreach (var v in verts)
        {
            Assert.Equal(0f, v.Normal.X, 5);
            Assert.Equal(0f, v.Normal.Y, 5);
            Assert.Equal(1f, v.Normal.Z, 5);
        }

        // Without VCLR the vertex color is the engines' (1, 1, 1, 0): CreateLandscape's template, which InitLandscape
        // also writes for a LAND without the VCLR bit (near miss: opaque white, alpha 1).
        Assert.Equal(new Vector4(1f, 1f, 1f, 0f), verts[0].VertexColor);

        // The per-vertex UV this used to assert is gone with the texture coordinate itself: the
        // terrain shader derives its UV from the reconstructed world XY (× a per-frame scale) so
        // tiling is continuous across cells, which a 0..1-per-cell coordinate could not express.
        // The positions asserted above ARE that input, so nothing went untested.
    }

    [Fact]
    public void Build_SingleSpike_TiltsNeighborNormalsAwayFromBump()
    {
        // ExactHeights overrides the cumulative-delta decoder, so we can drop one isolated
        // spike at (10, 10) and leave the rest of the grid flat at z=0.
        var exact = new float[33, 33];
        exact[10, 10] = 100f;

        var cell = new CellRecord
        {
            FormId = 0x1,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap
            {
                HeightOffset = 0f,
                HeightDeltas = new sbyte[33 * 33],
                ExactHeights = exact
            }
        };

        var mesh = TerrainMeshBuilder.Build(cell);
        Assert.NotNull(mesh);
        var verts = mesh.Value.Vertices;

        // Spike vertex itself: z = 100, but its own normal stays +Z (symmetric tent — neighbors slope down equally on both sides).
        var spike = verts[10 * 33 + 10];
        Assert.Equal(100f, spike.Height, 5);
        Assert.Equal(0f, spike.Normal.X, 5);
        Assert.Equal(0f, spike.Normal.Y, 5);
        Assert.Equal(1f, spike.Normal.Z, 5);

        // Neighbor west of the spike (9, 10): height rises to the east → normal tilts west (-X).
        var west = verts[10 * 33 + 9];
        Assert.True(west.Normal.X < -0.1f, $"expected -X normal, got {west.Normal.X}");

        // Neighbor east (11, 10): height rises to the west → normal tilts east (+X).
        var east = verts[10 * 33 + 11];
        Assert.True(east.Normal.X > 0.1f, $"expected +X normal, got {east.Normal.X}");

        // Neighbor south (10, 9): height rises to the north → normal tilts south (-Y).
        var south = verts[9 * 33 + 10];
        Assert.True(south.Normal.Y < -0.1f, $"expected -Y normal, got {south.Normal.Y}");

        // Neighbor north (10, 11): height rises to the south → normal tilts north (+Y).
        var north = verts[11 * 33 + 10];
        Assert.True(north.Normal.Y > 0.1f, $"expected +Y normal, got {north.Normal.Y}");

        // Vertex away from the spike is unaffected.
        var faraway = verts[0];
        Assert.Equal(0f, faraway.Height, 5);
        Assert.Equal(Vector3.UnitZ, faraway.Normal);
    }

    [Fact]
    public void Build_ConsumesVertexColorsFromLandVisualData()
    {
        var colors = new byte[33 * 33 * 3];
        colors[0] = 255; // R
        colors[1] = 128; // G
        colors[2] = 64; // B

        var cell = new CellRecord
        {
            FormId = 0x1,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap
            {
                HeightOffset = 0f,
                HeightDeltas = new sbyte[33 * 33]
            },
            LandVisualData = new LandVisualData { VertexColors = colors }
        };

        var mesh = TerrainMeshBuilder.Build(cell);
        Assert.NotNull(mesh);
        var v0 = mesh.Value.Vertices[0];

        Assert.Equal(1f, v0.VertexColor.X, 4);
        Assert.Equal(128f / 255f, v0.VertexColor.Y, 4);
        Assert.Equal(64f / 255f, v0.VertexColor.Z, 4);
        Assert.Equal(1f, v0.VertexColor.W);
    }

    [Fact]
    public void Build_PrefersAuthoredLandVertexNormals()
    {
        var normals = new byte[33 * 33 * 3];
        for (var i = 0; i < 33 * 33; i++)
        {
            // VNML stores signed XYZ bytes. Give every vertex a deliberately tilted normal so this
            // cannot be confused with the +Z normal recomputed from the flat synthetic heightmap.
            normals[i * 3] = unchecked(64);
            normals[i * 3 + 1] = unchecked((byte)-64);
            normals[i * 3 + 2] = unchecked(64);
        }

        var cell = new CellRecord
        {
            FormId = 0x1,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap
            {
                HeightOffset = 0f,
                HeightDeltas = new sbyte[33 * 33]
            },
            LandVisualData = new LandVisualData { VertexNormals = normals }
        };

        var mesh = TerrainMeshBuilder.Build(cell);

        Assert.NotNull(mesh);
        // The stored normal is octahedral SNORM16, so the exact float no longer survives — compare
        // by ANGLE against a bound far tighter than the VNML byte lattice this normal came from
        // (~0.45° between adjacent representable directions). Asserting component equality to 5
        // decimals would be asserting the packing does not exist. TerrainNormalPackingTests owns
        // the precision claim itself.
        var expected = Vector3.Normalize(new Vector3(1f, -1f, 1f));
        var actual = mesh.Value.Vertices[0].Normal;
        // AngleDegrees, not acos(dot): in single precision the latter cannot resolve anything below
        // ~0.03°, which is an order of magnitude coarser than the drift being bounded here.
        var degrees = TerrainNormalPacking.AngleDegrees(expected, actual);
        Assert.True(degrees < 0.01, $"authored normal drifted {degrees:F5}° (expected {expected}, got {actual})");
    }

    [Fact]
    public void Build_ZeroAuthoredVertexNormalFallsBackToUp()
    {
        var cell = new CellRecord
        {
            FormId = 0x1,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap
            {
                HeightOffset = 0f,
                HeightDeltas = new sbyte[33 * 33]
            },
            LandVisualData = new LandVisualData { VertexNormals = new byte[33 * 33 * 3] }
        };

        var mesh = TerrainMeshBuilder.Build(cell);

        Assert.NotNull(mesh);
        Assert.Equal(Vector3.UnitZ, mesh.Value.Vertices[0].Normal);
    }

    [Fact]
    public void Build_ReturnsNullWhenCellHasNoGridCoordinates()
    {
        var cell = new CellRecord
        {
            FormId = 0x1,
            // Interior cell: GridX / GridY are null
            Heightmap = new LandHeightmap
            {
                HeightOffset = 0f,
                HeightDeltas = new sbyte[33 * 33]
            }
        };

        Assert.Null(TerrainMeshBuilder.Build(cell));
    }

    [Fact]
    public void Build_ReturnsNullWhenNoHeightSource()
    {
        var cell = new CellRecord
        {
            FormId = 0x1,
            GridX = 0,
            GridY = 0
            // No Heightmap, no RuntimeTerrainMesh
        };

        Assert.Null(TerrainMeshBuilder.Build(cell));
    }

    [Fact]
    public void Build_IndicesHaveCcwWindingFromAbove()
    {
        // A flat heightmap with one elevated corner — verify the two triangles per quad
        // both wind CCW when viewed from +Z. We pick quad (0, 0): corners v00=(0,0),
        // v10=(1,0), v01=(0,1), v11=(1,1). CCW pairing from +Z:
        //   tri 1 = (v00, v10, v01) — cross (east × NE) = +Z
        //   tri 2 = (v01, v10, v11) — cross (SE × north) = +Z
        var cell = new CellRecord
        {
            FormId = 0x1,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap
            {
                HeightOffset = 0f,
                HeightDeltas = new sbyte[33 * 33]
            }
        };

        var mesh = TerrainMeshBuilder.Build(cell);
        Assert.NotNull(mesh);
        var indices = mesh.Value.Indices;

        // Triangle 1 of quad (0, 0): indices[0..2].
        var t1 = TriangleNormal(
            mesh.Value.PositionOf(indices[0]), mesh.Value.PositionOf(indices[1]), mesh.Value.PositionOf(indices[2]));
        Assert.True(t1.Z > 0, $"triangle 1 should face +Z, got {t1}");

        // Triangle 2 of quad (0, 0): indices[3..5].
        var t2 = TriangleNormal(
            mesh.Value.PositionOf(indices[3]), mesh.Value.PositionOf(indices[4]), mesh.Value.PositionOf(indices[5]));
        Assert.True(t2.Z > 0, $"triangle 2 should face +Z, got {t2}");
    }

    [Fact]
    public void Build_SplitsIndicesIntoFourQuadrantRanges()
    {
        // v3 Phase 2b — the 6144-index buffer is laid out as 4 contiguous quadrant ranges of
        // 1536 indices each, in order 0=SW, 1=SE, 2=NW, 3=NE. Each range may only reference
        // vertices in its 17×17 sub-grid (including the shared center cross).
        var cell = new CellRecord
        {
            FormId = 0x1,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap
            {
                HeightOffset = 0f,
                HeightDeltas = new sbyte[33 * 33]
            }
        };

        var mesh = TerrainMeshBuilder.Build(cell);
        Assert.NotNull(mesh);
        var indices = mesh.Value.Indices;

        Assert.Equal(1536, TerrainMeshBuilder.IndicesPerQuadrant);

        for (var q = 0; q < 4; q++)
        {
            var iMin = (q & 1) == 0 ? 0 : 16;
            var jMin = (q & 2) == 0 ? 0 : 16;
            var start = q * TerrainMeshBuilder.IndicesPerQuadrant;
            var end = start + TerrainMeshBuilder.IndicesPerQuadrant;
            for (var k = start; k < end; k++)
            {
                var v = indices[k];
                var vi = v % 33;
                var vj = v / 33;
                Assert.InRange(vi, iMin, iMin + 16);
                Assert.InRange(vj, jMin, jMin + 16);
            }
        }
    }

    [Fact]
    public void BuildSharedIndexBufferData_MatchesPerCellMeshIndices()
    {
        var cell = new CellRecord
        {
            FormId = 0x1,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap
            {
                HeightOffset = 0f,
                HeightDeltas = new sbyte[33 * 33]
            }
        };

        var mesh = TerrainMeshBuilder.Build(cell);
        var shared = TerrainMeshBuilder.BuildSharedIndexBufferData();

        Assert.NotNull(mesh);
        Assert.Equal(mesh.Value.Indices, shared);
    }

    [Fact]
    public void BuildSharedIndexBufferData_ReadGamesUseTheEngineCheckerboardWithoutChangingDefaults()
    {
        var defaults = TerrainMeshBuilder.BuildSharedIndexBufferData(33);
        var fnv = TerrainMeshBuilder.BuildSharedIndexBufferData(
            33,
            TerrainTriangleTopology.AlternatingCheckerboard);

        // Default/non-profile callers retain the original v10-v01 diagonal.
        Assert.Equal(new ushort[] { 0, 1, 33, 33, 1, 34 }, defaults[..6]);

        // Checkerboard even quad (0,0): v00-v11 diagonal. Adjacent odd quad (1,0): original diagonal.
        Assert.Equal(new ushort[] { 0, 1, 34, 0, 34, 33 }, fnv[..6]);
        Assert.Equal(new ushort[] { 1, 2, 34, 34, 2, 35 }, fnv[6..12]);

        // Fallout 3, New Vegas, Skyrim and Oblivion draw it (docs/formats/landscape-triangulation-20261027.md);
        // Fallout 4 is unread and stays fixed. Near miss: Skyrim fixed, as before Skyrim and Oblivion were read.
        Assert.Equal(
            TerrainTriangleTopology.FalloutLandQuadrants,
            TerrainSurfaceTopology.ForGame(BethesdaGame.FalloutNewVegas));
        Assert.Equal(
            TerrainTriangleTopology.AlternatingCheckerboard,
            TerrainSurfaceTopology.ForGame(BethesdaGame.Skyrim));
        Assert.Equal(
            TerrainTriangleTopology.AlternatingCheckerboard,
            TerrainSurfaceTopology.ForGame(BethesdaGame.Oblivion));
        Assert.Equal(
            TerrainTriangleTopology.FixedSouthEastNorthWest,
            TerrainSurfaceTopology.ForGame(BethesdaGame.Fallout4));
    }

    [Fact]
    public void BuildSharedIndexBufferData_CheckerboardMovesOnlyTheEvenSquares()
    {
        // Square (i, j) of the 33 x 33 cell grid is drawn v00-v11 when i + j is even and v10-v01 when odd; quadrant
        // parity is cell parity because 16 is even. One buffer serves every game that draws it. Near misses: the
        // opposite phase differs from the legacy buffer on the 512 odd squares instead, and a parity flip on quadrants
        // 1 and 2 puts 256 of the 512 differing squares on odd parity; both fail the even-only check.
        var skyrim = TerrainMeshBuilder.BuildSharedIndexBufferData(
            33, TerrainSurfaceTopology.ForGame(BethesdaGame.Skyrim));
        var oblivion = TerrainMeshBuilder.BuildSharedIndexBufferData(
            33, TerrainSurfaceTopology.ForGame(BethesdaGame.Oblivion));
        var newVegas = TerrainMeshBuilder.BuildSharedIndexBufferData(
            33, TerrainSurfaceTopology.ForGame(BethesdaGame.FalloutNewVegas));
        var legacy = TerrainMeshBuilder.BuildSharedIndexBufferData(33);
        Assert.Equal(skyrim, oblivion);
        Assert.Equal(skyrim, Array.ConvertAll(newVegas, index =>
        {
            var (i, j) = FalloutLandQuadrantMesh.GridIndexOf(index);
            return (ushort)(j * 33 + i);
        }));

        var drawn = SquareDiagonals(skyrim);
        var fixedDiagonals = SquareDiagonals(legacy);
        Assert.Equal(1024, drawn.Count);
        Assert.Equal(1024, fixedDiagonals.Count);
        var differing = 0;
        foreach (var (square, southWestNorthEast) in drawn)
        {
            Assert.Equal(((square.I + square.J) & 1) == 0, southWestNorthEast);
            Assert.False(fixedDiagonals[square]);
            if (southWestNorthEast)
            {
                differing++;
            }
        }

        Assert.Equal(512, differing);

        // Every triangle counterclockwise from +Z, and four contiguous 1,536-index quadrant ranges, each inside its
        // own 17 x 17 sub-grid (the hidden-quadrant draws depend on it).
        for (var k = 0; k < skyrim.Length; k += 3)
        {
            Assert.True(GridCross(skyrim[k], skyrim[k + 1], skyrim[k + 2]) > 0, $"triangle {k / 3} is clockwise");
        }

        for (var q = 0; q < 4; q++)
        {
            var iMin = (q & 1) == 0 ? 0 : 16;
            var jMin = (q & 2) == 0 ? 0 : 16;
            var start = q * TerrainMeshBuilder.IndicesPerQuadrant;
            var end = start + TerrainMeshBuilder.IndicesPerQuadrant;
            for (var k = start; k < end; k++)
            {
                Assert.InRange(skyrim[k] % 33, iMin, iMin + 16);
                Assert.InRange(skyrim[k] / 33, jMin, jMin + 16);
            }
        }
    }

    [Fact]
    public void TrySampleTriangle_UsesTheSamePlaneAsTheSelectedDiagonal()
    {
        var heights = new float[33 * 33];
        heights[34] = 128f; // first quad's v11 only

        Assert.True(TerrainSurfaceTopology.TrySampleTriangle(
            heights,
            33,
            32f,
            32f,
            128f,
            TerrainTriangleTopology.FixedSouthEastNorthWest,
            out var fixedHeight,
            out var fixedNormal));
        Assert.True(TerrainSurfaceTopology.TrySampleTriangle(
            heights,
            33,
            32f,
            32f,
            128f,
            TerrainTriangleTopology.AlternatingCheckerboard,
            out var fnvHeight,
            out var fnvNormal));

        Assert.Equal(0f, fixedHeight, 5);
        Assert.Equal(32f, fnvHeight, 5);
        Assert.Equal(Vector3.UnitZ, fixedNormal);
        Assert.True(fnvNormal.Z > 0f);
        Assert.NotEqual(fixedNormal, fnvNormal);
    }

    private static Vector3 TriangleNormal(Vector3 a, Vector3 b, Vector3 c)
    {
        return Vector3.Cross(b - a, c - a);
    }

    /// <summary>
    ///     Each six-index square group of a 33 x 33 shared buffer: its square (the minimum (i, j) of its corners) and
    ///     whether the edge its two triangles share runs south-west to north-east (v00-v11).
    /// </summary>
    private static Dictionary<(int I, int J), bool> SquareDiagonals(ushort[] indices)
    {
        var result = new Dictionary<(int I, int J), bool>();
        for (var k = 0; k < indices.Length; k += 6)
        {
            var group = indices[k..(k + 6)].Select(static index => (int)index).ToArray();
            var i = group.Min(static index => index % 33);
            var j = group.Min(static index => index / 33);
            var v00 = j * 33 + i;
            Assert.Equal(new[] { v00, v00 + 1, v00 + 33, v00 + 34 }, group.Distinct().Order());
            var shared = group[..3].Intersect(group[3..]).Order().ToArray();
            var southWestNorthEast = shared.SequenceEqual(new[] { v00, v00 + 34 });
            Assert.True(southWestNorthEast || shared.SequenceEqual(new[] { v00 + 1, v00 + 33 }),
                $"square ({i}, {j}) shares {string.Join(", ", shared)}");
            result.Add((i, j), southWestNorthEast);
        }

        return result;
    }

    /// <summary>The z of (b - a) x (c - a) on grid coordinates: positive when a, b, c run counterclockwise.</summary>
    private static int GridCross(ushort a, ushort b, ushort c)
    {
        var ax = a % 33;
        var ay = a / 33;
        var bx = b % 33;
        var by = b / 33;
        var cx = c % 33;
        var cy = c / 33;
        return (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
    }
}