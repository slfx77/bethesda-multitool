using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Source pins for a conversation row's first line (App/** is not compiled for net10.0). A row with a speaker
///     shows the number and the speaker on one line and the text under them; a row with no speaker (Daggerfall's quest
///     texts) puts its first text block on the number's line, so no empty line stands above the text (review update
///     141, on the card about a picked line's shading: the number on "the same line the dialog starts"). A follow-up
///     with no speaker draws no empty speaker line either. Near misses: the speaker TextBlock placed whatever its
///     text, which keeps an empty line's height; the first text block always added on a new row.
/// </summary>
public sealed class DialogueRowFirstLineSourceContractTests
{
    [Fact]
    public void A_row_without_a_speaker_starts_its_text_on_the_number_line()
    {
        var builder = SourceContract.ReadAppSource("DialogueConversationBuilder.cs");
        var phase0 = SourceContract.Extract(builder, "private static void FillPhase0(",
            "private static void AddRowBand(");
        SourceContract.AssertOrderIgnoringWhitespace(phase0, "Place(root, number, first, 0);",
            "var hasSpeaker = !string.IsNullOrWhiteSpace(row.Speaker);", "if (hasSpeaker)",
            "Place(root, Speaker(row), first, 1);",
            "AddLines(root, row, opened, textColumn: 1, firstRow: hasSpeaker ? null : first);");

        var lines = SourceContract.Extract(builder, "private static void AddLines(", "private static TextBlock Speaker(");
        SourceContract.AssertOrderIgnoringWhitespace(lines, "var pending = firstRow;",
            "if (pending is { } place)", "Place(root, element, place, textColumn);", "pending = null;",
            "Add(root, element, textColumn);");
        Assert.DoesNotContain("Add(root, text, textColumn);", lines, StringComparison.Ordinal);
        Assert.DoesNotContain("Add(root, note, textColumn);", lines, StringComparison.Ordinal);

        var followUp = SourceContract.Extract(builder, "private static Grid FollowUpBlock(",
            "private static void AddFollowUps(");
        SourceContract.AssertOrderIgnoringWhitespace(followUp, "if (!string.IsNullOrWhiteSpace(row.Speaker))",
            "Add(block, Speaker(row), 0);");
    }
}
