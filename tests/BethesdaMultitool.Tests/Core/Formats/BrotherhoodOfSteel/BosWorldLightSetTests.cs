using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldLightFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The S11 static light set (<see cref="BosWorldLightSet" />, the V-LIGHT verifier's rule 1) on a synthetic level file
///     and placement list: a light placement, an effect whose children are a light, a special name and a missing hash,
///     an expiring light, a radius-0 light, a grouped light, a light outside the grid, LAB_4's start-up hide by callName
///     and DOCKS_1's start-up light standing on the ground. Expected values are written out here.
/// </summary>
public sealed class BosWorldLightSetTests
{
    private static readonly uint LampA = BosNameHash.Compute("lamp_a");
    private static readonly uint LampB = BosNameHash.Compute("lamp_b");
    private static readonly uint Fire = BosNameHash.Compute("fire_fx");
    private static readonly uint Flash = BosNameHash.Compute("flash");
    private static readonly uint Dark = BosNameHash.Compute("dark");
    private static readonly uint Grouped = BosNameHash.Compute("grouped");
    private static readonly uint Orange = BosNameHash.Compute("LIGHT_orange_large");

    private static readonly BosWorldLightDisposition[] OrdinaryDispositions =
    [
        BosWorldLightDisposition.Kept, BosWorldLightDisposition.Kept, BosWorldLightDisposition.Expiring,
        BosWorldLightDisposition.RadiusZero, BosWorldLightDisposition.Group, BosWorldLightDisposition.OutsideGrid
    ];

    /// <summary>
    ///     ⚑ Construction order follows the placements, an effect's children at the EFFECT's position (depth 1): lamp_a at
    ///     (10, 20, 30); lamp_b at fire_fx's (100, 0, 5); then flash (lifetime 0.4: expiring), dark (radius 0), grouped
    ///     (group 1) and lamp_a again at x 5000 (outside the 60 x 60 grid). Kept: the first two. The effect's special child
    ///     (Player1's hash) and missing hash are counted; Player1's own placement constructs nothing.
    ///     ⛔ Control: the effect's child does not stand at its own record's (absent) position, nor at the origin.
    /// </summary>
    [Fact]
    public void Build_ConstructsPlacementsAndEffectChildrenInOrder()
    {
        var set = Build(BosNameHash.Compute("TEST_9a"));

        Assert.Equal(OrdinaryDispositions, set.Lights.Select(static light => light.Disposition));
        Assert.Equal((10f, 20f, 30f), (set.Lights[0].X, set.Lights[0].Y, set.Lights[0].Z));
        var child = set.Lights[1];
        Assert.Equal(LampB, child.RecordKey);
        Assert.Equal((100f, 0f, 5f), (child.X, child.Y, child.Z));
        Assert.Equal(1, child.Origin.Depth);
        Assert.Equal("eLight1", child.Origin.CallName);
        Assert.Equal(2, set.Kept.Count);
        Assert.Equal((1, 1), (set.Specials, set.Misses));
        Assert.Null(set.StartLight);

        // ⛔ Control.
        Assert.NotEqual((0f, 0f, 0f), (child.X, child.Y, child.Z));
    }

    /// <summary>
    ///     ⚑ LAB_4's start-up script hides eLight1..4: under the long name LAB_4 the child light of the eLight1 placement is
    ///     HiddenAtStart and the grid does not hold it.
    ///     ⛔ Control: under another long name it is Kept.
    /// </summary>
    [Fact]
    public void Build_HidesTheLightsLab4sStartScriptHides()
    {
        var set = Build(BosNameHash.Compute("LAB_4"));

        Assert.Equal(BosWorldLightDisposition.HiddenAtStart, set.Lights[1].Disposition);
        Assert.Single(set.Kept);
        Assert.NotNull(set.StartHide);

        // ⛔ Control.
        Assert.Equal(BosWorldLightDisposition.Kept, Build(BosNameHash.Compute("TEST_9a")).Lights[1].Disposition);
    }

    /// <summary>
    ///     ⚑ DOCKS_1's start-up script creates LIGHT_orange_large at (2343, 1254) and the ground height there + 20: with a
    ///     ground of 7 the light stands at z 27, constructed after every placement (registered last, at its cell's head),
    ///     persistent and kept.
    ///     ⛔ Control: another long name constructs no start-up light.
    /// </summary>
    [Fact]
    public void Build_AddsDocks1sStartLightOnTheGround()
    {
        var set = Build(BosNameHash.Compute("DOCKS_1"));

        var start = set.Lights[^1];
        Assert.True(start.Origin.StartScript);
        Assert.Equal(-1, start.Origin.Placement);
        Assert.Equal(Orange, start.RecordKey);
        Assert.Equal((2343f, 1254f, 27f), (start.X, start.Y, start.Z));
        Assert.Equal(BosWorldLightDisposition.Kept, start.Disposition);
        Assert.Equal(7f, set.StartGround);
        Assert.Same(start, set.Kept[^1]);

        // ⛔ Control.
        Assert.DoesNotContain(Build(BosNameHash.Compute("TEST_9a")).Lights, static light => light.Origin.StartScript);
    }

    /// <summary>The set over the synthetic level file and placements, the ground answering 7 everywhere.</summary>
    private static BosWorldLightSet Build(uint levelKey)
    {
        var bytes = BosLevelFixture.DataFile(
            BosLevelFixture.Record(LightRecord(LampA, (10, 20, 30, 0), 50f)),
            BosLevelFixture.Record(EffectRecord(Fire, LampB, BosNameHash.Compute("Player1"), 0xDEADBEEF)),
            BosLevelFixture.Record(LightRecord(LampB, (40, 0, 0, 0), 60f)),
            BosLevelFixture.Record(LightRecord(Flash, (0, 0, 90, 0), 80f, 0.4f)),
            BosLevelFixture.Record(LightRecord(Dark, (9, 9, 9, 0), 0f)),
            BosLevelFixture.Record(LightRecord(Grouped, (9, 9, 9, 0), 40f, group: 1)),
            BosLevelFixture.Record(LightRecord(Orange, (255, 193, 132, 0), 200f)));
        var file = BosDataFile.Parse(bytes, "test.ddf");
        BosLevelSceneFixture.Placement[] entries =
        [
            new("lamp_a", 0, 10f, 20f, 30f, []),
            new("fire_fx", 0, 100f, 0f, 5f, ["callName=eLight1"]),
            new("flash", 0, 0f, 0f, 0f, []),
            new("dark", 0, 0f, 0f, 0f, []),
            new("grouped", 0, 0f, 0f, 0f, []),
            new("lamp_a", 0, 5000f, 0f, 0f, []),
            new("Player1", 0, 1f, 1f, 1f, [])
        ];
        var placements = BosPlacementList.Parse(BosLevelSceneFixture.PlacementList(entries), file, "placements");
        return BosWorldLightSet.Build(file, bytes, placements, levelKey, static (_, _) => 7f);
    }
}
