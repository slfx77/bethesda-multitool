using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     The Stormhold and Dawnstar map scene reader, <c>bmt.travels.generated</c> (travels-export): one map of an
///     install, as <see cref="TravelsDungeonSource" /> serves it (<c>scene info &lt;JAR&gt; -e travels/dungeon/2</c>,
///     <c>scene convert &lt;folder&gt; --all</c>), read as the model the 3D view draws, registered in the <c>scene</c>
///     registry only (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the item must come from a <see cref="TravelsDungeonSource" /> (a map is generated from its whole
///         install, so a record read from a loose file or another container is refused, naming the two input forms); the
///         game option must be absent, <c>auto</c> or the install's own game; the entry is read under
///         <see cref="TravelsDungeonSource.MaximumEntryBytes" /> and must be the cells record of its own game and map;
///         the document is <see cref="TravelsDungeonSource.BuildModelAsync" />'s, unchanged, and its digest must be the
///         served cells' digest; the census covers the record's line and every cell
///         (<see cref="TravelsDungeonSceneCoverage" />).
///     </para>
///     <para>
///         Inspection decodes the install's pictures, as the view does, so the reader declares no pixel-free inspection
///         and the workflow inspects through the preparation route. The format takes no export light: its materials are
///         unlit, as the game copies its pictures.
///     </para>
/// </remarks>
internal sealed class TravelsDungeonSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <inheritdoc />
    public string FormatId => TravelsDungeonSceneFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => false;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => TravelsDungeonSceneFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return TravelsDungeonSceneModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">
    ///     The item is not served by a map source, exceeds the entry bound, or its map offers no 3D model.
    /// </exception>
    /// <exception cref="ArgumentException">The game option names another game.</exception>
    /// <exception cref="InvalidDataException">
    ///     The bytes are not this map's record, the model's digest is not the served cells' digest, or the world source
    ///     refuses the model.
    /// </exception>
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (item.Source is not TravelsDungeonSource maps)
        {
            throw new NotSupportedException(
                "A Stormhold or Dawnstar map is generated from its whole install (geomin.dat for its cells, the view " +
                "pictures for its walls), so it is read only from " + TravelsDungeonSceneFormat.InputForms +
                ", never as an entry on its own.");
        }

        TravelsDungeonSceneFormat.RequireGame(context.AppOptions, maps.Game);
        var culture = CultureInfo.InvariantCulture;
        if (item.Length > TravelsDungeonSource.MaximumEntryBytes)
        {
            throw new NotSupportedException(string.Create(culture,
                $"The map entry declares {item.Length} bytes, more than the reader's " +
                $"{TravelsDungeonSource.MaximumEntryBytes}-byte bound."));
        }

        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, TravelsDungeonSource.MaximumEntryBytes,
            cancellationToken);
        if (!TravelsDungeonSceneFormat.TryParse(bytes, out var cells) || cells.Game != maps.Game.Game ||
            !maps.PathComparer.Equals(TravelsWorldIds.Map(cells.MapId), item.Reference.Path))
        {
            throw new InvalidDataException(string.Create(culture,
                $"The entry {item.Reference.Path} is not the {TravelsDungeonSceneFormat.CellsMagic} record of a " +
                $"{maps.Game.Title} map of that name."));
        }

        // Shared's reader contract is synchronous, so the read waits on the source's async build (a departure from the
        // precedent, whose build is synchronous). Every await below it is ConfigureAwait(false) and the world source runs
        // its builds on the thread pool, so blocking here waits for no captured context.
        var document = maps.BuildModelAsync(item.Reference.Path, cancellationToken).AsTask().GetAwaiter().GetResult();
        var built = document.SourceProvenance?.Sha256;
        if (cells.Size > 0 && !string.Equals(built, cells.Sha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException(string.Create(culture,
                $"The map's cells as served (SHA-256 {cells.Sha256}) are not the cells its model was built from " +
                $"({built ?? "no digest"})."));
        }

        var coverage = TravelsDungeonSceneCoverage.Build(item.Reference, cells, cancellationToken);
        return new ModelReadResult(document, coverage);
    }
}
