using System.Collections.ObjectModel;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool;

/// <summary>
///     Node in the ESM data browser tree.
///     Supports lazy loading for performance.
/// </summary>
public sealed class EsmBrowserNode
{
    private List<EsmPropertyEntry>? _properties;
    private ObservableCollection<EsmBrowserNode>? _children;
    public string DisplayName { get; init; } = "";
    public string? FormIdHex { get; init; }
    public string? EditorId { get; init; }

    /// <summary>"Category", "RecordType", or "Record".</summary>
    public string NodeType { get; init; } = "";

    /// <summary>Parent record type name (e.g., "Weapons", "NPCs") for search grouping.</summary>
    public string? ParentTypeName { get; init; }

    /// <summary>Icon glyph inherited from parent category.</summary>
    public string? ParentIconGlyph { get; init; }

    public string? Detail { get; init; }

    /// <summary>
    ///     A detail the row does not draw but its accessible name says (the Dialogue picker's topic kind "Topic" under
    ///     a quest row: look 27's L2); null for every row that draws its <see cref="Detail" />.
    /// </summary>
    public string? SpokenDetail { get; init; }

    /// <summary>
    ///     The identity part of <see cref="Detail" /> (an editor ID, a form ID, a Morrowind response's topic name),
    ///     without the placement and use words: what the Records search reads (BrowserSearchMatch), or null.
    /// </summary>
    public string? Identity { get; init; }

    /// <summary>True when <see cref="Identity" /> is another record's name (a Morrowind response's topic).</summary>
    public bool IdentityNamesAnotherRecord { get; init; }

    /// <summary>
    ///     The number the row's count column shows (records under a category or type, topics under a quest or speaker,
    ///     responses of a topic), or null for a row that counts nothing. Names no longer carry the count.
    /// </summary>
    public int? Count { get; init; }

    /// <summary>
    ///     The count column's digits, grouped by the display culture (RecordUseWords.CountText), or null.
    /// </summary>
    public string? CountText { get; init; }

    /// <summary>The count in words for a screen reader, "3 responses" (RecordUseWords.CountWords), or null.</summary>
    public string? CountWords { get; init; }

    /// <summary>
    ///     The icon's tooltip on a record type row: its record signature ("Record type: DIAL"), else null.
    /// </summary>
    public string? TypeTooltip { get; init; }

    public object? DataObject { get; init; }
    public long? FileOffset { get; init; }
    /// <summary>
    ///     The stable mutable child collection, created when first inspected or populated. Most record rows are
    ///     leaves; concurrent category builders still receive the same collection and lock identity.
    /// </summary>
    public ObservableCollection<EsmBrowserNode> Children => LazyInitializer.EnsureInitialized(ref _children);
    public bool HasUnrealizedChildren { get; set; }

    /// <summary>
    ///     The row's icon (a Segoe Fluent glyph), or null, the default, for none: the row template then collapses
    ///     its icon, so the name starts where the icon was (R2-4). A node has a glyph only when its builder sets one:
    ///     the Records tree's categories (RecordTreeGlyphs) and a save file's categories and top rows
    ///     (SaveBrowserTreeBuilder); the Dialogue picker sets none.
    /// </summary>
    public string? IconGlyph { get; init; }

    /// <summary>
    ///     Optional deferred builder for <see cref="Properties" />. Record nodes set THIS instead of
    ///     eagerly assigning <see cref="Properties" />: expanding one large record-type node would
    ///     otherwise materialize ~80 <see cref="EsmPropertyEntry" /> objects PER sibling record up
    ///     front, even though only the SELECTED node's properties are ever displayed. (A 922 MB memory
    ///     dump expanded ~14M EsmPropertyEntry / ~1.9 GB this way \u2014 dump-confirmed.) The factory runs
    ///     once on first <see cref="Properties" /> read (UI-thread selection) and the result is cached.
    /// </summary>
    public Func<List<EsmPropertyEntry>>? PropertyFactory { get; init; }

    /// <summary>
    ///     Detail-panel properties. When <see cref="PropertyFactory" /> is set, built on demand and
    ///     cached on first read; otherwise holds the eagerly-assigned list (small/bounded node kinds).
    /// </summary>
    public List<EsmPropertyEntry> Properties
    {
        get => _properties ??= PropertyFactory?.Invoke() ?? [];
        init => _properties = value;
    }

    /// <summary>
    ///     The row's accessible name in the record and dialogue trees: the display name, the detail text the row shows
    ///     beside it (else the detail it only says), then its count in words ("Topics, 1 record"; the column's digits
    ///     when no words were made), joined as columns. The count column itself is raw to UI Automation, so the count
    ///     is said once, here. Without a ToString a TreeView row announced "BethesdaMultitool.EsmBrowserNode" (measured
    ///     2026-11-16).
    /// </summary>
    public override string ToString() =>
        RowAccessibleName.Columns(DisplayName, Detail ?? SpokenDetail, CountWords ?? CountText);
}
