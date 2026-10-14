using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using BosActors = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneActorFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of the placed actors (BoS level plan, slice S9b) on <see cref="BosLevelSceneActorFixture" />: an
///     actor's skinned mesh composes in its bind pose (the stored vertices / 16, every bone at identity) at the V-OBJ
///     matrix world = p + s Rz(2 pi (a + 0x4000) / 65536) (v / 16) with its rivals, two actors of one mesh share one
///     document, a record without a mesh and one too short for the fields stay markers, and the rows, diagnostics and
///     census describe the actors. Since slice S9c the fixture's 816-byte records hold no animation set (their set count
///     is 0, so the walk ends at +0x218, not at 816): their rest pose is refused and they are drawn in the bind pose as a
///     stated fallback (<see cref="BosLevelScenePosedActorTests" /> covers the posed actors).
/// </summary>
public sealed class BosLevelSceneActorTests
{
    private const float Tolerance = 1e-4f;

    /// <summary>
    ///     The skinned actor (angle 0x1800, record scale 0.0 so 1, jitter 0.05, at (300, 400, 20)) turns by 0x5800, 123.75
    ///     degrees: model (2, 0, 0) lands at (298.888860, 401.662939, 20), (0, -3, 40) at (302.494409, 401.666711, 60) and
    ///     (2, -3, 40) at (301.383268, 403.329650, 60). The document holds the four stored positions / 16 exactly, the
    ///     two-bone vertex 2 included: the bind pose moves no vertex by its weights. Its model -y, the engine's heading,
    ///     turns to (cos a, sin a) = (0.831470, 0.555570). Its texture binds: slot 1's UV (16, 32) reads (0.0625, 0.125).
    ///     The scaled actor (angle -0x4000, scale 2, at (-60, 10, 0)) places the same mesh at (-56, 10, 0) and
    ///     (-60, 4, 80). ⛔ Controls on the same vertex (0, -3, 40), each more than 1 unit away: the sign-flipped angle
    ///     (-a + 0x4000) puts it at (302.494409, 398.333289, 60), the angle without the quarter turn at (301.666711,
    ///     397.505591, 60), the jitter applied (s 1.05) at z 62, and the stored scale read raw (0.0) at (300, 400, 20); the
    ///     flipped heading would be (0.831470, -0.555570).
    /// </summary>
    [Fact]
    public void AnActorPlacement_ComposesItsBindPoseAtTheObjectMatrix()
    {
        var document = Read(BosActors.Files()).Document;

        var raider = Placed(document, BosActors.Raider);
        AssertNear(new Vector3(300f, 400f, 20f), raider(Vector3.Zero));
        AssertNear(new Vector3(298.888860f, 401.662939f, 20f), raider(new Vector3(2f, 0f, 0f)));
        AssertNear(new Vector3(302.494409f, 401.666711f, 60f), raider(new Vector3(0f, -3f, 40f)));
        AssertNear(new Vector3(301.383268f, 403.329650f, 60f), raider(new Vector3(2f, -3f, 40f)));
        Assert.Equal(
            [new Vector3(0f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(0f, -3f, 40f), new Vector3(2f, -3f, 40f)],
            Positions(document, BosActors.Raider).Distinct().OrderBy(static p => p.Z).ThenBy(static p => p.X));
        AssertNear(new Vector3(0.831470f, 0.555570f, 0f), raider(-Vector3.UnitY) - raider(Vector3.Zero));

        var primitive = Assert.Single(document.Meshes[Root(document, BosActors.Raider).MeshIndex!.Value].Primitives);
        Assert.NotNull(document.Materials[primitive.MaterialIndex!.Value].Texture);
        Assert.Equal(new Vector2(0.0625f, 0.125f),
            Assert.Single(primitive.Vertices, static vertex => vertex.Position == new Vector3(2f, 0f, 0f)).TexCoord);

        var big = Placed(document, BosActors.BigRaider);
        AssertNear(new Vector3(-56f, 10f, 0f), big(new Vector3(2f, 0f, 0f)));
        AssertNear(new Vector3(-60f, 4f, 80f), big(new Vector3(0f, -3f, 40f)));
        Assert.Equal(Root(document, BosActors.Raider).MeshIndex, Root(document, BosActors.BigRaider).MeshIndex);

        // ⛔ Rivals: the sign flip, no quarter turn, the jitter applied and the stored scale read raw.
        var head = raider(new Vector3(0f, -3f, 40f));
        var position = new Vector3(300f, 400f, 20f);
        var model = new Vector3(0f, -3f, 40f);
        Assert.True(Vector3.Distance(head, Rival(-BosActors.RaiderAngle + 0x4000, 1f, position, model)) > 1f);
        Assert.True(Vector3.Distance(head, Rival(BosActors.RaiderAngle, 1f, position, model)) > 1f);
        Assert.True(Vector3.Distance(head, Rival(BosActors.RaiderAngle + 0x4000, 1f + BosActors.RaiderJitter, position,
            model)) > 1f);
        Assert.True(Vector3.Distance(head, Rival(BosActors.RaiderAngle + 0x4000, 0f, position, model)) > 1f);
        var flipped = Rival(-BosActors.RaiderAngle + 0x4000, 1f, Vector3.Zero, -Vector3.UnitY);
        AssertNear(new Vector3(0.831470f, -0.555570f, 0f), flipped);
    }

    /// <summary>
    ///     The actor whose record names no mesh (+0x30 = 0) draws nothing: no <c>object:5</c> node, the objects row says
    ///     Meshless, the summary counts it, the refused-placement diagnostic does not name it, and its marker stays.
    ///     Control: the skinned actor's placement 4 is composed.
    /// </summary>
    [Fact]
    public void AnActorRecordWithoutAMesh_StaysAMarker()
    {
        var document = Read(BosActors.Files()).Document;

        Assert.DoesNotContain(document.Nodes, static node => node.Name == "object:5");
        Assert.NotNull(Node(document, "placement:5"));
        Assert.Equal("Meshless", ObjectRow(document, BosActors.Ghost)[5]!.GetValue<string>());
        Assert.Contains("1 placement(s) of records whose +0x30 mesh tag is 0",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Objects), StringComparison.Ordinal);
        Assert.DoesNotContain("placement 5 ", Diagnostic(document, BosLevelSceneObjectDiagnostics.Refused),
            StringComparison.Ordinal);
        Assert.NotNull(Node(document, "object:4"));
    }

