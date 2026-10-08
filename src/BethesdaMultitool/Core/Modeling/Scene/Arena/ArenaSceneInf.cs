using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Xngine;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>One .INF a scene asked for: the companion that answered, the parse and the voxel-texture index it yields.</summary>
/// <param name="RequestedName">The name asked of the resolver (upper case, <c>.INF</c> appended).</param>
/// <param name="File">The companion, or null when none was read.</param>
/// <param name="Inf">The parsed .INF, or null when it is unavailable.</param>
/// <param name="Textures">The voxel-texture index (an empty index when the .INF is unavailable).</param>
/// <param name="Encrypted">Whether the bytes were deciphered (<see cref="ArenaInfFile.IsProbablyEncrypted" />), or null.</param>
/// <param name="Reason">Why the .INF is unavailable, or null.</param>
internal sealed record ArenaSceneInf(
    string RequestedName,
    XnGineCompanionFile? File,
    ArenaInfFile? Inf,
    ArenaInfVoxelTextures Textures,
    bool? Encrypted,
    string? Reason)
{
    /// <summary>The cipher rule: content decides, measured to agree with residency on every retail .INF.</summary>
    public const string CipherRule =
        "deciphered when its first 256 bytes are less than 95% printable (ArenaInfFile.IsProbablyEncrypted): residency " +
        "decides in the game (GLOBAL.BSA copies are enciphered, loose ones are not), and the content test agrees with it " +
        "on all 98 retail files (93 archived enciphered, 5 loose plain; measured 2026-10-07), so it also serves a " +
        "companion whose residency the resolver does not state";

    /// <summary>True when the .INF was read and parsed.</summary>
    public bool IsResolved => Inf is not null;

    /// <summary>An empty voxel-texture index, the one the 3D pane builds a level with when no .INF is found.</summary>
    /// <returns>The empty index.</returns>
    public static ArenaInfVoxelTextures EmptyTextures()
    {
        return ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(string.Empty, "NONE.INF"));
    }
}
