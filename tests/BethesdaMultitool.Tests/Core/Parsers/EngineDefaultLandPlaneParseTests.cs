using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Parsers;

/// <summary>
///     CreateLandscape's flat plane end to end: a synthetic New Vegas plugin with one master, written to disk and read as
///     production reads a file (EsmFileAnalyzer, then RecordParser). The analyzer records the plugin's master count, the
///     parse marks every cell a LAND record belongs to (a LAND with DATA alone included, which the LAND extraction never
///     keeps) and lays the plane under the plugin-alone scope (TestOutput/flat-default-land-20261026).
/// </summary>
public sealed class EngineDefaultLandPlaneParseTests : IDisposable
{
    private const uint WorldFormId = 0x000DA726; // the master's world, which the plugin overrides
    private const uint OwnLandCell = 0x01000B00; // (0, 0): a LAND with VHGT
    private const uint OwnDataOnlyLandCell = 0x01000B01; // (1, 0): a LAND with DATA alone
    private const uint OwnLandlessCell = 0x01000B02; // (2, 0)
    private const uint MastersLandlessCell = 0x00000B03; // (3, 0): a master CELL the plugin overrides
    private const uint OwnIslandCell = 0x01000B04; // (6, 0)
    private const uint OwnReferencedCell = 0x01000B05; // (10, 0): one reference

    private readonly List<string> _tempDirectories = [];

    public void Dispose()
    {
        foreach (var directory in _tempDirectories)
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [Fact]
    public async Task APluginParsedAloneLaysThePlaneUnderItsOwnCellsAndEveryLandWithoutHeights()
    {
        // The plugin owns every CELL but one (file index 1); its world has no DNAM, so the plane lies at -2048.0. The LAND
        // with DATA alone holds the plane under it (near miss: no LAND known, so a bare plane only if near enough); the
        // LAND-less cells next to it and the referenced one far away hold the plane; the master's CELL holds none, its
        // LAND may be in the master (near miss: the load-order scope, the control below); the cell four beyond any
        // authored grid is an island.
        var path = WritePlugin();
        var analysis = await EsmFileAnalyzer.AnalyzeAsync(path, null, TestContext.Current.CancellationToken);
        var scan = Assert.IsType<EsmRecordScanResult>(analysis.EsmRecords);
        Assert.Equal(BethesdaGame.FalloutNewVegas, scan.Game);
        Assert.Equal(1, scan.PluginMasterCount);
        Assert.Single(scan.LandRecords); // the DATA-only LAND is not extracted

        var records = Parse(path, analysis.FormIdMap, scan);

        var withHeights = Cell(records, OwnLandCell);
        Assert.True(withHeights.HasLandRecord);
        Assert.Equal(4f, withHeights.Heightmap?.HeightOffset);
        Assert.False(withHeights.Heightmap!.IsEngineDefault);
        var dataOnly = Cell(records, OwnDataOnlyLandCell);
        Assert.True(dataOnly.HasLandRecord);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, dataOnly.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, Cell(records, OwnLandlessCell).Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, Cell(records, OwnReferencedCell).Heightmap);
        var mastersCell = Cell(records, MastersLandlessCell);
        Assert.False(mastersCell.HasLandRecord);
        Assert.Null(mastersCell.Heightmap);
        Assert.Null(Cell(records, OwnIslandCell).Heightmap);

        // Control: the same parse judged as a load order lays a plane under the master's CELL, two from the DATA-only LAND.
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(records.Worldspaces, records.Game);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, Cell(records, MastersLandlessCell).Heightmap);
        Assert.Null(Cell(records, OwnIslandCell).Heightmap);
    }

    private string WritePlugin()
    {
        var builder = new EsmTestFileBuilder().WithMasters("FalloutNV.esm");
        builder.AddWorldspace(new EsmTestFileBuilder.WorldspaceData
        {
            FormId = WorldFormId,
            EditorId = "WastelandNV",
            ExteriorCells =
            [
                new EsmTestFileBuilder.CellData
                {
                    FormId = OwnLandCell, GridX = 0, GridY = 0,
                    Land = new EsmTestFileBuilder.LandData { FormId = 0x01000C00, HeightOffset = 4f }
                },
                new EsmTestFileBuilder.CellData
                {
                    FormId = OwnDataOnlyLandCell, GridX = 1, GridY = 0,
                    Land = new EsmTestFileBuilder.LandData { FormId = 0x01000C01 }
                },
                new EsmTestFileBuilder.CellData { FormId = OwnLandlessCell, GridX = 2, GridY = 0 },
                new EsmTestFileBuilder.CellData { FormId = MastersLandlessCell, GridX = 3, GridY = 0 },
                new EsmTestFileBuilder.CellData { FormId = OwnIslandCell, GridX = 6, GridY = 0 },
                new EsmTestFileBuilder.CellData
                {
                    FormId = OwnReferencedCell, GridX = 10, GridY = 0,
                    TemporaryRefs =
                    [
                        new EsmTestFileBuilder.PlacedRefData
                        {
                            RecordType = "REFR", FormId = 0x01000D05, BaseFormId = 0x00001000,
                            X = 10 * 4096f + 100f, Y = 100f
                        }
                    ]
                }
            ]
        });

        var directory = Path.Combine(Path.GetTempPath(), "flat-default-land-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _tempDirectories.Add(directory);
        var filePath = Path.Combine(directory, "FlatPlane.esp");
        File.WriteAllBytes(filePath, builder.Build());
        return filePath;
    }

    private static RecordCollection Parse(string path, Dictionary<uint, string> formIdMap, EsmRecordScanResult scan)
    {
        var length = new FileInfo(path).Length;
        using var mmf = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        using var accessor = mmf.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
        return new RecordParser(scan, formIdMap, accessor, length).ParseAll();
    }

    private static CellRecord Cell(RecordCollection records, uint formId)
    {
        return Assert.Single(records.Cells, cell => cell.FormId == formId);
    }

    private static void AssertPlane(LandHeightmapOrigin origin, LandHeightmap? heightmap)
    {
        var plane = Assert.IsType<LandHeightmap>(heightmap);
        Assert.Equal(origin, plane.Origin);
        Assert.Equal(-256f, plane.HeightOffset);
        Assert.DoesNotContain(plane.HeightDeltas, static delta => delta != 0);
    }
}
