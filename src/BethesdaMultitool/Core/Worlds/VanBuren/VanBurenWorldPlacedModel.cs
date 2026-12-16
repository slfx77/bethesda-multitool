using BethesdaMultitool.Core.Formats.VanBuren;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>What the 3D view draws of something a map places.</summary>
/// <param name="Model">The name of its model; a creature's is its body's.</param>
/// <param name="Key">
///     What names it in an install: a creature's template, since its clothes and its weapon make the difference, else
///     the model.
/// </param>
/// <param name="Meshes">Its meshes, in the model's axes, with texture coordinates for the pictures they name.</param>
internal sealed record VanBurenWorldPlacedModel(
    string Model,
    string Key,
    IReadOnlyList<VanBurenB3DMesh> Meshes);
