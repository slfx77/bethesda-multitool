namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

/// <summary>Preserves original Skyrim GMST identities and raw-field admission separately from permissive display parsing.</summary>
internal sealed class GameSettingRawEvidence : IReflectedEsmModel
{
    /// <summary>Copies identities and diagnostics so retained source evidence cannot change through caller-owned arrays.</summary>
    internal GameSettingRawEvidence(string[] editorIds, bool isFramingComplete, bool hasCompleteEditorIds,
        bool hasExactFloatData, string[] diagnostics)
    {
        EditorIds = Array.AsReadOnly((string[])editorIds.Clone());
        IsFramingComplete = isFramingComplete;
        HasCompleteEditorIds = hasCompleteEditorIds;
        HasExactFloatData = hasExactFloatData;
        Diagnostics = Array.AsReadOnly((string[])diagnostics.Clone());
    }

    /// <summary>Every completely framed EDID, including duplicate or malformed strings, before last-field selection.</summary>
    public IReadOnlyList<string> EditorIds { get; }
    /// <summary>Whether all bytes form complete subrecords and paired extended-size markers.</summary>
    public bool IsFramingComplete { get; }
    /// <summary>Whether the full record has at least one EDID and every identity has one final terminator and no control characters.</summary>
    public bool HasCompleteEditorIds { get; }
    /// <summary>Whether exactly one complete authored identity establishes the setting's name.</summary>
    public bool HasUnambiguousEditorId => HasCompleteEditorIds && EditorIds.Count == 1;
    /// <summary>Whether complete framing proves one f-prefixed EDID and exactly one four-byte DATA field.</summary>
    public bool HasExactFloatData { get; }
    /// <summary>Field failures retained without replacing the legacy parsed values or implying a valid default.</summary>
    public IReadOnlyList<string> Diagnostics { get; }
}
