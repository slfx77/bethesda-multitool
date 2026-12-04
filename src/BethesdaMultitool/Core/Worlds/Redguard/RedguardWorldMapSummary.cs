using System.Globalization;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     What the catalog knows of one <c>maps\*.RGM</c> before any view loads: whether <see cref="RedguardRgmFile" /> reads
///     it, the scene reader's companion plan for it (<see cref="RedguardSceneCompanionPlan" />, from the same WORLD.INI
///     bytes the reader reads), the worlds that register it, whether its plan's terrain and its own ROB are present, its
///     placement counts and its content rectangle.
/// </summary>
/// <param name="File">The map file.</param>
/// <param name="Refusal">Why the map does not read, or null.</param>
/// <param name="Plan">The scene reader's companion plan (the unregistered plan for a map no world names).</param>
/// <param name="Registrations">The WORLD.INI worlds whose <c>world_map</c> names the map, in index order.</param>
/// <param name="TerrainPath">The plan's WLD on disk, or null when the plan names none or the install lacks it.</param>
/// <param name="HasArchive">Whether the map's own software or 3dfx ROB is present.</param>
/// <param name="Placements">MPOB, MPSO and MPSF rows.</param>
/// <param name="Content">The rectangle the map places things in, padded (<see cref="RedguardWorldExtent.Content" />).</param>
/// <param name="SceneReason">Why the map offers no 3D view, or null.</param>
internal sealed record RedguardWorldMapSummary(
    RedguardWorldMapFile File,
    string? Refusal,
    RedguardSceneCompanionPlan Plan,
    IReadOnlyList<RedguardWorld> Registrations,
    string? TerrainPath,
    bool HasArchive,
    int Placements,
    MapRectangle? Content,
    string? SceneReason)
{
    /// <summary>The selected hardware art bank, when the software ROB is absent.</summary>
    public string? FxArtDirectory { get; private init; }

    /// <summary>The map's identity.</summary>
    public string Stem => File.Stem;

    /// <summary>Whether <see cref="RedguardRgmFile" /> reads the map.</summary>
    public bool IsReadable => Refusal is null;

    /// <summary>Whether the map offers a 3D view.</summary>
    public bool HasScene => IsReadable && SceneReason is null;

    /// <summary>Whether the plan places a terrain the install holds: the map is an exterior.</summary>
    public bool HasTerrain => TerrainPath is not null;

    /// <summary>The world the plan takes (the first that registers the map), or null for an unregistered map.</summary>
    public int? PlanWorld => Plan.WorldIndex;

    /// <summary>Summarizes one map (see the type remarks).</summary>
    /// <param name="install">The install.</param>
    /// <param name="file">The map file.</param>
    /// <param name="registry">The install's WORLD.INI.</param>
    /// <param name="registrations">The worlds that name the map, in index order.</param>
    /// <param name="cancellationToken">Cancels the plan's read.</param>
    /// <returns>The summary.</returns>
    public static RedguardWorldMapSummary Read(RedguardWorldInstall install, RedguardWorldMapFile file,
        RedguardWorldRegistry registry, IReadOnlyList<RedguardWorld> registrations, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(registrations);
        var plan = PlanFor(registry, file.Stem + RedguardWorldInstall.MapExtension, cancellationToken);
        var terrain = plan.TerrainCandidate is { } candidate ? install.FindMapFile(candidate) : null;
        var softwareArchive = install.FindArtFile(plan.ArchiveName);
        var fxDirectory = softwareArchive is null ? install.FindFxArchiveDirectory(plan.ArchiveName) : null;
        var archive = softwareArchive is not null || fxDirectory is not null;
        RedguardRgmFile map;
        try
        {
            map = RedguardRgmFile.Parse(System.IO.File.ReadAllBytes(file.FullPath), file.FileName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new RedguardWorldMapSummary(file, file.FileName + " does not read: " + error.Message, plan,
                registrations, terrain, archive, 0, null, null)
            {
                FxArtDirectory = fxDirectory
            };
        }

        var placements = map.Placements.Count + map.StaticMeshes.Count + map.Flats.Count;
        return new RedguardWorldMapSummary(file, null, plan, registrations, terrain, archive, placements,
            RedguardWorldExtent.Content(map), FindSceneReason(map, plan, archive, terrain is not null))
        {
            FxArtDirectory = fxDirectory
        };
    }

    /// <summary>
    ///     The scene reader's companion plan for a map: read from WORLD.INI's bytes as the reader reads them, else (no
    ///     registry, or one the plan refuses) the unregistered plan, as the reader falls back.
    /// </summary>
    /// <param name="registry">The install's WORLD.INI.</param>
    /// <param name="mapName">The map's RGM basename.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The plan.</returns>
    public static RedguardSceneCompanionPlan PlanFor(RedguardWorldRegistry registry, string mapName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (registry.Bytes is not { } bytes)
        {
            return RedguardSceneCompanionPlan.WithoutRegistry(mapName);
        }

        try
        {
            using var stream = new MemoryStream(bytes, false);
            return RedguardSceneCompanionPlan.Read(stream, mapName, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return RedguardSceneCompanionPlan.WithoutRegistry(mapName);
        }
    }

    /// <summary>
    ///     Why the scene reader would place nothing, or more than the composer admits: it places a static, an object or an
    ///     actor's still (RG-3DC: an MPOB row whose object has a rest frame) only through the map's own ROB, a flat through
    ///     its TEXTURE file and the terrain through the plan's WLD, and declines a map that places none of them; null when
    ///     the 3D view is offered (design review D11: the actors count).
    /// </summary>
    internal static string? FindSceneReason(RedguardRgmFile map, RedguardSceneCompanionPlan plan, bool archive,
        bool terrain)
    {
        var meshes = map.StaticMeshes.Count +
                     map.Placements.Count(static row => row.HasMesh && row.MeshStem.Length > 0) +
                     map.Placements.Count(row => map.Animations.ActorFor(row)?.RestFrame is not null);
        var placed = meshes + map.Flats.Count + (terrain ? 1 : 0);
        if (placed > ModelSceneComposer.MaximumPlacements)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the map places {placed} meshes, actors, flats and terrain, more than the composer's {ModelSceneComposer.MaximumPlacements}");
        }

        if ((archive ? meshes : 0) + map.Flats.Count == 0 && !terrain)
        {
            return archive || meshes == 0
                ? "the map places no mesh, flat or terrain"
                : "the map's " + plan.ArchiveName + " is missing, and it places no flat or terrain";
        }

        return null;
    }
}
