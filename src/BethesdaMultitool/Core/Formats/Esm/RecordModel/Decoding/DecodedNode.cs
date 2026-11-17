using BethesdaMultitool.Core.Formats.Esm.Localization;

namespace BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

/// <summary>
///     One node in the ordered, labeled tree produced by <see cref="SchemaRecordDecoder" /> from a raw
///     record and its <see cref="Schema.RecordDef" />. The tree mirrors the schema's member order, so it
///     can present the decoded structure in source order — a label, a display value, optional children
///     (structs/arrays), and a FormID when the node is a reference. It is a read/display model, not a
///     serialization contract; raw nodes retain bytes only so unmodeled coverage remains inspectable.
/// </summary>
public sealed record DecodedNode : IReflectedEsmModel
{
    /// <summary>Human-readable field label (the schema member's descriptive name, or its signature).</summary>
    public required string Label { get; init; }

    /// <summary>Display string for the value; null for container nodes (structs/arrays).</summary>
    public string? Value { get; init; }

    /// <summary>Boxed decoded value (int/float/string/uint), for typed consumers that walk the tree.</summary>
    public object? RawValue { get; init; }

    /// <summary>Set when this node is a FormID reference, so the GUI can render it as a clickable link.</summary>
    public uint? FormId { get; init; }

    /// <summary>
    ///     The string table a localized string field was resolved against, when the decoder had the plugin's tables
    ///     (<see cref="LStringFieldKinds" />); <see cref="RawValue" /> then holds the string id as a
    ///     <see cref="uint" />. Null for every other node, and for an lstring decoded without tables (its value stays a
    ///     placeholder).
    /// </summary>
    public LStringKind? StringTable { get; init; }

    /// <summary>
    ///     For an integer the schema declares an enum or flags for: the meaning in <see cref="Value" />, the enum
    ///     member's label or the set bits' labels joined by ", " (set only when every set bit has a label). Null
    ///     otherwise. <see cref="Value" /> is unchanged by it; the record panel shows this and puts
    ///     <see cref="CodeText" /> in its Advanced area.
    /// </summary>
    public string? CodeMeaning { get; init; }

    /// <summary>The stored code beside <see cref="CodeMeaning" />: the enum value, or the flags in hex.</summary>
    public string? CodeText { get; init; }

    /// <summary>The 4-char subrecord signature this node was decoded from, when it owns one.</summary>
    public string? Signature { get; init; }

    /// <summary>
    ///     True when the bytes were preserved verbatim rather than structurally decoded — an unmatched
    ///     subrecord, an opaque <see cref="Schema.RawMemberDef" />, or a tail the schema does not model.
    ///     Surfacing these keeps coverage gaps visible instead of silently dropped.
    /// </summary>
    public bool IsRaw { get; init; }

    /// <summary>Child nodes for struct and array members; empty for leaf scalars.</summary>
    public IReadOnlyList<DecodedNode> Children { get; init; } = [];
}
