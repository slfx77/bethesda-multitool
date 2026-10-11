using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Resolves a level's LFIL names to the cut-1c XnGine documents of their meshes (cut-2 SCENE-3D plan, slice S1), once
///     per distinct name, so every placement of a mesh places the same document object and the composer shares its
///     meshes, materials and images.
/// </summary>
/// <remarks>
///     <para>
///         Resolution: the name plus <c>.3D</c> (unless it already ends so) is asked of the read context's companion
///         resolver once, which BMT's shell serves from <see cref="ClassicModelCompanions" />: an entry of 3D.BSA, then of
///         3D.BS6, then a loose <c>.3D</c> beside them, the legacy <c>BattlespireMeshLibrary</c>'s order. No answer leaves the
///         name unresolved; several answers at the first location that has any are an ambiguity, also unresolved (never an
///         arbitrary pick; retail has no duplicate name in either archive).
///     </para>
///     <para>
///         Reading: the record is read under <see cref="Bs6SceneMemory.MeshRecordBound" /> (a larger record is not loaded
///         and stays unresolved, which keeps the item inside its estimate) and passed to <see cref="XnGineModelReader" />
///         with the scene's purpose, native detail and resolver, the <see cref="Bs6SceneMemory.MeshCompanionAllowance" />
///         companion allowance, and <c>bmt.game=battlespire</c>: a BS6 level lists only Battlespire meshes, so the game is
///         the level's, and the identity's first step fixes the 10-byte plane headers and the Battlespire unit row. A
///         record the reader refuses (a 3dfx tag, the .3DC shape, a corrupt record) stays unresolved with the reader's
///         message, as the legacy library leaves a record that does not parse.
///     </para>
///     <para>
///         The placement shape: the document without its native rows and diagnostics, because the composer copies both
///         once per placement (Shared <c>ModelCompositionBuilder.Append</c>), which would multiply them by the placement
///         count (a mesh placed 36 times) and run into the 4,096-diagnostic document bound; the scene keeps each distinct
///         mesh's rows and diagnostics once (<see cref="Bs6SceneComposition" />).
///     </para>
///     <para>
///         Lit (the world view only, plan slice B10): with a <see cref="Bs6SceneLighting" />, each placement shape is
///         prepared from the record as soon as it is read (<see cref="Bs6SceneLighting.PrepareMesh" />: its plane layout,
///         checked), and the scene lights it per placement afterwards; the shape and the full document, whose native rows the
///         scene keeps, stay as read (lighting only appends materials, images and primitives, so every index its rows name
///         keeps its meaning). Without one, nothing changes.
///     </para>
/// </remarks>
internal sealed class Bs6SceneMeshes
{
    /// <summary>The <c>bmt.game</c> value every mesh read takes.</summary>
    public const string GameValue = "battlespire";

    /// <summary>The extension a mesh name is asked for with.</summary>
    public const string MeshExtension = ".3D";

    private readonly Dictionary<string, Bs6SceneMesh> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationToken _cancellationToken;
    private readonly ModelReadContext _context;
    private readonly ModelSourceItem _level;
    private readonly IReadOnlyDictionary<string, string> _options;
    private readonly List<Bs6SceneMesh> _order = [];
    private readonly IXnGineTextureCodec _codec;
    private readonly Bs6SceneLighting? _lighting;

