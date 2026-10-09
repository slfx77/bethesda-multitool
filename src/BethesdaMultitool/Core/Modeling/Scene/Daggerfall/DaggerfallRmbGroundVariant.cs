namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Which variant of a climate's ground and nature sets FALL.EXE draws (<see cref="DaggerfallRmbClimate" />; RE-31,
///     sub_88a68 0x88AD0..0x88B87): the season and the weather are run-time state, so a reader takes the variant as an input.
/// </summary>
internal enum DaggerfallRmbGroundVariant
{
    /// <summary>Neither winter nor rain: the ground set and the nature set as the climate tables give them.</summary>
    Dry,

    /// <summary>
    ///     Winter: the ground set + 1 and the nature set + 1. FALL.EXE takes it when the weather byte of the climate's class
    ///     is 5 (snow), or in a winter month for climate classes 1, 3 and 5.
    /// </summary>
    Winter,

    /// <summary>Rain (weather byte 4 outside winter): the ground set + 2; the nature set unchanged.</summary>
    Rain
}
