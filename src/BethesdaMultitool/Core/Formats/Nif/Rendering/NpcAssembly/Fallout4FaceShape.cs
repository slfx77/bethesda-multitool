using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>How the record of a Fallout 4 or 76 person changes the bones of the face.</summary>
/// <param name="Regions">The changed regions of the face.</param>
/// <param name="Strength">The factor of every change (FMIN); 1 where the record stores none.</param>
internal sealed record Fallout4FaceShape(IReadOnlyList<Fallout4FaceRegion> Regions, float Strength);

/// <summary>The change of one region of the face, as parts of what the race allows there: -1 is its minimum, 1 its maximum.</summary>
/// <param name="Id">The region (FMRI), as the race's range file numbers it.</param>
/// <param name="Move">The move along the bone's axes.</param>
/// <param name="Turn">The turn about the bone's axes.</param>
/// <param name="Size">The change of size, one value for all axes.</param>
internal readonly record struct Fallout4FaceRegion(uint Id, Vector3 Move, Vector3 Turn, float Size);
