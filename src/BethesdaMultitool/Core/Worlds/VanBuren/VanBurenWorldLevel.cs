using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>One level, read: its placements, its geometry, its walk grid and where all of it lies.</summary>
internal sealed class VanBurenWorldLevel
{
    /// <summary>The margin around a level that only its placements frame, in world units.</summary>
    public const double PlacementMargin = 4;

    /// <summary>The walk grid's cell side when no scene states one; every scene that states it says this.</summary>
    public const float DefaultCellSize = 0.5f;

    private TopDownImage?[]? _pictures;

    private VanBurenWorldLevel(VanBurenWorldLevelFile file)
    {
        File = file;
        EntryId = VanBurenWorldIds.Level(file.Stem);
    }

    /// <summary>The level's members.</summary>
    public VanBurenWorldLevelFile File { get; }

    /// <summary>The level's entry id.</summary>
    public string EntryId { get; }

    /// <summary>The placements, or null for a scene that no map names.</summary>
    public VanBurenMapFile? Map { get; private init; }

    /// <summary>The English name of each placed entity, or null for one whose template states none.</summary>
    public IReadOnlyList<string?> EntityNames { get; private init; } = [];

    /// <summary>The geometry, or null when the level has no scene.</summary>
    public VanBurenSceneGeometry? Scene { get; private init; }

    /// <summary>The walk grid, or null.</summary>
    public VanBurenWalkGrid? WalkGrid { get; private init; }

    /// <summary>The developers' area map, when it has the walk grid's size and so lies on it cell by cell.</summary>
    public DecodedImage? AreaMap { get; private init; }

    /// <summary>Where the scene lies on the map, or where the placements do without one.</summary>
    public MapRectangle Bounds { get; private init; }

    /// <summary>Where the walk grid lies on the map, or null without a grid.</summary>
    public MapRectangle? GridBounds { get; private init; }

    /// <summary>
    ///     The light that the map's header gives to what stands in the level, 0 to 1 a channel; see <see
    ///     cref="AmbientAssumed" />. The level's own surfaces do not take it (<see cref="VanBurenShader" />).
    /// </summary>
    public Vector3 Ambient { get; private init; } = Vector3.One;

    /// <summary>
    ///     Whether <see cref="Ambient" /> is white because nothing lights what stands in the level: the map stores
    ///     black or no map names the scene, and the scene places no light. In the game an object is black there; here
    ///     it shows its own vertex light. ⚠ A black map whose scene places lights keeps its black.
    /// </summary>
    public bool AmbientAssumed { get; private init; }

