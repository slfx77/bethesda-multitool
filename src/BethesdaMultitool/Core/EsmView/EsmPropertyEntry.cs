using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     A name/value property entry displayed in the data browser detail panel.
///     Supports expandable list properties with sub-items.
/// </summary>
public sealed class EsmPropertyEntry
{
    /// <summary>An empty entry, filled by an object initializer.</summary>
    public EsmPropertyEntry()
    {
    }

    /// <summary>
    ///     A copy of <paramref name="source" /> (every property below), which an object initializer then changes
    ///     (PanelRowRules). A property added to this class is added here too.
    /// </summary>
    internal EsmPropertyEntry(EsmPropertyEntry source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Name = source.Name;
        Value = source.Value;
        Category = source.Category;
        IsExpandable = source.IsExpandable;
        IsExpandedByDefault = source.IsExpandedByDefault;
        SubItems = source.SubItems;
        Col1 = source.Col1;
        Col2 = source.Col2;
        Col3 = source.Col3;
        Col4 = source.Col4;
        LinkedFormId = source.LinkedFormId;
        Col3FormId = source.Col3FormId;
        Col4FormId = source.Col4FormId;
        Col4CellNavigationFormId = source.Col4CellNavigationFormId;
        CellNavigationFormId = source.CellNavigationFormId;
        PlacedReferenceFormId = source.PlacedReferenceFormId;
        ScriptLink = source.ScriptLink;
        IsAdvanced = source.IsAdvanced;
        TotalCount = source.TotalCount;
        LinkTooltip = source.LinkTooltip;
        ValueTooltip = source.ValueTooltip;
        OpensInDialogue = source.OpensInDialogue;
        CodeMeaning = source.CodeMeaning;
        CodeText = source.CodeText;
        IsCode = source.IsCode;
        CodeKind = source.CodeKind;
        Swatch = source.Swatch;
        WidestValue = source.WidestValue;
        IsLineGroup = source.IsLineGroup;
        HeadingCount = source.HeadingCount;
    }

    public string Name { get; init; } = "";
    public string Value { get; init; } = "";
    public string? Category { get; init; }

    /// <summary>Whether this entry is expandable (contains sub-items).</summary>
    public bool IsExpandable { get; init; }

    /// <summary>Whether this expandable entry should render expanded initially.</summary>
    public bool IsExpandedByDefault { get; init; }

    /// <summary>Sub-items for expandable entries (list contents).</summary>
    public List<EsmPropertyEntry>? SubItems { get; init; }

    // Additional columns for inventory/faction sub-items (4-column layout)
    public string? Col1 { get; init; } // Editor ID
    public string? Col2 { get; init; } // Full Name
    public string? Col3 { get; init; } // Form ID
    public string? Col4 { get; init; } // Quantity/Rank

    /// <summary>Raw FormID for the main Value field (top-level FormID references).</summary>
    public uint? LinkedFormId { get; init; }

    /// <summary>Raw FormID for Col3 (sub-item FormID column).</summary>
    public uint? Col3FormId { get; init; }

    /// <summary>Raw FormID for Col4 (sub-item FormID column).</summary>
    public uint? Col4FormId { get; init; }

    /// <summary>Cell FormID for Col4 world-map navigation (door destinations).</summary>
    public uint? Col4CellNavigationFormId { get; init; }

    /// <summary>Cell FormID for world map navigation (linked cells, door destinations).</summary>
    public uint? CellNavigationFormId { get; init; }

    /// <summary>
    ///     Reference FormID of a placed object (REFR/ACHR/ACRE) used to navigate to
    ///     that placement on the world map. Distinct from <see cref="LinkedFormId" />,
    ///     which targets the base record for Records navigation.
    /// </summary>
    public uint? PlacedReferenceFormId { get; init; }

    /// <summary>
    ///     The Papyrus script, and for a fragment the function, a script or fragment row names (VMAD-DECODE): the
    ///     record panel draws the row as a link that opens it in the Papyrus view (PropertyPanelBuilder,
    ///     VMAD-PAPYRUS-LINK).
    /// </summary>
    public PapyrusScriptLink? ScriptLink { get; init; }

