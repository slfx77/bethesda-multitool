using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The INFO view of a line a later plugin replaced (<see cref="Tes3DialogueRecordViews.BuildInfo" />): it keeps its
///     topic, its own journal label and stored fields, and names the plugin that replaced it, with a link.
/// </summary>
public sealed class Tes3DialogueRecordViewsTests
{
    /// <summary>
    ///     Near misses: no Topic row (the replaced INFO is in no merged chain), the "Disposition" label on a journal
    ///     line, and no "Replaced by" row.
    /// </summary>
    [Fact]
    public void AReplacedJournalLineKeepsItsTopicAndNamesItsReplacement()
    {
        var records = Tes3DialogueFixtures.ReplacedJournalFixture();
        Tes3PluginNames.Register(records, ["Morrowind.esm", "Tribunal.esm"]);
        var original = records.Dialogues.Single(info => info.FormId == 0x00000031);

        var model = Tes3DialogueRecordViews.BuildInfo(original, Tes3DialogueContext.For(records));

        var identity = Entries(model, "Identity");
        var topic = Assert.Single(identity, entry => entry.Label == "Topic");
        Assert.Equal(0x01000030u, topic.LinkedFormId);
        Assert.Equal("MV_DeadTaxman", topic.Value);
        var replaced = Assert.Single(identity, entry => entry.Label == "Replaced by");
        Assert.Equal("Tribunal.esm", replaced.Value);
        Assert.Equal(0x01000031u, replaced.LinkedFormId);
        var filters = Entries(model, "Filters");
        Assert.Equal("20", Assert.Single(filters, entry => entry.Label == "Journal Index").Value);
        Assert.DoesNotContain(filters, entry => entry.Label == "Disposition");
        Assert.Equal("Old.", Assert.Single(Entries(model, "Response")).Value);
    }

    /// <summary>The winner is not replaced, and a collection without registered names says "load index N".</summary>
    [Fact]
    public void TheWinnerHasNoReplacedRowAndAnUnnamedStampIsALoadIndex()
    {
        var records = Tes3DialogueFixtures.ReplacedJournalFixture();
        var context = Tes3DialogueContext.For(records);

        var winner = Tes3DialogueRecordViews.BuildInfo(records.Dialogues.Single(info => info.FormId == 0x01000031),
            context);
        var replaced = Tes3DialogueRecordViews.BuildInfo(records.Dialogues.Single(info => info.FormId == 0x00000031),
            context);

        Assert.DoesNotContain(Entries(winner, "Identity"), entry => entry.Label == "Replaced by");
        Assert.Equal("load index 1",
            Assert.Single(Entries(replaced, "Identity"), entry => entry.Label == "Replaced by").Value);
    }

    /// <summary>
    ///     A topic of 201 responses lists 200 and says the 201st is not listed in a row of its own after the list, so
    ///     the record panel's Responses heading counts 200, the true number listed, and the note stays a row under it.
    ///     Near miss: the note as a 201st item of the list (the heading would say 201).
    /// </summary>
    [Fact]
    public void ResponsesNotListedAreARowAfterTheListNotAnItem()
    {
        const uint topicFormId = 0x00000040;
        var infos = Enumerable.Range(1, Tes3DialogueRecordViews.MaxListedResponses + 1)
            .Select(index => Tes3DialogueFixtures.Info(0x00001000u + (uint)index, topicFormId, new Tes3InfoDetail
            {
                Id = index.ToString(CultureInfo.InvariantCulture),
                PreviousId = index == 1 ? "" : (index - 1).ToString(CultureInfo.InvariantCulture),
                Response = "Line."
            }))
            .ToList();
        var records = new RecordCollection
        {
            IsTes3 = true,
            DialogTopics = [Tes3DialogueFixtures.Topic(topicFormId, "greeting")],
            Dialogues = infos
        };
        var dial = new GenericEsmRecord { FormId = topicFormId, RecordType = "DIAL", EditorId = "greeting" };

        var model = Tes3DialogueRecordViews.BuildTopic(dial, records);

        var responses = Entries(model, "Responses");
        Assert.Equal(2, responses.Count);
        Assert.Equal(RecordDetailEntryKind.List, responses[0].Kind);
        Assert.Equal(Tes3DialogueRecordViews.MaxListedResponses, responses[0].Items!.Count);
        Assert.Equal(RecordDetailEntryKind.Scalar, responses[1].Kind);
        Assert.Equal(Tes3DialogueRecordViews.NotListedLabel, responses[1].Label);
        Assert.Equal("1 more; open the topic in the Dialogue tab", responses[1].Value);

        var section = Assert.Single(PropertySectionLayout.Build(RecordDetailPropertyAdapter.Convert(model)),
            candidate => candidate.Title == "Responses");
        Assert.Equal(Tes3DialogueRecordViews.MaxListedResponses, section.HeadingList!.SubItems!.Count);
        Assert.Equal(Tes3DialogueRecordViews.NotListedLabel, Assert.Single(section.Rows).Name);
    }

    /// <summary>A topic of exactly 200 responses has no row for responses not listed.</summary>
    [Fact]
    public void AFullyListedTopicHasNoNotListedRow()
    {
        var section = Tes3DialogueRecordViews.ResponsesSection(
            Enumerable.Range(0, Tes3DialogueRecordViews.MaxListedResponses)
                .Select(_ => new RecordDetailListItem { Label = "1. (any speaker)", Value = "Line." })
                .ToList(),
            0);

        var list = Assert.Single(section.Entries);
        Assert.Equal(RecordDetailEntryKind.List, list.Kind);
    }

    private static IReadOnlyList<RecordDetailEntry> Entries(RecordDetailModel model, string title)
    {
        return Assert.Single(model.Sections, section => section.Title == title).Entries;
    }
}
