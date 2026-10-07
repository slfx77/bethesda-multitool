namespace BethesdaMultitool.Core.Formats.Esm.Models.World;

/// <summary>
///     A cell entry extracted from a TESWorldSpace's runtime pCellMap hash table.
///     Maps grid coordinates to a real TESObjectCELL FormID.
/// </summary>
public record RuntimeCellMapEntry : IReflectedEsmModel
{
    /// <summary>FormID of the TESObjectCELL.</summary>
    public uint CellFormId { get; init; }

    /// <summary>Virtual address of the TESObjectCELL runtime struct.</summary>
    public uint? CellPointer { get; init; }

    /// <summary>Grid X coordinate (decoded from NiTMap key).</summary>
    public int GridX { get; init; }

    /// <summary>Grid Y coordinate (decoded from NiTMap key).</summary>
    public int GridY { get; init; }

    /// <summary>Whether this is an interior cell (cCellFlags bit 0).</summary>
    public bool IsInterior { get; init; }

    /// <summary>Whether this is the worldspace's persistent cell.</summary>
    public bool IsPersistent { get; init; }

    /// <summary>FormID of the parent worldspace (from pWorldSpace pointer).</summary>
    public uint? WorldspaceFormId { get; init; }

    /// <summary>
    ///     Raw FormID read from the cell's own pWorldSpace pointer before the owning pCellMap
    ///     is used as the effective worldspace.
    /// </summary>
    public uint? RawWorldspaceFormId { get; init; }

    /// <summary>
    ///     FormID of the associated LAND record (from pCellLand pointer), evidence-gated on the
    ///     per-dump empirical LAND FormType byte when one has been resolved.
    /// </summary>
    public uint? LandFormId { get; init; }

    /// <summary>
    ///     Whether the raw (ungated) pCellLand follow yielded a plausible FormID. A struct-shift
    ///     plausibility signal for the WRLD/CELL layout probe only — never a LAND link.
    /// </summary>
    public bool HasLandPointer { get; init; }

    /// <summary>
    ///     FormIDs of placed references currently linked from TESObjectCELL.listReferences.
    ///     This is runtime membership data, not carved REFR subrecord ownership.
    ///     Exposed read-only so the runtime walker can alias the probe snapshot's list directly
    ///     instead of copying it per cell (the snapshot produces a fresh list per call).
    /// </summary>
    public IReadOnlyList<uint> ReferenceFormIds { get; init; } = [];
}
