using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The terrain a Redguard map places (<see cref="RedguardSceneTerrain" />): the WLD the companion plan named, the
///     document built from it and its placement-shape copy, or why there is none.
/// </summary>
/// <param name="RequestedName">The WLD name the plan asked for, or null when the map has no terrain.</param>
/// <param name="IsOptional">Whether the plan's candidate was the unregistered map's optional same-stem WLD.</param>
/// <param name="File">The companion that answered, or null.</param>
/// <param name="Source">The owned WLD bytes and parsed stored tiles, or null.</param>
/// <param name="Document">The terrain document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">The document without native rows and diagnostics, or null.</param>
/// <param name="Quads">The quads the document holds, or 0.</param>
/// <param name="Reason">Why no terrain is placed (absent, unreadable, procedural), or null.</param>
internal sealed record RedguardSceneTerrainResult(
    string? RequestedName,
    bool IsOptional,
    XnGineCompanionFile? File,
    RedguardSceneTerrainSource? Source,
    ModelDocument? Document,
    ModelDocument? Placement,
    int Quads,
    string? Reason)
{
    /// <summary>The result of a map whose plan names no terrain (a registered indoor map).</summary>
    public static RedguardSceneTerrainResult None { get; } = new(null, false, null, null, null, null, 0, null);

    /// <summary>Whether a terrain is placed.</summary>
    public bool IsResolved => Placement is not null;
}
