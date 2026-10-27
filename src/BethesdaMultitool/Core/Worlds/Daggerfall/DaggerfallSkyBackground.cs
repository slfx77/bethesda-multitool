using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     A Daggerfall exterior's sky as Shared's screen-space background (<see cref="IScreenBackgroundSource" />): what
///     FALL.EXE's sky pass writes into the 3D view before every exterior frame (its frame clear;
///     docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md), drawn by the default view behind all geometry.
/// </summary>
/// <remarks>
///     <para>
///         Each frame the view asks for the image at its own target size: <see cref="DaggerfallSkyRenderer" /> evaluates
///         the sky adaptively at that size (up to 4,096 a side, a larger target getting a capped image Shared stretches),
///         with A and B from the frame's camera (<see cref="XnGineViewAngles" />).
///     </para>
///     <para>
///         The clock: none, zero frames a second (the sky is one moment's still picture; the scene models no time, owner
///         call O11). The first frame is <see cref="ClassicSolidScreenBackground.FirstFrameNumber" /> (1), the first frame
///         the Redguard sky and the solid clears declare, so a Maps pane that shows a Daggerfall exterior first seeds its
///         background counter where a Redguard sky starts. The image ignores the frame. Immutable, so a live view and a
///         capture may share it.
///     </para>
/// </remarks>
internal sealed class DaggerfallSkyBackground : IScreenBackgroundSource
{
    /// <summary>Wraps an exterior's sky.</summary>
    /// <param name="renderer">The sky.</param>
    public DaggerfallSkyBackground(DaggerfallSkyRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        Renderer = renderer;
    }

    /// <summary>The sky this background draws.</summary>
    public DaggerfallSkyRenderer Renderer { get; }

    /// <inheritdoc />
    public double FramesPerSecond => 0;

    /// <inheritdoc />
    public long FirstFrame => ClassicSolidScreenBackground.FirstFrameNumber;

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

        Renderer.Fill(described, pixels);
    }

    private DaggerfallSkyImage Image(in ScreenBackgroundRequest request)
    {
        return Renderer.Describe(request.ViewportWidth, request.ViewportHeight, request.Camera.Pose.Forward);
    }
}
