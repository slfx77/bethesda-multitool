using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic.LoadOrder;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class DumpWorldPreviewTests(SampleFileFixture samples, ITestOutputHelper output) : IClassFixture<SampleFileFixture>
{
    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public async Task AddingRetailToXex44PreservesCasinoLayoutAndCapturedTerrain()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.ReleaseDumpXex44 is null || samples.PcFinalEsm is null, "Requires xex44 and PC retail");
        var sources = await SemanticSourceSetBuilder.LoadSourcesAsync([
            new() { FilePath = samples.ReleaseDumpXex44!, FileType = AnalysisFileType.Minidump },
            new() { FilePath = samples.PcFinalEsm!, FileType = AnalysisFileType.EsmFile }
        ]);
        var dump = sources.Sources[0].Records;
        var retail = sources.Sources[1].Records;
        var casino = Assert.Single(dump.Cells, c => string.Equals(c.EditorId, "TOPSCasino", StringComparison.OrdinalIgnoreCase));
        var preview = dump.CreateDumpWorldPreview(retail, false);
        Assert.Equal(dump.Cells.Count, preview.Cells.Count);
        foreach (var (cell, viewed) in dump.Cells.Zip(preview.Cells))
        {
            Assert.Equal(cell.FormId, viewed.FormId);
            Assert.Equal(cell.PlacedObjects.Select(p => (p.FormId, p.BaseFormId, p.X, p.Y, p.Z)),
                viewed.PlacedObjects.Select(p => (p.FormId, p.BaseFormId, p.X, p.Y, p.Z)));
            Assert.Same(cell.Heightmap, viewed.Heightmap);
            Assert.Same(cell.LandVisualData, viewed.LandVisualData);
            Assert.Same(cell.RuntimeTerrainMesh, viewed.RuntimeTerrainMesh);
        }
        var retailCasino = retail.Cells.First(c => c.FormId == casino.FormId);
        var casinoIds = casino.PlacedObjects.Select(p => p.FormId).ToHashSet();
        var retailOnly = retailCasino.PlacedObjects.Count(p => !casinoIds.Contains(p.FormId));
        output.WriteLine($"TOPSCasino has {casino.PlacedObjects.Count} captured placements and {retailOnly} additional retail placements.");
        foreach (var reference in preview.Cells.Single(c => c.FormId == casino.FormId).PlacedObjects.Where(p =>
                     p.ModelPath?.Contains("slot", StringComparison.OrdinalIgnoreCase) == true)
                 .DistinctBy(p => p.ModelPath))
            output.WriteLine($"Slot model {reference.ModelPath}, base {reference.BaseFormId:X8}");
    }
}
