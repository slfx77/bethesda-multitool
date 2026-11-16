using BethesdaMultitool.Core.Formats.Travels.View;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     View pictures whose background rows all differ: a floor picture's pixel (x, y) is (x, y, 77, 255), so a tile's
///     green names its source row and its red its source column. Everything else is the named pattern of
///     <see cref="TravelsSceneTestPictures" />, so the art cuts the same wall, gate and closing rectangles as there.
/// </summary>
internal static class TravelsSceneRowPictures
{
    /// <summary>The blue of every row-coded pixel.</summary>
    public const byte Marker = 77;

    /// <summary>The largest width or height a row-coded picture may have, so that every coordinate fits a byte.</summary>
    private const int MaximumSide = 256;

    /// <summary>A row-coded, fully opaque picture: pixel (x, y) is (x, y, 77, 255).</summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="width">The width, 1 to 256.</param>
    /// <param name="height">The height, 1 to 256.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side is above 256, or 0 or less.</exception>
    public static TravelsPicture Background(string name, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaximumSide);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaximumSide);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var rgba = new byte[4 * width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = 4 * (y * width + x);
                rgba[at] = (byte)x;
                rgba[at + 1] = (byte)y;
                rgba[at + 2] = Marker;
                rgba[at + 3] = 255;
            }
        }

        return new TravelsPicture(name, width, height, rgba);
    }

    /// <summary>Dawnstar's five pictures with row-coded <c>floor3.png</c> and <c>floorIce.png</c>.</summary>
    /// <returns>The pictures.</returns>
    public static TravelsViewPictures Dawnstar()
    {
        return TravelsSceneTestPictures.Dawnstar(change: Coded);
    }

    /// <summary>Stormhold's two pictures with a row-coded <c>floor3.png</c>.</summary>
    /// <returns>The pictures.</returns>
    public static TravelsViewPictures Stormhold()
    {
        return TravelsSceneTestPictures.Stormhold(change: Coded);
    }

    /// <summary>The row-coded pixel of a floor picture, or null for any other picture.</summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The pixel, or null to keep the pattern's.</returns>
    private static (byte, byte, byte, byte)? Coded(string name, int x, int y)
    {
        if (name is "floor3.png" or "floorIce.png")
        {
            return ((byte)x, (byte)y, Marker, 255);
        }

        return null;
    }
}
