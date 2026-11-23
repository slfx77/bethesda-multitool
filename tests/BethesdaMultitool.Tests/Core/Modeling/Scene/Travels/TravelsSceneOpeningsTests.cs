using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The openings of a map model (<see cref="TravelsSceneOpenings" />, TRAVELS-3D D6): the edge bits and their names,
///     the quads fixture G (<see cref="TravelsSceneGeometryTests" />) leaves out with them, and the document and its
///     texts as Dawnstar map 2 over the synthetic pictures (as <c>TravelsSceneDocumentsTests</c> builds it).
/// </summary>
/// <remarks>
///     <para>
///         <b>Fixture G with outside O</b> gives, without openings, the closing face K1 on the WEST side of (0, 1) and
///         the gate T1 on the NORTH side of (1, 0) (<c>TravelsSceneGeometryTests</c>, its type remarks and K1, T1), so
///         west and north are told apart: leaving out the wrong one keeps the quad that should go.
///     </para>
/// </remarks>
public sealed class TravelsSceneOpeningsTests
{
    private const string WestSentence =
        "In the 3D view the map beyond its west edge stands where the game's step across that edge enters it, in " +
        "its own art, so no closing face stands on that edge, and the transparent pixels of its gates, if any, show " +
        "the map beyond where the game shows its background picture; the game's own picture across an edge, which " +
        "in Dawnstar continues into the neighbor's cells, is what classic screen export draws, not this model.";

    private const string NeighborSentence =
        "In the 3D view this map stands beyond a passage of the map shown, its north edge against that map where the " +
        "game's step enters it, so neither a closing face nor a gate stands on that edge; the game's own picture " +
        "across an edge, which in Dawnstar continues into the neighbor's cells, is what classic screen export draws, " +
        "not this model.";

    private const string StormholdRule = "which in Stormhold repeats the neighbor's border cell at every depth";

    private const string NotModeledVariant =
        "Not modeled: objects, monsters and people, and the player states that change the background (Blind, ";

    private const string NotModeledPlain = "the neighbor maps past an edge, and the player states";

    private const string UncardedNotModeled = "objects, monsters and people";

    private static readonly TravelsSceneMetrics Metrics = new(100, 36, 18, true, 10, 90, 72, 4);

    // The committed reads of O over G, in order (TravelsSceneGeometryTests' FixtureCalls).
    private static readonly (int X, int Y)[] FixtureCalls = [(-1, 1), (-2, 1), (1, -1), (1, -2), (1, 3)];

    // K1 and T1 of TravelsSceneGeometryTests, written out again (those fields are private there).
    private static readonly TravelsSceneQuad K1 = new(TravelsSceneFaceKind.Closing, 0, 1, TravelsEdge.West,
        new Vector3(0, 0, 288), new Vector3(0, 0, 144), new Vector3(0, 100, 144), new Vector3(0, 100, 288),
        Vector3.UnitX, new Vector2(0, 1), new Vector2(8, 1), new Vector2(8, 0), new Vector2(0, 0));

    private static readonly TravelsSceneQuad T1 = new(TravelsSceneFaceKind.Gate, 1, 0, TravelsEdge.North,
        new Vector3(144, 10, 0), new Vector3(288, 10, 0), new Vector3(288, 90, 0), new Vector3(144, 90, 0),
        Vector3.UnitZ, new Vector2(0, 1), new Vector2(2, 1), new Vector2(2, 0), new Vector2(0, 0));

    private static readonly TravelsSceneQuad[] OnlyT1 = [T1];

    private static readonly TravelsSceneQuad[] OnlyK1 = [K1];

    private static readonly string[] VariantPrimitives = ["walls", "gates"];

    private static readonly string[] NeighborPrimitives = ["walls", "closing faces (not the game's)"];

    private static readonly string[] PlainPrimitives = ["walls", "closing faces (not the game's)", "gates"];

    private static readonly string[] WestOnly = ["west"];

    private static readonly string[] NorthOnly = ["north"];

