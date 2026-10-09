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
///         deleted again by the game, so it stays a native row and is not drawn
///         (<see cref="DaggerfallScenePlacedBlock.IsDeleted" />).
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
        var inputs = new DaggerfallSceneInputs(FormatId, record.Name, record.Sha256, blocks.Placed, false, occurrences);
        var (document, resolved) = DaggerfallSceneReading.Read(item, context, _codec, inputs, sceneRows,
            Diagnostics(record, blocks), cancellationToken);
        var coverage = DaggerfallSceneCoverage.BuildDungeon(item.Reference, record, blocks, resolved, cancellationToken);
        return new ModelReadResult(document, coverage);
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