    /// <summary>
    ///     A developer fact (a form ID, a signature, a raw flags or type code, an offset): the record panel shows it
    ///     only in its one Advanced area, last (PanelRowRules sets it; PropertySectionLayout moves it).
    /// </summary>
    public bool IsAdvanced { get; init; }

    /// <summary>
    ///     A list's total as the record states it (a count row the panel folded into the list, or the count its name
    ///     carried): the list's heading shows it before <see cref="SubItems" />' count. For the row that opens a
    ///     topic in the Dialogue tab, the number of responses it opens.
    /// </summary>
    public int? TotalCount { get; init; }

    /// <summary>
    ///     A link row's stored text (the target's name, editor ID and form ID) when the panel labels the link by the
    ///     target's name alone: the link's tooltip.
    /// </summary>
    public string? LinkTooltip { get; init; }

    /// <summary>More of a plain value than its text shows (the whole path of a file named in it): the value's tooltip.</summary>
    public string? ValueTooltip { get; init; }

    /// <summary>
    ///     A row that opens <see cref="LinkedFormId" /> in the Dialogue tab ("Open all {0} in the Dialogue tab"),
    ///     through the record navigation.
    /// </summary>
    public bool OpensInDialogue { get; init; }

    /// <summary>
    ///     The meaning of a coded value its producer marked (a schema enum or flags, DecodedNode.CodeMeaning;
    ///     Morrowind's flags, RecordDetailEntry.CodeMeaning): the record panel shows it in place of
    ///     <see cref="Value" /> and puts <see cref="CodeText" /> in its Advanced area (PanelRowRules).
    /// </summary>
    public string? CodeMeaning { get; init; }

    /// <summary>The stored code beside <see cref="CodeMeaning" />.</summary>
    public string? CodeText { get; init; }

    /// <summary>
    ///     A value that is code (a script's text, a result script): drawn as a code block, on its own surface under
    ///     its label in the app's code face (RecordDetailEntryKind.CodeBlock, RecordDetailListItem.IsCode; R2-1).
    /// </summary>
    public bool IsCode { get; init; }

    /// <summary>
    ///     For a code value: a script inside another record (capped at CodeBlockPlan.MaxInlineLines lines, then it
    ///     scrolls) or a script record's own text (shown whole).
    /// </summary>
    internal CodeBlockKind CodeKind { get; init; }

    /// <summary>
    ///     The stored red, green and blue of a value that is one stored color (a weather color's band, a weather's
    ///     lightning color; WeatherStructRows): the record panel draws its swatch to the right of <see cref="Value" />.
    ///     Null for every other value, a computed color included (a weather's Directional Ambient mean).
    /// </summary>
    public RgbSwatch? Swatch { get; init; }

    /// <summary>
    ///     With a <see cref="Swatch" />: the widest text a value of this row's kind can have, written by the producer
    ///     that wrote <see cref="Value" />, with every number at its widest (a weather color's
    ///     "#DDDDDD RGB(255,255,255)": D is the widest hex digit; WeatherStructRows). The
    ///     record panel holds the value's column at this text's width, measured in the value's own style, so the swatch
    ///     to its right sits at one place on every line of a list whatever the line's numbers (WEATHER-ALIGN-1). Null
    ///     for a row with no swatch; a swatched row without one draws its swatch right after its own text.
    /// </summary>
    public string? WidestValue { get; init; }

    /// <summary>
    ///     A list item of several lines (a weather color's times of day; WeatherStructRows.ItemRow): not expandable, it
    ///     has no text of its own, and the record panel draws each of <see cref="SubItems" /> as a line of the list, by
    ///     its name and value, in place of one line for the item. Only a list item of the Records panel
    ///     (PropertyPanelBuilder.BuildSubItemsGrid) is drawn so; no other route produces one.
    /// </summary>
    public bool IsLineGroup { get; init; }

    /// <summary>The count on a nested section heading. Zero is a visible count.</summary>
    public int? HeadingCount { get; init; }
}