    /// <summary>Creates the resolver for one level read.</summary>
    /// <param name="level">The level occurrence whose companions are resolved.</param>
    /// <param name="levelName">The level's name, quoted in each mesh's game evidence.</param>
    /// <param name="context">The level's read context (resolver, purpose, native detail, options).</param>
    /// <param name="codec">The pixel codec the mesh reads use (a spy in tests).</param>
    /// <param name="lighting">The lit read's lighting (the world view only), or null to keep every mesh as read.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public Bs6SceneMeshes(ModelSourceItem level, string levelName, ModelReadContext context, IXnGineTextureCodec codec,
        Bs6SceneLighting? lighting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(levelName);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        _level = level;
        _context = context;
        _cancellationToken = cancellationToken;
        _codec = codec;
        _lighting = lighting;
        var options = new Dictionary<string, string>(context.AppOptions, StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.GameOption] = GameValue,
            [BethesdaModelRegistration.GameEvidenceOption] =
                "listed by the LFIL mesh list of the Battlespire level " + levelName + " (BS6 levels are Battlespire's)"
        };
        _options = options;
    }

    /// <summary>Every name resolved so far, in first-use order.</summary>
    public IReadOnlyList<Bs6SceneMesh> Resolved => _order;

    /// <summary>The bytes of every record read so far.</summary>
    public long RecordBytes { get; private set; }

    /// <summary>Resolves one LFIL name once (see the type remarks).</summary>
    /// <param name="listName">The name as the level lists it.</param>
    /// <returns>The resolution, resolved or with its reason.</returns>
    public Bs6SceneMesh Resolve(string listName)
    {
        ArgumentNullException.ThrowIfNull(listName);
        _cancellationToken.ThrowIfCancellationRequested();
        if (!_byName.TryGetValue(listName, out var mesh))
        {
            mesh = Load(listName);
            _byName.Add(listName, mesh);
            _order.Add(mesh);
        }

        return mesh;
    }

    /// <summary>The document with the same content but no native rows or diagnostics (see the type remarks).</summary>
    /// <param name="source">The mesh document.</param>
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

    private Bs6SceneMesh Load(string listName)
    {
        var culture = CultureInfo.InvariantCulture;
        var requested = listName.EndsWith(MeshExtension, StringComparison.OrdinalIgnoreCase)
            ? listName
            : listName + MeshExtension;
        if (string.IsNullOrWhiteSpace(listName))
        {
            return Unresolved(listName, requested, "the LFIL name is empty");
        }

        IReadOnlyList<ModelSourceItem> found;
        try
        {
            found = _context.CompanionResolver(_level, requested, _cancellationToken).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException error)
        {
            return Unresolved(listName, requested,
                string.Create(culture, $"the companion resolver refused {requested}: {error.Message}"));
        }

        _cancellationToken.ThrowIfCancellationRequested();
        if (found.Count == 0)
        {
            return Unresolved(listName, requested,
                string.Create(culture, $"{requested} is in no mesh source (3D.BSA, 3D.BS6 or a loose .3D beside them)"));
        }

        if (found.Count > 1)
        {
            return Unresolved(listName, requested, string.Create(culture,
                $"{requested} is ambiguous: {found.Count} candidates ({string.Join(", ", found.Take(4).Select(static f => f.Reference.Path))})"));
        }

        var item = found[0];
        if (item.Length > Bs6SceneMemory.MeshRecordBound)
        {
            return Unresolved(listName, requested, "The mesh exceeds the scene record bound before opening.", item);
        }

        byte[] bytes;
        try
        {
            using var stream = item.OpenReadAsync(_cancellationToken).AsTask().GetAwaiter().GetResult();
            bytes = Bs6SceneModelReader.ReadBounded(stream, (int)Bs6SceneMemory.MeshRecordBound, _cancellationToken);
        }
        catch (NotSupportedException)
        {
            return Unresolved(listName, requested, string.Create(culture,
                $"{requested} holds more than the scene's {Bs6SceneMemory.MeshRecordBound}-byte mesh record bound " +
                $"(the retail maximum is 226,824), so it is not loaded"), item);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Unresolved(listName, requested, requested + " could not be read: " + error.Message, item);
        }

        RecordBytes += bytes.LongLength;
        ModelReadResult read;
        try
        {
            using var input = new MemoryStream(bytes, false);
            var context = new ModelReadContext(item, input, _context.CacheScope, _context.NativeDetail, _options,
                _context.CompanionResolver, _context.Purpose);
            var reader = new XnGineModelReader(new Bs6SceneTextureCodec(_codec, _cancellationToken),
                Bs6SceneMemory.MeshCompanionAllowance);
            read = reader.Read(item, context, _cancellationToken);
            _cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException or
                                          IOException)
        {
            return Unresolved(listName, requested, requested + " does not read as a Battlespire .3D: " + error.Message,
                item, bytes.LongLength);
        }

        var document = read.Document;
        if (document.Units is not { } units || units.MetersPerUnit != Bs6SceneUnits.Units.MetersPerUnit ||
            !IsSceneBasis(document.SourceBasis))
        {
            return Unresolved(listName, requested, string.Create(culture,
                    $"{requested} read with units {document.Units?.MetersPerUnit} m per unit and another basis than the scene's"),
                item, bytes.LongLength);
        }

        var placement = PlacementShape(document);
        _lighting?.PrepareMesh(placement, bytes);
        return new Bs6SceneMesh(listName, requested, item, document, placement, read.Coverage, bytes.LongLength, null);
    }

    /// <summary>Whether a basis is the scene's: +Y up, +Z forward, right-handed, normalized by the reader.</summary>
    private static bool IsSceneBasis(SceneSourceBasis? basis)
    {
        var scene = Bs6SceneUnits.Basis;
        return basis is not null && basis.Up == scene.Up && basis.Forward == scene.Forward &&
               basis.Handedness == scene.Handedness && basis.NormalizedByReader == scene.NormalizedByReader &&
               basis.Up == Vector3.UnitY;
    }

    private static Bs6SceneMesh Unresolved(string listName, string requested, string reason,
        ModelSourceItem? item = null, long recordBytes = 0)
    {
        return new Bs6SceneMesh(listName, requested, item, null, null, null, recordBytes, reason);
    }
}
