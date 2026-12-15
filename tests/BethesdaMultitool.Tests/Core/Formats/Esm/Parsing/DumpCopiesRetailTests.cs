using System.Collections;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): New Vegas memory dumps that hold records more than once, each listed once with
///     the fields of a whole copy, read outside the app (cells.py and outside.py in
///     TestOutput/matrix-plan-20261116/DUMP-COPIES/oracle, December 15, 2026).
/// </summary>
/// <remarks>
///     In 27 of the dumps the game had filled the buffer of one or two cell records again: the first copy has its
///     header and another record's bytes, and the whole record lies further on in the plugin file's own pages.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DumpCopiesRetailTests
{
    /// <summary>No list names a record twice, and there are as many settings as GMST form ids in the dump.</summary>
    /// <param name="dump">The dump's file name under Sample/MemoryDumps.</param>
    /// <param name="settings">The game settings, each counted once.</param>
    /// <param name="cell">A cell whose first copy is torn.</param>
    /// <param name="editorId">The editor id in its whole copy.</param>
    /// <param name="x">The column there.</param>
    /// <param name="y">The row there.</param>
    [Theory]
    [InlineData("Fallout_Release_Beta.xex6.dmp", 584, 0x000DDF32u, null, 1, 5)]
    [InlineData("Fallout_Release_Beta.xex24.dmp", 587, 0x000DDF3Au, "BlackMountain", 1, 4)]
    [InlineData("Fallout_Release_Beta.xex39.dmp", 588, 0x000DADB8u, null, -9, 1)]
    [InlineData("Fallout_Release_Beta.xex5.dmp", 584, 0x000E19CDu, "GoodspringsSource", -16, -5)]
    public async Task ADump_ListsEachRecordOnce_FromAWholeCopy(string dump, int settings, uint cell, string? editorId,
        int x, int y)
    {
        var records = await Records(dump);

        Assert.Empty(Repeated(records));
        Assert.Equal(settings, records.GameSettings.Count);
        var found = Assert.Single(records.Cells, candidate => candidate.FormId == cell);
        Assert.Equal(editorId, found.EditorId);
        Assert.Equal((x, y), (found.GridX!.Value, found.GridY!.Value));
        Assert.Equal(0x00113D62u, found.AcousticSpaceFormId);
        Assert.Equal(0x9Fu, found.LightingTemplateInheritanceFlags);
        Assert.Equal(0x02u, found.Flags & 0x02);
    }

    /// <summary>The dump of Jacobstown holds its 588 game settings twice.</summary>
    [Fact]
    public async Task SettingsHeldTwice_AreListedOnce()
    {
        var records = await Records("Jacobstown.dmp");

        Assert.Equal(588, records.GameSettings.Count);
        Assert.Empty(Repeated(records));
    }

    private static List<string> Repeated(RecordCollection records)
    {
        var lists = typeof(RecordCollection).GetProperties()
            .Where(static property => property.GetIndexParameters().Length == 0
                                      && typeof(IList).IsAssignableFrom(property.PropertyType)
                                      && property.PropertyType.IsGenericType
                                      && property.PropertyType.GetGenericArguments()[0].GetProperty(
                                          nameof(CellRecord.FormId))?.PropertyType == typeof(uint))
            .ToList();
        Assert.True(lists.Count > 50, $"Only {lists.Count} lists.");
        return lists.SelectMany(list => ((IList)list.GetValue(records)!).Cast<object>()
            .GroupBy(static row => (uint)row.GetType().GetProperty(nameof(CellRecord.FormId))!.GetValue(row)!)
            .Where(static rows => rows.Count() > 1)
            .Select(rows => $"{list.Name} {rows.Key:X8} x {rows.Count()}")).ToList();
    }

    private static async Task<RecordCollection> Records(string dump)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile(Path.Combine("MemoryDumps", dump));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(dump));
        return (await RealAssetEsmCache.LoadAsync(path!, TestContext.Current.CancellationToken)).Records;
    }
}
