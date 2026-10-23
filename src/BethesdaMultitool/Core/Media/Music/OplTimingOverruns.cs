namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     Where a driver run's ticks outlast the timer (<see cref="OplWriteTiming.MeasureOverruns" />): the game's
///     behavior there was never read, so a render's receipt states these counts.
/// </summary>
/// <param name="OverlappingTickPairs">
///     Pairs of consecutive written song ticks whose earlier tick's last write lands at or after the later tick's
///     first.
/// </param>
/// <param name="LargestBurst">The most writes one song tick makes.</param>
/// <param name="FirstOverlappingTick">The earlier tick of the first such pair, or null without one.</param>
internal readonly record struct OplTimingOverruns(
    int OverlappingTickPairs,
    int LargestBurst,
    long? FirstOverlappingTick);
