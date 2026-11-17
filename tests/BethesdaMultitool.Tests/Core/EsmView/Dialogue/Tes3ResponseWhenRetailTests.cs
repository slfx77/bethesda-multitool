using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI P3-1 on the installed Morrowind.esm (opt-in, RUN_BUCKET_B=1): the rows of "murder of
///     Processus Vitellius" and of "Greeting 5" as the Dialogue tab plans them. The expected values are the design's
///     measurements (design/p3/mw-processus.txt; the review's mw_counts.py: Greeting 5 holds 1,409 INFOs).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3ResponseWhenRetailTests
{
    /// <summary>
    ///     Rows 1 and 2 share their words; row 1's When is its journal condition by the journal's id (MV_DeadTaxman has
    ///     no QSTN entry); row 3 names Foryn Gilnith's dead count. Near miss: no When lines for Morrowind (HEAD), or
    ///     the cap of 25.
    /// </summary>
    [Fact]
    public async Task Processus_rows_read_their_stored_conditions()
    {
        var (plan, _) = await PlanAsync("murder of Processus Vitellius");
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal(20, plan.Rows.Count);
        Assert.Equal(1, plan.Rows[1].SameWordsAs);
        Assert.StartsWith("Journal MV_DeadTaxman is at 40", plan.Rows[0].When.Lines[0].Text, StringComparison.Ordinal);
        Assert.Equal("Journal MV_DeadTaxman is at 100 or later",
            plan.Rows[1].When.Lines[0].Text.Split(':')[0]);
        Assert.Contains(plan.Rows[2].When.Lines, line => line.Text == "Dead count of Foryn Gilnith is above 0");
        Assert.Equal("20 responses", plan.CountText);
        Assert.Equal(strings.GetString("Dialogue_Order_MergedNote") + " " + strings.GetString("Dialogue_Short_Note"),
            plan.InfoNote);

        // P3-MINIMAL B.5: the short lines over the 20 rows; row 4 names "before 85", the line only it holds (its
        // first line, "at 48 or later", is also rows 14's and 19's).
        Assert.Equal("Journal MV_DeadTaxman is at 40", plan.Rows[0].Short?.Text);
        Assert.Equal("Journal MV_DeadTaxman is at 100 or later", plan.Rows[1].Short?.Text);
        Assert.Equal("Dead count of Foryn Gilnith is above 0 and 2 more", plan.Rows[2].Short?.Text);
        Assert.Equal("Journal MV_DeadTaxman is before 85 and 2 more", plan.Rows[3].Short?.Text);
    }

    /// <summary>
    ///     Greeting 5: every one of its 1,409 responses is a row, and the player says nothing there (no line). Near
    ///     miss: the 25-card cap, or "Player: Greeting 5".
    /// </summary>
    [Fact]
    public async Task Greeting_five_has_every_row_and_no_player_line()
    {
        var (plan, topic) = await PlanAsync("Greeting 5");

        Assert.Equal(1_409, plan.Rows.Count);
        Assert.Null(DialogueStepRules.Draw(DialogueStepRules.Picker(topic, null, null), topic,
            topic.InfoChain[0].Info, topic.InfoChain, BethesdaGame.Morrowind));
    }

    private static async Task<(ResponseListPlan Plan, TopicDialogueNode Topic)> PlanAsync(string name)
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        RecordCollection records = result.Records;
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var tes3 = Tes3DialogueContext.For(records);
        var when = DialogueResponseWhen.CreateContext(records, records.CreateResolver(), strings, tes3);
        var topic = tes3.Dialogue.FindTopic(name);
        Assert.NotNull(topic);
        var plan = ResponseRowPlan.Build(topic.InfoChain.Select(node => node.Info).ToList(),
            ResponseOrderSource.MergedLoadOrder, id => tes3.Ids.NameOf(id ?? 0) ?? "",
            info => DialogueResponseWhen.Describe(info, when), null, strings);
        return (plan, topic);
    }
}
