using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Granny;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>The members of one level, as <c>resource.rht</c> names them.</summary>
/// <param name="Stem">The name they share.</param>
/// <param name="MapName">The map's own name in the index, or null when no map names the scene.</param>
/// <param name="Map">The <c>EMAP</c> file, or null for a scene alone.</param>
/// <param name="Scene">The <c>8TRE</c> scene, or null when the build holds none.</param>
/// <param name="WalkGrid">The walk grid, or null.</param>
/// <param name="AreaMap">The area map picture, or null.</param>
/// <param name="Placements">How many entities the map places.</param>
/// <param name="Refusal">Why the map does not read, or null.</param>
internal sealed record VanBurenWorldLevelFile(
    string Stem,
    string? MapName,
    VanBurenResourceEntry? Map,
    VanBurenResourceEntry? Scene,
    VanBurenResourceEntry? WalkGrid,
    VanBurenResourceEntry? AreaMap,
    int Placements,
    string? Refusal);

/// <summary>
///     The levels of a Van Buren install: which archive members make up each, and the reading of those members.
/// </summary>
/// <remarks>
///     The maps (type 1300), scenes (400), walk grids (1700) and area map pictures (200) of the build carry one name,
///     the stem a map's header states, and <c>resource.rht</c> gives each name its archive and position. The index
///     names the map file itself differently (<c>00_03_Tutorial_Junktown</c>, <c>zz_TestMapsMarkTest</c>). Of the
///     build's 38 maps 35 have a scene, and 4 of its 39 scenes belong to no map (measured December 15, 2026).
/// </remarks>
internal sealed class VanBurenWorldInstall : IVanBurenFigureSource
{
    /// <summary>What the index's name of a test level's map opens with.</summary>
    public const string TestPrefix = "zz_TestMaps";

    /// <summary>What an area map picture's name adds to its level's.</summary>
    public const string AreaMapSuffix = "_AM";

    /// <summary>What a creature's template ends with in a map's citation.</summary>
    private const string CreatureKind = ".CRT";

    private readonly Dictionary<(uint Type, string Name), VanBurenResourceEntry> _byName = [];
    private readonly Dictionary<string, VanBurenFigure?> _figures = new(StringComparer.OrdinalIgnoreCase);
    private readonly VanBurenResourceIndex _index;
    private readonly Dictionary<string, VanBurenB3DFile?> _models = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _root;
    private readonly Lazy<VanBurenStringTable?> _strings;
    private readonly Dictionary<string, VanBurenEntityTemplate?> _templates = new(StringComparer.OrdinalIgnoreCase);

    private VanBurenWorldInstall(string root, VanBurenResourceIndex index)
    {
        _root = root;
        _index = index;
        _strings = new Lazy<VanBurenStringTable?>(() => VanBurenRecordSource.ReadStringTable(root));
        foreach (var entry in index.Entries)
        {
            _byName.TryAdd((entry.TypeId, entry.Name.ToUpperInvariant()), entry);
        }
    }

