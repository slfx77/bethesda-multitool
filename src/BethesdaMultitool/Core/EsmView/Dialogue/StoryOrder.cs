namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Story order (OURS; DIALOGUE-STORY-ORDER A.2, Revision 2): nothing is regrouped. A SLICE is the lines of one
///     quest and one speaker (the speaker the row shows; the lines whose speaker is not named form one slice per
///     quest). Each slice's lines, in the slice's inner order, go back into the places that slice's lines hold in the
///     source's order; no other row moves, so quests and speakers are never gathered. A list of one row, or one where
///     no line has a key, keeps the source's order. Deterministic: it reads only the items.
/// </summary>
internal static class StoryOrder
{
    /// <summary>
    ///     The story order of <paramref name="items" /> (the shown responses in the source's order): the items'
    ///     positions in the list, in story order.
    /// </summary>
    internal static int[] Arrange(IReadOnlyList<StoryItem> items, StoryOrderRule rule)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(rule);
        var result = new int[items.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = i;
        }

        var anyKey = false;
        foreach (var item in items)
        {
            anyKey |= item.Key is not null;
        }

        if (items.Count < 2 || !anyKey)
        {
            return result;
        }

        // The slices in the order of their first line (their places, in the source's order).
        var slices = new Dictionary<(uint? Quest, uint? Speaker), List<int>>();
        for (var i = 0; i < items.Count; i++)
        {
            var slice = (items[i].Quest, items[i].Speaker);
            if (!slices.TryGetValue(slice, out var places))
            {
                places = [];
                slices.Add(slice, places);
            }

            places.Add(i);
        }

        foreach (var ((_, speaker), places) in slices)
        {
            var inner = speaker is null
                ? KeyedOnly(places, items)
                : Inner(places, items, rule.NamedSlices);
            for (var n = 0; n < places.Count; n++)
            {
                result[places[n]] = inner[n];
            }
        }

        return result;
    }

    private static List<int> Inner(List<int> places, IReadOnlyList<StoryItem> items, SliceOrder order) =>
        order switch
        {
            SliceOrder.ByStoredPlace => ByStoredPlace(places, items),
            SliceOrder.ReversedBeside => ReversedBeside(places, items),
            SliceOrder.KeyedOnly => KeyedOnly(places, items),
            _ => throw new NotSupportedException(
                $"{order} is added by its game's package (STORY-SK); STORY-MW has Oblivion's and Morrowind's.")
        };

    /// <summary>
    ///     Morrowind (review/mwalt.py, DIALOGUE-STORY-ORDER A.2 item 4): the slice's lines in reverse stored order,
    ///     then <see cref="Beside" /> on that sequence: the keyed lines by key (equal keys: in the reversed order),
    ///     each keyless line right after the keyed line before it in the reversed order (at the front when none is). A
    ///     slice without a keyed line comes out reversed.
    /// </summary>
    private static List<int> ReversedBeside(List<int> places, IReadOnlyList<StoryItem> items)
    {
        var reversed = new List<int>(places);
        reversed.Reverse();
        return Beside(reversed, items);
    }

    /// <summary>
    ///     Oblivion: the keyless lines stored after every keyed line first (reverse stored order), then the keyed lines
    ///     by key with each keyless line stored between keyed ones right after the keyed one stored before it, then the
    ///     keyless lines stored before every keyed line (stored order). A slice without a keyed line keeps its order.
    /// </summary>
    private static List<int> ByStoredPlace(List<int> places, IReadOnlyList<StoryItem> items)
    {
        var keyed = places.FindAll(i => items[i].Key is not null);
        if (keyed.Count == 0 || places.Count < 2)
        {
            return places;
        }

        var first = keyed[0];
        var last = keyed[^1];
        var after = places.FindAll(i => items[i].Key is null && i > last);
        after.Reverse();
        var middle = Beside(places.FindAll(i => i >= first && i <= last), items);
        var before = places.FindAll(i => items[i].Key is null && i < first);
        return [.. after, .. middle, .. before];
    }

    /// <summary>
    ///     The keyed lines by key (equal keys: their order in <paramref name="sequence" />, which is the stored order
    ///     for Oblivion and the reversed order for Morrowind), each keyless line right after the keyed line before it
    ///     in the sequence (in the sequence's order when several follow one keyed line; at the front when none is
    ///     before it).
    /// </summary>
    private static List<int> Beside(List<int> sequence, IReadOnlyList<StoryItem> items)
    {
        var front = new List<int>();
        var following = new Dictionary<int, List<int>>();
        int? lastKeyed = null;
        foreach (var i in sequence)
        {
            if (items[i].Key is not null)
            {
                lastKeyed = i;
                following[i] = [];
            }
            else if (lastKeyed is { } keyedPlace)
            {
                following[keyedPlace].Add(i);
            }
            else
            {
                front.Add(i);
            }
        }

        var result = new List<int>(front);
        var place = new Dictionary<int, int>(sequence.Count);
        for (var n = 0; n < sequence.Count; n++)
        {
            place[sequence[n]] = n;
        }

        foreach (var i in sequence.Where(i => items[i].Key is not null).OrderBy(i => items[i].Key)
                     .ThenBy(i => place[i]))
        {
            result.Add(i);
            result.AddRange(following[i]);
        }

        return result;
    }

    /// <summary>
    ///     The keyed lines by key (equal keys: stored order) in the places the keyed lines hold; a line without a key
    ///     keeps its own place.
    /// </summary>
    private static List<int> KeyedOnly(List<int> places, IReadOnlyList<StoryItem> items)
    {
        var keyed = places.FindAll(i => items[i].Key is not null);
        var sorted = keyed.OrderBy(i => items[i].Key).ThenBy(i => i).ToList();
        var result = new List<int>(places.Count);
        var next = 0;
        foreach (var i in places)
        {
            result.Add(items[i].Key is null ? i : sorted[next++]);
        }

        return result;
    }
}
