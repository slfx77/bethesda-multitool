using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     Actors in the Redguard map scene (RG-3DC R8, R9): an MPOB row that names no mesh and whose object owns RAAN entries
///     places a still of its RAGR rest frame, resolved through the ROB placeholder of the frame's mesh and its loose
///     <c>.3DC</c>, at the row's transform. The install is <see cref="RedguardSceneTestInstall.Standard" /> (its
///     <c>ACTOR.3DC</c> holds frame 0 and frame 1, which moves point 1 by (0, -64, 0)) with the map replaced by one whose
///     RAHD, RAAN and RAGR come from <see cref="RedguardAnimationTestData" />; every expected value is worked out by hand.
/// </summary>
public sealed class RedguardSceneActorTests
{
    /// <summary>The standard MPOB rows (object 0 DOORLOCK, 1 ENTRY01, 2 TS_ACTOR) plus the actor rows given.</summary>
    private static byte[] Map(AnimatedObject[] objects, params RedguardSceneTestData.ObjectRow[] actors)
    {
        RedguardSceneTestData.ObjectRow[] rows =
        [
            new(1, "DOORLOCK", "DOOR.3D", true, (2560, -512, 5120), (0, 512, 0)),
            new(2, "ENTRY01", "", false, (512, 0, 512), (0, 0, 0)),
            new(257, "TS_ACTOR", "ACTOR.", true, (256, 0, 256), (0, 0, 0)),
            .. actors
        ];
        return Rgm(objects,
            ("MPSO", RedguardSceneTestData.Statics(
                new RedguardSceneTestData.StaticRow("WALL", (10, 20, 30), RedguardSceneTestData.IdentityMatrix))),
            ("MPOB", RedguardSceneTestData.Objects(rows)));
    }

    /// <summary>An actor row: type 1, the object's label, no mesh, at a native position.</summary>
    private static RedguardSceneTestData.ObjectRow Actor(string label, (int X, int Y, int Z) position)
    {
        return new RedguardSceneTestData.ObjectRow(1, label, "", false, position, (0, 0, 0));
    }

    private static RedguardSceneTestInstall Install(byte[] map)
    {
        var install = RedguardSceneTestInstall.Standard();
        install.Files[RedguardSceneTestInstall.MapPath] = map;
        return install;
    }