    /// <summary>Opens an install: its resource index is read and nothing else.</summary>
    /// <param name="root">The folder that holds <c>resource.rht</c> and <c>data</c>.</param>
    /// <returns>The install.</returns>
    /// <exception cref="InvalidDataException">The folder has no index that reads.</exception>
    public static VanBurenWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        return VanBurenRecordSource.ReadResourceIndex(root) is { } index
            ? new VanBurenWorldInstall(root, index)
            : throw new InvalidDataException(root + " has no " + VanBurenResourceIndex.FileName +
                                             " that reads, and only that file names the archives' members.");
    }

    /// <summary>Every level: the maps, then the scenes that no map names.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The levels, in the index's order.</returns>
    public IReadOnlyList<VanBurenWorldLevelFile> List(CancellationToken cancellationToken)
    {
        var levels = new List<VanBurenWorldLevelFile>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in _index.Entries.Where(static entry => entry.TypeId == VanBurenResourceIndex.MapType))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var level = Read(entry);
            if (!taken.Add(level.Stem))
            {
                level = level with { Stem = entry.Name };
                taken.Add(entry.Name);
            }

            levels.Add(level);
        }

        foreach (var entry in _index.Entries.Where(entry =>
                     entry.TypeId == VanBurenResourceIndex.SceneType && taken.Add(entry.Name)))
        {
            levels.Add(Companions(entry.Name, null, null, 0));
        }

        return levels;
    }

    /// <summary>Reads one member.</summary>
    /// <param name="entry">The member.</param>
    /// <returns>Its bytes.</returns>
    /// <exception cref="IOException">The archive is missing or cannot be read.</exception>
    /// <exception cref="InvalidDataException">The archive has no such member.</exception>
    public byte[] ReadMember(VanBurenResourceEntry entry)
    {
        var path = HostPath.TryResolveExisting(_root, @"data\" + entry.Group + ".grp")
                   ?? throw new FileNotFoundException("The install has no data\\" + entry.Group + ".grp.");
        return VanBurenGrpArchive.ReadMember(path, entry.Index);
    }

    /// <summary>
    ///     The English name of a placed object: its template's name string. Most templates carry none (178 of 285).
    /// </summary>
    /// <param name="template">The template as a map cites it, for example <c>CrittersCow.CRT</c>.</param>
    /// <returns>The name, or null.</returns>
    public string? ObjectName(string template)
    {
        return Template(template) is { } read &&
               VanBurenRecordSource.Resolve(_strings.Value, read.NameId) is { Length: > 0 } text
            ? text
            : null;
    }

    /// <summary>What a placement draws: a creature as it stands there, or the model of an object's template.</summary>
    /// <param name="template">The template as a map cites it.</param>
    /// <returns>It, or null when the build lacks the template, its mesh or a triangle in it.</returns>
    public VanBurenWorldPlacedModel? Placed(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return ReadPlaced(IsCreature(template) ? template : Template(template)?.Model ?? string.Empty);
    }

    /// <summary>Reads what a placement draws.</summary>
    /// <param name="key">Its <see cref="VanBurenWorldPlacedModel.Key" />, in any case.</param>
    /// <returns>It, or null for a key the install does not serve.</returns>
    public VanBurenWorldPlacedModel? ReadPlaced(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (IsCreature(key))
        {
            return Figure(key) is { } figure ? new VanBurenWorldPlacedModel(figure.Model, key, figure.Meshes) : null;
        }

        return ReadModel(key) is { } model && model.Meshes.Any(static mesh => mesh.TriangleCount > 0)
            ? new VanBurenWorldPlacedModel(model.Name, key, VanBurenJoinedPicture.MeshesOf(model))
            : null;
    }

    /// <summary>Decodes a texture as the top view and the 3D documents take it.</summary>
    /// <param name="reference">The name as the scene or the model lists it; its extension is not read.</param>
    /// <returns>The picture, or null when the build holds none of that name or it does not decode.</returns>
    public TopDownImage? ReadTexture(string reference)
    {
        return ReadPicture(reference) is { } picture
            ? new TopDownImage(picture.Width, picture.Height, picture.Pixels.ToArray())
            : null;
    }

    /// <summary>Reads a model, once.</summary>
    /// <param name="name">The model's name.</param>
    /// <returns>The model, or null when the build holds none of that name or it does not read.</returns>
    public VanBurenB3DFile? ReadModel(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_models.TryGetValue(name, out var model))
        {
            model = Find(VanBurenResourceIndex.MeshType, name) is { } entry &&
                    TryRead(entry) is { } bytes && VanBurenB3DFile.TryParse(bytes, entry.Name, out var read, out _)
                ? read
                : null;
            _models.Add(name, model);
        }

        return model;
    }

    /// <summary>Decodes the picture a scene's texture name means.</summary>
    /// <param name="reference">The name as the scene lists it; its extension is not read.</param>
    /// <returns>The picture, or null when the build holds none of that name or it does not decode.</returns>
    public DecodedImage? ReadPicture(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return Find(VanBurenResourceIndex.TextureType, Path.ChangeExtension(reference, null)) is { } entry
            ? ReadPicture(entry)
            : null;
    }

    /// <summary>Decodes a picture member.</summary>
    /// <param name="entry">The member.</param>
    /// <returns>The picture, or null when it does not decode.</returns>
    public DecodedImage? ReadPicture(VanBurenResourceEntry entry)
    {
        try
        {
            var bytes = ReadMember(entry);
            if (VanBurenPicture.ExtensionOf(bytes, bytes.Length) is not { } extension)
            {
                return null;
            }

            var picture = StandardImageDecoder.Decode(bytes, entry.Name + extension);
            return new DecodedImage(picture.Width, picture.Height, picture.Pixels);
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    byte[]? IVanBurenFigureSource.FigureTemplate(string name)
    {
        return FindTemplate(name) is { } entry ? TryRead(entry) : null;
    }

    /// <inheritdoc />
    VanBurenB3DFile? IVanBurenFigureSource.FigureModel(string name)
    {
        return ReadModel(name);
    }

    /// <inheritdoc />
    Gr2Skeleton? IVanBurenFigureSource.FigureSkeleton(string model)
    {
        return ReadGranny(VanBurenResourceIndex.SkeletonType, model)?.Skeletons is [var first, ..] ? first : null;
    }

    /// <inheritdoc />
    Gr2AnimationClip? IVanBurenFigureSource.FigureClip(string name)
    {
        return ReadGranny(VanBurenResourceIndex.ClipType, name)?.Animations is [var first, ..] ? first : null;
    }

    private static bool IsCreature(string key)
    {
        return key.EndsWith(CreatureKind, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A creature as a map places it, built once, or null without its template or its model.</summary>
    private VanBurenFigure? Figure(string template)
    {
        if (!_figures.TryGetValue(template, out var figure))
        {
            figure = VanBurenFigureBuilder.Build(template, this);
            _figures.Add(template, figure);
        }

        return figure;
    }

    private Gr2File? ReadGranny(uint type, string name)
    {
        if (Find(type, name) is not { } entry || TryRead(entry) is not { } bytes)
        {
            return null;
        }

        try
        {
            return VanBurenGrannyFile.Parse(bytes, entry.Name);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The template a map cites, read once, or null when the build lacks it or it does not read.</summary>
    private VanBurenEntityTemplate? Template(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (!_templates.TryGetValue(template, out var read))
        {
            read = FindTemplate(template) is { } found && TryRead(found) is { } bytes &&
                   VanBurenEntityTemplate.TryParse(bytes, template, out var parsed, out _)
                ? parsed
                : null;
            _templates.Add(template, read);
        }

        return read;
    }

    private VanBurenResourceEntry? FindTemplate(string template)
    {
        var name = Path.GetFileNameWithoutExtension(template);
        var group = "_" + Path.GetExtension(template).TrimStart('.');
        return _index.Entries.Where(entry =>
                entry.Group.Equals(group, StringComparison.OrdinalIgnoreCase) &&
                entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(static entry => (VanBurenResourceEntry?)entry).FirstOrDefault();
    }

    /// <summary>A member's bytes, or null when they cannot be read.</summary>
    private byte[]? TryRead(VanBurenResourceEntry entry)
    {
        try
        {
            return ReadMember(entry);
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private VanBurenWorldLevelFile Read(VanBurenResourceEntry entry)
    {
        try
        {
            return VanBurenMapFile.TryParse(ReadMember(entry), entry.Name, out var map, out var error)
                ? Companions(map.Header.Stem, entry, null, map.Entities.Count)
                : Companions(entry.Name, entry, error, 0);
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Companions(entry.Name, entry, failure.Message, 0);
        }
    }

    private VanBurenWorldLevelFile Companions(string stem, VanBurenResourceEntry? map, string? refusal, int placements)
    {
        return new VanBurenWorldLevelFile(stem, map?.Name, map, Find(VanBurenResourceIndex.SceneType, stem),
            Find(VanBurenResourceIndex.WalkGridType, stem),
            Find(VanBurenResourceIndex.TextureType, stem + AreaMapSuffix), placements, refusal);
    }

    private VanBurenResourceEntry? Find(uint type, string name)
    {
        return _byName.TryGetValue((type, name.ToUpperInvariant()), out var entry) ? entry : null;
    }
}
