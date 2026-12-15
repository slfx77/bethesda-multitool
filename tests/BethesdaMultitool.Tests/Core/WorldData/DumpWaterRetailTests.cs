using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the water the 3D view draws of a New Vegas memory dump, against what the running
///     game held, read outside the app (cells.py in TestOutput/matrix-plan-20261116/DUMP-MAPS/oracle, December 15,
///     2026).
/// </summary>
/// <remarks>
///     An interior has water when its flag is set and it has a level. A loaded exterior cell's flags hold the result of
///     the game's own land test: 0x10 is set with its LAND, and 0x02 stays only where the land goes below the water.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DumpWaterRetailTests
{
    /// <summary>Every interior and every exterior cell with water, at its level, and no other.</summary>
    /// <param name="dump">The dump's file name under Sample/MemoryDumps.</param>
    /// <param name="interiors">The interiors with water.</param>
    /// <param name="interiorDigest">The start of the SHA-256 over their form ids and levels.</param>
    /// <param name="exteriors">The exterior cells with water, and their levels.</param>
    /// <param name="dryCell">A loaded exterior cell whose water the land hides.</param>
    [Theory]
    [InlineData("Jacobstown.dmp", 31, "db8eca25aed558d3", "000DAF09:11850 000DAF0A:11850", 0x000DAF08u)]
    [InlineData("Fallout_Release_Beta.xex21.dmp", 23, "9e407afeb44eb259", "", 0x0010B9AAu)]
    [InlineData("Fallout_Release_Beta.xex42.dmp", 32, "1ed67d384e0fff9b", "", 0x000DADC4u)]
    public async Task TheWaterOfADump_IsWhatTheGameKept(string dump, int interiors, string interiorDigest,
        string exteriors, uint dryCell)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));
        var loaded = await RealAssetEsmCache.LoadAsync(path!, TestContext.Current.CancellationToken);
        var data = WorldMapOverlayBuilder.BuildFromRecords(loaded.Records, path);
        data.IsMemoryDump = true;

        var inside = loaded.Records.Cells.Where(static cell => cell.IsInterior)
            .SelectMany(cell => WorldSpatialIndex.BuildInterior(data, cell).WaterCells)
            .OrderBy(static water => water.Cell.FormId)
            .Select(static water => Hex(water.Cell.FormId) + ":" + Hex(BitConverter.SingleToUInt32Bits(water.Height)))
            .ToList();
        Assert.Equal(interiors, inside.Count);
        Assert.Equal(interiorDigest, Digest(inside));

        var outside = loaded.Records.Worldspaces.SelectMany(world => WorldSpatialIndex.BuildFor3D(data, world.Cells,
                data.WaterCatalog.Get(world.FormId).Height).WaterCells)
            .OrderBy(static water => water.Cell.FormId)
            .Select(static water =>
                string.Create(CultureInfo.InvariantCulture, $"{water.Cell.FormId:X8}:{water.Height:R}"));
        Assert.Equal(exteriors, string.Join(' ', outside));

        var dry = Assert.Single(loaded.Records.Worldspaces.SelectMany(static world => world.Cells),
            cell => cell.FormId == dryCell);
        Assert.NotNull(dry.Heightmap);
        Assert.Equal((0x10u, (float?)float.MaxValue), (dry.Flags, dry.WaterHeight));
    }

    private static string Hex(uint value)
    {
        return value.ToString("X8", CultureInfo.InvariantCulture);
    }

    private static string Digest(IEnumerable<string> lines)
    {
        var text = string.Concat(lines.Select(static line => line + "\n"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }
}
