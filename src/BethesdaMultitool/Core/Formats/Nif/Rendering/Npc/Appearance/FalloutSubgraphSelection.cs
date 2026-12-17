// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Picks the folders a Fallout 4 or 76 person's body animations come from: the third-person body (MT) entry of the
///     race's subgraph table whose actor keywords the person all carries and that asks nothing of a target. Of those the
///     game keeps the ones with the most keywords (CollectQualifyingSubgraphsFunctor and SubGraphDataUtils::
///     GetAllKeywordsMatch in the Fallout 4 program).
/// </summary>
internal static class FalloutSubgraphSelection
{
    /// <summary>The default object naming the keyword of women's animations.</summary>
    internal const string FemaleKeywordObject = "FemaleKeyword_DO";

    /// <summary>Returns the chosen entry's folders, or none, with a note for whatever the choice leaves open.</summary>
    /// <param name="index">The loaded records.</param>
    /// <param name="race">The person's race.</param>
    /// <param name="keywords">The person's own keywords.</param>
    /// <param name="femaleAnimations">Whether the person moves as a woman: female, or male with opposite-sex animations.</param>
    /// <param name="notes">Receives what the choice leaves open.</param>
    internal static IReadOnlyList<string> Folders(NpcAppearanceIndex index, RaceScanEntry? race,
        IEnumerable<uint> keywords, bool femaleAnimations, List<string> notes)
    {
        if (race is null)
        {
            return [];
        }
        var owner = race.Subgraphs.Count != 0 || race.SubgraphTemplateRaceFormId is not { } templateId
            ? race
            : index.Races.GetValueOrDefault(templateId);
        var table = owner?.Subgraphs ?? [];
        notes.AddRange(owner?.SubgraphIssues ?? []);
        var carried = new HashSet<uint>(keywords);
        carried.UnionWith(race.KeywordFormIds);
        if (femaleAnimations)
        {
            if (index.FalloutDefaultObjects.TryGetValue(FemaleKeywordObject, out var female))
            {
                carried.Add(female);
            }
            else
            {
                notes.Add($"The female animation keyword ({FemaleKeywordObject}) is unavailable.");
            }
        }
        FalloutSubgraph? best = null;
        var ties = 0;
        foreach (var entry in table)
        {
            if (entry.Role != 0 || entry.FirstPerson || entry.TargetKeywords.Count != 0 ||
                !entry.ActorKeywords.All(carried.Contains))
            {
                continue;
            }
            if (best is null || entry.ActorKeywords.Count > best.ActorKeywords.Count)
            {
                (best, ties) = (entry, 0);
            }
            else if (entry.ActorKeywords.Count == best.ActorKeywords.Count)
            {
                ties++;
            }
        }
        if (ties != 0)
        {
            notes.Add($"{ties + 1} body subgraphs fit this person equally; the first in the race's table is used.");
        }
        return best?.AnimationFolders ?? [];
    }
}
