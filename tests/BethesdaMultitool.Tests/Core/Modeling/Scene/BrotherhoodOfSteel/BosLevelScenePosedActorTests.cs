using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Posed = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelScenePosedActorFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of the posed actors and their held weapons (BoS level plan, slice S9c) on
///     <see cref="BosLevelScenePosedActorFixture" />: frame 0 of the rest animation skinned with the PS2 palette the EE
///     stores, idle 3's slot 55, the bind pose with no channel, the fallbacks, the weapon at object x M_bone x H against its
///     transpose, and the rows, diagnostics and census. Expected positions were computed independently (S9c
///     scratch/scripts/scene_expect.py, in double), never read back from the code under test.
/// </summary>
public sealed class BosLevelScenePosedActorTests
{
    private const float ModelTolerance = 1e-4f;

    private const float WorldTolerance = 1e-3f;

    /// <summary>
    ///     ⚑ The walker rests in Walk (set 0, slot 0) at frame 0, the palette quantized: vertices stored (0, 0, 0) and
    ///     (2, 0, 0) on bone 0 [I | (1, 0, 2)] land at (1, 0, 2) and (3, 0, 2); (0, -3, 40) at 128/255 bone 1 and 127/255
    ///     bone 2 at (895, -125, 10583) / 255 = (3.509804, -0.490196, 41.501961); (2, -3, 40) on bone 2 [I | (1, 0, 1)] at
    ///     (3, -3, 41). In the level (angle 0x1800 at (300, 400, 20)) the last lands at (300.827698, 404.161120, 61). ⛔ The bind
    ///     pose's (0, -3, 40) is not among them.
    /// </summary>
    [Fact]
    public void ARestingActor_IsSkinnedToFrameZeroOfItsRestAnimation()
    {
        var document = Read(Posed.Files()).Document;

        var positions = Positions(document, Posed.Walker);
        AssertContains(positions, new Vector3(1f, 0f, 2f));
        AssertContains(positions, new Vector3(3f, 0f, 2f));
        AssertContains(positions, new Vector3(3.509804f, -0.490196f, 41.501961f));
        AssertContains(positions, new Vector3(3f, -3f, 41f));
        Assert.DoesNotContain(positions, static p => Vector3.Distance(p, new Vector3(0f, -3f, 40f)) < 0.5f);
        AssertNear(new Vector3(300.827698f, 404.161120f, 61f), Placed(document, "object:4")(new Vector3(3f, -3f, 41f)),
            WorldTolerance);

        var row = ObjectRow(document, Posed.Walker);
        Assert.Equal("Posed", Column(row, "pose")!.GetValue<string>());
        Assert.Equal(Hex(Posed.WalkTag), Column(row, "animation")!.GetValue<string>());
        Assert.Equal((0, 0, 0, 0), (Column(row, "stance")!.GetValue<int>(), Column(row, "set")!.GetValue<int>(),
            Column(row, "idle")!.GetValue<int>(), Column(row, "slot")!.GetValue<int>()));
        Assert.Equal("Drawn", Column(row, "weaponOutcome")!.GetValue<string>());
        Assert.False(Column(row, "weaponFromProperty")!.GetValue<bool>());
        Assert.Null(Column(row, "laterWeapons"));
    }

    /// <summary>
    ///     ⚑ "idle=3" rests on slot 55 (Idle: every bone raised 4), so the idler's vertices are the stored ones raised 4:
    ///     (0, 0, 4), (2, 0, 4), (0, -3, 44), (2, -3, 44); drawn unturned at (-60, 10, 0), the first lands at (-60, 10, 4).
    /// </summary>
    [Fact]
    public void IdleThree_RestsOnSlot55()
    {
        var document = Read(Posed.Files()).Document;

        var positions = Positions(document, Posed.Idler);
        foreach (var expected in new[]
                 {
                     new Vector3(0f, 0f, 4f), new Vector3(2f, 0f, 4f), new Vector3(0f, -3f, 44f), new Vector3(2f, -3f, 44f)
                 })
        {
            AssertContains(positions, expected);
        }

        AssertNear(new Vector3(-60f, 10f, 4f), Placed(document, "object:5")(new Vector3(0f, 0f, 4f)), WorldTolerance);
        var row = ObjectRow(document, Posed.Idler);
        Assert.Equal((3, 55), (Column(row, "idle")!.GetValue<int>(), Column(row, "slot")!.GetValue<int>()));
        Assert.Equal(Hex(Posed.IdleTag), Column(row, "animation")!.GetValue<string>());
    }

