using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     The Fallout: Brotherhood of Steel PS2 object mesh reader, <c>bmt.bos.mesh.ps2</c> (BoS level plan, slice S8;
///     docs/formats/bos-level-worlds.md section 15.2): one type-1 VIF section, an entry of a <c>.CLP</c> clump
///     (<c>BosClumpBackend</c>) or a loose extracted section, read into Shared's <see cref="ModelDocument" />.
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c>, <c>bos</c> or <c>FalloutBrotherhoodOfSteel</c>; the stream
///         is read once under <see cref="BosMeshModelFormat.MaximumSourceBytes" />, hashed, and parsed by
///         <see cref="BosPs2Mesh" /> (one decode path: the S2 readers <see cref="BosVifBatch" /> and
///         <see cref="BosStripAssembler" />, which the level scene uses too). A section that does not parse throws
///         <see cref="InvalidDataException" /> naming the submesh.
///     </para>
///     <para>
///         The document (<see cref="BosMeshModelDocument" />): one node per submesh with its own mesh, built by
///         <see cref="BosMeshModelGeometry.BuildPs2" /> with no texture size (texel-unit UVs); the default-hidden submeshes
///         in a default-off layer set; native rows (<see cref="BosMeshModelNativeState.Ps2" />), diagnostics
///         (<see cref="BosMeshModelDiagnostics.Ps2" />) and the census (<see cref="BosMeshModelCoverage.Ps2" />). No image
///         is decoded, so inspection and conversion read the same document.
///     </para>
/// </remarks>
public sealed class BosPs2MeshModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <inheritdoc />
    public string FormatId => BosMeshModelFormat.Ps2FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => BosMeshModelFormat.Ps2Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return BosMeshModelProbe.ProbePs2(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        var input = BosMeshModelInput.Read(item, context, cancellationToken);
        if (!BosPs2Mesh.TryParse(input.Bytes, input.Name, out var mesh, out var error))
        {
            throw new InvalidDataException(error);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var parts = BosMeshModelGeometry.BuildPs2(mesh, 0, 0);
        var document = BosMeshModelDocument.Build(FormatId, input.Name, item.Reference.ToString(), parts,
            BosMeshModelNativeState.Ps2(mesh, input.Bytes, input.Sha256, parts, item.Reference, context.NativeDetail),
            BosMeshModelDiagnostics.Ps2(mesh, parts), input.Provenance);
        return new ModelReadResult(document, BosMeshModelCoverage.Ps2(item.Reference, mesh, cancellationToken));
    }
}
