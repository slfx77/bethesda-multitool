using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

/// <summary>
///     What a map needs of a Starfield decal (PDCL): the material it shows and the size it has when its reference gives
///     none. The older games place texture sets instead (<see cref="Misc.TextureSetRecord" />).
/// </summary>
public sealed record ProjectedDecalRecord : IReflectedEsmModel
{
    /// <summary>The decal's FormID.</summary>
    public uint FormId { get; init; }

    /// <summary>The material it shows, below the data folder.</summary>
    public string MaterialPath { get; init; } = string.Empty;

    /// <summary>Its size in meters along the reference's own axes: across the picture, down the picture, into the surface.</summary>
    public Vector3 Size { get; init; }
}
