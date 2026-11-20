using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Localization;
using Xunit;
using static BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules.NewVegasWalkOrderTests;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     NV-ORDER keeps today's ROW order: the owner's ruling of November 17, 2026 (rows are read in story order, a later
///     package, DIALOGUE-STORY-ORDER) means the walk order New Vegas TESTS responses in is data only. A New Vegas topic
///     of three responses stays in stored order through DialogueInfoOrder (the tree's chain, which the Dialogue tab
///     plans its rows from; `dialogue topic` orders by the same InfoIndex key) and ResponseRowPlan numbers them so,
///     although its walk order differs. Near miss: the rows in the walk order (B's response first). It calls the same
///     two methods the tree builder and the tab call, so it catches nothing in this package (which changes neither):
///     it guards the NEXT package, which decides the reading order.
/// </summary>
public sealed class NewVegasRowOrderTests
{
    private const uint QuestA = 0x00200001;
    private const uint QuestB = 0x00200002;

    [Fact]
    public void A_New_Vegas_topic_keeps_its_stored_row_order()
    {
        var a = Info(0x10, QuestA) with { Responses = [new DialogueResponse { Text = "A first." }] };
        var b = Info(0x11, QuestB) with { Responses = [new DialogueResponse { Text = "B second." }] };
        var c = Info(0x12, QuestA) with { Responses = [new DialogueResponse { Text = "A third." }] };
        var chain = new List<DialogueRecord> { a, b, c };

        DialogueInfoOrder.Sort(chain);
        var plan = ResponseRowPlan.Build(chain, ResponseOrderSource.StoredPlugin,
            id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"), _ => ResponseWhen.None, null,
            ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")));

        Assert.Equal(new[] { a.FormId, b.FormId, c.FormId }, plan.Rows.Select(row => row.InfoFormId));
        Assert.Equal("A first.", plan.Rows[0].LineText);
        // The control: the game's walk tests B's group (priority 20) first, so a walk-ordered list would differ.
        var walk = Walk(DialTopic([QuestA, QuestB]), [a, b, c], Quests((QuestA, 10), (QuestB, 20)));
        Assert.Equal(new[] { b.FormId, a.FormId, c.FormId }, Ids(walk));
    }
}
