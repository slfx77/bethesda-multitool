using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check of the place a staged Daggerfall save names: the Steam build's dungeon
///     save, the October 1996 demo's six slots and the played save nested in its SAVE3, against an independent
///     reader.
/// </summary>
/// <remarks>
///     The expected places were printed outside the app on December 17, 2026 by
///     <c>TestOutput/matrix-plan-20261116/DF-SAVE-PLACE/oracle/place_oracle.py</c> (written from FALL.EXE 1.07's save
///     loader, not from the C# reader; <c>staged.txt</c> beside it), with the name the other table holds at the same
///     index: a reader that took the wrong table would show it. The nested save's parent holds no ARENA2, so no
///     install names its place.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallSavePlaceRetailTests
{
    private const string Prefix = @"Builds\The Elder Scrolls II - Daggerfall (";

    [Theory]
    [InlineData(@"2026-8-31, Steam - Final)\DF\DAGGER\SAVE0", "Privateer's Hold", "30", "Woodsmith Hall")]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE0", "Betony", "9", null)]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE1", "Betony", "9", null)]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE2", "Betony", "9", null)]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE3", "Betony", "9", null)]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE4", "Betony", "9", null)]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE5", "Betony", "9", null)]
    [InlineData(@"1996-10-21, PC - Demo)\Dag\DAGDEMO\SAVE3\SAVE1", null, "433", null)]
    public void EverySavesPlaceIsTheOneTheIndependentReaderNames(string slot, string? place, string index,
        string? otherTable)
    {
        ArgumentNullException.ThrowIfNull(slot);
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + slot);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + slot));

        var details = ClassicSaveDetails.TryRead(folder!);

        Assert.NotNull(details);
        var location = details.Fields.Where(static field => field.Section == "Location").ToArray();
        Assert.Equal(place, location.SingleOrDefault(static field => field.Name == "Place")?.Value);
        Assert.Equal(index, location.Single(static field => field.Name == "Place index").Value);
        if (otherTable is not null)
        {
            Assert.DoesNotContain(location, field => field.Value == otherTable);
        }
    }
}
