namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>A compiled quest the game finds no text for, and the text that most likely belongs to it.</summary>
/// <param name="QuestName">The QBN's quest name.</param>
/// <param name="ProbableSibling">
///     A text-only quest whose every macro names a record of this program, or null. A note only: the game never attaches
///     it.
/// </param>
/// <param name="SiblingMacroHits">The sibling's macros that name a record here (equals the count when there is one).</param>
/// <param name="SiblingMacroCount">The sibling's macros.</param>
internal sealed record DaggerfallQuestPairingNote(string QuestName, string? ProbableSibling, int SiblingMacroHits,
    int SiblingMacroCount);

/// <summary>
///     Pairing across an install. FALL.EXE pairs a QBN with the QRC of its own name and nothing else, so a QBN without one
///     has no text in the game (Steam and CD: 80C00Y00, A0C00Y04, N0C00Y01, P0B1XL08, R0C40Y23). For each such QBN this
///     looks for a text-only quest (Steam: M0B40Y04, P0B10L08) whose macros ALL name records of the program; retail has
///     exactly one, P0B10L08.QRC for P0B1XL08 (33 of 33, against at most 20 of 33 elsewhere and 6 of 10 for M0B40Y04).
/// </summary>
internal static class DaggerfallQuestPairing
{
    /// <summary>One note per compiled quest without text, in the order given.</summary>
    public static IReadOnlyList<DaggerfallQuestPairingNote> Analyze(IReadOnlyList<DaggerfallQuestFile> quests)
    {
        ArgumentNullException.ThrowIfNull(quests);

        var orphans = quests
            .Where(q => q.Text is not null && q.Compiled.Length == 0)
            .Select(q => (q.Name, Hashes: q.Macros().Select(m => m.Macro.Hash).ToList()))
            .Where(o => o.Hashes.Count > 0)
            .ToList();

        var notes = new List<DaggerfallQuestPairingNote>();
        foreach (var quest in quests.Where(q => q.Compiled.Length > 0 && q.Text is null))
        {
            string? sibling = null;
            var hits = 0;
            var count = 0;
            if (quest.Program is { } program)
            {
                foreach (var (name, hashes) in orphans)
                {
                    var resolved = hashes.Count(h => program.FindByHash(h).Count > 0);
                    if (resolved == hashes.Count && hashes.Count > count)
                    {
                        sibling = name;
                        hits = resolved;
                        count = hashes.Count;
                    }
                }
            }

            notes.Add(new DaggerfallQuestPairingNote(quest.Name, sibling, hits, count));
        }

        return notes;
    }
}
