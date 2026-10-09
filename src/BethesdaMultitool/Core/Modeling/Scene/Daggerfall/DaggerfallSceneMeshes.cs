using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Resolves the ARCH3D object ids a Daggerfall scene's model objects name to the cut-1c XnGine documents of their
///     meshes (cut-2 SCENE-3D plan, slice S3), once per distinct id, so every placement of a mesh places the same document
///     object and the composer shares its meshes, materials and images.
/// </summary>
/// <remarks>
///     <para>
///         Resolution: the id in decimal (for example <c>5090</c>, the name ARCH3D.BSA lists its first record of that id
///         under, the record the game's own lookup takes) is asked of the read context's companion resolver once, which
///         BMT's shell serves from <see cref="ClassicModelCompanions" />: an entry of ARCH3D.BSA (beside the input or in its
///         install's ARENA2), then a loose record named by the id. No answer leaves the id unresolved; several answers are
///         an ambiguity, also unresolved (never an arbitrary pick).
///     </para>
///     <para>
///         Reading: the record is read under <see cref="DaggerfallSceneMemory.MeshRecordBound" /> and passed to
///         <see cref="XnGineModelReader" /> with the scene's purpose, native detail and resolver, the
///         <see cref="DaggerfallSceneMemory.MeshCompanionAllowance" /> companion allowance, a pixel budget per mesh
///         (<see cref="DaggerfallSceneTextureCodec" />) and <c>bmt.game=daggerfall</c>: an RDB block places only Daggerfall
///         meshes. The companion source answers ARCH3D.BSA's container facts, so the record's object id reaches the reader
///         (its packed-UV unfold gate and its name) exactly as <c>mesh info ARCH3D.BSA -e &lt;id&gt;</c> sees it. A record
///         the reader refuses stays unresolved with the reader's message. Every mesh is read in the scene's texture context
///         (<see cref="Variants" />, B5), so its planes draw the TEXTURE sets FALL.EXE's sub_145CD picks for that scene.
///     </para>
///     <para>
///         The placement shape is the document without its native rows and diagnostics
///         (<see cref="Bs6SceneMeshes.PlacementShape" />): the composer copies both once per placement, and the scene keeps
///         each distinct mesh's rows and diagnostics once.
///     </para>
/// </remarks>
internal sealed class DaggerfallSceneMeshes
{
    /// <summary>The <c>bmt.game</c> value every mesh read takes.</summary>
    public const string GameValue = "daggerfall";

    private readonly Dictionary<uint, DaggerfallSceneMesh> _byId = [];
    private readonly CancellationToken _cancellationToken;
    private readonly IXnGineTextureCodec _codec;
    private readonly ModelReadContext _context;
    private readonly IReadOnlyDictionary<string, string> _options;
    private readonly List<DaggerfallSceneMesh> _order = [];
    private readonly ModelSourceItem _owner;

