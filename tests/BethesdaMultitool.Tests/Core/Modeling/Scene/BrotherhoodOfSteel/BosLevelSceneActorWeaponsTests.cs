using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Dual = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneActorWeaponsFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of <see cref="BosLevelSceneFormat.ActorWeaponRuleId" /> (bmt.bos.level.actor-weapon/3; the RE
///     TestOutput/bos-weapons-re-20261014 and its binding verification) on <see cref="BosLevelSceneActorWeaponsFixture" />:
///     every weapon an actor spawns is drawn on the hardpoint its own mesh names, the stance weapon first and with the
///     identity <c>weapon:&lt;placement&gt;</c>, a later one as <c>weapon:&lt;placement&gt;:&lt;slot&gt;</c>; a
///     <c>weapon=</c> value that names no record spawns nothing while later slots still spawn, and the first spawned
///     weapon sets the stance; the rows and the diagnostic list every weapon. Expected positions are worked out in each
///     summary from the fixture (object x M_bone x H with the S9c palettes: Walk's bone 1 [Rz(90) | (3, 2, 2)], bone 2
///     [I | (1, 0, 1)]; Idle's every bone [I | (0, 0, 4)]; both actors unturned), never read back from the code under
///     test.
/// </summary>
public sealed class BosLevelSceneActorWeaponsTests
{
    private const float ModelTolerance = 1e-4f;

    private const float WorldTolerance = 1e-3f;

    /// <summary>
    ///     ⚑ The gunslinger (placement 4, posed by Walk, at (10, 20, 30)) holds both pistols. The right one (slot 0, the
    ///     stance weapon, as weapon:4) hangs from entry 0, Walk's bone 1: H maps (0, 0, 0), (2, 0, 0), (0, 3, 1) to
    ///     (2, 3, 4), (2, 5, 4), (-1, 3, 5), the bone to (0, 4, 6), (-2, 4, 6), (0, 1, 7), so the triangle lands at
    ///     (10, 24, 36), (8, 24, 36), (10, 21, 37). The left one (slot 1, as weapon:4:1) hangs from entry 1, which its own
    ///     mesh's +0x13 names, Walk's bone 2: H maps them to (-2, -3, 4), (-2, -5, 4), (1, -3, 5), so they land at
    ///     (9, 17, 35), (9, 15, 35), (12, 17, 36). The claw (slot 2) has no mesh and no node. ⛔ Near misses: drawing only
    ///     the first weapon (the rival R1) leaves no weapon:4:1; the left pistol on the stance weapon's entry 0 would put
    ///     its (0, 0, 0) at (10, 24, 36); entry 1 transposed would put its (2, 0, 0) at (9, 19, 35).
    /// </summary>
    [Fact]
    public void EverySpawnedWeapon_HangsFromTheEntryItsOwnMeshNames()
    {
        var document = Read(Dual.Files()).Document;

        var right = Placed(document, "weapon:4");
        AssertNear(new Vector3(10f, 24f, 36f), right(Vector3.Zero), WorldTolerance);
        AssertNear(new Vector3(8f, 24f, 36f), right(new Vector3(2f, 0f, 0f)), WorldTolerance);
        AssertNear(new Vector3(10f, 21f, 37f), right(new Vector3(0f, 3f, 1f)), WorldTolerance);

        var left = Placed(document, "weapon:4:1");
        AssertNear(new Vector3(9f, 17f, 35f), left(Vector3.Zero), WorldTolerance);
        AssertNear(new Vector3(9f, 15f, 35f), left(new Vector3(2f, 0f, 0f)), WorldTolerance);
        AssertNear(new Vector3(12f, 17f, 36f), left(new Vector3(0f, 3f, 1f)), WorldTolerance);
        Assert.True(Vector3.Distance(left(Vector3.Zero), new Vector3(10f, 24f, 36f)) > 5f);
        Assert.True(Vector3.Distance(left(new Vector3(2f, 0f, 0f)), new Vector3(9f, 19f, 35f)) > 3.5f);

        Assert.NotEqual(Root(document, "weapon:4").MeshIndex, Root(document, "weapon:4:1").MeshIndex);
        Assert.DoesNotContain(document.Nodes, static node => node.Name is "weapon:4:0" or "weapon:4:2");
    }

    /// <summary>
    ///     ⚑ Placement 5's "weapon=test_nothing" names no record, so slot 0 spawns nothing and slots 1 and 2 still spawn
    ///     from the record: the left pistol is the first spawned weapon, its stance 3 maps to set 1, and the actor rests in
    ///     Idle, its vertices the stored ones raised 4: (0, 0, 4), (2, 0, 4), (0, -3, 44), (2, -3, 44). The left pistol is
    ///     the stance weapon, so it is weapon:5 (not weapon:5:1), on entry 1, Idle's bone 2: (0, 0, 0), (2, 0, 0),
    ///     (0, 3, 1) land at (-42, 47, 8), (-42, 45, 8), (-39, 47, 9). ⛔ Near miss: a present property that names nothing
    ///     falling back to the record would spawn the right pistol in slot 0 (stance 0, set 0, Walk): the actor's
    ///     (0, 0, 0) at (1, 0, 2) and weapon:5 on entry 0 at (-40, 54, 6).
    /// </summary>
    [Fact]
    public void APropertyNamingNoRecord_SpawnsNothing_AndTheFirstSpawnedWeaponSetsTheStance()
    {
        var document = Read(Dual.Files()).Document;

        var positions = Positions(document, Dual.Lefty);
        foreach (var expected in new[]
                 {
                     new Vector3(0f, 0f, 4f), new Vector3(2f, 0f, 4f), new Vector3(0f, -3f, 44f), new Vector3(2f, -3f, 44f)
                 })
        {
            AssertContains(positions, expected);
        }

        Assert.DoesNotContain(positions, static p => Vector3.Distance(p, new Vector3(1f, 0f, 2f)) < 0.5f);

        var held = Placed(document, "weapon:5");
        AssertNear(new Vector3(-42f, 47f, 8f), held(Vector3.Zero), WorldTolerance);
        AssertNear(new Vector3(-42f, 45f, 8f), held(new Vector3(2f, 0f, 0f)), WorldTolerance);
        AssertNear(new Vector3(-39f, 47f, 9f), held(new Vector3(0f, 3f, 1f)), WorldTolerance);
        Assert.True(Vector3.Distance(held(Vector3.Zero), new Vector3(-40f, 54f, 6f)) > 5f);
        Assert.DoesNotContain(document.Nodes, static node => node.Name is "weapon:5:1" or "weapon:5:2");

        var row = ObjectRow(document, Dual.Lefty);
        Assert.Equal((3, 1, 0), (Column(row, "stance")!.GetValue<int>(), Column(row, "set")!.GetValue<int>(),
            Column(row, "slot")!.GetValue<int>()));
        Assert.Equal((1, Hex(Dual.LeftKey), false, "Drawn", 1, 2),
            (Column(row, "weaponSlot")!.GetValue<int>(), Column(row, "weapon")!.GetValue<string>(),
                Column(row, "weaponFromProperty")!.GetValue<bool>(), Column(row, "weaponOutcome")!.GetValue<string>(),
                Column(row, "hardpoint")!.GetValue<int>(), Column(row, "hardpointBone")!.GetValue<int>()));
    }

    /// <summary>
    ///     The rows and the diagnostic list every weapon: placement 4's weapon columns hold the right pistol (slot 0,
    ///     Drawn, hardpoint 0, bone 1, the node weapon:4) and its laterWeapons the left pistol (slot 1, Drawn, hardpoint 1,
    ///     bone 2, the node weapon:4:1) and the claw (slot 2, Meshless, no node, its reason); placement 5's laterWeapons
    ///     holds the claw alone. The diagnostic counts 2 actors spawning 5 weapons (2 stance, 3 later), 3 drawn (2
    ///     stance, 1 later) through 2 documents, 2 meshless. The document has 21 nodes (the S4 document's 9, two marker
    ///     nodes, a helper and a root per placed actor and per drawn weapon) and 4 object documents (Walk's, Idle's and
    ///     the two pistols').
    /// </summary>
    [Fact]
    public void RowsAndDiagnostic_ListEveryWeaponOfEachActor()
    {
        var document = Read(Dual.Files()).Document;

        Assert.Equal(21, document.Nodes.Count);
        Assert.Equal(4, Row(document, BosLevelSceneObjectNativeState.DocumentsKind)["documents"]!.AsArray().Count);

        var objects = Row(document, BosLevelSceneObjectNativeState.ObjectsKind);
        var nested = objects["laterWeaponColumns"]!.AsArray().Select(static column => column!.GetValue<string>()).ToList();
        var gunslinger = ObjectRow(document, Dual.Gunslinger);
        Assert.Equal((0, Hex(Dual.RightKey), "Drawn", 0, 1),
            (Column(gunslinger, "weaponSlot")!.GetValue<int>(), Column(gunslinger, "weapon")!.GetValue<string>(),
                Column(gunslinger, "weaponOutcome")!.GetValue<string>(), Column(gunslinger, "hardpoint")!.GetValue<int>(),
                Column(gunslinger, "hardpointBone")!.GetValue<int>()));
        Assert.Equal(NodeIndex(document, "weapon:4"), Column(gunslinger, "weaponNode")!.GetValue<int>());

        var later = Column(gunslinger, "laterWeapons")!.AsArray().Select(static entry => entry!.AsArray()).ToList();
        Assert.Equal(2, later.Count);
        Assert.Equal((1, Hex(Dual.LeftKey), false, "Drawn", 1, 2),
            (Nested(later[0], nested, "weaponSlot")!.GetValue<int>(), Nested(later[0], nested, "weapon")!.GetValue<string>(),
                Nested(later[0], nested, "weaponFromProperty")!.GetValue<bool>(),
                Nested(later[0], nested, "weaponOutcome")!.GetValue<string>(),
                Nested(later[0], nested, "hardpoint")!.GetValue<int>(),
                Nested(later[0], nested, "hardpointBone")!.GetValue<int>()));
        Assert.Equal(NodeIndex(document, "weapon:4:1"), Nested(later[0], nested, "weaponNode")!.GetValue<int>());
        Assert.Null(Nested(later[0], nested, "weaponReason"));
        Assert.Equal((2, Hex(Dual.ClawKey), "Meshless"),
            (Nested(later[1], nested, "weaponSlot")!.GetValue<int>(), Nested(later[1], nested, "weapon")!.GetValue<string>(),
                Nested(later[1], nested, "weaponOutcome")!.GetValue<string>()));
        Assert.Null(Nested(later[1], nested, "weaponNode"));
        Assert.Equal("the weapon record's +0x30 mesh tag is 0: nothing is drawn",
            Nested(later[1], nested, "weaponReason")!.GetValue<string>());

        var lefty = ObjectRow(document, Dual.Lefty);
        Assert.Equal(NodeIndex(document, "weapon:5"), Column(lefty, "weaponNode")!.GetValue<int>());
        var claw = Assert.Single(Column(lefty, "laterWeapons")!.AsArray())!.AsArray();
        Assert.Equal((2, "Meshless"),
            (Nested(claw, nested, "weaponSlot")!.GetValue<int>(), Nested(claw, nested, "weaponOutcome")!.GetValue<string>()));

        var weapons = Diagnostic(document, BosLevelSceneObjectDiagnostics.ActorWeapons);
        Assert.StartsWith("2 placed actor(s) spawn 5 weapon(s) that name a record (2 stance weapon(s), the first each " +
                          "spawns, and 3 later; the game draws every one): 3 drawn (2 stance, 1 later) at the actor's " +
                          "object matrix x M_bone x H through 2 document(s); not drawn by kind: Meshless 2; rule " +
                          BosLevelSceneFormat.ActorWeaponRuleId + ": ", weapons, StringComparison.Ordinal);
    }

    private static string Hex(uint tag)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{tag:X8}");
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
        return Nested(row.Entry, row.Columns, name);
    }

    private static JsonNode? Nested(JsonArray entry, List<string> columns, string name)
    {
        var at = columns.IndexOf(name);
        Assert.True(at >= 0, name);
        return entry[at];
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