    /// <summary>Reads a level's members; its pictures are read later (<see cref="Pictures" />).</summary>
    /// <param name="install">The install.</param>
    /// <param name="file">The level's members.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The level.</returns>
    /// <exception cref="InvalidDataException">The map or the scene does not read.</exception>
    public static VanBurenWorldLevel Load(VanBurenWorldInstall install, VanBurenWorldLevelFile file,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(file);
        var map = file.Map is { } mapEntry
            ? VanBurenMapFile.Parse(install.ReadMember(mapEntry), file.MapName ?? file.Stem)
            : null;
        cancellationToken.ThrowIfCancellationRequested();
        VanBurenSceneGeometry? scene = null;
        MapRectangle? frame = null;
        var cell = DefaultCellSize;
        if (file.Scene is { } sceneEntry)
        {
            var bytes = install.ReadMember(sceneEntry);
            scene = VanBurenSceneGeometry.Parse(bytes, file.Stem);
            frame = VanBurenWorldFrame.Rectangle(scene.Minimum, scene.Maximum);
            if (VanBurenSceneFile.TryReadLevelGrid(bytes, VanBurenSceneFile.Parse(bytes, file.Stem), out _, out _,
                    out var stated, out _))
            {
                cell = stated;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var grid = file.WalkGrid is { } gridEntry &&
                   VanBurenWalkGrid.TryParse(install.ReadMember(gridEntry), file.Stem, out var parsed, out _)
            ? parsed
            : null;
        var bounds = frame ?? PlacementBounds(map);
        // The grid's first row is the scene's LOW Z edge, which is the map's bottom.
        MapRectangle? gridBounds = grid is null
            ? null
            : new MapRectangle(bounds.X, bounds.Y + bounds.Height - grid.Height * cell, grid.Width * cell,
                grid.Height * cell);
        var area = grid is not null && file.AreaMap is { } areaEntry ? install.ReadPicture(areaEntry) : null;
        var stored = map is null ? Vector3.Zero : Color(map.Header.ColourA);
        var unlit = stored == Vector3.Zero && scene is not { LightGrid: not null, Lights.Count: > 0 };
        return new VanBurenWorldLevel(file)
        {
            Map = map,
            EntityNames = map is null ? [] : [.. map.Entities.Select(entity => install.ObjectName(entity.Template))],
            Scene = scene,
            WalkGrid = grid,
            AreaMap = area is not null && area.Width == grid!.Width && area.Height == grid.Height ? area : null,
            Bounds = bounds,
            GridBounds = gridBounds,
            Ambient = unlit ? Vector3.One : stored,
            AmbientAssumed = unlit
        };
    }

    /// <summary>The placed lights that reach an entity: the game asks for the cell that its position lies in.</summary>
    /// <param name="entity">Its place in the map's list of entities.</param>
    /// <returns>The lights.</returns>
    public IReadOnlyList<VanBurenSceneLight> LightsOn(int entity)
    {
        var position = Map!.Entities[entity].Position;
        return Scene?.LightsAt(new Vector3(position.X, position.Y, position.Z)) ?? [];
    }

    /// <summary>The light on a placed object's vertices.</summary>
    /// <param name="entity">
    ///     Its place in the map's list of entities, or null for one that no placed light reaches.
    /// </param>
    /// <returns>The light, or null for an entity that the map does not place.</returns>
    public VanBurenVertexLight? LightOn(int? entity)
    {
        if (entity is not { } index)
        {
            return VanBurenVertexLight.White with { Ambient = Ambient };
        }

        return index >= (Map?.Entities.Count ?? 0)
            ? null
            : new VanBurenVertexLight(Ambient, LightsOn(index),
                VanBurenWorldSceneBuilder.Place(Map!.Entities[index].Position, Map.Entities[index].Rotation));
    }

    /// <summary>
    ///     The scene's textures and light map pages by their place in its name list, read once: a name no triangle
    ///     uses, one the build does not hold and one that does not decode are null.
    /// </summary>
    /// <param name="install">The install.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The pictures.</returns>
    public TopDownImage?[] Pictures(VanBurenWorldInstall install, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        if (_pictures is { } loaded)
        {
            return loaded;
        }

        var pictures = new TopDownImage?[Scene?.TextureNames.Count ?? 0];
        var seen = new bool[pictures.Length];
        foreach (var run in Scene?.Leaves.SelectMany(static leaf => leaf.Runs) ?? [])
        {
            Use(run.Texture - 1);
            Use(run.LightMap > 0 ? Scene!.TextureCount + run.LightMap - 1 : -1);
        }

        _pictures = pictures;
        return pictures;

        void Use(int index)
        {
            if (index < 0 || seen[index])
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            seen[index] = true;
            pictures[index] = install.ReadTexture(Scene!.TextureNames[index]);
        }
    }

    /// <summary>The pictures a run of triangles is drawn with, those that do not read left out.</summary>
    /// <param name="scene">The scene.</param>
    /// <param name="shader">The run's shader.</param>
    /// <param name="run">The run.</param>
    /// <param name="pictures">The scene's pictures (<see cref="Pictures" />).</param>
    /// <returns>The places of the texture and of the light map page in the list, -1 for none.</returns>
    public static (int Picture, int Page) PicturesOf(VanBurenSceneGeometry scene, VanBurenShader shader,
        VanBurenSceneRun run, IReadOnlyList<TopDownImage?> pictures)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(pictures);
        var picture = shader.Textured ? run.Texture - 1 : -1;
        var page = shader.LightMapped && run.LightMap > 0 ? scene.TextureCount + run.LightMap - 1 : -1;
        return (picture >= 0 && pictures[picture] is not null ? picture : -1,
            page >= 0 && pictures[page] is not null ? page : -1);
    }

    /// <summary>The placed objects that the 3D view draws: those whose template has a model in this build.</summary>
    /// <param name="install">The install.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The objects, in the map's order.</returns>
    public IReadOnlyList<VanBurenWorldObject> Objects(VanBurenWorldInstall install,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        var objects = new List<VanBurenWorldObject>();
        for (var index = 0; index < (Map?.Entities.Count ?? 0); index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (install.Placed(Map!.Entities[index].Template) is { } placed)
            {
                objects.Add(new VanBurenWorldObject(index, placed.Model, placed.Key,
                    VanBurenWorldSceneBuilder.Bounds(placed.Meshes)));
            }
        }

        return objects;
    }

    /// <summary>Every position a map states, entry point slots left at zero excepted.</summary>
    /// <param name="map">The map.</param>
    /// <returns>The positions.</returns>
    internal static IEnumerable<VanBurenVector3> Positions(VanBurenMapFile map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.Entities.Select(static entity => entity.Position)
            .Concat(map.Effects.Select(static effect => effect.Position))
            .Concat(map.EntryPoints.Where(static point => point.Position != default)
                .Select(static point => point.Position))
            .Concat(map.Triggers.SelectMany(static trigger => trigger.Points))
            .Concat(map.Paths.SelectMany(static path => path.Points).Select(static point => point.Position))
            .Concat(map.NavPoints.Select(static point => point.Position))
            .Concat(map.Sounds.Select(static sound => sound.Position))
            .Concat(map.Notes.Select(static note => note.Position));
    }

    private static MapRectangle PlacementBounds(VanBurenMapFile? map)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        foreach (var point in map is null ? [] : Positions(map).Select(VanBurenWorldFrame.ToMap))
        {
            left = Math.Min(left, point.X);
            top = Math.Min(top, point.Y);
            right = Math.Max(right, point.X);
            bottom = Math.Max(bottom, point.Y);
        }

        return left > right
            ? new MapRectangle(-PlacementMargin, -PlacementMargin, 2 * PlacementMargin, 2 * PlacementMargin)
            : new MapRectangle(left - PlacementMargin, top - PlacementMargin, right - left + 2 * PlacementMargin,
                bottom - top + 2 * PlacementMargin);
    }

    private static Vector3 Color(byte[] stored)
    {
        return stored.Length < 3 ? Vector3.Zero : new Vector3(stored[0], stored[1], stored[2]) / 255f;
    }
}
