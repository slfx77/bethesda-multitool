using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Resolves the mesh names a Redguard map places to the cut-1c documents of their meshes (cut-2 SCENE-3D plan, slice
///     S2), once per distinct name (without regard to case), so every placement of a mesh places the same document object
///     and the composer shares its meshes, materials and images.
/// </summary>
/// <remarks>
///     <para>
///         Resolution follows the legacy <c>RedguardMeshLibrary</c>, measured on all 41 retail ROBs: a name is looked up in
///         the map's OWN ROB only (<see cref="RedguardSceneArchive" />; a segment name is unique only inside its archive);
///         a nonempty segment is read as an XnGine <c>.3D</c> (<see cref="XnGineModelReader" />) and never falls back to a
///         loose namesake; an empty segment (size 0, whatever its type word) stands for the loose <c>3dart</c> <c>.3DC</c>
///         of its name, read by <see cref="Redguard3DcModelReader" /> (its keyframe is the rest pose, its later frames a
///         Step pose clip); a name the ROB does not hold, an unsafe name, an unreadable record and a missing loose file stay
///         unresolved with their reason, never an arbitrary pick.
///     </para>
///     <para>
///         Reading: the record is served from the scene's <see cref="RedguardSceneMeshSource" /> with its segment's ROB
///         container facts, under <c>bmt.game=redguard</c> (an RGM places only Redguard meshes), the scene's purpose and
///         native detail, a pixel codec shared by the whole scene (<see cref="RedguardSceneTextureCodec" />) and the
///         <see cref="RedguardSceneMemory.MeshReadCompanionAllowance" />; the mesh's own companions (TEXTURE files, the
///         palette, WORLD.INI) resolve through the scene read's resolver on behalf of the map. The placement shape is the
///         document without its native rows and diagnostics, which the composer would copy once per placement; the scene
///         keeps them once per distinct mesh.
///     </para>
/// </remarks>
internal sealed class RedguardSceneMeshes
{
    /// <summary>The <c>bmt.game</c> value every mesh read takes.</summary>
    public const string GameValue = "redguard";

    /// <summary>The path prefix of an inline segment's served record.</summary>
    public const string InlinePrefix = "rob/";

    /// <summary>The path prefix of a placeholder's served loose file.</summary>
    public const string LoosePrefix = "loose/";

    /// <summary>The extension an inline segment is served with (the archive view's <c>NAME.3D</c>).</summary>
    public const string MeshExtension = ".3D";

    private readonly RedguardSceneArchive _archive;
    private readonly Dictionary<string, RedguardSceneMesh> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationToken _cancellationToken;
    private readonly IXnGineTextureCodec _codec;
    private readonly ModelReadContext _context;
    private readonly IReadOnlyDictionary<string, string> _options;
    private readonly List<RedguardSceneMesh> _order = [];
    private readonly ModelCompanionResolver _resolver;
    private readonly RedguardSceneMeshSource _source;
    private readonly XnGineCompanionFiles _store;

    /// <summary>Creates the resolver for one map read.</summary>
    /// <param name="map">The map occurrence on whose behalf every companion is resolved.</param>
    /// <param name="mapName">The map's file name, quoted in each mesh's game evidence.</param>
    /// <param name="context">The map's read context (resolver, purpose, native detail, options, cache scope).</param>
    /// <param name="codec">The scene-wide pixel codec.</param>
    /// <param name="source">The scene's mesh source, which the reader owns and retires.</param>
    /// <param name="store">The scene's companion store (the loose .3DC files are read through it).</param>
    /// <param name="archive">The map's ROB outcome.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public RedguardSceneMeshes(ModelSourceItem map, string mapName, ModelReadContext context, IXnGineTextureCodec codec,
        RedguardSceneMeshSource source, XnGineCompanionFiles store, RedguardSceneArchive archive,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(mapName);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(archive);
        _context = context;
        _codec = codec;
        _source = source;
        _store = store;
        _archive = archive;
        _cancellationToken = cancellationToken;
        _resolver = (_, name, token) => context.CompanionResolver(map, name, token);
        _options = new Dictionary<string, string>(context.AppOptions, StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.GameOption] = GameValue,
            [BethesdaModelRegistration.GameEvidenceOption] =
                "placed by the Redguard map " + mapName + " (an RGM places only meshes of its own ROB)"
        };
    }

    /// <summary>Every name resolved so far, in first-use order.</summary>
    public IReadOnlyList<RedguardSceneMesh> Resolved => _order;

    /// <summary>Resolves one name once (see the type remarks).</summary>
    /// <param name="name">The name as a static or object requests it.</param>
    /// <returns>The resolution, resolved or with its reason.</returns>
    public RedguardSceneMesh Resolve(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _cancellationToken.ThrowIfCancellationRequested();
        if (!_byName.TryGetValue(name, out var mesh))
        {
            mesh = Load(name);
            _byName.Add(name, mesh);
            _order.Add(mesh);
        }

        return mesh;
    }

    /// <summary>The document with the same content but no native rows or diagnostics (see the type remarks).</summary>
    /// <param name="source">The placed document.</param>
    /// <returns>The placement-shape copy.</returns>
    public static ModelDocument PlacementShape(ModelDocument source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new ModelDocument(source.SourceFormat, source.Name, source.Scenes, source.Nodes, source.Meshes,
            materials: source.Materials, images: source.Images, samplers: source.Samplers,
            animations: source.Animations, defaultSceneIndex: source.DefaultSceneIndex,
            sourceIdentity: source.SourceIdentity, extrasJson: source.ExtrasJson, skins: source.Skins,
            diagnostics: null, units: source.Units, sourceBasis: source.SourceBasis, nativeStates: null,
            layerSets: source.LayerSets, palettes: source.Palettes, cameras: source.Cameras)
        {
            SourceProvenance = source.SourceProvenance,
            ReflectedFaces = source.ReflectedFaces
        };
    }

    /// <summary>Whether a basis is the scene's: +Y up, +Z forward, right-handed, normalized by the reader.</summary>
    /// <param name="basis">The candidate basis.</param>
    /// <returns>True for the scene's basis.</returns>
    public static bool IsSceneBasis(SceneSourceBasis? basis)
    {
        var scene = RedguardSceneUnits.Basis;
        return basis is not null && basis.Up == scene.Up && basis.Forward == scene.Forward &&
               basis.Handedness == scene.Handedness && basis.NormalizedByReader == scene.NormalizedByReader &&
               basis.Up == Vector3.UnitY;
    }

    private RedguardSceneMesh Load(string name)
    {
        var culture = CultureInfo.InvariantCulture;
        if (!RedguardSceneRob.IsSegmentName(name))
        {
            return Unresolved(name, string.Create(culture,
                $"'{name}' is not an archive-local ROB segment name (1 to {RedguardSceneRob.MaximumNameLength} printable " +
                $"characters without path syntax)"));
        }

        if (_archive.Directory is not { } directory)
        {
            return Unresolved(name, string.Create(culture,
                $"the map's {_archive.ArchiveName} is unavailable: {_archive.Reason}"));
        }

        if (!directory.Selected.TryGetValue(name, out var segment))
        {
            return Unresolved(name, string.Create(culture,
                $"{_archive.ArchiveName} holds no segment named {name} ({directory.EntryCount} segments)"));
        }

        return segment.PlaceholderName is { } loose ? LoadPlaceholder(name, segment, loose) : LoadInline(name, segment);
    }

    private RedguardSceneMesh LoadInline(string name, RedguardSceneMeshBytes segment)
    {
        var bytes = segment.Payload.ToArray();
        var entry = _source.Add(InlinePrefix + segment.Name + MeshExtension, bytes, _archive.SegmentFacts(segment),
            _archive.Provenance(segment));
        var item = new ModelSourceItem(_source, entry);
        ModelReadResult read;
        try
        {
            using var input = new MemoryStream(bytes, false);
            var context = new ModelReadContext(item, input, _context.CacheScope, _context.NativeDetail, _options,
                _resolver, _context.Purpose);
            read = new XnGineModelReader(_codec, RedguardSceneMemory.MeshReadCompanionAllowance).Read(item, context,
                _cancellationToken);
            _cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException or
                                          IOException)
        {
            return Unresolved(name, string.Create(CultureInfo.InvariantCulture,
                    $"{_archive.ArchiveName} segment {segment.Name} does not read as a Redguard .3D: {error.Message}"),
                RedguardSceneMeshOrigin.Inline, segment);
        }

        return Accept(name, RedguardSceneMeshOrigin.Inline, segment, null, null, read);
    }

    private RedguardSceneMesh LoadPlaceholder(string name, RedguardSceneMeshBytes segment, string looseName)
    {
        var culture = CultureInfo.InvariantCulture;
        var file = _store.TryRead(looseName, out var reason);
        _cancellationToken.ThrowIfCancellationRequested();
        if (file is null)
        {
            return Unresolved(name, string.Create(culture,
                    $"{_archive.ArchiveName} segment {segment.Name} is an empty placeholder for {looseName}: {reason}"),
                RedguardSceneMeshOrigin.Placeholder, segment);
        }

        var entry = _source.Add(LoosePrefix + file.FileName, file.Bytes, _archive.SegmentFacts(segment), file.Identity);
        var item = new ModelSourceItem(_source, entry);
        ModelReadResult read;
        try
        {
            using var input = new MemoryStream(file.Bytes, false);
            var context = new ModelReadContext(item, input, _context.CacheScope, _context.NativeDetail, _options,
                _resolver, _context.Purpose);
            read = new Redguard3DcModelReader(_codec, RedguardSceneMemory.MeshReadCompanionAllowance).Read(item, context,
                _cancellationToken);
            _cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException or
                                          IOException)
        {
            return Unresolved(name, string.Create(culture,
                    $"{_archive.ArchiveName} segment {segment.Name} is an empty placeholder for {file.FileName}, which " +
                    $"does not read as a Redguard .3DC: {error.Message}"),
                RedguardSceneMeshOrigin.Placeholder, segment, file.Item, file.Sha256);
        }

        return Accept(name, RedguardSceneMeshOrigin.Placeholder, segment, file.Item, file.Sha256, read);
    }

    private static RedguardSceneMesh Accept(string name, RedguardSceneMeshOrigin origin, RedguardSceneMeshBytes segment,
        ModelSourceItem? loose, string? looseSha256, ModelReadResult read)
    {
        var document = read.Document;
        if (document.Units is not { } units || units.MetersPerUnit != RedguardSceneUnits.Units.MetersPerUnit ||
            !IsSceneBasis(document.SourceBasis))
        {
            return Unresolved(name, string.Create(CultureInfo.InvariantCulture,
                    $"{segment.Name} read with units {document.Units?.MetersPerUnit} m per unit or another basis than the " +
                    $"scene's"),
                origin, segment, loose, looseSha256);
        }

        return new RedguardSceneMesh(name, origin, segment, loose, looseSha256, document, PlacementShape(document),
            read.Coverage, null);
    }

    private static RedguardSceneMesh Unresolved(string name, string reason,
        RedguardSceneMeshOrigin origin = RedguardSceneMeshOrigin.Absent, RedguardSceneMeshBytes? segment = null,
        ModelSourceItem? loose = null, string? looseSha256 = null)
    {
        return new RedguardSceneMesh(name, origin, segment, loose, looseSha256, null, null, null, reason);
    }
}
