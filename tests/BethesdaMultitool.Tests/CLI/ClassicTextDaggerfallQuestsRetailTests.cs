using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of <c>classic text</c>'s quest printout on the Steam install, through the
///     shipped exe (<see cref="CliExeRunner" />, never the in-process invoker that swaps the console): a quest's
///     references follow its text, as the owner answered on 2026-11-23 (ask-df-quest-display-20261123). A0C00Y17's P1
///     is a faction person (kind -1, faction 40) that no symbol-table entry or macro names, so it takes FACTION.TXT's
///     name for faction 40 (measured by the read-only census
///     <c>TestOutput/matrix-plan-20261116/DF-QUEST-LABEL-REFS/tools/measure_name_census.py</c>); B0B71Y03's #61 plays
///     sound 19, DAGGER.SND entry 17 (pinned by <c>DaggerfallQuestReferenceRetailTests</c>).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicTextDaggerfallQuestsRetailTests
{
    private static readonly TimeSpan RunTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     The quest, filtered by its name, prints its text, then its references with the expected line, then the
    ///     footer counting one quest. Near misses: the printout before the answer (no references line), and the faction
    ///     person under its synthetic label (<c>P1 faction 40 = The Mages Guild</c>, which the first row does not
    ///     contain).
    /// </summary>
    /// <param name="quest">The quest's name, which is the filter too.</param>
    /// <param name="line">A reference line the quest prints, its words separated by single spaces.</param>
    [Theory]
    [InlineData("A0C00Y17", "P1=\"The Mages Guild\" faction 40 = The Mages Guild")]
    [InlineData("B0B71Y03", "#61 sound 19 = DAGGER.SND entry 17, 6.89 s")]
    public async Task Steam_AQuestsReferencesFollowItsText(string quest, string line)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));

        var result = await CliExeRunner.RunAsync(
            ["classic", "text", arena2, "--source", "quests", "--filter", quest],
            TestContext.Current.CancellationToken, RunTimeout);

        Assert.True(result.ExitCode == 0, result.Describe());
        AssertInOrder(Flat(result.StandardOutput), quest + " ", "references (", line, "1 entry shown.");
    }

    /// <summary>Asserts that each part occurs in <paramref name="text" />, each after the one before it.</summary>
    private static void AssertInOrder(string text, params string[] parts)
    {
        var from = 0;
        foreach (var part in parts)
        {
            var at = text.IndexOf(part, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"'{part}' does not follow position {from} in:\n{text}");
            from = at + part.Length;
        }
    }

    /// <summary>The exe's output with its line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