    /// <summary>
    ///     Test 15: AVIK's row (object 3, native (1024, 0, 512)) draws ACTOR frame 1, which group 0 names after a step
    ///     (group 1, stored first, names frame 0). The row is a placement <c>object:3</c> at (1024, 0, -512) (the row frame of
    ///     object 2), its mesh row is <c>actor@001</c> with frame 1 and the placeholder's loose file, its objects row
    ///     carries the rest frame, and the actor diagnostic counts it. Near misses: the first STORED group's frame 0
    ///     (<c>actor@000</c>) is never requested; the whole-mesh document TS_ACTOR places is another mesh.
    /// </summary>
    [Fact]
    public void ActorRow_IsDrawnAtItsRestFrame_AtTheRowsTransform()
    {
        AnimatedObject avik = new("AVIK", [("3dart\\actor.3d", 2)],
            [new Group(1, 1, [Entry(0, 0)]), new Group(0, 1, [Entry(3, 7), Entry(0, 1)])]);
        var document = Install(Map([avik], Actor("AVIK", (1024, 0, 512))))
            .Read(cancellationToken: TestContext.Current.CancellationToken).Document;

        var placement = Assert.Single(document.Nodes, static node => node.Name == "object:3");
        Assert.Equal(new Vector3(1024, 0, -512), placement.LocalTransform.Translation);
        var still = document.Nodes[Assert.Single(placement.Children)].MeshIndex;
        var whole = document.Nodes[Assert.Single(Assert.Single(document.Nodes, static n => n.Name == "object:2").Children)]
            .MeshIndex;
        Assert.NotNull(still);
        Assert.NotEqual(whole, still);

        var meshes = MeshRows(document);
        var row = meshes["actor@001"];
        Assert.Equal(1, row.GetProperty("frame").GetInt32());
        Assert.True(row.GetProperty("resolved").GetBoolean());
        Assert.Equal(RedguardSceneTestInstall.ActorPath, row.GetProperty("loose").GetProperty("path").GetString());
        Assert.False(meshes.ContainsKey("actor@000"));
        Assert.Equal(JsonValueKind.Null, meshes["ACTOR"].GetProperty("frame").ValueKind);

        var objects = Rows(document, RedguardSceneNativeState.ObjectsKind).Single().GetProperty("rows");
        Assert.Equal("object:3", objects[3].GetProperty("identity").GetString());
        var rest = objects[3].GetProperty("restFrame");
        Assert.Equal(("actor", 1, 1), (rest.GetProperty("stem").GetString(), rest.GetProperty("frame").GetInt32(),
            rest.GetProperty("flatIndex").GetInt32()));
        var diagnostic = Assert.Single(document.Diagnostics,
            static d => d.Code == RedguardSceneDiagnostics.ActorRestFrames);
        Assert.StartsWith("1 actor row(s) drawn at their RAGR group-0 rest frame", Text(diagnostic),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Design review D1 and D3: two actors drawing frames 0 and 1 of the same loose <c>ACTOR.3DC</c> become two stills
    ///     (<c>actor@000</c> and <c>actor@001</c>), distinct documents, both served from the one loose file (one path, one
    ///     digest), and the still at frame 0 is not the morphing whole-mesh document TS_ACTOR places.
    /// </summary>
    [Fact]
    public void TwoFramesOfOneFile_AreTwoStillsOfOneLooseFile()
    {
        AnimatedObject avik = new("AVIK", [("3dart\\actor.3d", 2)], [new Group(0, 1, [Entry(0, 0)])]);
        AnimatedObject coyle = new("COYLE", [("3dart\\actor.3d", 2)], [new Group(0, 1, [Entry(0, 1)])]);
        var document = Install(Map([avik, coyle], Actor("AVIK", (1024, 0, 0)), Actor("COYLE", (2048, 0, 0))))
            .Read(cancellationToken: TestContext.Current.CancellationToken).Document;

        var meshes = MeshRows(document);
        var zero = meshes["actor@000"];
        var one = meshes["actor@001"];
        Assert.Equal((0, 1), (zero.GetProperty("frame").GetInt32(), one.GetProperty("frame").GetInt32()));
        Assert.Equal(zero.GetProperty("loose").GetProperty("path").GetString(),
            one.GetProperty("loose").GetProperty("path").GetString());
        Assert.Equal(zero.GetProperty("loose").GetProperty("sha256").GetString(),
            one.GetProperty("loose").GetProperty("sha256").GetString());

        var a = MeshOf(document, "object:3");
        var b = MeshOf(document, "object:4");
        Assert.NotEqual(a, b);
        Assert.NotEqual(MeshOf(document, "object:2"), a);
    }

    /// <summary>
    ///     Test 16: a table RG.EXE's walk cannot read (here two RAHD objects named AVIK) draws the map without actors and
    ///     says why (<see cref="RedguardSceneDiagnostics.AnimationsUnread" />). Near miss: the same objects under distinct
    ///     labels place the actor.
    /// </summary>
    [Fact]
    public void RefusedTable_DrawsTheMapWithoutActors_AndSaysWhy()
    {
        AnimatedObject avik = new("AVIK", [("3dart\\actor.3d", 2)], [new Group(0, 1, [Entry(0, 1)])]);
        var refused = Install(Map([avik, avik], Actor("AVIK", (1024, 0, 0))))
            .Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.DoesNotContain(refused.Nodes, static node => node.Name == "object:3");
        Assert.Contains(refused.Nodes, static node => node.Name == "object:0");
        var warning = Assert.Single(refused.Diagnostics, static d => d.Code == RedguardSceneDiagnostics.AnimationsUnread);
        Assert.Contains("repeats the label 'AVIK'", Text(warning), StringComparison.Ordinal);

        var read = Install(Map([avik, avik with { Label = "COYLE" }], Actor("AVIK", (1024, 0, 0))))
            .Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.Contains(read.Nodes, static node => node.Name == "object:3");
        Assert.DoesNotContain(read.Diagnostics, static d => d.Code == RedguardSceneDiagnostics.AnimationsUnread);
    }

    /// <summary>
    ///     Test 17 (design review D10): an actor row whose object has no rest frame (no RAGR group 0) and one whose rest
    ///     frame names a frame its loose file does not hold (frame 5 of 2: the RAAN count says 6) are not placed; the first
    ///     keeps its reason on its objects row and the diagnostic counts both. Near miss: a row naming no mesh whose label
    ///     owns no RAAN entry is a plain nonmesh object, not an actor.
    /// </summary>
    [Fact]
    public void ActorRowsWithoutADrawableRestFrame_AreReported_NotPlaced()
    {
        AnimatedObject noGroup = new("AVIK", [("3dart\\actor.3d", 2)], [new Group(1, 1, [Entry(0, 0)])]);
        AnimatedObject pastFile = new("COYLE", [("3dart\\actor.3d", 6)], [new Group(0, 1, [Entry(0, 5)])]);
        var document = Install(Map([noGroup, pastFile], Actor("AVIK", (1024, 0, 0)), Actor("COYLE", (2048, 0, 0)),
                Actor("MARKER", (0, 0, 0))))
            .Read(cancellationToken: TestContext.Current.CancellationToken).Document;

        Assert.DoesNotContain(document.Nodes, static node => node.Name is "object:3" or "object:4" or "object:5");
        var objects = Rows(document, RedguardSceneNativeState.ObjectsKind).Single().GetProperty("rows");
        Assert.Contains("no RAGR group 0", objects[3].GetProperty("restFrameReason").GetString(), StringComparison.Ordinal);
        Assert.Equal(5, objects[4].GetProperty("restFrame").GetProperty("frame").GetInt32());
        Assert.False(objects[5].TryGetProperty("restFrame", out _));
        Assert.False(objects[5].TryGetProperty("restFrameReason", out _));
        var diagnostic = Assert.Single(document.Diagnostics,
            static d => d.Code == RedguardSceneDiagnostics.ActorRestFrames);
        Assert.StartsWith("0 actor row(s) drawn", Text(diagnostic), StringComparison.Ordinal);
        Assert.Contains("2 row(s) without a drawn rest frame", Text(diagnostic), StringComparison.Ordinal);
    }

    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static int? MeshOf(ModelDocument document, string identity)
    {
        var placement = Assert.Single(document.Nodes, node => node.Name == identity);
        return document.Nodes[Assert.Single(placement.Children)].MeshIndex;
    }

    private static Dictionary<string, JsonElement> MeshRows(ModelDocument document)
    {
        return Rows(document, RedguardSceneNativeState.MeshesKind).SelectMany(static part =>
                part.GetProperty("rows").EnumerateArray())
            .ToDictionary(static row => row.GetProperty("name").GetString()!, StringComparer.Ordinal);
    }

    private static List<JsonElement> Rows(ModelDocument document, string kind)
    {
        return document.NativeStates.Where(row => row.Kind == kind)
            .Select(static row => JsonDocument.Parse(row.PayloadJson).RootElement.Clone()).ToList();
    }
}
