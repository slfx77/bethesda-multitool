using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     The Fallout: Brotherhood of Steel Xbox object mesh reader, <c>bmt.bos.mesh.xbox</c> (BoS level plan, slice S8;
///     docs/formats/bos-level-worlds.md section 15.3): one type-1 section of an Xbox <c>.clp</c> clump
///     (<c>BosClumpBackend</c>) or a loose extracted section, read into Shared's <see cref="ModelDocument" />.
/// </summary>
/// <remarks>
///     <para>
///         Reading: as <see cref="BosPs2MeshModelReader" />, the section parsed by <see cref="BosXboxMesh" /> (segments and
///         two batches, spec 15.3). The document: one node per segment holding that segment's triangles of both batches
///         (<see cref="BosMeshModelGeometry.BuildXbox" />); a default-hidden segment drawn alone, in the default-off layer
///         set; native rows (<see cref="BosMeshModelNativeState.Xbox" />), diagnostics
///         (<see cref="BosMeshModelDiagnostics.Xbox" />) and the census (<see cref="BosMeshModelCoverage.Xbox" />).
///     </para>
///     <para>
///         This reader is the one decode path of an Xbox object mesh: <c>mesh info|convert --entry</c> writes its
///         document through Shared's writers. It replaced <c>BosXboxMeshGlbExporter</c>, retired as the slice S8 notes
///         proposed: every default-draw triangle the exporter wrote (and the zero-area ones its builder dropped), the
///         same vertices and UVs and the same Z-up to Y-up quarter turn (the writer's coordinate parent), with the
///         positions in the world unit instead of the stored integers, every triangle oriented by its stored normals,
///         zero normals repaired, the default-hidden segments in their default-off layer and the skin lanes, bone
///         tables and halo vector kept as native rows.
///     </para>
/// </remarks>
public sealed class BosXboxMeshModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <inheritdoc />
    public string FormatId => BosMeshModelFormat.XboxFormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => BosMeshModelFormat.XboxMetadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return BosMeshModelProbe.ProbeXbox(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        var input = BosMeshModelInput.Read(item, context, cancellationToken);
        if (!BosXboxMesh.TryParse(input.Bytes, input.Name, out var mesh, out var error))
        {
            throw new InvalidDataException(error);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var parts = BosMeshModelGeometry.BuildXbox(mesh, input.Bytes);
        var document = BosMeshModelDocument.Build(FormatId, input.Name, item.Reference.ToString(), parts,
            BosMeshModelNativeState.Xbox(mesh, input.Bytes, input.Sha256, parts, item.Reference, context.NativeDetail),
            BosMeshModelDiagnostics.Xbox(mesh, parts), input.Provenance);
        return new ModelReadResult(document, BosMeshModelCoverage.Xbox(item.Reference, mesh, cancellationToken));
    }
}
