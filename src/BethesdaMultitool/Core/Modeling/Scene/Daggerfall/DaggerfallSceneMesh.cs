using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One ARCH3D object id as the scene resolved it (<see cref="DaggerfallSceneMeshes" />): the mesh's cut-1c XnGine
///     document and the placement-shape copy the composer places, or why it is unresolved.
/// </summary>
/// <param name="Id">The ARCH3D object id the reference slots name.</param>
/// <param name="RequestedName">The companion name asked for (the id in decimal, for example <c>5090</c>).</param>
/// <param name="Item">The companion occurrence that answered, or null.</param>
/// <param name="Document">The XnGine reader's whole document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">The document without native rows and diagnostics, which the composer places, or null.</param>
/// <param name="Coverage">The XnGine reader's census of the record, or null.</param>
/// <param name="RecordBytes">The record's length, or 0 when nothing was read.</param>
/// <param name="Reason">Why the id is unresolved, or null.</param>
internal sealed record DaggerfallSceneMesh(
    uint Id,
    string RequestedName,
    ModelSourceItem? Item,
    ModelDocument? Document,
    ModelDocument? Placement,
    ModelSourceCoverage? Coverage,
    long RecordBytes,
    string? Reason)
{
    /// <summary>Whether the id resolved to a placeable document.</summary>
    public bool IsResolved => Placement is not null;
}
