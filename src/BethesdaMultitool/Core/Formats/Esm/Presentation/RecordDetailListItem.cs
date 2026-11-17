using BethesdaMultitool.Core.Formats.Papyrus;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

internal sealed record RecordDetailListItem
{
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
    public uint? LinkedFormId { get; init; }

    /// <summary>The Papyrus script (and fragment function) a script or fragment row names; else null.</summary>
    public PapyrusScriptLink? ScriptLink { get; init; }
}
