using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Stormhold and Dawnstar 3D scenes on the retail installs (both
///     Stormhold JARs and its unpacked tree, the Dawnstar JAR and its unpacked tree, each that is staged).
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> The start cells are the rules' (design 3.9 and its addendum 12.5: the hub's new-game
///         cell, seen in both running games on 2026-11-15; a dungeon's return doorway); the eye and the gate's rows are
///         Measured on 2026-11-15 by an independent reader of the PNG files (TRAVELS-3D/measure/strip_rows-result.txt
///         lines 6, 7 and 241 for Dawnstar, 666 to 671 for Stormhold), not the cutter's output. Retail places map 2 in
///         slot (0, -1), returning south to the hub (<c>TravelsWorldRetailTests</c>), and the hub in slot (0, 0), 8 cells
///         in: map 2's origin is world (0, 0, -5040), the hub's (1152, 0, 1152).
///     </para>
///     <para>
///         <b>Consistency checks only</b> (design 6.3): the fronting and closure of every vertical quad on the retail
///         grids, and the JAR's models against the tree's. They show the rules hold together on retail, not that the
///         rules are the game's.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsWorldSceneRetailTests
{
    private const string Layout = "travels/dungeons";

    // (78 - horizon) / 267.3103 of the measured art, over the camera's fitted lens: Stormhold 42 / 267.3103, Dawnstar
    // (78 - 38.667) / 267.3103 (TRAVELS-3D D9; over D7's 288 they were 0.1458333 and 0.1365741).
    private const double StormholdSlope = 0.1571208;

    private const double DawnstarSlope = 0.1471449;

    private static readonly int[] CheckedMaps = [1, 2, 10, 19, 28, 37];

    // The sides by the normal of the quad that closes them: a north side faces +Z into its cell, and so on.
    private static readonly (string Side, int Dx, int Dy, Vector3 Normal)[] Sides =
    [
        ("North", 0, -1, Vector3.UnitZ),
        ("East", 1, 0, -Vector3.UnitX),
        ("South", 0, 1, -Vector3.UnitZ),
        ("West", -1, 0, Vector3.UnitX)
    ];

    /// <summary>
    ///     Every map entry of every staged root offers its scene; the hub starts at the new game's cell and map 2 at its
    ///     return doorway, both facing north, the eye 25 units inside the cell's south edge (47 back from its middle),
    ///     turned 0.43 degrees left (the level direction (-0.0074817, -0.9999720)) and looking down by
    ///     (78 - horizon) / 267.3103. Stormhold (eye 112, Measured: rows 8 to 147 and 15 to 119 give
    ///     140 x 28 / 35; horizon 36, slope 0.1571208): the camp (9, 10) at (1152 + 144 x 9 + 72, 112,
    ///     1152 + 144 x 10 + 72 + 47) = (2520, 112, 2711), map 2 (17, 34) at (0 + 144 x 17 + 72, 112,
    ///     -5040 + 144 x 34 + 72 + 47) = (2520, 112, -25). Dawnstar (eye 107.333, Measured: rows 8 to 145 and 16 to 117
    ///     give 138 x 28 / 36; horizon 38.667, slope 0.1471449): the town (9, 9) at (2520, 107.333, 2567), map 2 at
    ///     (2520, 107.333, -25). The town's art cuts as the dungeon's (Measured on the retail install).
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryMap_OffersAScene_AndStartsWhereTheRulesSay(bool dawnstar)
    {
        var token = TestContext.Current.CancellationToken;
        var eye = dawnstar ? 107.333 : 112.0;
        var hubZ = dawnstar ? 2567f : 2711f;
        var slope = dawnstar ? DawnstarSlope : StormholdSlope;
        foreach (var root in Roots(dawnstar))
        {
            await using var source = Open(dawnstar, root);
            var catalog = await source.LoadCatalogAsync(token);
            Assert.All(catalog.GetChildren(Layout), static entry =>
                Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, entry.Capabilities));

            var hub = await source.LoadSceneAsync(Entry(catalog, MapId(1)), token);
            Assert.NotNull(hub);
            AssertPose(hub.Document, 2520, eye, hubZ, slope);
            var second = await source.LoadSceneAsync(Entry(catalog, MapId(2)), token);
            Assert.NotNull(second);
            AssertPose(second.Document, 2520, eye, -25, slope);
        }
    }

    /// <summary>
    ///     Dawnstar's map 2 returns south to the town, so two cells past its south edge the town's open column reads as a
    ///     gate: its model holds a gate quad on the south side of (17, 34), X 2448 to 2592 at Z 5040, from Y 0 to 138
    ///     (Measured: <c>gate.png</c> rows 0 to 137 drawn 8 rows down against the wall's rows 8 to 145, so Y 145 - 137 - 8
    ///     = 0 to 146 - 0 - 8 = 138; strip_rows-result.txt lines 6 and 241).
    /// </summary>
    [Fact]
    public async Task DawnstarMap2_HasTheGateOfTheTownEdge()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var root in Roots(true))
        {
            await using var source = Open(true, root);
            _ = await source.LoadCatalogAsync(token);
            var model = await source.Source.LoadModelAsync(MapId(2), token);
            Assert.NotNull(model);
            var gatePrimitive = Assert.Single(model.Meshes[0].Primitives,
                static primitive => primitive.Name == "gates");
            var gates = Quads(gatePrimitive);
            Assert.Contains((new Vector3(2592, 0, 5040), new Vector3(2448, 0, 5040), new Vector3(2448, 138, 5040),
                new Vector3(2592, 138, 5040), -Vector3.UnitZ), gates);
        }
    }

    /// <summary>
    ///     A consistency check on maps 1, 2, 10, 19, 28 and 37 of each game's first staged root: every vertical quad's
    ///     winding gives its stored normal and half a cell along it lies in an open cell, every side of an open cell that
    ///     faces rock or the edge has exactly one quad and a side between open cells none, and there is one floor and one
    ///     ceiling for each open cell.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetailModels_FrontAndCloseTheirCells(bool dawnstar)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = Open(dawnstar, Roots(dawnstar)[0]);
        var catalog = await source.LoadCatalogAsync(token);
        var map = await source.Source.LoadMapAsync(Entry(catalog, Layout), token);
        Assert.NotNull(map);
        foreach (var id in CheckedMaps)
        {
            var grid = map.Interiors.Map(id).Grid;
            Assert.NotNull(grid);
            var model = await source.Source.LoadModelAsync(MapId(id), token);
            Assert.NotNull(model);
            var vertical = model.Meshes[0].Primitives.SelectMany(Quads).ToList();
            var open = grid.Size * grid.Size - grid.Cells.ToArray().Count(static cell =>
                (cell & (byte)TravelsCellBits.Rock) != 0);

            Assert.Empty(Problems(grid, vertical));
            Assert.Equal(4 * open, model.Meshes[1].Primitives.Sum(static primitive => primitive.Vertices.Count));
            Assert.Equal(4 * open, model.Meshes[2].Primitives.Sum(static primitive => primitive.Vertices.Count));
        }
    }

    /// <summary>
    ///     A consistency check: every staged root of a game builds map 2's model with the same primitives, vertices and
    ///     indices as its first root (the JAR and the unpacked tree hold the same pictures and tables).
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetailModels_JarAndTreeBuildTheSame(bool dawnstar)
    {
        var token = TestContext.Current.CancellationToken;
        var roots = Roots(dawnstar);
        Assert.SkipWhen(roots.Count < 2, "Only one root of the game is staged; nothing to compare.");
        var models = new List<ModelDocument>(roots.Count);
        foreach (var root in roots)
        {
            await using var source = Open(dawnstar, root);
            _ = await source.LoadCatalogAsync(token);
            var model = await source.Source.LoadModelAsync(MapId(2), token);
            Assert.NotNull(model);
            models.Add(model);
        }

        var first = models[0];
        foreach (var other in models.Skip(1))
        {
            Assert.Equal(first.Meshes.Count, other.Meshes.Count);
            for (var mesh = 0; mesh < first.Meshes.Count; mesh++)
            {
                var expected = first.Meshes[mesh].Primitives;
                var actual = other.Meshes[mesh].Primitives;
                Assert.Equal(expected.Select(static primitive => primitive.Name),
                    actual.Select(static primitive => primitive.Name));
                for (var index = 0; index < expected.Count; index++)
                {
                    Assert.True(expected[index].Vertices.SequenceEqual(actual[index].Vertices),
                        "the vertices of " + expected[index].Name + " differ");
                    Assert.True(expected[index].Indices.SequenceEqual(actual[index].Indices),
                        "the indices of " + expected[index].Name + " differ");
                }
            }
        }
    }

    /// <summary>The staged roots of a game; skips when none is.</summary>
    private static List<string> Roots(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        if (dawnstar)
        {
            var dawnstarRoots = new[]
            {
                RealAssetPaths.Travels.DawnstarJar(),
                RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                    "The Elder Scrolls Travels - Dawnstar (J2ME - Final)"))
            }.OfType<string>().ToList();
            Assert.SkipWhen(dawnstarRoots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
            return dawnstarRoots;
        }

        var stormholdRoots = new[]
        {
            RealAssetPaths.Travels.StormholdJar(), RealAssetPaths.Travels.StormholdAlternateJar(),
            RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                "The Elder Scrolls Travels - Stormhold (J2ME - Final)"))
        }.OfType<string>().ToList();
        Assert.SkipWhen(stormholdRoots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        return stormholdRoots;
    }

    private static TravelsWorldDocumentSource Open(bool dawnstar, string root)
    {
        return dawnstar
            ? TravelsWorldDocumentSource.OpenDawnstar(root, 0)
            : TravelsWorldDocumentSource.OpenStormhold(root, 0);
    }

    private static string MapId(int id)
    {
        return "travels/dungeon/" + id.ToString(CultureInfo.InvariantCulture);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    /// <summary>
    ///     The start pose's position (the eye within 1e-3) and its forward direction: north turned 0.43 degrees left,
    ///     its level part (-0.0074817, -0.9999720) as literals worked by hand, never the production turn, sloping
    ///     down by the given slope (1e-6 each).
    /// </summary>
    private static void AssertPose(WorldSceneDocument document, float x, double eye, float z, double slope)
    {
        var pose = document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(x, pose.Position.X);
        Assert.Equal(eye, pose.Position.Y, 1e-3);
        Assert.Equal(z, pose.Position.Z);
        var forward = pose.Forward;
        var flat = MathF.Sqrt(forward.X * forward.X + forward.Z * forward.Z);
        Assert.Equal(-0.0074817, forward.X / flat, 1e-6);
        Assert.Equal(-0.9999720, forward.Z / flat, 1e-6);
        Assert.Equal(slope, -forward.Y / flat, 1e-6);
    }

    /// <summary>A primitive's quads: four vertices each, in a, b, c, d order, with the first vertex's normal.</summary>
    private static IEnumerable<(Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector3 Normal)> Quads(
        ScenePrimitive primitive)
    {
        var vertices = primitive.Vertices;
        for (var at = 0; at + 3 < vertices.Count; at += 4)
        {
            yield return (vertices[at].Position, vertices[at + 1].Position, vertices[at + 2].Position,
                vertices[at + 3].Position, vertices[at].Normal);
        }
    }

    /// <summary>
    ///     Every quad that does not front an open cell, and every side of an open cell whose quad count is not the
    ///     closure rule's (one where the neighbor is rock or outside, none between open cells), in words.
    /// </summary>
    private static List<string> Problems(TravelsInteriorGrid grid,
        List<(Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector3 Normal)> quads)
    {
        var problems = new List<string>();
        var counts = new Dictionary<(int X, int Y, string Side), int>();
        foreach (var quad in quads)
        {
            var computed = Vector3.Normalize(Vector3.Cross(quad.B - quad.A, quad.C - quad.A));
            var point = (quad.A + quad.B + quad.C + quad.D) / 4f + 72f * quad.Normal;
            var x = (int)MathF.Floor(point.X / 144f);
            var y = (int)MathF.Floor(point.Z / 144f);
            var side = Sides.FirstOrDefault(candidate => Vector3.Distance(candidate.Normal, quad.Normal) < 1e-5f).Side;
            if (Vector3.Distance(computed, quad.Normal) > 1e-5f || side is null || !Open(grid, x, y))
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture,
                    $"the quad at {quad.A} with normal {quad.Normal} does not front an open cell"));
                continue;
            }

            counts[(x, y, side)] = counts.GetValueOrDefault((x, y, side)) + 1;
        }

        for (var x = 0; x < grid.Size; x++)
        {
            for (var y = 0; y < grid.Size; y++)
            {
                if (!Open(grid, x, y))
                {
                    continue;
                }

                foreach (var (side, dx, dy, _) in Sides)
                {
                    var expected = 1;
                    if (Open(grid, x + dx, y + dy))
                    {
                        expected = 0;
                    }

                    var actual = counts.GetValueOrDefault((x, y, side));
                    if (actual != expected)
                    {
                        problems.Add(string.Create(CultureInfo.InvariantCulture,
                            $"({x}, {y}) {side}: {actual} quads, {expected} expected"));
                    }
                }
            }
        }

        return problems;
    }

    /// <summary>Whether a cell lies inside the grid without the rock bit.</summary>
    private static bool Open(TravelsInteriorGrid grid, int x, int y)
    {
        return x >= 0 && y >= 0 && x < grid.Size && y < grid.Size && !grid.IsRock(x, y);
    }
}
