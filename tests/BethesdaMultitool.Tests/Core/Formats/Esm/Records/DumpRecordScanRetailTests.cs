using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Records;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the records the scan finds in New Vegas memory dumps, against a search of the
///     dumps' bytes outside the app (outside.py and outside_types.py in
///     TestOutput/matrix-plan-20261116/DUMP-SCAN/oracle, December 15, 2026).
/// </summary>
/// <remarks>
///     Each of these dumps holds settings or cells inside a torn record: in Fallout_Release_Beta.xex29.dmp a landscape
///     record of 20,374 bytes whose buffer the game had filled again hid 18 game settings. The scan did not look for
///     the other types at all.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DumpRecordScanRetailTests
{
    /// <summary>Every record of a type, torn ones included.</summary>
    /// <param name="dump">The dump's file name under Sample/MemoryDumps.</param>
    /// <param name="type">The record type.</param>
    /// <param name="copies">The records, every copy counted.</param>
    /// <param name="ids">Their form ids.</param>
    /// <param name="digest">The start of the SHA-256 over the form ids in order, one line each.</param>
    [Theory]
    [InlineData("Fallout_Release_Beta.xex29.dmp", "GMST", 588, 588, "cc7e71b1b890b368")]
    [InlineData("Fallout_Release_Beta.xex29.dmp", "CELL", 27, 26, "6e3a4eefe9899a35")]
    [InlineData("Jacobstown.dmp", "GMST", 1176, 588, "cc7e71b1b890b368")]
    [InlineData("Fallout_Release_Beta.xex27.dmp", "GMST", 588, 588, "cc7e71b1b890b368")]
    [InlineData("Fallout_Release_Beta.xex27.dmp", "CELL", 26, 25, "7b5c564f41a64f3e")]
    [InlineData("Fallout_Release_Beta.xex5.dmp", "GMST", 584, 584, "d734016f45af026a")]
    [InlineData("Fallout_Release_Beta.xex5.dmp", "CELL", 197, 196, "1ef87e50f2f09c07")]
    [InlineData("Fallout_Release_Beta.xex29.dmp", "TXST", 128, 128, "228f252fa76b6986")]
    [InlineData("Fallout_Release_Beta.xex29.dmp", "LGTM", 24, 24, "7b33a7babb52eca5")]
    [InlineData("Fallout_Release_Beta.xex29.dmp", "RGDL", 37, 37, "65f8b8e0b1ca7584")]
    [InlineData("Fallout_Release_Beta.xex16.dmp", "ECZN", 136, 136, "65de6edc8322b80a")]
    [InlineData("Fallout_Release_Beta.xex16.dmp", "ARMA", 20, 20, "85047c53185ea67d")]
    public async Task TheScanOfADump_FindsEveryRecordOfAType(string dump, string type, int copies, int ids,
        string digest)
    {
        var found = (await Records(dump)).Where(record => record.RecordType == type).ToList();

        Assert.Equal(copies, found.Count);
        var formIds = found.Select(static record => record.FormId).Distinct().Order().ToList();
        Assert.Equal(ids, formIds.Count);
        var lines = string.Concat(formIds.Select(static id => $"{id:X8}\n"));
        Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(lines)))[..16]);
    }

    /// <summary>Bytes whose flags ask for a compressed record where no zlib stream follows are no record.</summary>
    [Fact]
    public async Task TheEndOfAnEditorId_IsNoRecord()
    {
        // The end of the editor id "FollowersCharonShotgunENCH" and other memory behind it: listed for 32 of the dumps.
        var records = await Records("Fallout_Release_Beta.xex29.dmp");

        Assert.DoesNotContain(records, static record => record.FormId == 0xB6000000);
        Assert.Contains(records, static record => record is { RecordType: "LAND", IsCompressed: true });
    }

    private static async Task<List<DetectedMainRecord>> Records(string dump)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));
        var loaded = await RealAssetEsmCache.LoadAsync(path!, TestContext.Current.CancellationToken);
        return loaded.RawResult!.EsmRecords!.MainRecords;
    }
}
