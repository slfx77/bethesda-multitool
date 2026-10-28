using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Oblivion 1.2.0416 stores its LAND drawing strip in the executable: MakeLandTriStrips (0x004BFF00) copies the
///     1,021 u16 at 0x00B08BA8 (file offset 0x7077A8) into every quadrant's strip, and Fallout 3 and New Vegas copy the
///     same bytes (docs/formats/landscape-triangulation-20261027.md). Decoded here from the user's installed binary at
///     run time, it must be BMT's checkerboard in every quadrant of the shared index buffer. Nothing from the binary is
///     stored in the repository but two hashes. Every figure was measured from the file bytes by the investigator, the
///     binding verifier, the design review and the stager (the doc's receipts), never by running BMT.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionLandStripRetailTests
{
    private const string ExecutableSha256 = "a8f313845c1545e9a60e1e995961eef4c033115da9443f6d756341df3c2b7dc6";
    private const string StripSha256 = "19fc0cd9fa77991979e87fbde9973d37ec781d909d424345c87026109afe2cfe";
    private const int StripFileOffset = 0x7077A8;
    private const int StripIndexCount = 1021;
    private const int QuadrantEdge = 17;
    private const int CellGridSize = 33;

    [Fact]
    public void TheStoredDrawingStripIsTheCheckerboardInEveryQuadrant()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Executables.Oblivion();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Oblivion.exe"));
        var bytes = File.ReadAllBytes(path);
        Assert.SkipUnless(Convert.ToHexStringLower(SHA256.HashData(bytes)) == ExecutableSha256,
            $"{path} is not Oblivion 1.2.0416 as the 2022-6-18 Steam build ships it (SHA-256 a8f31384...)");
        var region = bytes.AsSpan(StripFileOffset, StripIndexCount * sizeof(ushort));
        Assert.Equal(StripSha256, Convert.ToHexStringLower(SHA256.HashData(region)));
        var strip = new int[StripIndexCount];
        for (var k = 0; k < StripIndexCount; k++)
        {
            strip[k] = BinaryPrimitives.ReadUInt16LittleEndian(region[(k * sizeof(ushort))..]);
        }

        // Triangle k of the strip is (s[k], s[k+1], s[k+2]); a degenerate one draws nothing, and an odd k swaps its
        // first two so every drawn triangle keeps the strip's winding. Control: without the swap only 273 of the 512
        // are counterclockwise, so the decode itself is pinned.
        const int stripTriangles = StripIndexCount - 2;
        var drawn = Decode(strip, swapOddTriangles: true);
        Assert.Equal(512, drawn.Count);
        Assert.Equal(507, stripTriangles - drawn.Count); // degenerate
        Assert.All(drawn, static triangle => Assert.True(Counterclockwise(triangle, QuadrantEdge)));
        Assert.Equal(273, Decode(strip, swapOddTriangles: false).Count(static t => Counterclockwise(t, QuadrantEdge)));

        // Each of the quadrant's 256 squares is two of those triangles sharing one diagonal.
        var stripDiagonals = new Dictionary<(int C, int R), bool>();
        foreach (var triangle in drawn)
        {
            var c = Math.Min(Math.Min(triangle.A % QuadrantEdge, triangle.B % QuadrantEdge), triangle.C % QuadrantEdge);
            var r = Math.Min(Math.Min(triangle.A / QuadrantEdge, triangle.B / QuadrantEdge), triangle.C / QuadrantEdge);
            var v00 = r * QuadrantEdge + c;
            var southWestNorthEast = Holds(triangle, v00, v00 + QuadrantEdge + 1);
            Assert.True(southWestNorthEast || Holds(triangle, v00 + 1, v00 + QuadrantEdge),
                $"strip triangle {triangle} holds no diagonal of square ({c}, {r})");
            if (stripDiagonals.TryGetValue((c, r), out var seen))
            {
                Assert.Equal(seen, southWestNorthEast);
            }
            else
            {
                stripDiagonals.Add((c, r), southWestNorthEast);
            }
        }

        Assert.Equal(256, stripDiagonals.Count);

        // The strip against the drawn buffer quadrant by quadrant: strip square (c, r) is cell square (16 (q & 1) + c,
        // 16 (q >> 1) + r). Controls: the legacy fixed buffer agrees on 128 squares a quadrant, the opposite phase
        // (south-west to north-east on odd c + r) on none.
        var checkerboard = CellDiagonals(TerrainMeshBuilder.BuildSharedIndexBufferData(
            CellGridSize, TerrainSurfaceTopology.ForGame(BethesdaGame.Oblivion)));
        var legacy = CellDiagonals(TerrainMeshBuilder.BuildSharedIndexBufferData(CellGridSize));
        for (var q = 0; q < 4; q++)
        {
            var quadrantX = 16 * (q & 1);
            var quadrantY = 16 * (q >> 1);
            Assert.Equal(256, stripDiagonals.Count(entry =>
                checkerboard[(quadrantX + entry.Key.C, quadrantY + entry.Key.R)] == entry.Value));
            Assert.Equal(128, stripDiagonals.Count(entry =>
                legacy[(quadrantX + entry.Key.C, quadrantY + entry.Key.R)] == entry.Value));
        }

        Assert.DoesNotContain(stripDiagonals,
            static entry => entry.Value == (((entry.Key.C + entry.Key.R) & 1) == 1));
    }

    private static List<(int A, int B, int C)> Decode(int[] strip, bool swapOddTriangles)
    {
        var triangles = new List<(int A, int B, int C)>();
        for (var k = 0; k + 2 < strip.Length; k++)
        {
            var a = strip[k];
            var b = strip[k + 1];
            var c = strip[k + 2];
            if (a == b || b == c || a == c)
            {
                continue;
            }

            triangles.Add(swapOddTriangles && (k & 1) != 0 ? (b, a, c) : (a, b, c));
        }

        return triangles;
    }

    private static bool Counterclockwise((int A, int B, int C) triangle, int width)
    {
        var ax = triangle.A % width;
        var ay = triangle.A / width;
        var bx = triangle.B % width;
        var by = triangle.B / width;
        var cx = triangle.C % width;
        var cy = triangle.C / width;
        return (bx - ax) * (cy - ay) - (by - ay) * (cx - ax) > 0;
    }

    private static bool Holds((int A, int B, int C) triangle, int first, int second)
    {
        return (triangle.A == first || triangle.B == first || triangle.C == first) &&
               (triangle.A == second || triangle.B == second || triangle.C == second);
    }

    /// <summary>
    ///     Each six-index square group of a 33 x 33 shared buffer: its square, the minimum (i, j) of its corners, and
    ///     whether the edge its two triangles share runs south-west to north-east.
    /// </summary>
    private static Dictionary<(int I, int J), bool> CellDiagonals(ushort[] indices)
    {
        var result = new Dictionary<(int I, int J), bool>();
        for (var k = 0; k < indices.Length; k += 6)
        {
            var group = indices[k..(k + 6)].Select(static index => (int)index).ToArray();
            var i = group.Min(static index => index % CellGridSize);
            var j = group.Min(static index => index / CellGridSize);
            var v00 = j * CellGridSize + i;
            var shared = group[..3].Intersect(group[3..]).Order().ToArray();
            result.Add((i, j), shared.SequenceEqual(new[] { v00, v00 + CellGridSize + 1 }));
        }

        return result;
    }
}
