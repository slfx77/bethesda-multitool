using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.AI;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Default-suite guards for the two FNV parity breaks the opt-in <c>ProfileParityTests</c> reported in
///     Bucket-B cycle 21 (47 DIAL topics and 124 packages of the installed FalloutNV.esm). The typed DIAL
///     builder lists every INFO while the profile capped its list at twenty. The decoder boxes a package
///     union's object-type and unused arms as <c>long</c> and a FormID arm as <c>uint</c>, and the PACK
///     profile read the long arms as zero. Synthetic bytes run through the real decoder and both builders,
///     and every expected row is written out literally.
/// </summary>
public sealed class ProfileParitySyntheticTests
{
    private const uint TopicFormId = 0x0010CCCC;
    private const uint PackageFormId = 0x00ABC123;

    [Fact]
    public void DialogTopicProfile_ListsEveryInfo_AsTheTypedBuilderDoes()
    {
        var topic = new DialogTopicRecord { FormId = TopicFormId };
        var records = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            DialogTopics = [topic],
            Dialogues = Enumerable.Range(1, 25)
                .Select(i => new DialogueRecord { FormId = (uint)i, TopicFormId = TopicFormId })
                .ToList()
        };
        var expected = Enumerable.Range(1, 25).Select(i => $"0x{i:X8}|(no text)|{i:X8}").ToList();

        var typed = RecordDetailBuilders.BuildDialogTopic(topic, records, FormIdResolver.Empty);
        var profiled = new DialogTopicProfile().Build(TopicFormId, null, null, [], BethesdaGame.FalloutNewVegas,
            FormIdResolver.Empty, records);

        Assert.Equal(expected, InfoRows(typed));
        Assert.Equal(expected, InfoRows(profiled));
    }

    [Theory]
    // Object Type: an arm the decoder boxes as long. Retail FNV has 124 PTDT with a nonzero value here.
    [InlineData(2, 18u, 1, "Object Type: 18, count 1")]
    // Linked Reference: an unused arm, also boxed as long. Retail stores zero; a stray value prints raw.
    [InlineData(3, 7u, 0, "Linked Reference: raw 0x00000007, count 0")]
    // Control: a FormID arm, boxed as uint, which the profile read correctly before the fix too.
    [InlineData(0, 0x14u, 750, "Specific Reference: 0x00000014, count 750")]
    public void PackageProfile_ReadsEachTargetArm_AsTheTypedBuilderDoes(int type, uint union, int count, string head)
    {
        var ptdt = new byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(ptdt, type);
        BinaryPrimitives.WriteUInt32LittleEndian(ptdt.AsSpan(4), union);
        BinaryPrimitives.WriteInt32LittleEndian(ptdt.AsSpan(8), count);
        var expected = $"{head}, radius {0f:F1}";

        var typed = RecordDetailBuilders.BuildPackage(
            new PackageRecord { FormId = PackageFormId, Target = AiRecordHandler.ParsePackageTarget(ptdt, false) },
            FormIdResolver.Empty);
        var profiled = new PackageProfile().Build(PackageFormId, null, null, DecodePackage("PTDT", ptdt),
            BethesdaGame.FalloutNewVegas, FormIdResolver.Empty, null);

        Assert.Equal(expected, EntryValue(typed, "Target", "Primary"));
        Assert.Equal(expected, EntryValue(profiled, "Target", "Primary"));
    }

    [Theory]
    // Object Type: boxed as long. No retail FNV PLD2 uses this arm, so only synthetic bytes reach it.
    [InlineData(5, 18u, 512, "Type 5, object type 18, radius 512")]
    // At Package Location: an unused arm boxed as long; a stray value prints raw.
    [InlineData(7, 1u, 0, "Type 7, raw 0x00000001, radius 0")]
    // Control: the In Cell FormID arm, boxed as uint.
    [InlineData(1, 0x0009A285u, 0, "Type 1, 0x0009A285, radius 0")]
    public void PackageProfile_ReadsEachSecondaryLocationArm_AsTheTypedBuilderDoes(
        int type, uint union, int radius, string expected)
    {
        var pld2 = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(pld2, type);
        BinaryPrimitives.WriteUInt32LittleEndian(pld2.AsSpan(4), union);
        BinaryPrimitives.WriteInt32LittleEndian(pld2.AsSpan(8), radius);

        var typed = RecordDetailBuilders.BuildPackage(
            new PackageRecord
            {
                FormId = PackageFormId, Location2 = AiRecordHandler.ParsePackageLocation(pld2, false)
            },
            FormIdResolver.Empty);
        var profiled = new PackageProfile().Build(PackageFormId, null, null, DecodePackage("PLD2", pld2),
            BethesdaGame.FalloutNewVegas, FormIdResolver.Empty, null);

        Assert.Equal(expected, EntryValue(typed, "Location", "Secondary"));
        Assert.Equal(expected, EntryValue(profiled, "Location", "Secondary"));
    }

    private static IReadOnlyList<DecodedNode> DecodePackage(string signature, byte[] data)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.FalloutNewVegas)!["PACK"],
            [new RawSubrecord(signature, data)], game: BethesdaGame.FalloutNewVegas);
    }

    private static List<string> InfoRows(RecordDetailModel model)
    {
        var section = Assert.Single(model.Sections, candidate => candidate.Title == "INFO Records");
        return section.Entries
            .SelectMany(entry => entry.Items ?? [])
            .Select(item => $"{item.Label}|{item.Value}|"
                            + item.LinkedFormId?.ToString("X8", CultureInfo.InvariantCulture))
            .ToList();
    }

    private static string? EntryValue(RecordDetailModel model, string sectionTitle, string label)
    {
        var section = Assert.Single(model.Sections, candidate => candidate.Title == sectionTitle);
        return Assert.Single(section.Entries, entry => entry.Label == label).Value;
    }
}
