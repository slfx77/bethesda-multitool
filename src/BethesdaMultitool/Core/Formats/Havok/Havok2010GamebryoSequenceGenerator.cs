namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Bethesda's generator that plays a controller sequence of the model itself instead of a Havok clip.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="SequenceName">The name of the model's NiControllerSequence.</param>
internal sealed record Havok2010GamebryoSequenceGenerator(Havok2010Address Address, string? Name, string? SequenceName);
