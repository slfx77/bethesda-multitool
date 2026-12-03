using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class VerifiedFalloutRecordLabelsRetailTests
{
    [Fact]
    public async Task Fallout3_armor_retains_the_stored_0x30()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Fallout3();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Fallout3.esm"));
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var armor = records.Armor.Single(a => a.FormId == 0x0008F571);
        Assert.Equal("ArmorTeslaPowerFX", armor.EditorId);
        Assert.Equal(0x30, armor.GeneralFlags);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(armor, records, records.CreateResolver(), out var model));
        Assert.Equal("0x30 (0x10 cleared on load)", Row(model!, "General Flags"));
    }

    [Theory]
    [InlineData(0x0016D553u, "VES02GeckomanWaitForPCPackage", 0x0000, 0x0004,
        null, "0x0004 (Near Reference, Remain Near Reference to Guard)")]
    [InlineData(0x00142DD5u, "VHDMPStageGuardPackage", 0x01F6, 0x003B, "0x01F6 (Avoid Radiation)",
        "0x003B (Linked Ref, Remain Near Guard Location, 0x0001, 0x0008, 0x0010, 0x0020)")]
    [InlineData(0x0017BA2Bu, "VFactionSquadPackageLegionDialogueLeaderToPlayer", 0x0100, 0x0000,
        "0x0100 (Avoid Radiation)", null)]
    public async Task FalloutNV_packages_bind_the_editor_controls_to_the_stored_words(
        uint formId, string editorId, int behaviorWord, int specificWord, string? interrupt, string? guard)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var package = records.Packages.Single(p => p.FormId == formId);
        Assert.Equal(editorId, package.EditorId);
        Assert.NotNull(package.Data);
        Assert.Equal(behaviorWord, package.Data.FalloutBehaviorFlags);
        Assert.Equal(specificWord, package.Data.TypeSpecificFlags);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(package, records, records.CreateResolver(), out var model));
        Assert.Equal(interrupt, Row(model!, "Interrupt flags"));
        Assert.Equal(guard, Row(model!, "Guard flags"));
    }

    private static string? Row(RecordDetailModel model, string label) =>
        model.Sections.SelectMany(s => s.Entries).SingleOrDefault(e => e.Label == label)?.Value;
}