    /// <summary>
    ///     ⚑ The weapon hangs at object x M_bone x H: the walker's rifle (hardpoint 0: bone 1, the asymmetric frame) puts its
    ///     triangle (0, 0, 0), (2, 0, 0), (0, 3, 1) at (296.674122, 397.777719, 26), (297.785262, 396.114780, 26) and
    ///     (299.168530, 399.444430, 27). ⛔ H's transpose would put (2, 0, 0) at (295.562981, 399.440658, 26), 4 units
    ///     away. The idler's rifle hangs from Idle's bone 1 ([I | (0, 0, 4)]): its (0, 0, 0) at (-58, 13, 8). The lost soldier
    ///     has no channel, so its rifle hangs from the identity bones: (102, -47, 4), (102, -45, 4), (99, -47, 5).
    /// </summary>
    [Fact]
    public void AHeldWeapon_HangsAtTheObjectTimesTheBoneTimesH()
    {
        var document = Read(Posed.Files()).Document;

        var rifle = Placed(document, "weapon:4");
        AssertNear(new Vector3(296.674122f, 397.777719f, 26f), rifle(Vector3.Zero), WorldTolerance);
        AssertNear(new Vector3(297.785262f, 396.114780f, 26f), rifle(new Vector3(2f, 0f, 0f)), WorldTolerance);
        AssertNear(new Vector3(299.168530f, 399.444430f, 27f), rifle(new Vector3(0f, 3f, 1f)), WorldTolerance);
        Assert.True(Vector3.Distance(rifle(new Vector3(2f, 0f, 0f)), new Vector3(295.562981f, 399.440658f, 26f)) > 3.5f);
        AssertNear(new Vector3(-58f, 13f, 8f), Placed(document, "weapon:5")(Vector3.Zero), WorldTolerance);

        var lost = Placed(document, "weapon:6");
        AssertNear(new Vector3(102f, -47f, 4f), lost(Vector3.Zero), WorldTolerance);
        AssertNear(new Vector3(102f, -45f, 4f), lost(new Vector3(2f, 0f, 0f)), WorldTolerance);
        AssertNear(new Vector3(99f, -47f, 5f), lost(new Vector3(0f, 3f, 1f)), WorldTolerance);
        Assert.Equal(Root(document, "weapon:4").MeshIndex, Root(document, "weapon:6").MeshIndex);
    }