    /// <summary>Creates the resolver for one dungeon-block or dungeon scene read.</summary>
    /// <param name="owner">The scene occurrence whose companions are resolved.</param>
    /// <param name="sceneName">The block's or dungeon's name, quoted in each mesh's game evidence.</param>
    /// <param name="context">The scene's read context (resolver, purpose, native detail, options).</param>
    /// <param name="codec">The pixel codec the mesh reads use (a spy in tests).</param>
    /// <param name="variants">The scene's texture context (B5).</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public DaggerfallSceneMeshes(ModelSourceItem owner, string sceneName, ModelReadContext context,
        IXnGineTextureCodec codec, DaggerfallTextureVariants variants, CancellationToken cancellationToken)
        : this(owner, context, codec, DungeonEvidence(sceneName), variants, cancellationToken)
    {
    }

    /// <summary>
    ///     Creates the resolver for one scene read whose meshes carry a given game evidence (since slice S4, the RMB exterior
    ///     scene states its own: an RMB block, not an RDB one, places them).
    /// </summary>
    /// <param name="owner">The scene occurrence whose companions are resolved.</param>
    /// <param name="context">The scene's read context (resolver, purpose, native detail, options).</param>
    /// <param name="codec">The pixel codec the mesh reads use (a spy in tests).</param>
    /// <param name="gameEvidence">The <c>bmt.game-evidence</c> text every mesh read takes.</param>
    /// <param name="variants">The scene's texture context (B5).</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public DaggerfallSceneMeshes(ModelSourceItem owner, ModelReadContext context, IXnGineTextureCodec codec,
        string gameEvidence, DaggerfallTextureVariants variants, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(gameEvidence);
        ArgumentNullException.ThrowIfNull(variants);
        _owner = owner;
        _context = context;
        _codec = codec;
        Variants = variants;
        _cancellationToken = cancellationToken;
        _options = new Dictionary<string, string>(context.AppOptions, StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.GameOption] = GameValue,
            [BethesdaModelRegistration.GameEvidenceOption] = gameEvidence
        };
    }

    /// <summary>Every id resolved so far, in first-use order.</summary>
    public IReadOnlyList<DaggerfallSceneMesh> Resolved => _order;

    /// <summary>The scene's texture context every mesh is read in (B5).</summary>
    public DaggerfallTextureVariants Variants { get; }

    /// <summary>Resolves one id once (see the type remarks).</summary>
    /// <param name="id">The ARCH3D object id.</param>
    /// <returns>The resolution, resolved or with its reason.</returns>
    public DaggerfallSceneMesh Resolve(uint id)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (!_byId.TryGetValue(id, out var mesh))
        {
            mesh = Load(id);
            _byId.Add(id, mesh);
            _order.Add(mesh);
        }

        return mesh;
    }

    private DaggerfallSceneMesh Load(uint id)
    {
        var culture = CultureInfo.InvariantCulture;
        var requested = id.ToString(culture);
        IReadOnlyList<ModelSourceItem> found;
        try
        {
            found = _context.CompanionResolver(_owner, requested, _cancellationToken).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException error)
        {
            return Unresolved(id, requested,
                string.Create(culture, $"the companion resolver refused {requested}: {error.Message}"));
        }

        _cancellationToken.ThrowIfCancellationRequested();
        if (found.Count == 0)
        {
            return Unresolved(id, requested,
                string.Create(culture, $"ARCH3D id {requested} is in no mesh source (ARCH3D.BSA or a loose record named by the id)"));
        }

        if (found.Count > 1)
        {
            return Unresolved(id, requested, string.Create(culture,
                $"ARCH3D id {requested} is ambiguous: {found.Count} candidates ({string.Join(", ", found.Take(4).Select(static f => f.Reference.Path))})"));
        }

        var item = found[0];
        if (item.Length > DaggerfallSceneMemory.MeshRecordBound)
        {
            return Unresolved(id, requested, "The mesh exceeds the scene record bound before opening.", item);
        }

        byte[] bytes;
        try
        {
            using var stream = item.OpenReadAsync(_cancellationToken).AsTask().GetAwaiter().GetResult();
            bytes = Bs6SceneModelReader.ReadBounded(stream, (int)DaggerfallSceneMemory.MeshRecordBound, _cancellationToken);
        }
        catch (NotSupportedException)
        {
            return Unresolved(id, requested, string.Create(culture,
                $"ARCH3D id {requested} holds more than the scene's {DaggerfallSceneMemory.MeshRecordBound}-byte mesh record bound " +
                $"(the archive's maximum is 81,394), so it is not loaded"), item);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Unresolved(id, requested, "ARCH3D id " + requested + " could not be read: " + error.Message, item);
        }

        ModelReadResult read;
        try
        {
            using var input = new MemoryStream(bytes, false);
            var context = new ModelReadContext(item, input, _context.CacheScope, _context.NativeDetail, _options,
                _context.CompanionResolver, _context.Purpose);
            var reader = new XnGineModelReader(new DaggerfallSceneTextureCodec(_codec, _cancellationToken),
                DaggerfallSceneMemory.MeshCompanionAllowance, Variants);
            read = reader.Read(item, context, _cancellationToken);
            _cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException or
                                          IOException)
        {
            return Unresolved(id, requested, "ARCH3D id " + requested + " does not read as a Daggerfall .3D: " +
                                             error.Message, item, bytes.LongLength);
        }

        var document = read.Document;
        if (document.Units is not { } units || units.MetersPerUnit != DaggerfallSceneUnits.Units.MetersPerUnit ||
            !IsSceneBasis(document.SourceBasis))
        {
            return Unresolved(id, requested, string.Create(culture,
                    $"ARCH3D id {requested} read with units {document.Units?.MetersPerUnit} m per unit and another basis than the scene's"),
                item, bytes.LongLength);
        }

        return new DaggerfallSceneMesh(id, requested, item, document, Bs6SceneMeshes.PlacementShape(document),
            read.Coverage, bytes.LongLength, null);
    }

    /// <summary>The game evidence of a dungeon-block or dungeon scene's meshes (the text before slice S4, unchanged).</summary>
    private static string DungeonEvidence(string sceneName)
    {
        ArgumentNullException.ThrowIfNull(sceneName);
        return "placed by the Daggerfall dungeon scene " + sceneName + " (RDB blocks place Daggerfall's ARCH3D meshes)";
    }

    /// <summary>Whether a basis is the scene's: +Y up, +Z forward, right-handed, normalized by the reader.</summary>
    private static bool IsSceneBasis(SceneSourceBasis? basis)
    {
        var scene = DaggerfallSceneUnits.Basis;
        return basis is not null && basis.Up == scene.Up && basis.Forward == scene.Forward &&
               basis.Handedness == scene.Handedness && basis.NormalizedByReader == scene.NormalizedByReader &&
               basis.Up == Vector3.UnitY;
    }

    private static DaggerfallSceneMesh Unresolved(uint id, string requested, string reason, ModelSourceItem? item = null,
        long recordBytes = 0)
    {
        return new DaggerfallSceneMesh(id, requested, item, null, null, null, recordBytes, reason);
    }
}
