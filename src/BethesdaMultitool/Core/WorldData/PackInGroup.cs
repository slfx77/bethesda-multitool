using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>One placed pack-in, as the objects it holds need it.</summary>
/// <param name="Reference">The reference on the map; for a pack-in inside another, the outermost one.</param>
/// <param name="World">From the storage cell to the world.</param>
/// <param name="Scale">How much larger the objects stand than in the storage cell.</param>
/// <param name="IsInitiallyDisabled">Whether the group starts disabled, and its objects with it.</param>
internal sealed record PackInGroup(
    PlacedReference Reference, Matrix4x4 World, float Scale, bool IsInitiallyDisabled);
