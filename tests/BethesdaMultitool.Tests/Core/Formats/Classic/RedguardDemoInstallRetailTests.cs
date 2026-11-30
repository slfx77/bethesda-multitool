using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) pins of RG-DEMO-DETECT on the staged 1998 Redguard demo: its game folder
///     <c>Game\Common_Files</c> is a Redguard install (its build folder, launcher and Rgfx.exe resolve to it), its
///     3dfx art is the sibling group's <c>Game\3DFX_Art\fxart</c>, and its records and ISLAND's 2D map read as on
///     Steam (the demo's ISLAND.RGM and ISLAND.WLD are byte for byte the Steam build's). Counts measured 2026-11-30
///     by an independent raw reader (TestOutput/matrix-plan-20261116/RG-DEMO-DETECT/tools/measure_demo.py): WORLD.INI
///     worlds 1 and 99, ENGDEMO.RTX 4,866 records (172 voiced), ISLAND's RAHD 268 objects and MPOB 972 placements.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardDemoInstallRetailTests
{
    private const string Build = @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)";

    /// <summary>The RWLD FormIDs of worlds 1 and 99 (domain 0x30 above the world index).</summary>
    private static readonly uint[] DemoWorlds = [0x30000001, 0x30000063];

    /// <summary>The demo's Maps catalog: ISLAND by world 1, then world 99, whose map the demo lacks.</summary>
    private static readonly string[] DemoEntries = ["redguard/map/ISLAND", "redguard/world/99"];

    private static string RequireBuild()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.SampleDirectory(Build);
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Redguard demo"));
        return build;
    }

    /// <summary>
    ///     The game folder is Redguard's install (WORLD.INI beside ENGDEMO.RTX, the database its SYSTEM.INI names), a
    ///     map in it climbs to it, its art group is no install, its 3dfx art is the sibling group's, and the build
    ///     folder, the launcher <c>Game\Common_Files\REDGUARD.EXE</c> and the game program <c>Rgfx.exe</c> at the
    ///     build's root each resolve to Redguard with the game folder as install root (GameSourceResolverRetailTests
    ///     pins only their kind, game and platform). Near misses: the base markers detect nothing; without the build's
    ///     layout row the build folder and Rgfx.exe resolve to no install (no install root); the level loader's old
    ///     default (<c>fxart</c> under the data root) finds no art.
    /// </summary>
    [Fact]
    public void TheDemoIsARedguardInstall_WithItsArtBesideIt()
    {
        var build = RequireBuild();
        var token = TestContext.Current.CancellationToken;
        var game = Path.Combine(build, "Game", "Common_Files");
        var art = Path.Combine(build, "Game", "3DFX_Art");

        Assert.Equal(BethesdaGame.Redguard, ClassicGameLocator.DetectFromDirectory(game)?.Game);
        var map = ClassicGameLocator.DetectRootForFile(Path.Combine(game, "maps", "ISLAND.RGM"));
        Assert.Equal(game, map?.Root, ignoreCase: true);
        Assert.Null(ClassicGameLocator.DetectFromDirectory(art));
        Assert.Equal("ENGDEMO.RTX", RedguardSystemIni.TextDatabaseName(game));
        Assert.Equal(Path.Combine(art, "fxart"), RedguardFxArtDirectory.Find(game), ignoreCase: true);
        Assert.False(Directory.Exists(Path.Combine(game, RedguardFxArtDirectory.DirectoryName)));

        var launcher = Path.Combine(game, "REDGUARD.EXE");
        var program = Path.Combine(build, "Rgfx.exe");
        var byFolder = GameSourceResolver.ResolveFolder(build, token);
        var byLauncher = GameSourceResolver.ResolveExecutable(launcher, ExecutableFormats.Detect(launcher), token);
        var byProgram = GameSourceResolver.ResolveExecutable(program, ExecutableFormats.Detect(program), token);
        foreach (var resolution in new[] { byFolder, byLauncher, byProgram })
        {
            Assert.Equal((GameSourceKind.Install, BethesdaGame.Redguard), (resolution.Kind, resolution.Game));
            Assert.Equal(game, resolution.InstallRoot, ignoreCase: true);
        }
    }

    /// <summary>
    ///     The records Explore lists: RWLD for worlds 1 and 99, one RMAP (ISLAND, with Steam's 268 objects and 972
    ///     placements), 268 ROBJ and 4,866 RTXT from ENGDEMO.RTX, 172 of them voiced, every FormID distinct. Near miss:
    ///     before RG-DEMO-DETECT the load is refused ("not inside a recognizable classic game install").
    /// </summary>
    [Fact]
    public async Task TheDemoRecordsReadAsOnSteam()
    {
        var game = Path.Combine(RequireBuild(), "Game", "Common_Files");

        using var result = await ClassicGameAnalyzer.LoadAsync(game, TestContext.Current.CancellationToken);

        var records = result.Records.GenericRecords;
        Assert.Equal(DemoWorlds, records.Where(static r => r.RecordType == RedguardRecordSource.WorldRecordType)
            .Select(static r => r.FormId).Order());
        var island = Assert.Single(records, static r => r.RecordType == RedguardMapRecordSource.MapRecordType);
        Assert.Equal("ISLAND", island.EditorId);
        Assert.Equal(268, island.Fields["Objects"]);
        Assert.Equal(972, island.Fields["Placements"]);
        Assert.Equal(268, records.Count(static r => r.RecordType == RedguardMapRecordSource.ObjectRecordType));
        var lines = records.Where(static r => r.RecordType == RedguardTextRecordSource.TextRecordType).ToList();
        Assert.Equal((4866, 172), (lines.Count, lines.Count(static r => (bool)r.Fields["Voiced"]!)));
        Assert.Equal(records.Count, records.Select(static r => r.FormId).Distinct().Count());
    }

    /// <summary>
    ///     Explore &gt; Maps: ISLAND (world 1) with its 2D map, and world 99 naming maps\brennans.rgm, which the demo
    ///     does not hold. ISLAND's surface is drawn in diagnostic hues with the stated reason (the demo ships no
    ///     TEXTURE.302, only 3dfx art), and its placements are the Steam install's ISLAND placements marker for marker
    ///     (same categories, positions and labels; the RGM is the same file). Both open as Explore opens them, through
    ///     the detected profile's world adapter. Near miss: before RG-DEMO-DETECT no profile is detected on the demo,
    ///     so no world source opens.
    /// </summary>
    [Fact]
    public async Task TheDemoIslandOpensIn2D_WithSteamsPlacements()
    {
        var game = Path.Combine(RequireBuild(), "Game", "Common_Files");
        var steam = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(steam is null, RealAssetPaths.SkipMessage("Redguard (Steam)"));
        var token = TestContext.Current.CancellationToken;

        await using var demo = ClassicWorldAdapters.TryOpen(ClassicGameLocator.DetectFromDirectory(game), game, 0);
        Assert.NotNull(demo);
        var catalog = await demo.LoadCatalogAsync(token);
        Assert.Equal(DemoEntries, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(@"WORLD.INI world 99 names maps\brennans.rgm, which the install does not hold",
            catalog.Entries[1].UnavailableReason);
        var map = await demo.LoadMapAsync(catalog.Entries[0], token);
        Assert.NotNull(map);
        Assert.StartsWith("Surface texture index (diagnostic hues: the install holds no TEXTURE.302",
            map.Document.Layers[0].Label, StringComparison.Ordinal);

        await using var retail = ClassicWorldAdapters.TryOpen(ClassicGameLocator.DetectFromDirectory(steam), steam, 0);
        Assert.NotNull(retail);
        var retailCatalog = await retail.LoadCatalogAsync(token);
        var retailMap = await retail.LoadMapAsync(
            retailCatalog.Entries.Single(static entry => entry.Id == "redguard/map/ISLAND"), token);
        Assert.NotNull(retailMap);
        Assert.Equal(Placements(retailMap.Document), Placements(map.Document));
    }

    /// <summary>The placements layer's markers as (category, position, label), in layer order.</summary>
    private static List<(int Category, MapPoint Position, string Label)> Placements(MapDocument document)
    {
        var layer = document.Layers.Single(static layer => layer.Id == RedguardWorldMapBuilder.PlacementsLayerId);
        Assert.NotEmpty(layer.Markers);
        return layer.Markers.Select(static marker => (marker.CategoryIndex, marker.Position, marker.Label)).ToList();
    }
}
