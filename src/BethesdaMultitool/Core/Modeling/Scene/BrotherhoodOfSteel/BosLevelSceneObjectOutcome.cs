using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One placement of a drawn-class record (class 0, 1, 2, 3 or 13) and what the scene made of it (BoS level plan, slices
///     S9, S9b and S9c), for the composition, the native rows, the coverage and the diagnostics.
/// </summary>
internal sealed class BosLevelSceneObjectOutcome
{
    /// <summary>The identity prefix of an object placement in the composition (its helper root's name).</summary>
    public const string IdentityPrefix = "object:";

    /// <summary>The placement.</summary>
    public required BosPlacement Placement { get; init; }

    /// <summary>The record's fields, or null when they do not read.</summary>
    public BosLevelSceneObjectRecord? Record { get; init; }

    /// <summary>What it became.</summary>
    public required BosLevelSceneObjectKind Kind { get; init; }

    /// <summary>The object document it places or would place, or null.</summary>
    public BosLevelSceneObjectDocument? Document { get; init; }

    /// <summary>The placement transform (<see cref="BosLevelSceneObjectMatrix.Of" />) of a placed object, or null.</summary>
    public Matrix4x4? Transform { get; init; }

    /// <summary>Why it is not placed, or null.</summary>
    public string? Reason { get; init; }

    /// <summary>The V-OBJ anomaly its name matches, or null.</summary>
    public BosLevelSceneObjectAnomaly? Anomaly { get; init; }

    /// <summary>An actor's rest pose (slice S9c), or null for every other class and an actor not placed.</summary>
    public BosLevelSceneActorPose? Pose { get; init; }

    /// <summary>True when the object is composed.</summary>
    public bool IsPlaced => Kind == BosLevelSceneObjectKind.Placed;

    /// <summary>The placement's identity in the composition: <c>object:&lt;placement index&gt;</c>.</summary>
    public string Identity => Name(Placement.Index);

    /// <summary>The composition identity of placement <paramref name="index" />.</summary>
    /// <param name="index">The placement-list index.</param>
    /// <returns><c>object:&lt;index&gt;</c>.</returns>
    public static string Name(int index)
    {
        return IdentityPrefix + index.ToString(CultureInfo.InvariantCulture);
    }
}
