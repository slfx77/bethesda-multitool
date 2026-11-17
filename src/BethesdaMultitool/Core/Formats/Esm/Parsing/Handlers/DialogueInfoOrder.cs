using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     A topic's responses in stored order (ours): a STABLE sort on InfoIndex alone (the GRUP position the schema
///     parser gives, the runtime iInfoIndex for a dump), so responses with equal keys keep the list's own order: the
///     parse order, which is file order within one plugin and the merged load order across plugins (Fallout 3 and
///     New Vegas INFOs all carry InfoIndex 0). List.Sort is not stable for more than 16 equal keys; a file offset is
///     not comparable across plugins. It is the order the view shows, not an order a game was read to use.
/// </summary>
internal static class DialogueInfoOrder
{
    internal static void Sort(List<DialogueRecord> infos)
    {
        ArgumentNullException.ThrowIfNull(infos);
        var ordered = infos.OrderBy(info => info.InfoIndex).ToList();
        infos.Clear();
        infos.AddRange(ordered);
    }
}
