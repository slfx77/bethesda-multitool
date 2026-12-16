namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>A creature as it stands on a map when the map has opened: dressed, armed and posed.</summary>
/// <param name="Model">The body's model.</param>
/// <param name="Meshes">
///     What is drawn, in the model's axes. Nothing is skinned any more, and each group names one picture, whose own
///     texture coordinates its vertices hold.
/// </param>
/// <param name="Worn">The parts worn, by where they sit.</param>
/// <param name="Held">The model of the weapon in the right hand, or null.</param>
/// <param name="Clip">The clip whose first frame gives the pose, or null for the pose the model is stored in.</param>
internal sealed record VanBurenFigure(
    string Model,
    IReadOnlyList<VanBurenB3DMesh> Meshes,
    IReadOnlyDictionary<VanBurenBodyPart, VanBurenWornPart> Worn,
    string? Held,
    string? Clip);
