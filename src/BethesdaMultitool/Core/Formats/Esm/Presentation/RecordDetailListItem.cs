using BethesdaMultitool.Core.Formats.Papyrus;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

internal sealed record RecordDetailListItem
{
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
    public uint? LinkedFormId { get; init; }

    /// <summary>A group heading inside a list item, with its item count at the right edge.</summary>
    public int? HeadingCount { get; init; }

    /// <summary>Detail rows for this item in Records. The command line uses its summary.</summary>
    public IReadOnlyList<RecordDetailListItem>? ExpansionItems { get; init; }

    /// <summary>The Papyrus script (and fragment function) a script or fragment row names; else null.</summary>
    public PapyrusScriptLink? ScriptLink { get; init; }

    /// <summary>
    ///     A value that is a script's text (a stage's result script): drawn as code in the record panel, whatever its
    ///     number of lines (QUEST-DIALOGUE-UI R2-1).
    /// </summary>
    public bool IsCode { get; init; }
}
