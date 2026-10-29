using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     One mesh name as the Redguard scene resolved it (<see cref="RedguardSceneMeshes" />): the segment it named, the
///     cut-1c document of its mesh and the placement-shape copy the composer places, or why it is unresolved.
/// </summary>
/// <param name="Name">The name as the statics or objects request it (first spelling).</param>
/// <param name="Origin">Where the name was found.</param>
/// <param name="Segment">The ROB segment the name selected, or null.</param>
/// <param name="Loose">The loose <c>.3DC</c> companion a placeholder resolved to, or null.</param>
/// <param name="LooseSha256">The loose file's SHA-256, or null.</param>
/// <param name="Document">The mesh reader's whole document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">The document without native rows and diagnostics, or null.</param>
/// <param name="Coverage">The mesh reader's census of the record, or null.</param>
/// <param name="Reason">Why the name is unresolved, or null.</param>
/// <param name="Frame">
///     Null for a name resolved as a whole mesh (a static's or an object's); for an actor row's still (R9), the frame of
///     the loose <c>.3DC</c> it draws.
/// </param>
internal sealed record RedguardSceneMesh(
    string Name,
    RedguardSceneMeshOrigin Origin,
    RedguardSceneMeshBytes? Segment,
    ModelSourceItem? Loose,
    string? LooseSha256,
    ModelDocument? Document,
    ModelDocument? Placement,
    ModelSourceCoverage? Coverage,
    string? Reason,
    int? Frame = null)
{
    /// <summary>Whether the name resolved to a placeable document.</summary>
    public bool IsResolved => Placement is not null;
}
