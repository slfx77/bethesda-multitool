using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     Starfield uses its authored DIAL.TIFL entries first. The fallback order is a STABLE sort on InfoIndex alone (the GRUP position the schema
///     parser gives, the runtime iInfoIndex for a dump), so responses with equal keys keep the list's own order: the
///     parse order, which is file order within one plugin and the merged load order across plugins (Fallout 3 and
///     New Vegas INFOs all carry InfoIndex 0). List.Sort is not stable for more than 16 equal keys; a file offset is
///     not comparable across plugins. It is the order the view shows, not an order a game was read to use.
/// </summary>
internal static class DialogueInfoOrder
{
    internal static void Sort(List<DialogueRecord> infos, IReadOnlyList<uint>? authoredOrder = null)
    {
        ArgumentNullException.ThrowIfNull(infos);
        if (infos.Count < 2)
        {
            return;
        }

        // Starfield DIAL.TIFL lists only its own group's INFOs. Stale or duplicate references in
        // an override cannot pull in another topic's lines. Unlisted children follow in stored order.
        var ordered = infos.OrderBy(info => info.InfoIndex).ToList();
        if (authoredOrder is { Count: > 0 })
        {
            var positions = new Dictionary<uint, int>();
            for (var i = 0; i < authoredOrder.Count; i++)
            {
                positions.TryAdd(authoredOrder[i], i);
            }

            ordered = ordered.OrderBy(info => positions.GetValueOrDefault(info.FormId, int.MaxValue)).ToList();
        }
        infos.Clear();
        infos.AddRange(ordered);
    }
}
