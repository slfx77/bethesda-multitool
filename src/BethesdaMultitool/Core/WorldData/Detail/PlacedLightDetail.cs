namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The Performance card's Placed lighting values: the Placed lights switch, the light draw distance in cells and
///     the largest number of placed lights. Their defaults and ranges, one source for the saved settings
///     (<see cref="ViewerDetailSettings" />), the store that persists them (<see cref="ViewerDetailSettingsStore" />)
///     and the card's number boxes. They are not preset rows: <see cref="ViewerDetailPresetTable" /> has no value for
///     them, so a preset pick keeps them. Pure.
/// </summary>
internal static class PlacedLightDetail
{
    /// <summary>Placed lights draw unless the switch is turned off.</summary>
    internal const bool DefaultEnabled = true;

    /// <summary>The light draw distance in cells when none is saved.</summary>
    internal const float DefaultDistanceCells = 16f;

    /// <summary>The shortest light draw distance in cells.</summary>
    internal const float MinDistanceCells = 1f;

    /// <summary>The longest light draw distance in cells.</summary>
    internal const float MaxDistanceCells = 256f;

    /// <summary>The largest number of placed lights when none is saved: 0, every light in range.</summary>
    internal const int DefaultLimit = 0;

    /// <summary>The highest limit the card takes.</summary>
    internal const int MaxLimit = 65536;

    /// <summary>True for a finite light draw distance from 1 to 256 cells.</summary>
    /// <param name="cells">The distance in cells.</param>
    /// <returns>Whether the store takes the distance.</returns>
    internal static bool AcceptsDistance(float cells)
    {
        return float.IsFinite(cells) && cells >= MinDistanceCells && cells <= MaxDistanceCells;
    }

    /// <summary>True for a limit from 0 (every light in range) to 65,536.</summary>
    /// <param name="limit">The largest number of placed lights.</param>
    /// <returns>Whether the store takes the limit.</returns>
    internal static bool AcceptsLimit(int limit)
    {
        return limit >= DefaultLimit && limit <= MaxLimit;
    }

    /// <summary>
    ///     The light draw distance a number box's value stands for: put to the nearer end of 1 to 256 cells and
    ///     rounded to two decimals, as the store writes it; null for a value that is not finite (an emptied box).
    /// </summary>
    /// <param name="input">The number box's value.</param>
    /// <returns>The distance in cells, or null.</returns>
    internal static float? DistanceOf(double input)
    {
        if (!double.IsFinite(input))
        {
            return null;
        }

        var cells = (float)Math.Clamp(input, MinDistanceCells, MaxDistanceCells);
        return MathF.Round(cells, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    ///     The limit a number box's value stands for: put to the nearer end of 0 to 65,536, then its whole part; null
    ///     for a value that is not finite (an emptied box).
    /// </summary>
    /// <param name="input">The number box's value.</param>
    /// <returns>The largest number of placed lights (0: every light in range), or null.</returns>
    internal static int? LimitOf(double input)
    {
        if (!double.IsFinite(input))
        {
            return null;
        }

        return (int)Math.Clamp(input, DefaultLimit, MaxLimit);
    }
}
