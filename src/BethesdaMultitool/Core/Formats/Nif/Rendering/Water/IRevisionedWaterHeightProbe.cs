namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

/// <summary>A water probe that can identify an unchanged point-query domain.</summary>
internal interface IRevisionedWaterHeightProbe : IWaterHeightProbe
{
    /// <summary>
    /// Gets a revision that changes before any point-query result can change, or null when the
    /// current domain is mutable. Revisions may be reused only for an identical query domain.
    /// </summary>
    long? WaterHeightRevision { get; }
}
