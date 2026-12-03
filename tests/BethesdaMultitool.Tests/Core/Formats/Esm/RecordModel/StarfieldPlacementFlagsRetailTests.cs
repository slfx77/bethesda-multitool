using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldPlacementFlagsRetailTests
{
    [Fact]
    public async Task InstalledLeveledPackInsShowTheirStoredPlacementFlags()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Starfield();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Starfield.esm"));
        Assert.SkipUnless(new FileInfo(esm).Length == 1_457_098_709, "The measured Starfield master is required.");
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        Assert.Equal(BethesdaGame.Starfield, result.Records.Game);

        // Direct GRUP/subrecord measurement: 51 LVLPs, 24 OPDS. The sole set bit is on LVLPI_ResourcesGas.
        var records = result.Records.GenericRecords.Where(record => record.RecordType == "LVLP").ToList();
        Assert.Equal(51, records.Count);
        var placements = new Dictionary<uint, EsmPropertyEntry>();
        foreach (var record in records)
        {
            var fields = DecodedTreePropertyAdapter.Convert(record, record.DecodedTree!, null);
            if (fields.SingleOrDefault(row => row.Name == "Object Palette Defaults") is { } placement)
            {
                placements.Add(record.FormId, Assert.Single(placement.SubItems!, row => row.Name == "Flags"));
            }
        }

        Assert.Equal(24, placements.Count);
        Assert.Equal(23, placements.Values.Count(row => row.CodeText == "0x00"));
        Assert.Equal("Max slope, Inside water height", placements[0x00000B22].CodeMeaning);
        Assert.Equal("0x01", placements[0x002543B3].CodeText);
        Assert.Equal("Conform to slope, Max slope, Inside water height", placements[0x002543B3].CodeMeaning);
    }
}
