using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class VerifiedRecordEnumRetailTests
{
    [Theory]
    [InlineData(BethesdaGame.Skyrim, "PROJ", 0x0010E737u, "Type", 0x40u, "Arrow")]
    [InlineData(BethesdaGame.Skyrim, "MUST", 0x000B83B2u, "Track Type", 0x23F678C3u, "Palette track")]
    [InlineData(BethesdaGame.Fallout4, "MUST", 0x002409F1u, "Track Type", 0x23F678C3u, "Palette track")]
    [InlineData(BethesdaGame.Starfield, "MUST", 0x000137FAu, "Track Type", 0xA1A9C4D5u, "Silent track")]
    public async Task MasterFieldKeepsItsStoredCodeAndEditorMeaning(BethesdaGame game, string recordType,
        uint formId, string field, uint stored, string meaning)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = game switch
        {
            BethesdaGame.Skyrim => RealAssetPaths.Masters.Skyrim(),
            BethesdaGame.Fallout4 => RealAssetPaths.Masters.Fallout4(),
            BethesdaGame.Starfield => RealAssetPaths.Masters.Starfield(),
            _ => throw new ArgumentOutOfRangeException(nameof(game))
        };
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage($"{game} master"));
        var result = await RealAssetEsmCache.LoadAloneAsync(path, TestContext.Current.CancellationToken);
        var record = Assert.Single(result.Records.GenericRecords, r => r.FormId == formId && r.RecordType == recordType);
        Assert.NotNull(record.DecodedTree);
        Assert.Contains(VerifiedRecordEnumTests.Walk(record.DecodedTree),
            n => n.Label == field && n.RawValue is long raw && raw == stored && n.CodeMeaning == meaning);
    }

    [Fact]
    public async Task Fallout4MasterEffectChainKeepsAllFourClassCodesInOrder()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Fallout4();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Fallout 4 master"));
        var result = await RealAssetEsmCache.LoadAloneAsync(path, TestContext.Current.CancellationToken);
        var record = Assert.Single(result.Records.GenericRecords, r => r.FormId == 0x002479F1u && r.RecordType == "AECH");
        Assert.NotNull(record.DecodedTree);
        var effects = VerifiedRecordEnumTests.Walk(record.DecodedTree).Where(node => node.Signature == "KNAM")
            .Select(node => (Assert.IsType<long>(node.RawValue), node.CodeMeaning)).ToArray();
        (long, string?)[] expected =
        [
            (0xEF575F7F, "State-variable filter"), (0x864804BE, "Overdrive"),
            (0xEF575F7F, "State-variable filter"), (0x18837B4F, "Delay effect")
        ];
        Assert.Equal(expected, effects);
    }
}
