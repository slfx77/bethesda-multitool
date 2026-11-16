using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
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

    private static IReadOnlyList<RecordDetailEntry> Entries(RecordDetailModel model, string title)
    {
        return Assert.Single(model.Sections, section => section.Title == title).Entries;
    }
}
