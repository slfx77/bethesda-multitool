using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     A Fallout row's When lines (F12-DIALOGUE-GUI section 3, FalloutResponseWhen): one line per guard, outermost
///     first, the else side's words included, no truth; the short form of an and / or is its first term; a computed
///     condition is in script terms and never named in a row's short line.
/// </summary>
public sealed class FalloutResponseWhenTests
{
    private static readonly string[] GuardsOfTheThenRow = ["Gender is male", "Intelligence < 4"];

    [Fact]
    public void EachGuardIsALineAndTheElseSideKeepsItsWords()
    {
        // FalloutConversationReaderTests' guard shape: if (Gender is male) { if (Intelligence < 4) { 102 } } else
        // { 103 }. Near miss: the condition's text without its side ("Gender is male" on the else row).
        var conversation = FalloutConversationReaderTests.Converse(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("else").Word(0x80BF).Int(34).Word(0x80CA).Int(0).Word(0x8033).Word(0x802F)
                .Target("inner").Word(0x80BF).Int(4).Word(0x80CA).Int(4).Word(0x8037).Word(0x802F)
                .Reply(102)
                .Label("inner")
                .Target("end").Word(0x8004)
                .Label("else").Reply(103)
                .Label("end").Return()), names: Names());
        var rows = Assert.Single(conversation.Steps).Rows;

        var then = FalloutResponseWhen.Lines(rows[0].Guards, F.Strings);
        var otherwise = Assert.Single(FalloutResponseWhen.Lines(rows[1].Guards, F.Strings));

        Assert.Equal(GuardsOfTheThenRow, then.Select(line => line.Text));
        Assert.All(then, line => Assert.Null(line.Truth));
        Assert.Equal("Gender is not male", otherwise.Text);
        Assert.Null(otherwise.ShortParts);
        Assert.False(otherwise.IsScript);
    }

    [Fact]
    public void AComputedConditionIsNeverNamedInTheShortLine()
    {
        // A row under a computed condition and a phrased one names the phrased one; under the computed condition
        // alone it has no short line. Near miss: the computed line marked phrased is named ("a computed condition").
        var computed = Term("talk_count + 1 > 3", F.Strings.GetString("Dialogue_Fallout_Computed"), 0);
        var phrased = FalloutDialogueTerm.Plain("local 1 is 1");
        var both = new ResponseWhen(FalloutResponseWhen.Lines([Guard(computed, 16), Guard(phrased, 32)], F.Strings),
            null, null, null, null, null);
        var alone = new ResponseWhen(FalloutResponseWhen.Lines([Guard(computed, 16)], F.Strings), null, null, null,
            null, null);
        var counts = ConditionShortForm.Counts([both, alone]);
        var nearMiss = new ResponseWhen([new ConditionLine([new PhrasePart("talk_count + 1 > 3")], null)], null,
            null, null, null, null);

        Assert.True(both.Lines[0].IsScript);
        Assert.Equal("local 1 is 1", ConditionShortForm.For(both, counts, F.Strings)!.Named);
        Assert.Null(ConditionShortForm.For(alone, counts, F.Strings));
        Assert.NotNull(ConditionShortForm.For(nearMiss, ConditionShortForm.Counts([nearMiss]), F.Strings));
    }

    [Fact]
    public void AnAndOrIsShortenedToItsFirstTermAndTheTermsItLeavesOut()
    {
        // Near miss: the short line saying the whole and / or.
        var term = Term("(Gender is male and local 1 is 1 and local 2 is 0)", "Gender is male", 2);

        var line = Assert.Single(FalloutResponseWhen.Lines([Guard(term, 16)], F.Strings));

        Assert.Equal("(Gender is male and local 1 is 1 and local 2 is 0)", line.Text);
        Assert.Equal("Gender is male +2", string.Concat(line.ShortParts!.Select(part => part.Text)));
        Assert.Equal("Gender is male +2", ConditionShortForm.Words(line, F.Strings));
    }

    [Fact]
    public void DescribeReadsAFalloutRowWithoutItsContext()
    {
        // The Dialogue tab's Describe takes a Fallout row's own lines, with no state and no mark, in any context; a
        // record of another game is described as before. Near miss: the row described from its (empty) conditions.
        var view = F.View();
        var row = F.Option(view, "TEST", "Floating.").InfoChain[0].Info;
        var start = F.Step(view, "TEST", "talk_p_proc").InfoChain[0].Info;
        var context = DialogueResponseWhen.CreateContext(new RecordCollection { Game = BethesdaGame.Fallout2 },
            FormIdResolver.Empty, F.Strings);

        var described = DialogueResponseWhen.Describe(row, context);
        var guarded = DialogueResponseWhen.Describe(start with
        {
            Fallout = new FalloutLineDetail
            {
                Script = start.Fallout!.Script,
                Step = start.Fallout.Step,
                Row = start.Fallout.Row with { Guards = [Guard(FalloutDialogueTerm.Plain("local 4 is 0"), 16)] }
            }
        }, context);
        var plain = DialogueResponseWhen.Describe(start with { Fallout = null }, context);

        Assert.Empty(described.Lines);
        Assert.Null(described.Mark);
        Assert.Equal("local 4 is 0", Assert.Single(guarded.Lines).Text);
        Assert.Empty(plain.Lines);
        Assert.Empty(start.Conditions);
    }

    private static FalloutDialogueTerm Term(string text, string shortForm, int extraTerms)
    {
        return new FalloutDialogueTerm(text, shortForm, extraTerms);
    }

    private static FalloutGuardTerm Guard(FalloutDialogueTerm term, int ifOffset)
    {
        return new FalloutGuardTerm([], ifOffset, FalloutScriptGuardSide.Then, 1, term);
    }

    private static FalloutScriptNames Names()
    {
        var latin1 = System.Text.Encoding.Latin1;
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [FalloutScriptNames.StatPath] = latin1.GetBytes("{104}{}{Intelligence}\r\n{134}{}{Gender}"),
            [FalloutScriptNames.EditorPath] = latin1.GetBytes("{645}{}{Male}\r\n{646}{}{Female}")
        };
        return FalloutScriptNames.Read(path => files.GetValueOrDefault(path));
    }
}
