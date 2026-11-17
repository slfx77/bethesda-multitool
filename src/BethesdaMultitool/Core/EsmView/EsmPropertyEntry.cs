using BethesdaMultitool.Core.Formats.Papyrus;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     A name/value property entry displayed in the data browser detail panel.
///     Supports expandable list properties with sub-items.
/// </summary>
public sealed class EsmPropertyEntry
{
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
    ///     The Papyrus script, and for a fragment the function, a script or fragment row names (VMAD-DECODE). Inert in
    ///     this package: no panel follows it yet.
    /// </summary>
    public PapyrusScriptLink? ScriptLink { get; init; }
}
