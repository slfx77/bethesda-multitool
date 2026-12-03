using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.AI;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

public sealed class VerifiedFalloutRecordLabelsTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3, "0000020030000000", "0x30 (0x10 cleared on load)")]
    [InlineData(BethesdaGame.Fallout3, "0000020020101010", "0x20")]
    [InlineData(BethesdaGame.FalloutNewVegas, "0000020030000000", "0x30")]
    public void Armor_general_flags_keep_the_stored_byte(BethesdaGame game, string payload, string expected)
    {
        var bmdt = Convert.FromHexString(payload);
        var typed = RecordDetailBuilders.BuildArmor(new ArmorRecord { GeneralFlags = bmdt[4] },
            FormIdResolver.Empty, game);
        var profiled = new ArmorProfile().Build(1, null, null, Decode(game, "ARMO", "BMDT", bmdt, false),
            game, FormIdResolver.Empty, null);

        Assert.Equal(expected, Row(typed, "General Flags"));
        Assert.Equal(expected, Row(profiled, "General Flags"));
    }

    [Theory]
    [InlineData("021000100E6B000004000000", false, null, "0x0004 (Near Reference, Remain Near Reference to Guard)")]
    [InlineData("0210101D0E00000006000000", false, null, "0x0006 (Linked Ref, Remain Near Reference to Guard)")]
    [InlineData("001280000E49F6013B008F06", false, "0x01F6 (Avoid Radiation)",
        "0x003B (Linked Ref, Remain Near Guard Location, 0x0001, 0x0008, 0x0010, 0x0020)")]
    [InlineData("000000000E00000000000400", false, null, "0x0000 (Near Reference, Remain Near Guard Location)")]
    [InlineData("003008080F00000100001A14", false, "0x0100 (Avoid Radiation)", null)]
    [InlineData("000000000E000001", false, "0x0100 (Avoid Radiation)", null)]
    [InlineData("000000000E0000000400", false, null, null)]
    [InlineData("000000000E0000000400FF", false, null, null)]
    [InlineData("000000000E00000004000000AB", false, null, null)]
    [InlineData("000000000E0001CD", false, "0xCD01", null)]
    [InlineData("000000000E00010004CD0000", false, null, "0xCD04")]
    [InlineData("000000000E0001000004ABCD", true, "0x0100 (Avoid Radiation)",
        "0x0004 (Near Reference, Remain Near Reference to Guard)")]
    public void New_Vegas_Pack_reads_the_words_from_their_own_offsets(
        string payload, bool bigEndian, string? interrupt, string? guard)
    {
        const BethesdaGame game = BethesdaGame.FalloutNewVegas;
        var bytes = Convert.FromHexString(payload);
        var data = AiRecordHandler.ParsePackageData(bytes, bigEndian);
        var typed = RecordDetailBuilders.BuildPackage(new PackageRecord { Data = data }, FormIdResolver.Empty,
            ConditionDisplayContext.ForResolver(FormIdResolver.Empty, game));
        var profiled = new PackageProfile().Build(1, null, null, Decode(game, "PACK", "PKDT", bytes, bigEndian),
            game, FormIdResolver.Empty, null);

        foreach (var model in new[] { typed, profiled })
        {
            Assert.Equal(interrupt, Row(model, "Interrupt flags"));
            Assert.Equal(guard, Row(model, "Guard flags"));
            if (interrupt == "0xCD01" || guard == "0xCD04")
            {
                var label = interrupt == "0xCD01" ? "Interrupt flags" : "Guard flags";
                Assert.True(model.Sections.SelectMany(s => s.Entries).Single(e => e.Label == label).IsAdvanced);
            }
        }
    }

    [Fact]
    public void Fallout_3_guard_does_not_inherit_the_New_Vegas_editor_bindings()
    {
        const BethesdaGame game = BethesdaGame.Fallout3;
        var bytes = Convert.FromHexString("000000000E00000104000000");
        var model = new PackageProfile().Build(1, null, null, Decode(game, "PACK", "PKDT", bytes, false),
            game, FormIdResolver.Empty, null);
        Assert.Null(Row(model, "Guard flags"));
        Assert.Null(Row(model, "Interrupt flags"));
    }

    [Fact]
    public void Typed_guard_requires_a_detected_game_and_survives_rebasing()
    {
        var bytes = Convert.FromHexString("000000000E00000104000000");
        var package = new PackageRecord { FormId = 0x01012345, Data = AiRecordHandler.ParsePackageData(bytes, false) };
        Assert.True(RecordDetailPresenter.TryBuildForRecord(package, null, FormIdResolver.Empty, out var assumed));
        Assert.Null(Row(assumed!, "Guard flags"));
        Assert.Null(Row(assumed!, "Interrupt flags"));

        var records = new RecordCollection { Game = BethesdaGame.FalloutNewVegas, Packages = [package] };
        var rebased = RecordCollectionFormIdRebaser.Rebase(records, id => id & 0xFFFFFF);
        var copy = Assert.Single(rebased.Packages);
        Assert.Equal(0x00012345u, copy.FormId);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(copy, rebased, rebased.CreateResolver(), out var model));
        Assert.Equal("0x0004 (Near Reference, Remain Near Reference to Guard)", Row(model!, "Guard flags"));
        Assert.Equal("0x0100 (Avoid Radiation)", Row(model!, "Interrupt flags"));
    }

    private static IReadOnlyList<DecodedNode> Decode(
        BethesdaGame game, string record, string signature, byte[] bytes, bool bigEndian)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)![record],
            [new RawSubrecord(signature, bytes)], bigEndian: bigEndian, game: game);
    }

    private static string? Row(RecordDetailModel model, string label) =>
        model.Sections.SelectMany(s => s.Entries).SingleOrDefault(e => e.Label == label)?.Value;
}
