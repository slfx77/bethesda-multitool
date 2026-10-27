using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     The image size of an adaptive screen background, a sky evaluated at the viewport's own resolution (the owner's
///     ruling of 2026-10-16 for Redguard, applied to Daggerfall's exterior sky): the viewport's size when both sides are at
///     most <see cref="MaximumImageDimension" /> (Shared's limit), drawn texel for pixel; a larger viewport gets an image
///     whose longer side is that limit and whose other side keeps the viewport's proportion, rounded down and at least 1
///     (a stated choice), which Shared stretches over the viewport (<see cref="ScreenBackgroundSampling.SourceIndex" />).
/// </summary>
internal static class ScreenBackgroundImageSize
{
    /// <summary>The largest image side: Shared's screen background limit.</summary>
    public const int MaximumImageDimension = ScreenBackgroundImage.MaximumDimension;

    /// <summary>The largest viewport side (the Direct3D 12 texture limit, Shared's request limit).</summary>
    public const int MaximumViewportDimension = ScreenBackgroundRequest.MaximumViewportDimension;

    /// <summary>The image size for a viewport (see the type summary).</summary>
    /// <param name="viewportWidth">The viewport width, 1 to <see cref="MaximumViewportDimension" />.</param>
    /// <param name="viewportHeight">The viewport height, 1 to <see cref="MaximumViewportDimension" />.</param>
    /// <returns>The image size.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side is outside its range.</exception>
    public static (int Width, int Height) Of(int viewportWidth, int viewportHeight)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(viewportWidth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(viewportWidth, MaximumViewportDimension);
        ArgumentOutOfRangeException.ThrowIfLessThan(viewportHeight, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(viewportHeight, MaximumViewportDimension);
        var longer = Math.Max(viewportWidth, viewportHeight);
        if (longer <= MaximumImageDimension)
        {
            return (viewportWidth, viewportHeight);
        }

        return (Math.Max(1, (int)((long)viewportWidth * MaximumImageDimension / longer)),
            Math.Max(1, (int)((long)viewportHeight * MaximumImageDimension / longer)));
    }
}
