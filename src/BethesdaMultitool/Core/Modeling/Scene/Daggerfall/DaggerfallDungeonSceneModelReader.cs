using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall whole-dungeon scene reader, <c>bmt.daggerfall.dungeon</c> (cut-2 SCENE-3D plan, slice S3): one dungeon
///     record of MAPS.BSA, as <see cref="DaggerfallDungeonSource" /> serves it (<c>scene info MAPS.BSA -e
///     "Daggerfall/Privateer's Hold"</c>), read as one composed 3D document of every block of its grid, registered in the
///     <c>scene</c> registry only (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Daggerfall; the record is read under
///         <see cref="DaggerfallDungeonSceneFormat.MaximumSourceBytes" /> and parsed exactly
///         (<see cref="DaggerfallDungeonRecord" />); each used slot names a block (<see cref="DaggerfallDungeonBlockName" />)
///         resolved once per distinct name through the context's companion resolver (BLOCKS.BSA) and placed at its grid
///         cell (<see cref="DaggerfallSceneBlocks" />); the shared Daggerfall scene read (<see cref="DaggerfallSceneReading" />)
///         then counts, resolves and composes every object of every placed slot, the grid offset (2048 X, 0, -2048 Z)
///         in the scene frame (+2048 X and +2048 Z natively). A slot whose block does not resolve stays a native row with
///         its reason; a dungeon whose blocks place nothing is declined (NotSupported). A slot's grid cell also decides
///         FALL.EXE's grid deletion: in a block off (0, 0) a model whose reference slot reads 703 or 704 is created and
///         deleted again by the game, so it stays a native row and is not drawn by default: once its mesh resolves, it
///         is placed only in the default-off <see cref="DaggerfallSceneBlock.EditorLayerSet" /> layer set, as
///         <c>deleted:&lt;k&gt;</c> (owner ruling 2026-10-14; <see cref="DaggerfallScenePlacedBlock.IsDeleted" />).
///         A slot's start flag decides FALL.EXE's start marker: a TEXTURE.199 record-10 flat is a marker only in the
///         start slot, and every TEXTURE.199 flat is a marker row, never a billboard
///         (<see cref="DaggerfallRdbMarkers" />), carrying the serial FALL.EXE gives it
///         (<see cref="DaggerfallDungeonSerials" />, from the record's root serial). The record's origin and location id
///         decide the meshes' texture context
///         (<see cref="TextureVariants(ModelSourceItem, ModelReadContext, DaggerfallDungeonRecord, CancellationToken)" />,
///         B5): CLIMATE.PAK, read once through the same resolver, gives the climate, and sub_1478f's table the sets the
///         walls draw.
///     </para>
///     <para>
///         The document adds the dungeon record row (<see cref="DaggerfallSceneNativeState.DungeonKind" />) and one block row
///         per distinct block (its occurrence being the companion that served it), and its census covers the record and each
///         distinct resolved block once (<see cref="DaggerfallSceneCoverage.BuildDungeon" />). Inspection decodes no pixel.
///     </para>
/// </remarks>
public sealed class DaggerfallDungeonSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest dungeon record the reader loads (<see cref="DaggerfallDungeonSceneFormat.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = DaggerfallDungeonSceneFormat.MaximumSourceBytes;

    /// <summary>The climate overlay the dungeon's texture context is read from (B5).</summary>
    internal const string ClimateFileName = "CLIMATE.PAK";

    /// <summary>The most bytes CLIMATE.PAK may take: 1 MiB (Assumed; the retail file is 14,771 bytes).</summary>
    private const long ClimatePakBound = 1024 * 1024;

    private readonly IXnGineTextureCodec _codec;

    /// <summary>Creates the reader with the production pixel codec.</summary>
    public DaggerfallDungeonSceneModelReader()
        : this(XnGineTextureCodec.Instance)
    {
    }

    /// <summary>Creates the reader with a given pixel codec (a spy in tests).</summary>
    /// <param name="codec">Every pixel operation the mesh and sprite reads perform.</param>
    internal DaggerfallDungeonSceneModelReader(IXnGineTextureCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _codec = codec;
    }

    /// <inheritdoc />
    public string FormatId => DaggerfallDungeonSceneFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => DaggerfallDungeonSceneFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return DaggerfallDungeonSceneModelProbe.Probe(candidate);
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
                $"The dungeon record declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        context = DaggerfallSceneReading.WithCancellationAwareResolver(context);
        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, MaximumSourceBytes, cancellationToken);
        if (!DaggerfallDungeonRecord.TryParse(bytes, out var record, out var reason))
        {
            throw new InvalidDataException("The input is not a MAPS.BSA dungeon record: " + reason + ".");
        }

        return Compose(item, context, record, null, cancellationToken);
    }

    /// <summary>
    ///     Reads a dungeon record the caller already holds, as <see cref="Read" /> reads a parsed one: the record of a
    ///     1995 demo's MAPDITEM (<see cref="DaggerfallDungeonRecord.TryFromDemo1995" />), whose bytes are not a
    ///     MAPS.BSA entry. The item names the occurrence the record came from and its companions resolve the blocks;
    ///     its bytes are not read again.
    /// </summary>
    /// <param name="item">The occurrence the record came from.</param>
    /// <param name="context">The read's context, borrowing the same occurrence.</param>
    /// <param name="record">The record.</param>
    /// <param name="textureVariants">
    ///     The meshes' texture context, or null for retail's lookup from CLIMATE.PAK at the record's origin (the
    ///     other <c>TextureVariants</c> overload).
    /// </param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The composed document and its census.</returns>
    internal ModelReadResult ReadRecord(ModelSourceItem item, ModelReadContext context, DaggerfallDungeonRecord record,
        DaggerfallTextureVariants? textureVariants, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(record);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        DaggerfallSceneReading.RequireDaggerfall(context.AppOptions);
        return Compose(item, DaggerfallSceneReading.WithCancellationAwareResolver(context), record, textureVariants,
            cancellationToken);
    }

    /// <summary>Places, composes and censuses a parsed record (the read's body after the record is in hand).</summary>
    private ModelReadResult Compose(ModelSourceItem item, ModelReadContext context, DaggerfallDungeonRecord record,
        DaggerfallTextureVariants? textureVariants, CancellationToken cancellationToken)
    {
        var blocks = DaggerfallSceneBlocks.Place(item, record, context.CompanionResolver, cancellationToken);
        var occurrences = new Dictionary<DaggerfallSceneBlock, ModelSourceItem>();
        foreach (var resolution in blocks.Resolutions)
        {
            if (resolution is { Block: { } block, Item: { } companion })
            {
                occurrences[block] = companion;
            }
        }

        if (blocks.Placed.Count == 0)
        {
            var labels = blocks.Slots.Select(static slot => SlotLabel(slot)).Distinct(StringComparer.Ordinal).Take(8);
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{record.Name}' places none of its {record.BlockCount} block(s): {string.Join("; ", labels)}"));
        }

        var sceneRows = new[] { DaggerfallSceneNativeState.Dungeon(record, item, blocks, context.NativeDetail) };
        var inputs = new DaggerfallSceneInputs(FormatId, record.Name, record.Sha256, blocks.Placed, false, occurrences)
        {
            Serials = DaggerfallDungeonSerials.Assign(record.RootSerial, blocks),
            TextureVariants = textureVariants ?? TextureVariants(item, context, record, cancellationToken)
        };
        var (document, resolved) = DaggerfallSceneReading.Read(item, context, _codec, inputs, sceneRows,
            Diagnostics(record, blocks), cancellationToken);
        var coverage = DaggerfallSceneCoverage.BuildDungeon(item.Reference, record, blocks, resolved, cancellationToken);
        return new ModelReadResult(document, coverage);
    }

    /// <summary>
    ///     The dungeon's texture context (B5, <see cref="DaggerfallTextureVariants" />): the climate CLIMATE.PAK holds at the
    ///     record's origin as FALL.EXE looks it up (<see cref="DaggerfallRmbClimate.PakCell" />; that the dungeon's climate
    ///     byte is read there is inferred, and measured equal on Privateer's Hold, 231), the presentation default 231 when
    ///     CLIMATE.PAK is unavailable or holds no climate there, and the table sub_1478f writes for the record's location id,
    ///     or the game-start table when the climate's class keeps the previous dungeon's (227), which no single read can know.
    /// </summary>
    internal static DaggerfallTextureVariants TextureVariants(ModelSourceItem item, ModelReadContext context,
        DaggerfallDungeonRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(record);
        DaggerfallPakFile? pak = null;
        string? reason;
        var file = new XnGineCompanionFiles(item, context, ClimatePakBound, cancellationToken)
            .TryRead(ClimateFileName, out reason);
        if (file is not null)
        {
            try
            {
                pak = DaggerfallPakFile.Parse(file.Bytes, file.FileName);
            }
            catch (InvalidDataException error)
            {
                reason = ClimateFileName + " does not read: " + error.Message;
            }
        }

        return TextureVariants(pak, reason, record.OriginX, record.OriginZ, record.LocationId);
    }

    /// <summary>
    ///     A dungeon's texture context from its CLIMATE.PAK, origin and location id (see the overload above); shared with
    ///     <c>classic dungeon export</c>, which reads CLIMATE.PAK from the install itself.
    /// </summary>
    /// <param name="climatePak">The decoded CLIMATE.PAK, or null.</param>
    /// <param name="climatePakReason">Why CLIMATE.PAK is null.</param>
    /// <param name="originX">The dungeon record's X as stored.</param>
    /// <param name="originZ">The dungeon record's Z as stored.</param>
    /// <param name="locationId">The dungeon record's location id.</param>
    /// <returns>The context.</returns>
    internal static DaggerfallTextureVariants TextureVariants(DaggerfallPakFile? climatePak, string? climatePakReason,
        int originX, int originZ, ushort locationId)
    {
        var culture = CultureInfo.InvariantCulture;
        var climate = DaggerfallTextureVariants.DefaultClimate;
        string climateSource;
        if (climatePak is null)
        {
            climateSource = string.Create(culture,
                $"{ClimateFileName} is unavailable ({climatePakReason}): the presentation default climate {climate}");
        }
        else
        {
            var (column, row) = DaggerfallRmbClimate.PakCell(climatePak, originX, originZ);
            var value = climatePak[column, row];
            if (value is >= DaggerfallRmbClimate.FirstClimate and <= DaggerfallRmbClimate.LastClimate)
            {
                climate = value;
                climateSource = string.Create(culture,
                    $"{ClimateFileName} holds {value} at column {column}, row {row}, the cell of the dungeon's origin " +
                    $"({originX}, {originZ})");
            }
            else
            {
                climateSource = string.Create(culture,
                    $"{ClimateFileName} holds {value}, no climate, at column {column}, row {row}: the presentation default " +
                    $"climate {climate}");
            }
        }

        var table = DaggerfallTextureVariants.DungeonTable(climate, locationId);
        var tableSource = table is null
            ? string.Create(culture,
                $"climate {climate}'s class keeps the previous dungeon's table, which one read cannot know: the game-start table")
            : string.Create(culture, $"sub_1478f's table for location id {locationId}");
        return DaggerfallTextureVariants.Dungeon(climate, table ?? DaggerfallTextureVariants.GameStartTable,
            climateSource + "; " + tableSource);
    }

    /// <summary>The dungeon's own diagnostics: unresolved slots, and unused slots that are not zero.</summary>
    private static List<SceneDiagnostic> Diagnostics(DaggerfallDungeonRecord record, DaggerfallSceneDungeonBlocks blocks)
    {
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>();
        var unresolved = blocks.Slots.Where(static slot => slot.Resolution is not { IsResolved: true }).ToList();
        if (unresolved.Count > 0)
        {
            var labels = unresolved.Take(16).Select(static slot =>
                string.Create(CultureInfo.InvariantCulture, $"slot {slot.Slot} {SlotLabel(slot)}"));
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.BlockUnresolved, string.Create(culture,
                $"{unresolved.Count} of the dungeon's {blocks.Slots.Count} block slot(s) place nothing and are kept in " +
                $"{DaggerfallSceneNativeState.DungeonKind} only: {string.Join("; ", labels)}")));
        }

        if (record.NonZeroUnusedSlots > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.UnusedSlotsNonZero,
                string.Create(culture,
                    $"{record.NonZeroUnusedSlots} unused block slot(s) are not zero (none is on retail); they are kept in " +
                    $"{DaggerfallSceneNativeState.DungeonKind} and not placed")));
        }

        return diagnostics;
    }

    /// <summary>A slot's block name and why it places nothing.</summary>
    private static string SlotLabel(DaggerfallSceneDungeonSlot slot)
    {
        return (slot.Name ?? "(no family)") + " (" + (slot.Resolution?.Reason ?? "the family index names no letter") + ")";
    }
}
