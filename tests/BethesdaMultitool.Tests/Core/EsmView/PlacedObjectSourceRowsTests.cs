using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     The Source rows of a picked map object, as the owner marked them up on December 21: the plugin by its file name with
///     the whole path on hover, the file offset with eight digits, and no row that says nothing.
/// </summary>
public sealed class PlacedObjectSourceRowsTests
{
    private const string Path = @"C:\Games\New Vegas\Data\FalloutNV.esm";

    [Fact]
    public void ARecordInUseShowsItsPluginAndFileOffsetOnly()
    {
        var rows = Rows(Owner(0x0015A796), 0x0015A796);

        Assert.Equal([("Placement Plugin", "FalloutNV.esm", Path), ("Placement File Offset", "0x00EC2D68", null)],
            rows.Select(static row => (row.Name, row.Value, row.ValueTooltip)));
        Assert.All(rows, static row => Assert.Equal("Source", row.Category));
    }

    [Fact]
    public void TheIdInThePluginShowsWhereTheLoadOrderChangesIt()
    {
        Assert.Contains(Rows(Owner(0x0100A796), 0x0500A796),
            static row => row is { Name: "Placement ID in Plugin", Value: "0x0100A796" });
    }

    [Fact]
    public void ADeletedRecordSaysSo_AndARecordNoPluginHoldsShowsNothing()
    {
        Assert.Contains(Rows(Owner(1) with { Status = "Deleted" }, 1),
            static row => row is { Name: "Placement State", Value: "Deleted by this plugin" });
        Assert.Empty(Rows(AssetRecordOwner.Unavailable("REFR", 1), 1));
    }

    private static AssetRecordOwner Owner(uint local)
    {
        return AssetRecordOwner.Selected(
            new LoadOrderRecordVersion("FalloutNV.esm", Path, local, local, "REFR", null, 0, 0xEC2D68), null);
    }

    private static List<EsmPropertyEntry> Rows(AssetRecordOwner owner, uint formId)
    {
        var rows = new List<EsmPropertyEntry>();
        PlacedObjectCategoryResolver.AddSourceRows(rows, "Placement", owner, formId);
        return rows;
    }
}
