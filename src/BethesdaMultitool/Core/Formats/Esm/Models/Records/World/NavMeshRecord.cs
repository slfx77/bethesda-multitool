namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

/// <summary>
///     Navigation Mesh (NAVM) record.
///     Defines AI pathfinding mesh for a cell — vertices, triangles, and door portals.
/// </summary>
public record NavMeshRecord : IReflectedEsmModel
{
    private readonly List<NavMeshSubrecord> _rawSubrecords = [];

    /// <summary>FormID of the navigation mesh record.</summary>
    public uint FormId { get; init; }

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>
    ///     Parent cell FormID. For FO3/FNV (DATA) this is set directly; for Skyrim interior navmeshes
    ///     it comes from the NVNM "Parent Cell" union. Skyrim EXTERIOR navmeshes carry no direct cell
    ///     FormID — they identify their cell by <see cref="WorldspaceFormId" /> + grid (resolved to a
    ///     cell downstream), so this stays 0 for them until that resolution runs.
    /// </summary>
    public uint CellFormId { get; init; }

    /// <summary>Parent worldspace FormID for a Skyrim EXTERIOR navmesh (NVNM); 0 otherwise.</summary>
    public uint WorldspaceFormId { get; init; }

    /// <summary>Exterior-cell grid X for a Skyrim exterior navmesh (NVNM); null otherwise.</summary>
    public int? GridX { get; init; }

    /// <summary>Exterior-cell grid Y for a Skyrim exterior navmesh (NVNM); null otherwise.</summary>
    public int? GridY { get; init; }

    /// <summary>Number of vertices in this navmesh.</summary>
    public uint VertexCount { get; init; }

    /// <summary>Number of triangles in this navmesh.</summary>
    public uint TriangleCount { get; init; }

    /// <summary>Number of door portal connections.</summary>
    public int DoorPortalCount { get; init; }

    /// <summary>
    ///     Subrecords captured verbatim during parsing (post-endian-conversion to PC LE).
    ///     Used by the cell pipeline to re-emit DMP-captured NAVMs for cells where master
    ///     has no NAVM (proto-only worldspaces, master-cell augmentation). Empty when
    ///     parsing failed or the record was a runtime-only stub.
    /// </summary>
    /// <remarks>
    ///     A plugin's nav meshes are read from the file at every get (<see cref="RawSubrecordsSource" />), so take the
    ///     list once. The counts beside it are known without it.
    /// </remarks>
    public List<NavMeshSubrecord> RawSubrecords
    {
        get => RawSubrecordsSource is { } source && _rawSubrecords.Count == 0 ? source() : _rawSubrecords;
        init => _rawSubrecords = value;
    }

    /// <summary>
    ///     Reads <see cref="RawSubrecords" /> from the plugin. All of Fallout 4's are 206 MB, and only the ones near the
    ///     camera are ever drawn. Ignored when the list was set.
    /// </summary>
    internal Func<List<NavMeshSubrecord>>? RawSubrecordsSource { get; init; }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }
}

/// <summary>
///     One NAVM subrecord captured verbatim from parsing, in PC little-endian byte form.
///     The cell pipeline patches DATA (Cell field) and NVEX (Navmesh field) entries
///     before re-emission.
/// </summary>
public readonly record struct NavMeshSubrecord(string Signature, byte[] Bytes) : IReflectedEsmModel;
