namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

internal sealed record RecordDetailEntry
{
    public required RecordDetailEntryKind Kind { get; init; }
    public required string Label { get; init; }
    public string? Value { get; init; }
    public uint? LinkedFormId { get; init; }
    public IReadOnlyList<RecordDetailListItem>? Items { get; init; }
    public bool ExpandByDefault { get; init; }

    /// <summary>
    ///     For a coded value the view words as "code (meaning)" (Morrowind's flags): its meaning alone, beside
    ///     <see cref="CodeText" />. Read only by the record panel's adapter (RecordDetailPropertyAdapter,
    ///     PanelRowRules), which shows the meaning and puts the code in its Advanced area; <see cref="Value" /> is
    ///     unchanged, so CLI <c>show</c> prints what it printed.
    /// </summary>
    public string? CodeMeaning { get; init; }

    /// <summary>The stored code beside <see cref="CodeMeaning" /> (for flags, the value in hex).</summary>
    public string? CodeText { get; init; }

    /// <summary>
    ///     A developer fact its producer marks for the record panel's one Advanced area (a synthesized record's form
    ///     ID, a raw id or table key: ClassicRecordViewBuilder), whatever its label. Read only by the record panel's
    ///     adapter (RecordDetailPropertyAdapter), which marks the row (EsmPropertyEntry.IsAdvanced); CLI <c>show</c>
    ///     prints the entry where it stands.
    /// </summary>
    public bool IsAdvanced { get; init; }
}
