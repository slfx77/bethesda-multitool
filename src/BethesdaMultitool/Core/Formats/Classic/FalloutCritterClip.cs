namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     One animation of a Fallout critter that its install holds art for (<see cref="FalloutCritterClipCatalog" />).
/// </summary>
/// <param name="Animation">The animation code, bits 16-23 of the art id.</param>
/// <param name="Weapon">The weapon code, bits 12-15.</param>
/// <param name="First">The first file letter the game builds (the weapon or series letter).</param>
/// <param name="Second">The second file letter.</param>
/// <param name="ArtIds">
///     Per direction (0 north-east, clockwise), the art id <c>art_id</c> composes for that direction whose file exists,
///     with its rotation field where the animation is split; null where no candidate file exists.
/// </param>
/// <param name="Files">Per direction, that art id's file name as the game builds it; null where none exists.</param>
internal sealed record FalloutCritterClip(
    int Animation,
    int Weapon,
    char First,
    char Second,
    IReadOnlyList<uint?> ArtIds,
    IReadOnlyList<string?> Files);
