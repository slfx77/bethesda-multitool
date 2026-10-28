using System.Numerics;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Battlespire.BattlespireEnvironmentTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The world source over the environment install (<see cref="BattlespireEnvironmentTestData.CreateInstall" />): a line
///     that turns on a sky sheet or a water plane declares <see cref="BattlespireEnvironmentBackground" /> as its scene's
///     screen background, its files read through the classic companions (BSI.BSA's first match for <c>SKY1*.BSI</c>, the
///     loose tables in GAMEDATA without regard to case); a line with neither keeps its solid clear (owner call O-5 (a)); a
///     line whose files do not read keeps it and says why; the Inspection panel names what is drawn and the door zones.
/// </summary>
public sealed class BattlespireEnvironmentSceneTests
{
    /// <summary>
    ///     ⚑ SKYLV's own entry draws its first line (3): the sky SKY1X.BSI (the first entry SKY1*.BSI matches, ⛔ not the exact
    ///     name SKY1.BSI) 600 above the feet over +-66,800 and the water at y 300, at 20 frames a second from frame 1; its
    ///     line-7 entry draws the sky alone (line 7 turns no water on: the level's WATR 300 is not read there) over
    ///     +-175,000. DRY (line 1, neither) keeps its solid clear with no reason; MISTY (line 2, haze 333, which the install
    ///     lacks) keeps it and names the missing table. The start stands the eye at y -72, above the water: ⛔ the strict
    ///     test (300 &lt; -72) is false, so the scene opens above water.
    /// </summary>
    [Fact]
    public async Task SkyAndWaterLines_DeclareTheEnvironment_OthersKeepTheirClear()
    {
        using var install = CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var lake = await LoadAsync(source, catalog, "battlespire/level/SKYLV");
        var top = await LoadAsync(source, catalog, BattlespireWorldIds.Row(7));
        var dry = await LoadAsync(source, catalog, "battlespire/level/DRY");
        var misty = await LoadAsync(source, catalog, "battlespire/level/MISTY");

        var lakeBackground = Assert.IsType<BattlespireEnvironmentBackground>(lake.Document.ScreenBackground);
        Assert.Same(lake.Environment, lakeBackground);
        Assert.Null(lake.EnvironmentReason);
        var renderer = lakeBackground.Renderer;
        Assert.Equal(3, renderer.Settings.Line);
        Assert.True(renderer.DrawsSky);
        Assert.True(renderer.DrawsWater);
        Assert.True(renderer.ModelsUnderWater);
        Assert.Empty(renderer.Reasons);
        var sky = renderer.Sky;
        var water = renderer.Water;
        var sheet = renderer.Settings.Sky;
        Assert.NotNull(sky);
        Assert.NotNull(water);
        Assert.NotNull(sheet);
        Assert.Equal("SKY1X.BSI", sky.EntryName);
        Assert.Equal("WATER2.BSI", water.EntryName);
        Assert.Equal(-600, sheet.PlaneOffset);
        Assert.Equal(66_800d, sheet.Size);
        Assert.Equal(LakeWater, renderer.Settings.WaterLevel);
        Assert.Equal(BattlespireEnvironmentClock.FramesPerSecond, lakeBackground.FramesPerSecond);
        Assert.Equal(1, lakeBackground.FirstFrame);
        Assert.Equal(new Vector3(2_560, 18_432, -2_560), lake.Document.StartPose?.Position);
        Assert.False(renderer.IsUnderWater(-72));

        var topBackground = Assert.IsType<BattlespireEnvironmentBackground>(top.Document.ScreenBackground);
        Assert.Equal(7, topBackground.Renderer.Settings.Line);
        Assert.True(topBackground.Renderer.DrawsSky);
        Assert.False(topBackground.Renderer.DrawsWater);
        Assert.Equal(BattlespireWaterPlane.NoWater, topBackground.Renderer.Settings.WaterLevel);
        Assert.Equal(175_000d, topBackground.Renderer.Settings.Sky!.Size);

        Assert.IsType<ClassicSolidScreenBackground>(dry.Document.ScreenBackground);
        Assert.Null(dry.Environment);
        Assert.Null(dry.EnvironmentReason);

        var mistyClear = Assert.IsType<ClassicSolidScreenBackground>(misty.Document.ScreenBackground);
        Assert.Equal(((byte)8, (byte)8, (byte)8), mistyClear.Color);
        Assert.Null(misty.Environment);
        Assert.StartsWith("LEVELS.TXT line 2 turns on a sky sheet or water plane GAME.EXE draws from files this install " +
                          "does not give: the line's haze: the install holds no HAZE.333", misty.EnvironmentReason,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The geometry's Background line is the environment's summary for SKYLV (its clear, the sky by its BSI.BSA entry and
    ///     findfirst pattern, the water at y 300, the under-water state with HAZE.666), the reason and the solid clear for
    ///     MISTY, the clear alone for DRY; SKYLV's Zones line names its door zone record (INSIDE, OBJD 1, IDNB 50, ambient
    ///     1024, water 5000) and states that the view shows the main area. A level with no zone record has no Zones line.
    /// </summary>
    [Fact]
    public async Task Inspection_NamesTheBackground_AndTheDoorZones()
    {
        using var install = CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var (lakeEntry, lake) = await EntryAndSceneAsync(source, catalog, "battlespire/level/SKYLV");
        var (mistyEntry, misty) = await EntryAndSceneAsync(source, catalog, "battlespire/level/MISTY");
        var (dryEntry, dry) = await EntryAndSceneAsync(source, catalog, "battlespire/level/DRY");

        var lakeDetails = Details(lakeEntry, lake);
        var background = Value(lakeDetails, "Background");
        Assert.Equal(lake.Environment!.Renderer.Summary(), background);
        Assert.StartsWith("(8, 8, 8), GAME.EXE's frame clear 0x0421 of LEVELS.TXT line 3 (Lv3, haze 555), with what it " +
                          "draws beyond the level's geometry", background, StringComparison.Ordinal);
        Assert.Contains("; the sky sheet SKY1X.BSI (the first BSI.BSA entry GAME.EXE's findfirst SKY1*.BSI matches; " +
                        "256 x 256, full bright at HTBL row 31) 528 above the eye (600 above the feet)", background,
            StringComparison.Ordinal);
        Assert.Contains("; the water plane WATER2.BSI at y 300 (8 frames of 142 ms, +-66,800 world units)", background,
            StringComparison.Ordinal);
        Assert.Contains("; under water (the eye below y 300): the clear 0x109A, (33, 33, 214), and HAZE.666 (far 1024, " +
                        "start 8)", background, StringComparison.Ordinal);
        Assert.DoesNotContain("Not drawn", background, StringComparison.Ordinal);
        var zones = Value(lakeDetails, "Zones");
        Assert.StartsWith("1 door zone record (a door state: GAME.EXE applies one after its door, sub_1109a:", zones,
            StringComparison.Ordinal);
        Assert.EndsWith("INSIDE (OBJD 1, IDNB 50): ambient 1024, water 5000; this view shows the main area's state", zones,
            StringComparison.Ordinal);

        var mistyDetails = Details(mistyEntry, misty);
        Assert.Equal("the frame clear alone (" + misty.EnvironmentReason + "): " +
                     ClassicSolidScreenBackground.InspectionText(misty.Document.ScreenBackground),
            Value(mistyDetails, "Background"));
        Assert.DoesNotContain(mistyDetails.Properties, static property => property.Key == "Zones");

        var dryDetails = Details(dryEntry, dry);
        Assert.Equal(ClassicSolidScreenBackground.InspectionText(dry.Document.ScreenBackground),
            Value(dryDetails, "Background"));
        Assert.StartsWith("(8, 8, 8), GAME.EXE's frame clear, the x555 word", Value(dryDetails, "Background"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ A level no line reaches names the reached levels' door zone records that lead to it: INSIDE gets SKYLV's record
    ///     (line 3, OBJD 1, IDNB 50, ambient 1024, water 5000) and keeps its own solid clear, unlit; DEEPER, named only by
    ///     INSIDE's sub-level record, gets no such line, and neither does SKYLV, which a line reaches. ⛔ Near miss: counting
    ///     every level's records, which would also give INSIDE DEEPER's (ambient 1536) and DEEPER nothing new.
    /// </summary>
    [Fact]
    public async Task SubLevel_NamesTheReachedRecordsThatLeadToIt()
    {
        using var install = CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var (insideEntry, inside) = await EntryAndSceneAsync(source, catalog, "battlespire/level/INSIDE");
        var (deeperEntry, deeper) = await EntryAndSceneAsync(source, catalog, "battlespire/level/DEEPER");
        var (lakeEntry, lake) = await EntryAndSceneAsync(source, catalog, "battlespire/level/SKYLV");

        var reference = Assert.Single(inside.ZoneReferences);
        Assert.Equal((3, "Lv3", "SKYLV"), (reference.Line, reference.Code, reference.LevelStem));
        Assert.Equal((ZoneName, 1, 50, 1024, ZoneWater), (reference.Record.SubLevel, reference.Record.ObjectOrdinal,
            reference.Record.ObjectId, reference.Record.Ambient, reference.Record.WaterLevel));
        Assert.IsType<ClassicSolidScreenBackground>(inside.Document.ScreenBackground);
        Assert.Null(inside.Light);
        var named = Value(Details(insideEntry, inside), BattlespireWorldInspection.ZoneReferencesProperty);
        Assert.StartsWith("1 door zone record of the levels LEVELS.TXT reaches names this level as the sub-level behind " +
                          "a door (GAME.EXE applies the record there, sub_1109a:", named, StringComparison.Ordinal);
        Assert.Contains("): SKYLV (LEVELS.TXT line 3, Lv3), OBJD 1, IDNB 50: ambient 1024, water 5000; this view shows " +
                        "the level as loaded alone", named, StringComparison.Ordinal);
        Assert.DoesNotContain("ambient 1536", named, StringComparison.Ordinal);

        Assert.Empty(deeper.ZoneReferences);
        Assert.DoesNotContain(Details(deeperEntry, deeper).Properties,
            static property => property.Key == BattlespireWorldInspection.ZoneReferencesProperty);
        Assert.Empty(lake.ZoneReferences);
        Assert.DoesNotContain(Details(lakeEntry, lake).Properties,
            static property => property.Key == BattlespireWorldInspection.ZoneReferencesProperty);
    }

    private static async Task<BattlespireWorldSceneResult> LoadAsync(BattlespireWorldSource source,
        WorldCatalog catalog, string entryId)
    {
        var (_, scene) = await EntryAndSceneAsync(source, catalog, entryId);
        return scene;
    }

    private static async Task<(WorldEntry Entry, BattlespireWorldSceneResult Scene)> EntryAndSceneAsync(
        BattlespireWorldSource source, WorldCatalog catalog, string entryId)
    {
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        var scene = await source.LoadSceneAsync(entry, TestContext.Current.CancellationToken);
        Assert.NotNull(scene);
        return (entry, scene);
    }

    private static MapInspectionDetails Details(WorldEntry entry,
        BattlespireWorldSceneResult scene)
    {
        var details = BattlespireWorldInspection.DescribeSceneElement(entry, scene,
            BattlespireWorldLegend.GeometryElement);
        Assert.NotNull(details);
        return details;
    }

    private static string Value(MapInspectionDetails details, string name)
    {
        return Assert.Single(details.Properties, property => property.Key == name).Value;
    }
}