    /// <summary>
    ///     The S4 fixture's class-0 record is 24 bytes, shorter than the 56 the actor fields need (the texture tag ends at
    ///     <c>+0x38</c>): its placement is not drawn, the refused-placement diagnostic names it with the reason, and its
    ///     marker stays. Control: the 816-byte actor records are placed.
    /// </summary>
    [Fact]
    public void AClass0RecordTooShortForTheFields_IsRefusedAndStaysAMarker()
    {
        var document = Read(BosActors.Files()).Document;

        Assert.Equal("RecordTooShort", ObjectRow(document, BosActors.ShortActor)[5]!.GetValue<string>());
        Assert.Contains("placement 2 (test_actor): record 1 is 24 bytes, shorter than the 56 the object fields need",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Refused), StringComparison.Ordinal);
        Assert.DoesNotContain(document.Nodes, static node => node.Name == "object:2");
        Assert.NotNull(Node(document, "placement:2"));
        Assert.Equal("Placed", ObjectRow(document, BosActors.Raider)[5]!.GetValue<string>());
        Assert.Equal("Placed", ObjectRow(document, BosActors.BigRaider)[5]!.GetValue<string>());
    }

    /// <summary>
    ///     The rows, diagnostics and census: 16 nodes (the S4 document's 9, three more marker nodes for placements 4 to 6,
    ///     and a helper and a root per placed actor); the objects row lists the 4 class-0 placements (the skinned actor's
    ///     flags and jitter as stored), the documents row the 1 pair; the summary counts class 0 among the placed classes
    ///     and no marker-only class; the actors diagnostic counts both placed actors as bind-pose fallbacks (S9c: their
    ///     records hold no set) and names the pose rule, the 2 skeleton flags and the 1 jitter; the fallback diagnostic gives
    ///     the walk's reason;
    ///     the scale and classes diagnostics count the actors; the census types the placed actor records and the mesh and
    ///     texture sections and keeps the meshless and the short record native; the metadata declares the pose rule.
    /// </summary>
    [Fact]
    public void RowsDiagnosticsAndCensus_DescribeTheActors()
    {
        var result = Read(BosActors.Files());
        var document = result.Document;

        Assert.Equal(16, document.Nodes.Count);
        var objects = Row(document, BosLevelSceneObjectNativeState.ObjectsKind);
        Assert.Equal(4, objects["total"]!.GetValue<int>());
        Assert.Empty(objects["markerClasses"]!.AsObject());
        var raider = ObjectRow(document, BosActors.Raider);
        Assert.Equal(0, raider[2]!.GetValue<int>());
        Assert.Equal("0x0000000000000206", raider[14]!.GetValue<string>());
        Assert.Equal(BosActors.RaiderJitter, raider[13]!.GetValue<float>());
        Assert.Single(Row(document, BosLevelSceneObjectNativeState.DocumentsKind)["documents"]!.AsArray());

        Assert.StartsWith("2 of 4 placements of class 0, 1, 2, 3 and 13 records placed (class 0 2) through 1 object " +
                          "document(s) of 2 kept triangles and 4 vertices",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Objects), StringComparison.Ordinal);
        Assert.EndsWith("record placements that stay markers only: none",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Objects), StringComparison.Ordinal);
        var actors = Diagnostic(document, BosLevelSceneObjectDiagnostics.Actors);
        Assert.StartsWith("2 of 4 actor placement(s) (class 0) drawn through 1 document(s) of 2 kept triangles: 0 posed " +
                          "at frame 0 of their rest animation", actors, StringComparison.Ordinal);
        Assert.Contains("2 in the bind pose as a fallback", actors, StringComparison.Ordinal);
        Assert.Contains("placement 4 (test_raider): the record's animation sets do not read: the walk of 0 set(s) and " +
                        "the three tables ends at 536, not at the record's end 816",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.ActorPoseFallback), StringComparison.Ordinal);
        Assert.Contains("2 carry the skeleton flag 0x200", actors, StringComparison.Ordinal);
        Assert.Contains("1 carry a scale jitter", actors, StringComparison.Ordinal);
        Assert.Contains(BosLevelSceneFormat.ActorPoseRuleId, actors, StringComparison.Ordinal);
        Assert.Contains("2 x1", Diagnostic(document, BosLevelSceneObjectDiagnostics.Scale), StringComparison.Ordinal);
        Assert.StartsWith("2 placement(s) of class 0, 2, 3 and 13 records are placed by the class-1 rule",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Classes), StringComparison.Ordinal);

        var coverage = result.Coverage;
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("record:2").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("record:4").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, coverage.GetClassification("record:3").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, coverage.GetClassification("record:1").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification(
            string.Create(CultureInfo.InvariantCulture, $"object-mesh:0x{BosActors.RaiderMeshTag:X8}")).Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification(
            string.Create(CultureInfo.InvariantCulture, $"object-texture:0x{BosActors.RaiderTextureTag:X8}")).Kind);
        Assert.Contains(BosLevelSceneFormat.Metadata.AdmissionRules,
            static rule => rule.Id == BosLevelSceneFormat.ActorPoseRuleId);
    }

    /// <summary>The composed transform of placement <paramref name="index" />'s object document, as a position mapper.</summary>
    private static Func<Vector3, Vector3> Placed(ModelDocument document, int index)
    {
        var matrix = World(document, RootIndex(document, index));
        return position => Vector3.Transform(position, matrix);
    }

    /// <summary>The object document root under placement <paramref name="index" />'s helper node.</summary>
    private static SceneNode Root(ModelDocument document, int index)
    {
        return document.Nodes[RootIndex(document, index)];
    }

    /// <summary>The node index of the object document root under placement <paramref name="index" />'s helper node.</summary>
    private static int RootIndex(ModelDocument document, int index)
    {
        var helper = Node(document, "object:" + index.ToString(CultureInfo.InvariantCulture));
        return Assert.Single(helper.Children);
    }

    /// <summary>The model positions of placement <paramref name="index" />'s mesh.</summary>
    private static List<Vector3> Positions(ModelDocument document, int index)
    {
        return document.Meshes[Root(document, index).MeshIndex!.Value].Primitives
            .SelectMany(static primitive => primitive.Vertices).Select(static vertex => vertex.Position).ToList();
    }

    /// <summary>A rival reading's world position: p + s Rz(2 pi units / 65536) v, written out here, not the production code.</summary>
    private static Vector3 Rival(int units, float scale, Vector3 position, Vector3 model)
    {
        var phi = 2.0 * Math.PI * units / 65536.0;
        var (sin, cos) = Math.SinCos(phi);
        return new Vector3((float)(position.X + scale * (cos * model.X - sin * model.Y)),
            (float)(position.Y + scale * (sin * model.X + cos * model.Y)), position.Z + scale * model.Z);
    }

    /// <summary>The objects row entry of placement <paramref name="index" />.</summary>
    private static JsonArray ObjectRow(ModelDocument document, int index)
    {
        return Row(document, BosLevelSceneObjectNativeState.ObjectsKind)["objects"]!.AsArray()
            .Select(static entry => entry!.AsArray())
            .Single(entry => entry[0]!.GetValue<int>() == index);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }
}
