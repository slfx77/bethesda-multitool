using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3DialogueFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The CLI twins' plain text (<see cref="Tes3DialogueTextWriter" />) over the Choice fixture, each expected line
///     worked by hand from the format: the Filters section keeps only the stored disposition (every other filter is
///     unset), Identity is left out, the result is indented four spaces, and each choice counts its step's lines.
/// </summary>
public sealed class Tes3DialogueTextWriterTests
{
    private static readonly string[] ExpectedTopic =
    [
        "Topic: murder [Regular Topic] 0x00000010",
        "Definitions: 1",
        "Responses: 4",
        "",
        "[1] INFO 0x00000011 id 1",
        "  Disposition: 0",
        "  Response: Did you find it?",
        "  Result:",
        "    Choice \"Yes\" 1 \"No\" 2",
        "  Choice 1: Yes -> 1 response(s)",
        "  Choice 2: No -> 1 response(s)",
        "",
        "[2] INFO 0x00000012 id 2",
        "  Disposition: 0",
        "  Condition 1: Function Choice = 1  [01500]",
        "  Response: Good.",
        "",
        "[3] INFO 0x00000013 id 3",
        "  Disposition: 0",
        "  Condition 1: Function Choice = 2  [01500]",
        "  Response: Too bad.",
        "",
        "[4] INFO 0x00000014 id 4",
        "  Disposition: 0",
        "  Response: Hello."
    ];

    private static readonly string[] ExpectedTree =
    [
        "Morrowind dialogue: 2 topics, 5 responses, 2 Choice steps",
        "[Regular Topic] background (1 responses)",
        "[Regular Topic] murder (4 responses)",
        "    Choice 1 \"Yes\" -> 1 response(s)",
        "    Choice 2 \"No\" -> 1 response(s)"
    ];

    private static readonly string[] ExpectedSummary = ["  Condition 1: Function Choice = 1  [01500]"];

    /// <summary>Near miss: the steps counted as the whole topic (4 responses each), or Identity rows printed.</summary>
    [Fact]
    public void WriteTopicPrintsEachResponseWithItsConditionsResultAndChoices()
    {
        var context = Tes3DialogueContext.For(ChoiceFixture());

        var lines = Tes3DialogueTextWriter.WriteTopic(context.Dialogue.FindTopic("murder")!, context);

        Assert.Equal(ExpectedTopic, lines);
    }

    /// <summary>
    ///     Near miss: topics in load order instead of by name, or the steps listed under the topic twice.
    /// </summary>
    [Fact]
    public void WriteTreeCountsAndListsTheTopicsByTypeAndName()
    {
        var context = Tes3DialogueContext.For(ChoiceFixture());

        Assert.Equal(ExpectedTree, Tes3DialogueTextWriter.WriteTree(context.Dialogue, null));
        Assert.Equal(ExpectedTree[..2], Tes3DialogueTextWriter.WriteTree(context.Dialogue, 1));
    }

    [Fact]
    public void WriteInfoSummaryKeepsConditionsChoicesAndJournal()
    {
        var context = Tes3DialogueContext.For(ChoiceFixture());
        var line = context.Dialogue.FindInfo(0x00000012)!;

        Assert.Equal(ExpectedSummary, Tes3DialogueTextWriter.WriteInfoSummary(line, context));
    }
}
