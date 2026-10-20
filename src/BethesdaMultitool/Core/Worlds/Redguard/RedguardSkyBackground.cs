using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     A Redguard world's sky as Shared's screen-space background (<see cref="IScreenBackgroundSource" />): what RG.EXE
///     paints into its frame before every scene, the band of its sky image or MainLoop's clear
///     (docs/formats/redguard-rg-exe-sky-20261015.md), drawn by the default view behind all geometry.
/// </summary>
/// <remarks>
///     <para>
///         Each frame the view asks for the image at its own target size: <see cref="RedguardSkyRenderer" /> evaluates the
///         band adaptively at that size (up to 4,096 a side, a larger target getting a capped image Shared stretches), with
///         A and B from the frame's camera (<see cref="RedguardSkyCamera" />) and n from the request's frame counter
///         (<see cref="RedguardSkyClock" />: <c>sky_frame</c>'s 32 bits).
///     </para>
///     <para>
///         The clock: a drifting band (<c>sky_move</c> 1) advances at <see cref="RedguardSkyClock.FramesPerSecond" />, an
///         Assumed rate; a still band and the clear declare no clock. The first frame is 1, the golden frames' n. Immutable,
///         so a live view and a capture may share it.
///     </para>
/// </remarks>
internal sealed class RedguardSkyBackground : IScreenBackgroundSource
{
    /// <summary>Wraps a world's sky.</summary>
    /// <param name="renderer">The sky.</param>
    public RedguardSkyBackground(RedguardSkyRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        Renderer = renderer;
    }

    /// <summary>The sky this background draws.</summary>
    public RedguardSkyRenderer Renderer { get; }

    /// <inheritdoc />
    public double FramesPerSecond => Renderer.IsAnimated ? RedguardSkyClock.FramesPerSecond : 0;

    /// <inheritdoc />
    public long FirstFrame => RedguardSkyClock.FirstFrame;

    /// <inheritdoc />
    public ScreenBackgroundImage Describe(in ScreenBackgroundRequest request)
    {
        var image = Image(request);
        return new ScreenBackgroundImage(image.Width, image.Height, image.ContentKey);
    }

    /// <inheritdoc />
    public void Fill(in ScreenBackgroundRequest request, in ScreenBackgroundImage image, ScreenBackgroundPixels pixels)
    {
        var described = Image(request);
        if (described.Width != image.Width || described.Height != image.Height ||
            described.ContentKey != image.ContentKey || pixels.Width != image.Width || pixels.Height != image.Height)
        {
            throw new ArgumentException("The image was not described for this request and these rows.", nameof(image));
        }

        for (var y = 0; y < described.Height; y++)
        {
            Renderer.Fill(described, y, pixels.Row(y));
        }
    }

    private RedguardSkyImage Image(in ScreenBackgroundRequest request)
    {
        return Renderer.Describe(request.ViewportWidth, request.ViewportHeight, request.Camera.Pose.Forward,
            RedguardSkyClock.Counter(request.Frame));
    }
}
