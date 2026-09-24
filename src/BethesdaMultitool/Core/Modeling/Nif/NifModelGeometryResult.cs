using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>What <see cref="NifModelGeometryReader" /> produced for one file.</summary>
internal sealed class NifModelGeometryResult
{
    /// <summary>Creates a result.</summary>
    public NifModelGeometryResult(
        IReadOnlyList<SceneMesh> meshes,
        IReadOnlyDictionary<int, int> meshByGeometryBlock,
        IReadOnlyDictionary<int, int> meshByFedBlock,
        IReadOnlyDictionary<int, NifModelBlockDisposition> dispositions,
        IReadOnlyList<NifModelPrimitiveRow> primitiveRows,
        IReadOnlyList<SceneDiagnostic> diagnostics)
    {
        Meshes = meshes;
        MeshByGeometryBlock = meshByGeometryBlock;
        MeshByFedBlock = meshByFedBlock;
        Dispositions = dispositions;
        PrimitiveRows = primitiveRows;
        Diagnostics = diagnostics;
    }

    /// <summary>The document meshes, one per placed geometry block that yielded a primitive, in block order.</summary>
    public IReadOnlyList<SceneMesh> Meshes { get; }

    /// <summary>For each placed geometry block that yielded a primitive, its mesh index.</summary>
    public IReadOnlyDictionary<int, int> MeshByGeometryBlock { get; }

    /// <summary>For each data or morph data block that fed a mesh, the first mesh it fed (native-state targeting).</summary>
    public IReadOnlyDictionary<int, int> MeshByFedBlock { get; }

    /// <summary>Coverage decisions for every geometry, data and morph data block the reader visited.</summary>
    public IReadOnlyDictionary<int, NifModelBlockDisposition> Dispositions { get; }

    /// <summary>One native row per emitted primitive, in mesh order.</summary>
    public IReadOnlyList<NifModelPrimitiveRow> PrimitiveRows { get; }

    /// <summary>Document diagnostics (non-finite colors or tangents, morph issues), bounded per code.</summary>
    public IReadOnlyList<SceneDiagnostic> Diagnostics { get; }
}