    /// <summary>
    ///     The edge bits are north 1, east 2, south 4, west 8 (the engine's code order); north and south are named
    ///     "north and south", north, east and south "north, east and south", all four "north, east, south and west",
    ///     east alone "east"; west and north count 2; <see cref="TravelsSceneOpenings.None" /> is none. Control that
    ///     must fail: a list in the order west, south, east, north would name north and south "south and north".
    /// </summary>
    [Fact]
    public void Edges_AreOneBitPerSideInTheEnginesOrder()
    {
        Assert.Equal(1, (int)TravelsSceneOpenings.Of(TravelsEdge.North));
        Assert.Equal(2, (int)TravelsSceneOpenings.Of(TravelsEdge.East));
        Assert.Equal(4, (int)TravelsSceneOpenings.Of(TravelsEdge.South));
        Assert.Equal(8, (int)TravelsSceneOpenings.Of(TravelsEdge.West));
        Assert.Equal("north and south",
            TravelsSceneOpenings.Names(TravelsSceneEdges.North | TravelsSceneEdges.South));
        Assert.Equal("north, east and south",
            TravelsSceneOpenings.Names(TravelsSceneEdges.North | TravelsSceneEdges.East | TravelsSceneEdges.South));
        Assert.Equal("north, east, south and west", TravelsSceneOpenings.Names((TravelsSceneEdges)15));
        Assert.Equal("east", TravelsSceneOpenings.Names(TravelsSceneEdges.East));
        Assert.Empty(TravelsSceneOpenings.Names(TravelsSceneEdges.None));
        Assert.Equal(2, TravelsSceneOpenings.Count(TravelsSceneEdges.West | TravelsSceneEdges.North));
        Assert.True(TravelsSceneOpenings.None.IsNone);
        Assert.False(new TravelsSceneOpenings(TravelsSceneEdges.None, TravelsSceneEdges.West).IsNone);
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneOpenings.Of((TravelsEdge)5));
    }

    /// <summary>
    ///     G with O and the west closing faces opened: no closing quad, the 8 walls, T1 alone as the gates; O is
    ///     asked exactly (-1, 1), (-2, 1), (1, -1), (1, -2), (1, 3), in that order (the reads do not change).
    ///     Control that must fail: the north closing faces opened instead keeps K1, corners (0, 0, 288),
    ///     (0, 0, 144), so a code that mixed north and west is caught.
    /// </summary>
    [Fact]
    public void Geometry_LeavesOutTheClosingFacesOfAnOpenedEdge()
    {
        var outside = TravelsSceneGeometryTests.FixtureOutside();
        var faces = TravelsSceneGeometry.Build(TravelsSceneGeometryTests.FixtureGrid(), outside.Read, Metrics,
            new TravelsSceneOpenings(TravelsSceneEdges.West, TravelsSceneEdges.None));

        Assert.Empty(faces.Closings);
        Assert.Equal(8, faces.Walls.Count);
        Assert.Equal(OnlyT1, faces.Gates);
        Assert.Equal(FixtureCalls, outside.Calls);

        var north = TravelsSceneGeometry.Build(TravelsSceneGeometryTests.FixtureGrid(),
            TravelsSceneGeometryTests.FixtureOutside().Read, Metrics,
            new TravelsSceneOpenings(TravelsSceneEdges.North, TravelsSceneEdges.None));
        Assert.Equal(OnlyK1, north.Closings);
        Assert.Equal(new Vector3(0, 0, 288), north.Closings[0].A);
        Assert.Equal(new Vector3(0, 0, 144), north.Closings[0].B);
    }

    /// <summary>
    ///     The north closing faces and the north gates opened (a neighbor's facing edge): no gate quad, and K1 alone
    ///     as the closing faces, corners (0, 0, 288), (0, 0, 144), (0, 100, 144), (0, 100, 288). Control that must
    ///     fail: the west edge opened instead keeps T1 and drops K1.
    /// </summary>
    [Fact]
    public void Geometry_LeavesOutTheGateOfAFacingEdge()
    {
        var faces = TravelsSceneGeometry.Build(TravelsSceneGeometryTests.FixtureGrid(),
            TravelsSceneGeometryTests.FixtureOutside().Read, Metrics,
            new TravelsSceneOpenings(TravelsSceneEdges.North, TravelsSceneEdges.North));

        Assert.Empty(faces.Gates);
        var closing = Assert.Single(faces.Closings);
        Assert.Equal(new Vector3(0, 0, 288), closing.A);
        Assert.Equal(new Vector3(0, 0, 144), closing.B);
        Assert.Equal(new Vector3(0, 100, 144), closing.C);
        Assert.Equal(new Vector3(0, 100, 288), closing.D);

        var west = TravelsSceneGeometry.Build(TravelsSceneGeometryTests.FixtureGrid(),
            TravelsSceneGeometryTests.FixtureOutside().Read, Metrics,
            new TravelsSceneOpenings(TravelsSceneEdges.West, TravelsSceneEdges.West));
        Assert.Equal(OnlyT1, west.Gates);
        Assert.Empty(west.Closings);
    }

    /// <summary>
    ///     A consistency check (two calls of one method, so it tells only that none opens nothing): G with O and no
    ///     openings equals the three-argument build quad for quad in each list.
    /// </summary>
    [Fact]
    public void Geometry_WithNoOpenings_IsTheMapAlone()
    {
        var grid = TravelsSceneGeometryTests.FixtureGrid();
        var none = TravelsSceneGeometry.Build(grid, TravelsSceneGeometryTests.FixtureOutside().Read, Metrics,
            TravelsSceneOpenings.None);
        var plain = TravelsSceneGeometry.Build(grid, TravelsSceneGeometryTests.FixtureOutside().Read, Metrics);

        Assert.Equal(plain.Walls, none.Walls);
        Assert.Equal(plain.Closings, none.Closings);
        Assert.Equal(plain.Gates, none.Gates);
        Assert.Equal(plain.Floors, none.Floors);
        Assert.Equal(plain.Ceilings, none.Ceilings);
    }

    /// <summary>
    ///     The shown map's variant (the west closing faces opened, the gates kept): the walls mesh holds exactly
    ///     "walls" and "gates"; 5 images; the payload counts 0 closing faces and 1 gate and holds <c>openings</c>
    ///     with closings ["west"] and no gate; the openings diagnostic, the fourth and last, is the west sentence whole
    ///     (with the gate clause, as one gate stays); the geometry text holds no such sentence and lists no neighbor
    ///     map as not modeled. Control that must fail: the same inputs without openings have three diagnostics and
    ///     still say "the neighbor maps past an edge, and the player states".
    /// </summary>
    [Fact]
    public void Document_TheShownMapsVariant()
    {
        var document = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read) with
        {
            Openings = new TravelsSceneOpenings(TravelsSceneEdges.West, TravelsSceneEdges.None)
        }, TestContext.Current.CancellationToken);

        Assert.Equal(VariantPrimitives, document.Meshes[0].Primitives.Select(static primitive => primitive.Name));
        Assert.Equal(5, document.Images.Count);
        var payload = Payload(document);
        Assert.Equal(0, payload["faces"]!["closings"]!.GetValue<int>());
        Assert.Equal(1, payload["faces"]!["gates"]!.GetValue<int>());
        Assert.Equal(WestOnly, Strings(payload["openings"]!["closings"]));
        Assert.Empty(Strings(payload["openings"]!["gates"]));
        Assert.Equal(4, document.Diagnostics.Count);
        Assert.Equal(TravelsSceneOpenings.Diagnostic, document.Diagnostics[3].Code);
        Assert.Equal(WestSentence, Text(document, 3));
        var geometry = Text(document, 1);
        Assert.DoesNotContain("In the 3D view", geometry, StringComparison.Ordinal);
        Assert.Contains(NotModeledVariant, geometry, StringComparison.Ordinal);

        var plain = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read),
            TestContext.Current.CancellationToken);
        Assert.Equal(3, plain.Diagnostics.Count);
        Assert.Contains(NotModeledPlain, Text(plain, 1), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A neighbor's variant (the north closing faces and gates opened): 4 images (no gate image, as no gate quad
    ///     stays); the walls mesh holds exactly "walls" and the closing faces; the payload's <c>openings</c> name north
    ///     for both; the openings diagnostic, the last, is the neighbor sentence whole. Control that must fail: the
    ///     sentence for Stormhold names Stormhold's rule, not Dawnstar's.
    /// </summary>
    [Fact]
    public void Document_ANeighborsVariant()
    {
        var openings = new TravelsSceneOpenings(TravelsSceneEdges.North, TravelsSceneEdges.North);
        var document = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read) with
        {
            Openings = openings
        }, TestContext.Current.CancellationToken);

        Assert.Equal(4, document.Images.Count);
        Assert.Equal(NeighborPrimitives, document.Meshes[0].Primitives.Select(static primitive => primitive.Name));
        var payload = Payload(document);
        Assert.Equal(NorthOnly, Strings(payload["openings"]!["closings"]));
        Assert.Equal(NorthOnly, Strings(payload["openings"]!["gates"]));
        Assert.Equal(TravelsSceneOpenings.Diagnostic, document.Diagnostics[^1].Code);
        Assert.Equal(NeighborSentence, Text(document, document.Diagnostics.Count - 1));

        var stormhold = TravelsSceneOpenings.Sentence(openings, BethesdaGame.Stormhold, 0);
        Assert.Contains(StormholdRule, stormhold, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Without openings the payload has no <c>openings</c> key, 5 images and the three primitives of the committed
    ///     document. Control that must fail: the shown map's variant has the key.
    /// </summary>
    [Fact]
    public void Document_WithoutOpenings_HasNoOpeningsKey()
    {
        var plain = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read),
            TestContext.Current.CancellationToken);

        Assert.Null(Payload(plain)["openings"]);
        Assert.Equal(5, plain.Images.Count);
        Assert.Equal(PlainPrimitives, plain.Meshes[0].Primitives.Select(static primitive => primitive.Name));

        var variant = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read) with
        {
            Openings = new TravelsSceneOpenings(TravelsSceneEdges.West, TravelsSceneEdges.None)
        }, TestContext.Current.CancellationToken);
        Assert.NotNull(Payload(variant)["openings"]);
    }

    /// <summary>
    ///     A bound check of the texts Shared's export omits above 2,048 characters, on the longest variant the code can
    ///     build here (every edge's closing faces opened, the gate kept, so the openings text takes its four-edge form
    ///     and its gate clause): every diagnostic of the document is at or under 2048; the geometry text is shorter
    ///     than the plain document's (it no longer lists the neighbor maps) and stays at or under 2048 even with the
    ///     carded "Not modeled" phrase (<see cref="TravelsSceneCards.NotModeled" />) in place of the uncarded one,
    ///     the only difference a card set makes to that text; the longest openings text of all (four edges, a gate,
    ///     Stormhold's rule) is 465 characters and a neighbor's longest 372, both counted outside the C# code from
    ///     the method's own literals. Near miss, measured in this package's first build: the sentence joined to the
    ///     geometry text gave 2,150 characters with the carded phrase, which the export would have omitted whole.
    /// </summary>
    [Fact]
    public void Document_TheLongestTexts_StayWithinTheExportLimit()
    {
        var all = new TravelsSceneOpenings((TravelsSceneEdges)TravelsSceneOpenings.AllEdges, TravelsSceneEdges.None);
        var document = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read) with
        {
            Openings = all
        }, TestContext.Current.CancellationToken);
        var plain = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read),
            TestContext.Current.CancellationToken);

        var opened = Text(document, 3);
        Assert.StartsWith("In the 3D view the maps beyond its north, east, south and west edges stand", opened,
            StringComparison.Ordinal);
        Assert.Contains("and the transparent pixels of its gates", opened, StringComparison.Ordinal);
        for (var index = 0; index < document.Diagnostics.Count; index++)
        {
            Assert.InRange(Text(document, index).Length, 1, 2048);
        }

        var geometry = Text(document, 1);
        Assert.True(geometry.Length < Text(plain, 1).Length);
        var carded = geometry.Length - UncardedNotModeled.Length + TravelsSceneCards.NotModeled.Length;
        Assert.InRange(carded, 1, 2048);

        Assert.Equal(465, TravelsSceneOpenings.Sentence(all, BethesdaGame.Stormhold, 1).Length);
        Assert.Equal(372, TravelsSceneOpenings.Sentence(
            new TravelsSceneOpenings((TravelsSceneEdges)TravelsSceneOpenings.AllEdges,
                (TravelsSceneEdges)TravelsSceneOpenings.AllEdges), BethesdaGame.Stormhold, 0).Length);
    }

    /// <summary>
    ///     Openings that open nothing (<see cref="TravelsSceneOpenings.None" />) give the map alone: three
    ///     diagnostics, no <c>openings</c> key, and the geometry text of the plain document, neighbor maps listed as
    ///     not modeled. Control that must fail: the west variant has four diagnostics and another geometry text.
    /// </summary>
    [Fact]
    public void Document_WithOpeningsThatOpenNothing_IsTheMapAlone()
    {
        var none = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read) with
        {
            Openings = TravelsSceneOpenings.None
        }, TestContext.Current.CancellationToken);
        var plain = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read),
            TestContext.Current.CancellationToken);

        Assert.Equal(3, none.Diagnostics.Count);
        Assert.Null(Payload(none)["openings"]);
        Assert.Equal(Text(plain, 1), Text(none, 1));
        Assert.Equal(plain.Meshes[0].Primitives.Select(static primitive => primitive.Name),
            none.Meshes[0].Primitives.Select(static primitive => primitive.Name));

        var west = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read) with
        {
            Openings = new TravelsSceneOpenings(TravelsSceneEdges.West, TravelsSceneEdges.None)
        }, TestContext.Current.CancellationToken);
        Assert.Equal(4, west.Diagnostics.Count);
        Assert.NotEqual(Text(plain, 1), Text(west, 1));
    }

    /// <summary>Dawnstar map 2 over fixture G and the synthetic pictures, as the documents tests build it.</summary>
    private static TravelsSceneInputs Inputs(Func<int, int, TravelsCellBits> outside)
    {
        return new TravelsSceneInputs(TravelsViewGame.Dawnstar, 2, "Dungeon 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 16000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), outside,
            TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 2));
    }

    private static JsonNode Payload(ModelDocument document)
    {
        var payload = JsonNode.Parse(Assert.Single(document.NativeStates).PayloadJson);
        Assert.NotNull(payload);
        return payload;
    }

    private static string[] Strings(JsonNode? node)
    {
        Assert.NotNull(node);
        return node.AsArray().Select(static item => item!.GetValue<string>()).ToArray();
    }

    private static string Text(ModelDocument document, int diagnostic)
    {
        return document.Diagnostics[diagnostic].Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }
}
