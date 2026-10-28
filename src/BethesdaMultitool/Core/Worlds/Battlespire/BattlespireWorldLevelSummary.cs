using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>Where a level's bytes come from.</summary>
internal enum BattlespireLevelOrigin
{
    /// <summary>An entry of <c>GAMEDATA\BS6.BSA</c>.</summary>
    Archive,

    /// <summary>A loose <c>GAMEDATA\*.BS6</c> (retail: DMKA, DMOG and DMZR).</summary>
    Loose
}

/// <summary>
///     What the catalog knows of one level before any view loads: where it comes from, its bytes (kept, so a load never
///     reopens the archive; the 48 retail levels hold 2.9 MB), its row counts from <see cref="Bs6File" />, its content
///     rectangle and whether the scene reader would compose it.
/// </summary>
/// <param name="DocumentId">The level's identity (<see cref="BattlespireWorldIds.Level" />).</param>
/// <param name="FileName">The level's file or entry name as the install spells it.</param>
/// <param name="Origin">Where the bytes come from.</param>
/// <param name="ArchiveIndex">The entry's position in the BS6.BSA directory, or -1 for a loose level.</param>
/// <param name="Repeat">0 for the first level of its name, k for the k-th later one (no retail install has one).</param>
/// <param name="Bytes">The level's bytes.</param>
/// <param name="SpansLevel">Whether the GNRL chunk spans the whole level, which the scene reader requires.</param>
/// <param name="MeshNames">LFIL names.</param>
/// <param name="Placements">OBJD placements.</param>
/// <param name="PlacementsOutOfRange">OBJD placements whose IDFI indexes outside the mesh list.</param>
/// <param name="Lights">LITD lights.</param>
/// <param name="Flats">FLAD flats.</param>
/// <param name="DrawnFlats">FLADs GAME.EXE draws (no marker test matches, a sprite is named).</param>
/// <param name="Markers">FLADs GAME.EXE turns into markers (<see cref="Bs6FlatRules" />).</param>
/// <param name="Content">The padded rectangle the level places things in (<see cref="BattlespireWorldExtent.Content" />).</param>
/// <param name="SceneReason">Why the level offers no 3D view, or null.</param>
internal sealed record BattlespireWorldLevelSummary(
    string DocumentId,
    string FileName,
    BattlespireLevelOrigin Origin,
    int ArchiveIndex,
    int Repeat,
    byte[] Bytes,
    bool SpansLevel,
    int MeshNames,
    int Placements,
    int PlacementsOutOfRange,
    int Lights,
    int Flats,
    int DrawnFlats,
    int Markers,
    MapRectangle? Content,
    string? SceneReason)
{
    /// <summary>The level's upper-case file stem.</summary>
    public string Stem => BattlespireWorldIds.Stem(FileName);

    /// <summary>Whether the level offers a 3D view.</summary>
    public bool HasScene => SceneReason is null;

    /// <summary>
    ///     The level's door zone records (<see cref="Bs6ZoneRecord" />), in file order, read when the catalog summarizes
    ///     the level; empty when it holds none. The world source indexes the records of the levels LEVELS.TXT reaches by the
    ///     sub-level each names (docs/formats/battlespire-game-exe-sky-water-20261027.md section 5).
    /// </summary>
    public IReadOnlyList<Bs6ZoneRecord> Zones { get; init; } = [];

    /// <summary>Where the level comes from, for details: <c>L1.BS6 in BS6.BSA (entry 31)</c> or <c>DMKA.BS6, loose in GAMEDATA</c>.</summary>
    /// <returns>The description.</returns>
    public string DescribeSource()
    {
        return Origin == BattlespireLevelOrigin.Archive
            ? string.Create(CultureInfo.InvariantCulture,
                $"{FileName} in {BattlespireWorldInstall.LevelArchiveName} (entry {ArchiveIndex})")
            : FileName + ", loose in " + BattlespireWorldInstall.GameDataDirectoryName;
    }

    /// <summary>Summarizes one level's bytes (see the type remarks).</summary>
    /// <param name="documentId">The identity the catalog gives the level.</param>
    /// <param name="fileName">The file or entry name.</param>
    /// <param name="origin">Where the bytes come from.</param>
    /// <param name="archiveIndex">The BS6.BSA directory position, or -1.</param>
    /// <param name="repeat">0, or the level's position among later levels of its name.</param>
    /// <param name="bytes">The level's bytes.</param>
    /// <returns>The summary.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a level <see cref="Bs6File" /> reads.</exception>
    public static BattlespireWorldLevelSummary Read(string documentId, string fileName, BattlespireLevelOrigin origin,
        int archiveIndex, int repeat, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(bytes);
        var file = Bs6File.Parse(bytes, fileName);
        var spans = (long)file.Root.Payload.Length + 8 == bytes.Length;
        var outOfRange = file.Objects.Count(placed => placed.MeshIndex < 0 || placed.MeshIndex >= file.MeshNames.Count);
        int markers = 0, drawn = 0, named = 0;
        foreach (var flat in file.Flats)
        {
            if (string.IsNullOrEmpty(flat.FileName))
            {
                continue;
            }

            named++;
            if (Bs6FlatRules.MarkerRuleOf(flat.FileName) is null)
            {
                drawn++;
            }
            else
            {
                markers++;
            }
        }

        var reason = FindSceneReason(file, bytes.Length, spans, file.Objects.Count - outOfRange, drawn, named);
        return new BattlespireWorldLevelSummary(documentId, fileName, origin, archiveIndex, repeat, bytes, spans,
            file.MeshNames.Count, file.Objects.Count, outOfRange, file.Lights.Count, file.Flats.Count, drawn, markers,
            BattlespireWorldExtent.Content(file), reason)
        {
            Zones = Bs6ZoneRecord.Find(file)
        };
    }

    /// <summary>
    ///     Why the scene reader would decline the level, or null when the 3D view is offered: it requires the GNRL chunk to
    ///     span the level (<c>Bs6SceneLevel</c>), refuses more placements and named flats than the composer admits
    ///     (<c>Bs6SceneMemory.Measure</c>), and declines a level that places nothing; only a mesh placement or a drawn flat
    ///     places anything (markers are never drawn).
    /// </summary>
    private static string? FindSceneReason(Bs6File file, int length, bool spans, int inRange, int drawn, int named)
    {
        if (!spans)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"its GNRL chunk spans {file.Root.Payload.Length + 8L} of its {length} bytes");
        }

        if ((long)inRange + named > ModelSceneComposer.MaximumPlacements)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"it places {inRange} meshes and {named} flats, more than the composer's {ModelSceneComposer.MaximumPlacements}");
        }

        return inRange + drawn == 0 ? "it places no mesh and no drawn flat" : null;
    }
}
