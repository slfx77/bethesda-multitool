using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     RG-DEMO-DETECT through the two readers Explore opens a classic install with, on a synthetic install shaped like
///     the 1998 Redguard demo as the corpus stages it: <c>Game\Common_Files</c> holds WORLD.INI (world 1 names
///     <c>MAPS\TEST.rgm</c>, its terrain and <c>3DART\test.COL</c>; world 99 names <c>maps\brennans.rgm</c>, which the
///     install does not hold, as the demo's names a map it lacks), a SYSTEM.INI naming ENGDEMO.RTX, ENGDEMO.RTX (one
///     line, xtor) and <c>maps\TEST.RGM</c> with <c>TEST.WLD</c>; there is no <c>3dart</c>, and
///     <c>Game\3DFX_Art\fxart</c> sits beside the group. The map and terrain are the world adapter's own fixtures
///     (<see cref="RedguardWorldTestData" />), never a production writer's.
/// </summary>
public sealed class RedguardDemoInstallTests : IDisposable
{
    /// <summary>The demo-shaped registry (see the type remarks).</summary>
    private const string Registry =
        "[world]\r\nstart_world=1\r\nstart_marker=1\r\n" +
        "world_map[1]=MAPS\\TEST.rgm\r\nworld_world[1]=MAPS\\TEST.WLD\r\nworld_palette[1]=3DART\\test.COL\r\n" +
        "world_map[99]=maps\\brennans.rgm\r\nworld_palette[99]=3DART\\test.COL\r\n";

    private static readonly string[] DemoEntries = ["redguard/map/TEST", "redguard/world/99"];

    /// <summary>The RWLD FormIDs of worlds 1 and 99 (domain 0x30 above the world index).</summary>
    private static readonly uint[] DemoWorlds = [0x30000001, 0x30000063];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-rg-demo-install-").FullName;

    private string GameFolder => Path.Combine(_root, "Game", "Common_Files");

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary folder is harmless; the result stands.
        }
    }

    /// <summary>
    ///     The demo-shaped game folder is Redguard's install and its records are synthesized as on Steam: 2 RWLD
    ///     (worlds 1 and 99, the palette 3DART\test.COL stated as not shipped: the demo has no 3dart), 1 RMAP (TEST),
    ///     no ROBJ (the map's object table is empty) and 1 RTXT from ENGDEMO.RTX. Near miss: before RG-DEMO-DETECT the
    ///     folder was nobody's install (the control below).
    /// </summary>
    [Fact]
    public async Task ADemoShapedGameFolder_LoadsItsRecords()
    {
        WriteDemo(database: "ENGDEMO.RTX");

        using var result = await ClassicGameAnalyzer.LoadAsync(GameFolder, TestContext.Current.CancellationToken);

        Assert.Equal(AnalysisFileType.ClassicGameData, result.FileType);
        Assert.Equal(BethesdaGame.Redguard, result.Records.Game);
        var records = result.Records.GenericRecords;
        var worlds = records.Where(static r => r.RecordType == RedguardRecordSource.WorldRecordType).ToList();
        Assert.Equal(DemoWorlds, worlds.Select(static r => r.FormId).Order());
        Assert.All(worlds, static world => Assert.False((bool)world.Fields["PalettePresent"]!));
        var map = Assert.Single(records, static r => r.RecordType == RedguardMapRecordSource.MapRecordType);
        Assert.Equal("TEST", map.EditorId);
        Assert.DoesNotContain(records, static r => r.RecordType == RedguardMapRecordSource.ObjectRecordType);
        var line = Assert.Single(records, static r => r.RecordType == RedguardTextRecordSource.TextRecordType);
        Assert.Equal("xtor", line.Fields["Tag"]);
        Assert.Equal("EXAMINE TORCH", line.Fields["Text"]);
        Assert.Equal(records.Count, records.Select(static r => r.FormId).Distinct().Count());
    }

    /// <summary>
    ///     Control: the same folder with its database renamed ENGDEMO.TXT is nobody's install, as the demo's folder was
    ///     before RG-DEMO-DETECT, so the load is refused with the analyzer's reason.
    /// </summary>
    [Fact]
    public async Task WithoutATextDatabase_TheFolderIsNobodysInstall()
    {
        WriteDemo(database: "ENGDEMO.TXT");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await ClassicGameAnalyzer.LoadAsync(GameFolder, TestContext.Current.CancellationToken));

        Assert.Contains("not inside a recognizable classic game install", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Explore &gt; Maps opens the demo-shaped install through the Redguard world adapter: TEST (world 1) with its
    ///     2D map, world 99 naming a map the install does not hold; TEST's map draws its terrain's surface in
    ///     diagnostic hues with the stated reason (no TEXTURE.302: the demo ships only 3dfx art) and places its rows.
    ///     Near miss: before RG-DEMO-DETECT no profile is detected, so no world source opens.
    /// </summary>
    [Fact]
    public async Task ADemoShapedGameFolder_OpensItsMapIn2D()
    {
        WriteDemo(database: "ENGDEMO.RTX");
        var token = TestContext.Current.CancellationToken;

        var profile = ClassicGameLocator.DetectFromDirectory(GameFolder);
        await using var source = ClassicWorldAdapters.TryOpen(profile, GameFolder, 3);

        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.Equal(DemoEntries, catalog.Entries.Select(static entry => entry.Id));
        var test = catalog.Entries[0];
        Assert.True(test.HasMap2D);
        Assert.Equal(@"WORLD.INI world 99 names maps\brennans.rgm, which the install does not hold",
            catalog.Entries[1].UnavailableReason);

        var map = await source.LoadMapAsync(test, token);

        Assert.NotNull(map);
        var surface = map.Document.Layers[0];
        Assert.Equal(RedguardWorldMapBuilder.SurfaceLayerId, surface.Id);
        Assert.StartsWith("Surface texture index (diagnostic hues: the install holds no TEXTURE.302", surface.Label,
            StringComparison.Ordinal);
        Assert.NotEmpty(map.Document.Layers.Single(static layer =>
            layer.Id == RedguardWorldMapBuilder.PlacementsLayerId).Markers);
    }

    /// <summary>Writes the demo-shaped install (see the type remarks), its text database under a given name.</summary>
    /// <param name="database">The text database's file name.</param>
    private void WriteDemo(string database)
    {
        Write("WORLD.INI", Encoding.ASCII.GetBytes(Registry));
        Write("SYSTEM.INI", Encoding.ASCII.GetBytes("[system]\r\nrtx_filename=ENGDEMO.RTX\r\n"));
        Write(database, RedguardRtxFileTests.Build(("xtor", RedguardRtxFileTests.Payload("EXAMINE TORCH"))));
        Write(Path.Combine("maps", "TEST.RGM"), RedguardWorldTestData.TestMap());
        Write(Path.Combine("maps", "TEST.WLD"), RedguardWorldTestData.Terrain());
        Directory.CreateDirectory(Path.Combine(_root, "Game", "3DFX_Art", "fxart"));
    }

    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(GameFolder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }
}
