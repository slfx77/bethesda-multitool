namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>What one unreceipted mesh lookup (<see cref="MeshArchiveObservation" />) found.</summary>
internal enum MeshArchiveObservationOutcome
{
    /// <summary>A path probe found the path.</summary>
    Present,

    /// <summary>The path resolved to nothing.</summary>
    Missing,

    /// <summary>A bounded read returned bytes; the observation carries their SHA-256.</summary>
    Read,

    /// <summary>A bounded read threw; the observation carries the exception type, and the exception still propagated.</summary>
    Failed
}
