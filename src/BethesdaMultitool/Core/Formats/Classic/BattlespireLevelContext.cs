using BethesdaMultitool.Core.Worlds.Battlespire;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>Where a level's mesh-list name resolves: its source, and the BMSH record of that source's entry.</summary>
/// <param name="Source">
///     <see cref="BattlespireRecordSource.MeshArchiveName" />,
///     <see cref="BattlespireRecordSource.SecondMeshArchiveName" /> or
///     <see cref="BattlespireRecordSource.LooseSource" />.
/// </param>
/// <param name="Record">
///     The BMSH form ID, or null when that entry is no record (3D.BS6 has none; a stray never parses).
/// </param>
internal readonly record struct BattlespireMeshSource(string Source, uint? Record);

/// <summary>
///     What Battlespire's records analysis knows when it builds a level's record
///     (<see cref="BattlespireRecordSource" />): where each mesh name resolves, BSI.BSA's directory, and the LEVELS.TXT
///     lines.
/// </summary>
/// <remarks>
///     A name resolves as the level readers draw it (<c>BattlespireMeshLibrary</c>, <c>Bs6SceneMeshes</c>): the name
///     with <c>.3D</c> appended when it has none, without regard to case, in 3D.BSA (the first entry of that name),
///     then 3D.BS6, then a loose <c>.3D</c> in GAMEDATA. Measured on the Steam GAMEDATA and the 1997 CD's
///     (tools/bs_links.py of package BS-RECORD-VIEWS): every one of the 3,456 retail names that resolves is a 3D.BSA
///     entry that parses, so every placed retail mesh links a BMSH record; 44 names (161 placements) resolve nowhere on
///     Steam, 46 (163) on the CD.
/// </remarks>
internal sealed class BattlespireLevelContext
{
    private const string MeshExtension = ".3D";

    private readonly Dictionary<string, BattlespireMeshSource> _meshes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A context with no mesh source, no image directory and no LEVELS.TXT.</summary>
    public BattlespireLevelContext()
        : this(BattlespireImageDirectory.None, null)
    {
    }

    /// <summary>A context over an image directory and, when read, the LEVELS.TXT lines.</summary>
    /// <param name="images">BSI.BSA's directory.</param>
    /// <param name="table">The LEVELS.TXT lines, or null when the install holds no readable LEVELS.TXT.</param>
    public BattlespireLevelContext(BattlespireImageDirectory images, IReadOnlyList<BattlespireLevelRow>? table)
    {
        ArgumentNullException.ThrowIfNull(images);
        Images = images;
        Table = table;
    }

    /// <summary>BSI.BSA's directory.</summary>
    public BattlespireImageDirectory Images { get; }

    /// <summary>The LEVELS.TXT lines, or null when none was read.</summary>
    public IReadOnlyList<BattlespireLevelRow>? Table { get; }

    /// <summary>
    ///     Adds a mesh entry under its file name unless an earlier source already holds that name: the caller adds
    ///     3D.BSA's entries in directory order, then 3D.BS6's, then the loose files, so the first one added wins.
    /// </summary>
    /// <param name="fileName">The entry's or file's name (<c>7ARCH.3D</c>).</param>
    /// <param name="source">Where it is.</param>
    public void AddMesh(string fileName, BattlespireMeshSource source)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        _meshes.TryAdd(fileName, source);
    }

    /// <summary>
    ///     Where a level's mesh-list name resolves (see the type remarks), or null when no source holds it.
    /// </summary>
    /// <param name="name">The LFIL name as stored (<c>7arch</c>).</param>
    /// <returns>The source, or null.</returns>
    public BattlespireMeshSource? Mesh(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var fileName = name.EndsWith(MeshExtension, StringComparison.OrdinalIgnoreCase) ? name : name + MeshExtension;
        return _meshes.TryGetValue(fileName, out var source) ? source : null;
    }

    /// <summary>
    ///     The LEVELS.TXT lines that name a level file's stem (<c>DMKK</c> is named twice), in file order.
    /// </summary>
    /// <param name="stem">The level's upper-case stem.</param>
    /// <returns>The lines; none when no table was read.</returns>
    public IReadOnlyList<BattlespireLevelRow> LinesOf(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return Table is null
            ? []
            : Table.Where(row => string.Equals(row.Stem, stem, StringComparison.Ordinal)).ToList();
    }
}
