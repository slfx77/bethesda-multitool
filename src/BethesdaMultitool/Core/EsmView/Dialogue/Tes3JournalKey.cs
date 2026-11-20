using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A Morrowind response's story key (DIALOGUE-STORY-ORDER M.2 and D.2): the earliest entry of ONE journal at which
///     its Journal filters can hold. Story order is OURS: no part of Morrowind.exe was read for it. The journal is the
///     one the slice's responses test most (<see cref="MostTested" />). A Journal filter is an SCVR condition of type
///     '4' whose variable names the journal (case ignored), with an operator '0' to '5' and an INTV value; the
///     operators are =, !=, &gt;, &gt;=, &lt;, &lt;= as Morrowind rule 9 reads them (DIALOGUE-SYSTEM-RE L2-MW, read by
///     both readers), and every SCVR slot is a hard AND (the same rule), so each filter is a group of its own and the
///     filters intersect. The scale is the merged journal's entry indexes plus 0. <c>==</c> is exact, <c>&gt;</c> and
///     <c>&gt;=</c> are lower bounds, <c>&lt;</c>, <c>&lt;=</c> and <c>!=</c> upper bounds; a response whose filters on
///     the journal are all upper bounds keeps the smallest entry left, 0 in practice (<see cref="StageKeyStatus.Upper"
///     />, the design's S5 choice). A filter with another operator character, or with an FLTV in place of the INTV, is
///     not read as a Journal filter here.
/// </summary>
internal static class Tes3JournalKey
{
    /// <summary>
    ///     The key of <paramref name="info" /> on <paramref name="journal" /> with that journal's entry indexes
    ///     <paramref name="indexes" /> (0 is added); no key without a journal, without its entries, or for an INFO
    ///     that is not Morrowind's.
    /// </summary>
    internal static StageKey For(DialogueRecord info, string? journal, IReadOnlyCollection<int>? indexes)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (journal is null || indexes is null || info.Tes3 is not { } detail)
        {
            return StageKey.NoKey;
        }

        var allowed = new SortedSet<int>(indexes) { 0 };
        var counted = false;
        var lower = false;
        foreach (var condition in detail.Conditions)
        {
            if (Filter(condition) is not { } filter ||
                !string.Equals(filter.Journal, journal, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            counted = true;
            allowed.RemoveWhere(index => !Holds(index, filter.Op, filter.Value));
            lower |= filter.Op is 0 or 2 or 3;
        }

        if (!counted)
        {
            return StageKey.NoKey;
        }

        if (allowed.Count == 0)
        {
            return new StageKey(StageKeyStatus.Impossible, null);
        }

        return new StageKey(lower ? StageKeyStatus.Key : StageKeyStatus.Upper, allowed.Min);
    }

    /// <summary>
    ///     The journal the responses of <paramref name="slice" /> (one speaker's lines, in the source's order) test
    ///     most, each response counted once per journal; a tie goes to the journal the earliest response tests, then
    ///     to the name (lower case, ordinal). The name comes back in lower case; null when no response tests one.
    /// </summary>
    internal static string? MostTested(IReadOnlyList<DialogueRecord> slice)
    {
        ArgumentNullException.ThrowIfNull(slice);
        var counts = new Dictionary<string, (int Count, int First)>(StringComparer.Ordinal);
        for (var n = 0; n < slice.Count; n++)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var condition in slice[n].Tes3?.Conditions ?? [])
            {
                if (Filter(condition) is not { } filter || !seen.Add(filter.Journal))
                {
                    continue;
                }

                counts[filter.Journal] = counts.TryGetValue(filter.Journal, out var entry)
                    ? (entry.Count + 1, entry.First)
                    : (1, n);
            }
        }

        string? best = null;
        var bestEntry = (Count: 0, First: 0);
        foreach (var (journal, entry) in counts)
        {
            if (best is null || Better(journal, entry, best, bestEntry))
            {
                best = journal;
                bestEntry = entry;
            }
        }

        return best;
    }

    private static bool Better(string journal, (int Count, int First) entry, string best,
        (int Count, int First) bestEntry)
    {
        if (entry.Count != bestEntry.Count)
        {
            return entry.Count > bestEntry.Count;
        }

        if (entry.First != bestEntry.First)
        {
            return entry.First < bestEntry.First;
        }

        return string.CompareOrdinal(journal, best) < 0;
    }

    /// <summary>A Journal filter's journal (lower case), operator 0 to 5 and value; null for any other SCVR.</summary>
    private static (string Journal, int Op, int Value)? Filter(Tes3InfoCondition condition)
    {
        if (condition.TypeCode != "4" || condition.OperatorCode.Length != 1 || condition.IntValue is not { } value ||
            condition.Variable.Length == 0)
        {
            return null;
        }

        var op = condition.OperatorCode[0] - '0';
        if (op is < 0 or > 5)
        {
            return null;
        }

        return (condition.Variable.ToLowerInvariant(), op, value);
    }

    private static bool Holds(int left, int op, int right) => op switch
    {
        0 => left == right,
        1 => left != right,
        2 => left > right,
        3 => left >= right,
        4 => left < right,
        _ => left <= right
    };
}