    /// <summary>
    ///     ⚑ The lost soldier's slot names a tag in no clump: no channel, the bind pose, as the engine draws it. ⛔ Fallbacks,
    ///     each diagnosed: the pistoleer's stance 5 has no set (bind pose; the pistol names the all-zero hardpoint 1 and is not
    ///     drawn); the small soldier's Small has one bone, so its mesh's bone 1 is past it (bind pose).
    /// </summary>
    [Fact]
    public void TheBindPose_IsDrawnWithNoChannelAndWithEveryFallbackDiagnosed()
    {
        var document = Read(Posed.Files()).Document;

        foreach (var index in new[] { Posed.Lost, Posed.Pistoleer, Posed.Small })
        {
            AssertContains(Positions(document, index), new Vector3(0f, -3f, 40f));
        }

        var lost = ObjectRow(document, Posed.Lost);
        Assert.Equal("NoChannel", Column(lost, "pose")!.GetValue<string>());
        Assert.Contains("is in no resident clump", Column(lost, "poseReason")!.GetValue<string>(), StringComparison.Ordinal);

        var pistoleer = ObjectRow(document, Posed.Pistoleer);
        Assert.Equal("BindPose", Column(pistoleer, "pose")!.GetValue<string>());
        Assert.Equal("stance 5 has no animation set (the record's sets answer 0): the game would read set -1",
            Column(pistoleer, "poseReason")!.GetValue<string>());
        Assert.True(Column(pistoleer, "weaponFromProperty")!.GetValue<bool>());
        Assert.Equal("EmptyHardpoint", Column(pistoleer, "weaponOutcome")!.GetValue<string>());
        Assert.DoesNotContain(document.Nodes, static node => node.Name == "weapon:7");

        var small = ObjectRow(document, Posed.Small);
        Assert.Equal("BindPose", Column(small, "pose")!.GetValue<string>());
        Assert.EndsWith("submesh 0 batch 0 pool vertex 2: an influence names bone 1, past the animation's 1 bones",
            Column(small, "poseReason")!.GetValue<string>(), StringComparison.Ordinal);

        var fallback = Diagnostic(document, BosLevelSceneObjectDiagnostics.ActorPoseFallback);
        Assert.StartsWith("2 actor placement(s) drawn in the bind pose instead of their rest animation's frame 0",
            fallback, StringComparison.Ordinal);
        Assert.Contains("placement 7 (test_soldier): stance 5 has no animation set", fallback, StringComparison.Ordinal);
        Assert.Contains("placement 8 (test_soldier_small): animation 0x", fallback, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The rows, diagnostics and census: 30 nodes (the S4 document's 9, five marker nodes for placements 4 to 8, a
    ///     helper and a root per placed actor, the same per drawn weapon: the walker's, the idler's and the lost soldier's
    ///     rifles); four documents (Walk's, Idle's, the bind pose's, the rifle's; the pistol's is never built); the actors
    ///     diagnostic counts 2 posed (1 on slot 0, 1 on slot 55), 1 with no channel and 2 fallbacks; the weapons
    ///     diagnostic 4 actors spawning 4 weapons, all stance weapons (each soldier record names one weapon and the
    ///     pistoleer's property replaces it), 3 drawn through 1 document, the pistol's EmptyHardpoint with its slot; the
    ///     actor-animations row holds the three records' sets and the four animations asked for
    ///     (Walk, Idle, the lost tag, Small) in first-use order, Walk's palette as the EE's words; the census types Walk and
    ///     Idle and keeps the lost tag and Small native; the metadata declares the three rules.
    /// </summary>
    [Fact]
    public void RowsDiagnosticsAndCensus_DescribeThePosesAndWeapons()
    {
        var result = Read(Posed.Files());
        var document = result.Document;

        Assert.Equal(30, document.Nodes.Count);
        var documents = Row(document, BosLevelSceneObjectNativeState.DocumentsKind)["documents"]!.AsArray();
        Assert.Equal(4, documents.Count);

        var actors = Diagnostic(document, BosLevelSceneObjectDiagnostics.Actors);
        Assert.StartsWith("5 of 6 actor placement(s) (class 0) drawn through 3 document(s) of 6 kept triangles: 2 posed at " +
                          "frame 0 of their rest animation (1 resting on slot 0, 1 on slot 55 for idle=3; 2 animation(s)), " +
                          "1 in the bind pose with no animation channel", actors, StringComparison.Ordinal);
        Assert.Contains("2 in the bind pose as a fallback", actors, StringComparison.Ordinal);
        Assert.Contains("Static frame 0", actors, StringComparison.Ordinal);
        Assert.Contains("animation blending and later AI/script pose changes are not applied.", actors,
            StringComparison.Ordinal);
        var weapons = Diagnostic(document, BosLevelSceneObjectDiagnostics.ActorWeapons);
        Assert.StartsWith("4 placed actor(s) spawn 4 weapon(s) that name a record (4 stance weapon(s), the first each " +
                          "spawns, and 0 later", weapons, StringComparison.Ordinal);
        Assert.Contains("3 drawn (3 stance, 0 later) at the actor's object matrix x M_bone x H through 1 document(s); " +
                        "not drawn by kind: EmptyHardpoint 1; not drawn: placement 7 (test_soldier) slot 0: hardpoint 1",
            weapons, StringComparison.Ordinal);

        var animations = Row(document, BosLevelSceneObjectNativeState.ActorAnimationsKind);
        Assert.Equal(3, animations["records"]!.AsArray().Count);
        var rows = animations["animations"]!.AsArray().Select(static entry => entry!.AsArray()).ToList();
        Assert.Equal([Hex(Posed.WalkTag), Hex(Posed.IdleTag), Hex(Posed.LostTag), Hex(Posed.SmallTag)],
            rows.Select(static entry => entry[0]!.GetValue<string>()));
        var palette = rows[0][14]!.AsArray().Select(static word => word!.GetValue<int>()).ToList();
        Assert.Equal([0, -4096, 0, 192, 4096, 0, 0, 128, 0, 0, 4096, 128], palette.Skip(12).Take(12));
        Assert.Null(rows[2][14]);

        var coverage = result.Coverage;
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification(Animation(Posed.WalkTag)).Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification(Animation(Posed.IdleTag)).Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, coverage.GetClassification(Animation(Posed.LostTag)).Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, coverage.GetClassification(Animation(Posed.SmallTag)).Kind);
        foreach (var rule in new[]
                 {
                     BosLevelSceneFormat.ActorPoseRuleId, BosLevelSceneFormat.ActorPoseAssumedRuleId,
                     BosLevelSceneFormat.ActorWeaponRuleId
                 })
        {
            Assert.Contains(BosLevelSceneFormat.Metadata.AdmissionRules, candidate => candidate.Id == rule);
        }
    }

    private static string Hex(uint tag)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{tag:X8}");
    }

    private static string Animation(uint tag)
    {
        return string.Create(CultureInfo.InvariantCulture, $"object-animation:0x{tag:X8}");
    }

    /// <summary>The composed transform of the document under helper <paramref name="helper" />, as a position mapper.</summary>
    private static Func<Vector3, Vector3> Placed(ModelDocument document, string helper)
    {
        var matrix = World(document, Assert.Single(Node(document, helper).Children));
        return position => Vector3.Transform(position, matrix);
    }

    private static SceneNode Root(ModelDocument document, string helper)
    {
        return document.Nodes[Assert.Single(Node(document, helper).Children)];
    }

    /// <summary>The model positions of placement <paramref name="index" />'s document.</summary>
    private static List<Vector3> Positions(ModelDocument document, int index)
    {
        var root = Root(document, "object:" + index.ToString(CultureInfo.InvariantCulture));
        return document.Meshes[root.MeshIndex!.Value].Primitives.SelectMany(static primitive => primitive.Vertices)
            .Select(static vertex => vertex.Position).Distinct().ToList();
    }

    /// <summary>The objects row entry of placement <paramref name="index" /> with its column names.</summary>
    private static (JsonArray Entry, List<string> Columns) ObjectRow(ModelDocument document, int index)
    {
        var row = Row(document, BosLevelSceneObjectNativeState.ObjectsKind);
        var columns = row["columns"]!.AsArray().Select(static column => column!.GetValue<string>()).ToList();
        var entry = row["objects"]!.AsArray().Select(static item => item!.AsArray())
            .Single(item => item[0]!.GetValue<int>() == index);
        return (entry, columns);
    }

    private static JsonNode? Column((JsonArray Entry, List<string> Columns) row, string name)
    {
        var at = row.Columns.IndexOf(name);
        Assert.True(at >= 0, name);
        return row.Entry[at];
    }

    private static void AssertContains(List<Vector3> positions, Vector3 expected)
    {
        Assert.True(positions.Exists(position => Vector3.Distance(position, expected) <= ModelTolerance),
            $"{expected} is not among {string.Join(", ", positions)}");
    }

    private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance)
    {
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"expected {expected}, got {actual}");
    }
}
