using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The Redguard world adapter's view of actors (RG-3DC): the Inspection's "Rest frame" property (test 20) and the
///     scene pre-check, which counts actor rows (design review D11). Every map is written by
///     <see cref="BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData" />.
/// </summary>
public sealed class RedguardWorldActorTests
{
    /// <summary>
    ///     Test 20: AVIK's row (no mesh) is the actor of AVIK, whose group 0 names flat 2 = avika001 frame 2 of its 3
    ///     frames; the property says so. A row naming a mesh has no property; an actor without group 0 says why. Near miss
    ///     (D10): the text is not frame 0's, nor the first STORED group's frame 1.
    /// </summary>
    [Fact]
    public void RestFrameProperty_NamesTheStemFrameAndCount()
    {
        AnimatedObject avik = new("AVIK", [("3dart\\avika001.3d", 3)],
            [new Group(1, 1, [Entry(0, 1)]), new Group(0, 1, [Entry(3, 0), Entry(0, 2)])]);
        AnimatedObject rat = new("RAT", [("3dart\\rat.3d", 2)], [new Group(1, 1, [Entry(0, 0)])]);
        var map = RedguardRgmFile.Parse(Rgm([avik, rat], ("MPOB", Objects(("AVIK", "", false), ("AVIK", "DOOR.3D", true),
            ("RAT", "", false)))), "ACTORS.RGM");

        var property = RedguardWorldInspection.RestFrameProperty(map.Animations, map.Placements[0]);
        Assert.NotNull(property);
        Assert.Equal("Rest frame", property.Value.Key);
        Assert.Equal("avika001 frame 2 of 3 (RAGR group 0's first frame entry)", property.Value.Value);
        Assert.DoesNotContain("frame 0 ", property.Value.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("frame 1 ", property.Value.Value, StringComparison.Ordinal);

        Assert.Null(RedguardWorldInspection.RestFrameProperty(map.Animations, map.Placements[1]));
        var none = RedguardWorldInspection.RestFrameProperty(map.Animations, map.Placements[2]);
        Assert.NotNull(none);
        Assert.StartsWith("none: ", none.Value.Value, StringComparison.Ordinal);
        Assert.Contains("no RAGR group 0", none.Value.Value, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Design review D11: a map whose only placements are actor rows is offered (its archive present); the base
    ///     pre-check, which counted only rows naming a mesh, declined it. Near miss: the same map with its actor's group 0
    ///     removed places nothing and is declined; without its ROB an actor-only map says the archive is missing.
    /// </summary>
    [Fact]
    public void FindSceneReason_CountsActorRows()
    {
        AnimatedObject avik = new("AVIK", [("3dart\\avika001.3d", 3)], [new Group(0, 1, [Entry(0, 2)])]);
        var actorOnly = RedguardRgmFile.Parse(Rgm([avik], ("MPOB", Objects(("AVIK", "", false)))), "ACTORS.RGM");
        var plan = RedguardSceneCompanionPlan.WithoutRegistry("ACTORS.RGM");

        Assert.Null(RedguardWorldMapSummary.FindSceneReason(actorOnly, plan, archive: true, terrain: false));
        Assert.Contains("is missing", RedguardWorldMapSummary.FindSceneReason(actorOnly, plan, archive: false,
            terrain: false), StringComparison.Ordinal);

        AnimatedObject noGroup = avik with { Groups = [new Group(1, 1, [Entry(0, 2)])] };
        var nothing = RedguardRgmFile.Parse(Rgm([noGroup], ("MPOB", Objects(("AVIK", "", false)))), "ACTORS.RGM");
        Assert.Equal("the map places no mesh, flat or terrain",
            RedguardWorldMapSummary.FindSceneReason(nothing, plan, archive: true, terrain: false));
    }

    /// <summary>MPOB rows (66 bytes: type +4, object name +6, mesh name +15, has-mesh +24).</summary>
    private static byte[] Objects(params (string Name, string Mesh, bool HasMesh)[] rows)
    {
        var payload = new byte[4 + 66 * rows.Length];
        BinaryPrimitives.WriteInt32LittleEndian(payload, rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(4 + 66 * i, 66);
            BinaryPrimitives.WriteUInt16LittleEndian(row[4..], 1);
            Encoding.ASCII.GetBytes(rows[i].Name).CopyTo(row[6..]);
            Encoding.ASCII.GetBytes(rows[i].Mesh).CopyTo(row[15..]);
            BinaryPrimitives.WriteUInt16LittleEndian(row[24..], rows[i].HasMesh ? (ushort)1 : (ushort)0);
        }

        return payload;
    }
}
