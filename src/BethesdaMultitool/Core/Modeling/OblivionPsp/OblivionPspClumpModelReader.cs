using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.OblivionPsp;

/// <summary>
///     The Oblivion PSP member model reader, <c>bmt.oblivionpsp.clump</c>: one model of a <c>GR.ARC</c>
///     member (a CLUMP resource, or the first CLUMP of an RWS resource), as <see cref="OblivionPspMemberSource" /> serves
///     it (<c>mesh info GR.ARC -e Weapons/0039.clump</c>, <c>mesh convert GR.ARC</c>), registered in the <c>mesh</c>
///     registry (<see cref="BethesdaModelRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or <c>oblivionpsp</c>; the item must come from an
///         <see cref="OblivionPspMemberSource" /> (a model binds its textures through its member's context in the whole
///         pack, so a served chunk read from anywhere else is refused, naming the input forms); the served bytes are read
///         under <see cref="OblivionPspMemberCatalog.MaximumEntryBytes" /> for the census; the document is
///         <see cref="OblivionPspMemberSource.BuildModel" />'s, unchanged, and its census covers every direct child chunk of
///         the CLUMP (<see cref="OblivionPspClumpCoverage" />).
///     </para>
///     <para>
///         The reader decodes the bound rasters while it places the model, so it declares no inspection without pixel
///         decoding: <c>mesh info</c> and <c>mesh validate</c> resolve fidelity for a member source and <c>mesh dump</c>
///         reads it with the Conversion purpose (BethesdaModelWorkflow), the form <c>scene info</c> uses for zones.
///         <c>mesh census</c> skips the reader.
///     </para>
/// </remarks>
public sealed class OblivionPspClumpModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <inheritdoc />
    public string FormatId => OblivionPspClumpFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => false;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => OblivionPspClumpFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return OblivionPspClumpModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">
    ///     The item is not served by a member source, exceeds the member bound, or a bound of the model refuses it (its
    ///     triangles or its texture admission); the Shared operations report it as Unsupported with this message.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     The model does not read (its address and the reason), or its CLUMP's children do not tile; reported as Failed.
    /// </exception>
    /// <exception cref="ArgumentException">The game option names another game, or the item is not the context's.</exception>
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        OblivionPspClumpFormat.RequireOblivionPsp(context.AppOptions);
        if (item.Source is not OblivionPspMemberSource members)
        {
            throw new NotSupportedException(
                "An Oblivion PSP member model binds its textures through its whole pack, so it is read only from " +
                OblivionPspClumpFormat.InputForms + ", never as a file on its own.");
        }

        if (item.Length > OblivionPspMemberCatalog.MaximumEntryBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The model declares {item.Length} bytes, more than the reader's {OblivionPspMemberCatalog.MaximumEntryBytes}-byte bound."));
        }

        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, (int)OblivionPspMemberCatalog.MaximumEntryBytes,
            cancellationToken);
        var read = members.BuildModel(item.Reference.Path, cancellationToken);
        var coverage = OblivionPspClumpCoverage.Build(item.Reference, bytes, read, cancellationToken);
        return new ModelReadResult(read.Document, coverage);
    }
}
