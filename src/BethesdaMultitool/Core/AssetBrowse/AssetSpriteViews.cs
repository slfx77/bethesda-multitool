
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The views the Assets preview's Save sprite pictures draws, as Model Tools' perspective choice named them.</summary>
internal enum AssetSpriteViewSet
{
    /// <summary>One picture from the front, at the chosen elevation.</summary>
    Front,

    /// <summary>Four pictures from the front, back, left and right, level with the model.</summary>
    FrontBackLeftRight,

    /// <summary>Four isometric pictures at the chosen elevation.</summary>
    Isometric,

    /// <summary>Four trimetric pictures at the trimetric elevation.</summary>
    Trimetric
}

/// <summary>
///     The camera and size of the Assets preview's sprite pictures (<see cref="AssetNifSpritePictures" />), given as
///     Model Tools gave them to the CLI's sprite renderer: the same <see cref="CameraConfig" /> per choice and the same
///     size range.
/// </summary>
internal static class AssetSpriteViews
{
    /// <summary>The smallest picture edge, in pixels.</summary>
    internal const int MinimumSize = 64;

    /// <summary>The largest picture edge, in pixels.</summary>
    internal const int MaximumSize = 4096;

    /// <summary>The picture edge the pane starts with, in pixels.</summary>
    internal const int DefaultSize = 512;

    /// <summary>
    ///     The CLI camera for a choice, as Model Tools built it: front and isometric take the chosen elevation; front, back,
    ///     left and right are level with the model; trimetric keeps its own elevation.
    /// </summary>
    /// <param name="views">The chosen views.</param>
    /// <param name="elevation">The chosen elevation in degrees.</param>
    /// <returns>The camera whose <see cref="CameraConfig.ResolveViews" /> names the pictures.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The choice is not one of the four.</exception>
    internal static CameraConfig ToCamera(AssetSpriteViewSet views, double elevation)
    {
        var degrees = (float)elevation;
        return views switch
        {
            AssetSpriteViewSet.Front => new CameraConfig { ElevationDeg = degrees, ElevationOverridden = true },
            AssetSpriteViewSet.FrontBackLeftRight => new CameraConfig { SideProfile = true },
            AssetSpriteViewSet.Isometric => new CameraConfig
            {
                Isometric = true, ElevationDeg = degrees, ElevationOverridden = true
            },
            AssetSpriteViewSet.Trimetric => new CameraConfig { Trimetric = true },
            _ => throw new ArgumentOutOfRangeException(nameof(views), views, "Unknown sprite view choice.")
        };
    }

    /// <summary>
    ///     The picture edge for a requested size: within <see cref="MinimumSize" /> to <see cref="MaximumSize" />, as
    ///     Model Tools clamped it; an empty size box (NaN) gives <see cref="DefaultSize" />.
    /// </summary>
    /// <param name="value">The size box's value.</param>
    /// <returns>The edge in pixels.</returns>
    internal static int ClampSize(double value) =>
        double.IsNaN(value) ? DefaultSize : Math.Clamp((int)value, MinimumSize, MaximumSize);
}
