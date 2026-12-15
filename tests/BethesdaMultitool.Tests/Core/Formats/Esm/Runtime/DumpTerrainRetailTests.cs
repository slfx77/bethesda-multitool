using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Runtime;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the heights of every cell whose terrain a New Vegas memory dump holds, against
///     the vertex arrays read outside the app (terrain.py in TestOutput/matrix-plan-20261116/DUMP-TERRAIN/oracle,
///     December 15, 2026).
/// </summary>
/// <remarks>
///     The outside reader finds no vertex off the 33 x 33 grid in the 742 cells of the 25 dumps that hold any, and the
///     height extents the game keeps beside the vertices reach the cell's lowest and highest vertex. A steep cell is
///     not damage: Jacobstown's 0x000DAF10 is a flat valley floor with a ridge 2,336 units above it in one corner.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DumpTerrainRetailTests
{
    /// <summary>Every cell with terrain in memory, at the game's own heights.</summary>
    /// <param name="dump">The dump's file name under Sample/MemoryDumps.</param>
    /// <param name="cells">The cells with terrain in memory.</param>
    /// <param name="digest">The start of the SHA-256 over their form ids and heights.</param>
    /// <param name="steepCell">A cell the reader used to lose heights of.</param>
    /// <param name="lowest">Its lowest height.</param>
    /// <param name="highest">Its highest height.</param>
    [Theory]
    [InlineData("Jacobstown.dmp", 25, "8e8e85820a957332", 0x000DAF10u, 11_896f, 14_232f)]
    [InlineData("Fallout_Release_Beta.xex27.dmp", 36, "34176ce87bc00c33", 0x000DDF43u, 7_344f, 9_976f)]
    [InlineData("Fallout_Release_Beta.xex24.dmp", 25, "122bcc05d7504753", 0x00084339u, 6_288f, 8_280f)]
    [InlineData("Fallout_Release_Beta.xex4.dmp", 36, "a093b5766ea64ca7", 0x000DAD89u, 4_136f, 6_072f)]
    public async Task TheTerrainOfADump_IsWhatTheGameHeld(string dump, int cells, string digest, uint steepCell,
        float lowest, float highest)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));
        var loaded = await RealAssetEsmCache.LoadAsync(path!, TestContext.Current.CancellationToken);

        var found = loaded.Records.Cells.Where(static cell => cell.RuntimeTerrainMesh is not null)
            .OrderBy(static cell => cell.FormId).ToList();
        Assert.Equal(cells, found.Count);
        Assert.All(found, static cell => Assert.Equal(100f, cell.RuntimeTerrainMesh!.DiagnoseQuality()
            .SourceCoveragePercent));

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = new byte[4];
        foreach (var cell in found)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, cell.FormId);
            hash.AppendData(bytes);
            foreach (var height in Heights(cell))
            {
                BinaryPrimitives.WriteSingleBigEndian(bytes, height);
                hash.AppendData(bytes);
            }
        }

        Assert.Equal(digest, Convert.ToHexStringLower(hash.GetHashAndReset())[..16]);
        var steep = Heights(Assert.Single(found, cell => cell.FormId == steepCell)).ToList();
        Assert.Equal((lowest, highest), (steep.Min(), steep.Max()));
    }

    private static IEnumerable<float> Heights(CellRecord cell)
    {
        return cell.Heightmap!.CalculateHeights().Cast<float>();
    }
}
