using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Choice lines of the Steam masters merged as a Data Files folder (Morrowind, Tribunal, Bloodmoon; 31,822
///     merged INFOs), read by Morrowind rule 27 (<see cref="Tes3ChoiceArgument" />). Every count was measured by the
///     package's own helper (TestOutput/matrix-plan-20261116/MW-CHOICE-LINKS/measure/mcl_measure.py, measure.json) and
///     agrees with the second reader's (L2-MW/B-verify/VERIFY.md section 4 and B23): 1,413 result lines start with
///     Choice (case ignored, after leading white space), 161 of them written <c>Choice:</c>; the old reader and this
///     one differ on 163 lines (the 161 and two others). Named lines (INFO ids, measure/named.txt): "something
///     special" (savile imayn) 1676112532884610181, "Stalhrim" (Carnius Magius) 3213517364154376468, "overdue
///     payment" (ienas sarandas) 17770171059525240.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3InfoDetailReaderRetailTests
{
    private static readonly (string Text, int Number)[] SomethingSpecial = [("Let me consider your offer", 3)];
    private static readonly (string Text, int Number)[] Stalhrim = [("Yes, here's one.", 1), ("Nevermind.", 2)];

    private static readonly (string Text, int Number)[] OverduePayment =
    [
        ("Offer a drink of whiskey and a sympathetic ear.", 1),
        ("Threaten to take the merchant's goods by violence.", 6)
    ];

    /// <summary>
    ///     Near misses: a case-sensitive start counts 1,402 (11 lines are cased otherwise); the old token rule reads no
    ///     answer from any of the 161 <c>Choice:</c> lines.
    /// </summary>
    [Fact]
    public async Task EveryChoiceColonLineGivesAnswers()
    {
        var view = await MergedAsync();

        var lines = view.Topics
            .SelectMany(topic => topic.InfoChain)
            .SelectMany(node => (node.Info.Tes3?.ResultText ?? "").Split('\n'))
            .Select(line => line.Replace("\r", "", StringComparison.Ordinal).TrimStart())
            .Where(line => line.StartsWith("choice", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var colon = lines.Where(line => line.StartsWith("choice:", StringComparison.OrdinalIgnoreCase)).ToList();

        Assert.Equal(1_413, lines.Count);
        Assert.Equal(161, colon.Count);
        Assert.All(colon, line => Assert.NotEmpty(Tes3InfoDetailReader.ReadResult(line).Choices));
    }

    /// <summary>
    ///     The three named lines answer exactly as measured. "something special": the "1" glued to a quote is text,
    ///     so only ("Let me consider your offer", 3) (near miss: the old reader's two answers). "Stalhrim": "Choice :"
    ///     gives both answers (near miss: none). "overdue payment": the ';' still ends the line (ours), two answers
    ///     where the program's parser reads three.
    /// </summary>
    [Fact]
    public async Task TheNamedLinesAnswerAsMeasured()
    {
        var view = await MergedAsync();

        Assert.Equal(SomethingSpecial, Answers(view, "1676112532884610181"));
        Assert.Equal(Stalhrim, Answers(view, "3213517364154376468"));
        Assert.Equal(OverduePayment, Answers(view, "17770171059525240"));
    }

    private static List<(string Text, int Number)> Answers(Tes3DialogueView view, string id)
    {
        InfoDialogueNode node = Assert.Single(view.Topics.SelectMany(topic => topic.InfoChain),
            candidate => candidate.Info.Tes3?.Id == id);
        return node.Info.Tes3!.Choices.Select(choice => (choice.Text, choice.Number)).ToList();
    }

    private static async Task<Tes3DialogueView> MergedAsync()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        var merged = await SemanticSourceSetBuilder.LoadMergedBaseDirectoryAsync(Path.GetDirectoryName(esm)!,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(merged);
        var view = Tes3DialogueTreeBuilder.For(merged.Records);
        Assert.Equal(31_822, view.Topics.Sum(topic => topic.InfoChain.Count));
        return view;
    }
}
