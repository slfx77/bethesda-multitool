namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     How ACD.EXE's step test 0000:FB81 treats a raised platform the walker's body reaches
///     (<see cref="ArenaVoxelCollision.ClassifyPlatform" />).
/// </summary>
internal enum ArenaPlatformPassage
{
    /// <summary>Its bottom is above the eye: the walker passes under it.</summary>
    Under,

    /// <summary>The walker steps onto it at once.</summary>
    StepOnto,

    /// <summary>It stops the walker as a wall does.</summary>
    Blocked
}
