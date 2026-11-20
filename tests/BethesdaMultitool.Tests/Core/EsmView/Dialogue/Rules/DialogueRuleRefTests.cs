using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ORDER: <see cref="DialogueRuleRef" /> and <see cref="NewVegasRules" />. A rule's evidence is the WEAKEST of
///     its parts (design A.1, fix list S11), so a tooltip never says "confirmed by a second reader" for a rule a part
///     of which only one reader read. The strings are the embedded English catalog (a missing key comes back as the
///     key, so it fails).
/// </summary>
public sealed class DialogueRuleRefTests
{
    private static readonly int[] OneToFifteen = Enumerable.Range(1, 15).ToArray();

    /// <summary>
    ///     New Vegas rules 1 and 3 are read by one reader overall (the sort runs at load; INFX is the index), rule 2 by
    ///     both. Near miss: the strongest part (ReadByBoth) taken for rules 1 and 3.
    /// </summary>
    [Fact]
    public void A_rule_is_as_strong_as_its_weakest_part()
    {
        Assert.Equal(RuleEvidence.ReadByOne, NewVegasRules.GroupOrder.Evidence);
        Assert.Contains(NewVegasRules.GroupOrder.Parts, part => part.Evidence == RuleEvidence.ReadByBoth);
        Assert.Equal(RuleEvidence.ReadByBoth, NewVegasRules.OrderInGroup.Evidence);
        Assert.Equal(RuleEvidence.ReadByOne, NewVegasRules.LinkedResponses.Evidence);
        Assert.Equal(RuleEvidence.ReadByOne, NewVegasRules.RumorsTopic.Evidence);
    }

    /// <summary>The fifteen rules keep the verifier's numbers, in order. Near miss: a renumbered rule.</summary>
    [Fact]
    public void The_New_Vegas_rules_keep_the_verifiers_numbers()
    {
        Assert.Equal(OneToFifteen, NewVegasRules.All.Select(rule => rule.Number));
        Assert.All(NewVegasRules.All, rule => Assert.Equal(NewVegasRules.ProgramKey, rule.ProgramKey));
    }

    /// <summary>
    ///     Rule 2's tooltip claims a second reader; rule 1's says one reader and names each part with its own
    ///     evidence. Near miss: "confirmed by a second reader" on rule 1.
    /// </summary>
    [Fact]
    public void The_tooltip_never_claims_more_than_the_weakest_part()
    {
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal(
            "New Vegas rule 2: read in the game's Xbox 360 program of August 22, 2010 and confirmed by a second " +
            "reader.",
            NewVegasRules.OrderInGroup.Tooltip(strings));
        Assert.Equal(
            "New Vegas rule 1: read in the game's Xbox 360 program of August 22, 2010 by one reader. Its parts: the " +
            "sort of the quest groups by priority, confirmed by a second reader; that the sort runs when the data " +
            "files load, read by one reader.",
            NewVegasRules.GroupOrder.Tooltip(strings));
    }

    /// <summary>A rule needs at least one part (its evidence is computed from them).</summary>
    [Fact]
    public void A_rule_without_parts_is_refused()
    {
        Assert.Throws<ArgumentException>(() =>
            DialogueRuleRef.Of(BethesdaGame.FalloutNewVegas, 1, null));
    }
}
