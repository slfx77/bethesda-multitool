namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The environment FALL.EXE's model texture remap reads (<c>[0x1789FA]</c>, B5; <see cref="DaggerfallTextureVariants" />),
///     with the engine's own values.
/// </summary>
internal enum DaggerfallTextureEnvironment
{
    /// <summary>An exterior: the climate digit and the weather byte apply to the exterior set.</summary>
    Exterior = 1,

    /// <summary>A building interior: the climate digit applies to the interior set.</summary>
    Interior = 2,

    /// <summary>A dungeon: the per-dungeon table, and the climate digit for 74 and 168.</summary>
    Dungeon = 3
}
