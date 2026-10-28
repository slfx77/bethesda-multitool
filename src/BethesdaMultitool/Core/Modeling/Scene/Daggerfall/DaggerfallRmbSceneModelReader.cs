using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall RMB exterior block scene reader, <c>bmt.daggerfall.rmb</c> (cut-2 SCENE-3D plan, slice S4; design
///     appendix C.1, "Daggerfall RMB, RDB and dungeons"): one RMB record, a BLOCKS.BSA entry or a loose <c>.RMB</c>, read as
///     one composed 3D document of its exterior's placed models and flats, registered in the <c>scene</c> registry only
///     (<see cref="BethesdaSceneRegistration" />); and, for a later world adapter, a location exterior composed from a list
///     of (block name, grid cell) the caller supplies (<see cref="ReadLocation" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Daggerfall; the record is read under
///         <see cref="DaggerfallRmbSceneFormat.MaximumSourceBytes" />, parsed by BMT's <c>DaggerfallRmbBlock</c> (the
///         <c>classic block info/export</c> parser, <see cref="DaggerfallRmbSceneBlock" />), counted by the fail-closed
///         pre-pass (<see cref="DaggerfallRmbSceneMemory" />), and read by <see cref="DaggerfallRmbSceneReading" />: every
///         model's ARCH3D id (ObjectId1 x 100 + ObjectId2) is read once as its cut-1c XnGine document through the RDB
///         scene's resolver (<see cref="DaggerfallSceneMeshes" />: ARCH3D.BSA, then a loose record), every flat FALL.EXE
///         draws in its default state (<see cref="DaggerfallRmbSceneFlatPlan" />, RE-31) becomes one billboard quad
///         document through the RDB scene's builder in its RMB styles (<see cref="DaggerfallSceneFlats" />,
///         <see cref="DaggerfallRmbSceneFlatStores" />), and the placements are composed through Shared's
///         <c>ModelSceneComposer</c> with FALL.EXE's RMB composition, rotation and heights (<see cref="DaggerfallRmbSceneUnits" />,
///         RE-26 and RE-31). The scene is the block's exterior in the engine's default state: TEXTURE.199 editor markers
///         are kept in a markers row, never billboarded; a block flat with a faction word is drawn as the person object
///         FALL.EXE makes of it and kept in a persons row (B5, <see cref="DaggerfallPersonFlats" />, which reads FLATS.CFG
///         through the same resolver when a person exists); the ground grid is drawn as textured tiles and the scenery grid as
///         nature flats (<see cref="DaggerfallRmbSceneGround" />), in the default-off <c>scene.terrain</c> layer set;
///         interiors stay native rows. A block that places nothing but ground and scenery (22 retail blocks) is read with a
///         diagnostic, never declined.
///     </para>
///     <para>
///         The climate set (<see cref="DaggerfallRmbClimate" />): the ground set, the nature set of the scenery and of the
///         block flats FALL.EXE remaps depend on the location's climate, the season and the weather, none of which a block
///         states, so the reader takes the set as an input (an internal constructor; a world adapter passes the location's
///         CLIMATE.PAK value) and otherwise draws the presentation default (<see cref="DaggerfallRmbClimate.Default" />,
///         231 dry), stated in the presentation row; <c>scene info BLOCKS.BSA -e NAME.RMB</c> reads with the default. The
///         climate's digit also decides the sets the meshes draw (B5, <see cref="TextureVariants" />), with the weather
///         byte of the app option <see cref="WeatherOption" /> (absent: not 5, no snow, the presentation default).
///     </para>
///     <para>
///         The ground shift (<see cref="DaggerfallRmbSceneGround.NorthRowEvidence" />): FALL.EXE stamps the ground and
///         scenery of a block in the northmost row of a location with 8 block rows one tile row south, dropping the block's
///         RMB row 15. A block does not state its row, so a block read alone takes the shift as an input (an internal
///         constructor; the world adapter passes <see cref="DaggerfallRmbSceneGround.ShiftsGround" /> of the slot's far
///         edge) and is otherwise read unshifted; a location's cells carry it
///         (<see cref="DaggerfallRmbSceneCell.GroundShifted" />). The ground and scenery rows say which.
///     </para>
///     <para>
///         Objects only (an internal constructor; <see cref="DaggerfallRmbSceneInputs.ObjectsOnly" />): a Daggerfall
///         wilderness reads each of its city's blocks with its models and flats alone and stands it on the location's
///         plateau, because FALL.EXE's city stamp (sub_88551) writes the block's ground and scenery into the terrain the
///         wilderness draws; the block document then has no ground node and no scenery flat, its <c>scene.terrain</c> set
///         is empty, and its presentation row says so.
///     </para>
///     <para>
///         The oracle for the placements is the legacy <c>DaggerfallBlockSceneAssembler</c>, which took FALL.EXE's RMB
///         composition on 2026-10-06: under the document map (s = 256 (Q W + (0, 0, 4096)), Q = diag(1, -1, -1)) every
///         sub-block exterior model's transform equals the legacy transform's raised by RE-31's 6 block units (the Bucket-B
///         retail tests compare all 9,982). The legacy assembler places no misc model or flat; those follow the RE-26 and
///         RE-31 rules and the census pins.
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel, so
///         <see cref="SupportsInspectionWithoutPixelDecoding" /> holds. The census is every structure of the record
///         (<see cref="DaggerfallRmbSceneCoverage" />).
///     </para>
/// </remarks>
public sealed class DaggerfallRmbSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest block the reader loads (<see cref="DaggerfallRmbSceneFormat.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = DaggerfallRmbSceneFormat.MaximumSourceBytes;

    /// <summary>
    ///     The app option giving the weather byte the scene's meshes are drawn under (B5): a decimal 0 to 255, of which only 5
    ///     (snow) changes a set (sub_145CD adds 1 to a remapped exterior set); absent, the presentation default, not 5.
    /// </summary>
    public const string WeatherOption = "bmt.daggerfall.weather";

    private readonly DaggerfallRmbClimate _climate;
    private readonly IXnGineTextureCodec _codec;
    private readonly bool _groundShifted;
    private readonly bool _objectsOnly;

    /// <summary>Creates the reader with the production codec and the presentation-default climate set, unshifted.</summary>
    public DaggerfallRmbSceneModelReader()
        : this(XnGineTextureCodec.Instance, DaggerfallRmbClimate.Default, false)
    {
    }

    /// <summary>
    ///     Creates the reader with the production pixel codec, a climate set and the ground shift of the block it reads (a
    ///     world adapter's location and slot).
    /// </summary>
    /// <param name="climate">The climate set the ground, the scenery and the remapped block flats draw from.</param>
    /// <param name="groundShifted">
    ///     Whether the block read alone is stamped one tile row south (<see cref="DaggerfallRmbSceneGround.ShiftsGround" />
    ///     of its far edge in its location).
    /// </param>
    internal DaggerfallRmbSceneModelReader(DaggerfallRmbClimate climate, bool groundShifted)
        : this(XnGineTextureCodec.Instance, climate, groundShifted)
    {
    }

    /// <summary>
    ///     Creates the reader with the production pixel codec, a climate set, the ground shift and whether the block is read
    ///     objects only: its models and flats without its ground and scenery, which a Daggerfall wilderness draws from its
    ///     terrain (FALL.EXE's city stamp sub_88551 writes them there; <see cref="DaggerfallRmbSceneInputs.ObjectsOnly" />).
    /// </summary>
    /// <param name="climate">The climate set the remapped block flats and the meshes' sets draw from.</param>
    /// <param name="groundShifted">Whether the block read alone is stamped one tile row south (no effect objects only).</param>
    /// <param name="objectsOnly">Whether the read places the models and flats alone.</param>
    internal DaggerfallRmbSceneModelReader(DaggerfallRmbClimate climate, bool groundShifted, bool objectsOnly)
        : this(XnGineTextureCodec.Instance, climate, groundShifted, objectsOnly)
    {
    }

    /// <summary>
    ///     Creates the reader with a given pixel codec (a spy in tests), the presentation-default climate set and no ground
    ///     shift.
    /// </summary>
    /// <param name="codec">Every pixel operation the mesh and sprite reads perform.</param>
    internal DaggerfallRmbSceneModelReader(IXnGineTextureCodec codec)
        : this(codec, DaggerfallRmbClimate.Default, false)
    {
    }

    /// <summary>Creates the reader with a given pixel codec, climate set and ground shift.</summary>
    /// <param name="codec">Every pixel operation the mesh, sprite and ground reads perform.</param>
    /// <param name="climate">The climate set the ground, the scenery and the remapped block flats draw from.</param>
    /// <param name="groundShifted">
    ///     Whether a block read alone is stamped one tile row south (see the type remarks); a location's cells carry their
    ///     own.
    /// </param>
    internal DaggerfallRmbSceneModelReader(IXnGineTextureCodec codec, DaggerfallRmbClimate climate, bool groundShifted)
        : this(codec, climate, groundShifted, false)
    {
    }

    /// <summary>Creates the reader with a given pixel codec, climate set, ground shift and objects-only choice.</summary>
    /// <param name="codec">Every pixel operation the mesh, sprite and ground reads perform.</param>
    /// <param name="climate">The climate set the ground, the scenery and the remapped block flats draw from.</param>
    /// <param name="groundShifted">Whether a block read alone is stamped one tile row south.</param>
    /// <param name="objectsOnly">
    ///     Whether the read places the models and flats alone (<see cref="DaggerfallRmbSceneInputs.ObjectsOnly" />).
    /// </param>
    internal DaggerfallRmbSceneModelReader(IXnGineTextureCodec codec, DaggerfallRmbClimate climate, bool groundShifted,
        bool objectsOnly)
    {
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(climate);
        _codec = codec;
        _climate = climate;
        _groundShifted = groundShifted;
        _objectsOnly = objectsOnly;
    }

    /// <inheritdoc />
    public string FormatId => DaggerfallRmbSceneFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => DaggerfallRmbSceneFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return DaggerfallRmbSceneModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        DaggerfallSceneReading.RequireDaggerfall(context.AppOptions);
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The block declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        context = DaggerfallSceneReading.WithCancellationAwareResolver(context);
        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, MaximumSourceBytes, cancellationToken);
        var fileName = Path.GetFileName(item.Reference.Path);
        var block = DaggerfallRmbSceneBlock.Parse(bytes, fileName);
        var inputs = new DaggerfallRmbSceneInputs(FormatId, Path.GetFileNameWithoutExtension(fileName), block.Sha256,
            [new DaggerfallRmbScenePlacedBlock(null, block, 0, 0, _groundShifted)], true,
            new Dictionary<DaggerfallRmbSceneBlock, ModelSourceItem>(), _climate, _objectsOnly);
        var (document, blocks) = DaggerfallRmbSceneReading.Read(context, _codec, inputs, [], [], cancellationToken);
        var coverage = DaggerfallRmbSceneCoverage.BuildBlock(item.Reference, blocks[0], cancellationToken);
        return new ModelReadResult(document, coverage);
    }

    /// <summary>
    ///     Composes a location exterior from a layout the caller supplies (see the type remarks and
    ///     <see cref="DaggerfallRmbSceneLayout" />): every cell's block resolved once per distinct name through the
    ///     context's companion resolver (BLOCKS.BSA through <see cref="ClassicModelCompanions" />), each cell's block placed
    ///     at load_city_blocks' (column, row), (4096 column, 0, -4096 row) x 256 in the scene frame
    ///     (<see cref="DaggerfallRmbSceneUnits.Translation" />), every object identity prefixed <c>block:&lt;cell&gt;/</c>.
    /// </summary>
    /// <param name="context">
    ///     The read context: its item is the occurrence the companions resolve for (a world adapter passes the MAPS.BSA
    ///     entry or BLOCKS.BSA it reads from) and its input is not read.
    /// </param>
    /// <param name="layout">The cells; this method decides no block name and no row order.</param>
    /// <param name="cancellationToken">Cancels resolution, composition and the census.</param>
    /// <returns>
    ///     The composed document (its provenance hash is <see cref="DaggerfallRmbSceneLayout.Sha256" /> over the cells and
    ///     the blocks read) and its census; a cell whose block does not resolve stays a native row with its reason and a
    ///     diagnostic.
    /// </returns>
    /// <exception cref="NotSupportedException">
    ///     No cell's block resolves, or the location places more than the composer's 4,096 models and flats (place each
    ///     block's own document by <see cref="DaggerfallRmbSceneUnits.BlockOffset" /> instead).
    /// </exception>
    internal ModelReadResult ReadLocation(ModelReadContext context, DaggerfallRmbSceneLayout layout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(layout);
        cancellationToken.ThrowIfCancellationRequested();
        DaggerfallSceneReading.RequireDaggerfall(context.AppOptions);
        context = DaggerfallSceneReading.WithCancellationAwareResolver(context);
        var blocks = DaggerfallRmbSceneBlocks.Place(context.Item, layout, context.CompanionResolver, cancellationToken);
        if (blocks.Placed.Count == 0)
        {
            var reasons = blocks.Resolutions.Take(8).Select(static resolution => resolution.Name + " (" + resolution.Reason + ")");
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{layout.Name}' places none of its {layout.Cells.Count} cell(s): {string.Join("; ", reasons)}"));
        }

        var occurrences = new Dictionary<DaggerfallRmbSceneBlock, ModelSourceItem>(ReferenceEqualityComparer.Instance);
        foreach (var resolution in blocks.Resolutions)
        {
            if (resolution is { Block: { } block, Item: { } companion })
            {
                occurrences[block] = companion;
            }
        }

        var sha256 = layout.Sha256(blocks.Cells.Select(static cell => cell.Block?.Sha256).ToList());
        var inputs = new DaggerfallRmbSceneInputs(FormatId, layout.Name, sha256, blocks.Placed, false, occurrences,
            _climate);
        var sceneRows = new[] { DaggerfallRmbSceneNativeState.Location(layout, blocks) };
        var (document, resolved) = DaggerfallRmbSceneReading.Read(context, _codec, inputs, sceneRows,
            Diagnostics(layout, blocks), cancellationToken);
        var coverage = DaggerfallRmbSceneCoverage.BuildLocation(context.Item.Reference, layout, blocks, resolved,
            cancellationToken);
        return new ModelReadResult(document, coverage);
    }

    /// <summary>
    ///     The texture context an RMB scene's meshes are read in (B5, <see cref="DaggerfallTextureVariants" />): an exterior of
    ///     the climate set's value, under the weather byte <see cref="WeatherOption" /> gives (0 when absent).
    /// </summary>
    /// <param name="climate">The scene's climate set.</param>
    /// <param name="options">The read's app options.</param>
    /// <returns>The context.</returns>
    /// <exception cref="ArgumentException">The weather option is not a decimal 0 to 255.</exception>
    internal static DaggerfallTextureVariants TextureVariants(DaggerfallRmbClimate climate,
        IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(climate);
        ArgumentNullException.ThrowIfNull(options);
        var culture = CultureInfo.InvariantCulture;
        var source = climate.IsDefault
            ? "the presentation default climate 231 (a block alone states none)"
            : "the caller's climate (a world adapter reads CLIMATE.PAK at the location)";
        if (!options.TryGetValue(WeatherOption, out var value))
        {
            return DaggerfallTextureVariants.Exterior(climate.Climate, 0,
                source + "; weather not 5 (no snow), the presentation default");
        }

        if (!int.TryParse(value.Trim(), NumberStyles.None, culture, out var weather) || weather > 255)
        {
            throw new ArgumentException(string.Create(culture,
                $"The {WeatherOption} option '{value}' is not a weather byte (a decimal 0 to 255)."), nameof(options));
        }

        return DaggerfallTextureVariants.Exterior(climate.Climate, weather,
            string.Create(culture, $"{source}; weather {weather} from the {WeatherOption} option"));
    }

    /// <summary>The location's own diagnostics: cells whose block does not resolve.</summary>
    private static List<SceneDiagnostic> Diagnostics(DaggerfallRmbSceneLayout layout,
        DaggerfallRmbSceneLocationBlocks blocks)
    {
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>();
        var unresolved = new List<string>();
        for (var index = 0; index < layout.Cells.Count; index++)
        {
            var resolution = blocks.Cells[index];
            if (!resolution.IsResolved)
            {
                unresolved.Add(string.Create(culture, $"cell {index} {resolution.Name} ({resolution.Reason})"));
            }
        }

        if (unresolved.Count > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.BlockUnresolved, string.Create(
                culture,
                $"{unresolved.Count} of the location's {layout.Cells.Count} cell(s) place nothing and are kept in " +
                $"{DaggerfallRmbSceneNativeState.LocationKind} only: {string.Join("; ", unresolved.Take(16))}")));
        }

        return diagnostics;
    }
}
