using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     The Oblivion PSP zone scene reader, <c>bmt.oblivionpsp.world</c> (psp-zone-export): one zone of a <c>GR.ARC</c>, as
///     <see cref="OblivionPspZoneSource" /> serves it (<c>scene info GR.ARC -e Rhalta_2</c>, <c>scene convert
///     &lt;build&gt; --all</c>), read as the document the 3D view draws, registered in the <c>scene</c> registry only
///     (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or <c>oblivionpsp</c>; the item must come from an
///         <see cref="OblivionPspZoneSource" /> (a zone binds its textures through its whole pack, so an extracted entry or
///         a zone inside another container source is refused, naming the three input forms); the entry's bytes are read
///         under <see cref="OblivionPspZoneSource.MaximumZoneBytes" /> for the census; the document is
///         <see cref="OblivionPspZoneSource.BuildModel" />'s, unchanged (world, placed objects, sky domes at the identity
///         with Shared's camera-centered sky presentation, the native rows, the default-off <c>scene.editor</c> set), and
///         its census covers every top-level chunk (<see cref="OblivionPspZoneSceneCoverage" />).
///     </para>
///     <para>
///         The GLB writer lowers the Additive materials (table entries 2, 3 and 5) by its own rule: transmission and
///         emission for an unlit primitive of uniform vertex color, else the brightness-alpha BLEND fallback, each with
///         Shared's Degraded and Converted fidelity rows (psp-zone-export ei-8). Inspection decodes every bound raster, as
///         the view does.
///     </para>
/// </remarks>
public sealed class OblivionPspZoneSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <inheritdoc />
    public string FormatId => OblivionPspZoneSceneFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => false;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => OblivionPspZoneSceneFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return OblivionPspZoneSceneModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">
    ///     The item is not served by a zone source, exceeds the zone bound, or its zone offers no view.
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
        OblivionPspZoneSceneFormat.RequireOblivionPsp(context.AppOptions);
        if (item.Source is not OblivionPspZoneSource zones)
        {
            throw new NotSupportedException(
                "An Oblivion PSP zone binds its textures through its whole pack (its persistent streams are recognized " +
                "by the pack's directory, OblivionPspTextureChain), so it is read only from " +
                OblivionPspZoneSceneFormat.InputForms + ", never as an entry on its own.");
        }

        if (item.Length > OblivionPspZoneSource.MaximumZoneBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The zone declares {item.Length} bytes, more than the reader's {OblivionPspZoneSource.MaximumZoneBytes}-byte bound."));
        }

        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, (int)OblivionPspZoneSource.MaximumZoneBytes,
            cancellationToken);
        var read = zones.BuildModel(item.Reference.Path, cancellationToken);
        var coverage = OblivionPspZoneSceneCoverage.Build(item.Reference, bytes, read, cancellationToken);
        return new ModelReadResult(read.Document, coverage);
    }
}
