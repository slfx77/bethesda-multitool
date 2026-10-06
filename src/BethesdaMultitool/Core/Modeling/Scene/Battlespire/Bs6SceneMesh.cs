using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     One LFIL name as the scene resolved it (<see cref="Bs6SceneMeshes" />): the mesh's cut-1c XnGine document and the
///     placement-shape copy the composer places, or why it is unresolved.
/// </summary>
/// <param name="ListName">The name as the level's LFIL lists it (for example <c>7arch</c>).</param>
/// <param name="RequestedName">The companion name asked for (<c>7arch.3D</c>).</param>
/// <param name="Item">The companion occurrence that answered, or null.</param>
/// <param name="Document">The XnGine reader's whole document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">
///     The document without its native rows and diagnostics, which the composer would otherwise copy once per placement
///     (the scene keeps them once, from <paramref name="Document" />), or null.
/// </param>
/// <param name="Coverage">The XnGine reader's census of the record, or null.</param>
/// <param name="RecordBytes">The record's length, or 0 when nothing was read.</param>
/// <param name="Reason">Why the name is unresolved, or null.</param>
internal sealed record Bs6SceneMesh(
    string ListName,
    string RequestedName,
    ModelSourceItem? Item,
    ModelDocument? Document,
    ModelDocument? Placement,
    ModelSourceCoverage? Coverage,
    long RecordBytes,
    string? Reason)
{
    /// <summary>Whether the name resolved to a placeable document.</summary>
    public bool IsResolved => Placement is not null;
}
