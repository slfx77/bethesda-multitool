using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     An Arena exterior's background as Shared's screen-space background (<see cref="IScreenBackgroundSource" />): what
///     ACD.EXE's exterior pass 0000:D4B4 paints into the view before the floor and the scene every exterior frame, the water
///     below the horizon and the sky above it (its frame clear; docs/formats/arena-acd-exe-exterior-sky-20261026.md), drawn
///     by the default view behind all geometry.
/// </summary>
/// <remarks>
///     <para>
///         Each frame the view asks for the image at its own target size: <see cref="ArenaSkyRenderer" /> evaluates the
///         background adaptively at that size (up to 4,096 a side, a larger target getting a capped image Shared stretches),
///         with the heading and the band's shift from the frame's camera (<see cref="ArenaSkyCamera" />).
///     </para>
///     <para>
///         The clock: none, zero frames a second (one moment's still picture, owner call O5: water frame 0 and VOLCANO2
///         frame 0). The first frame is <see cref="ClassicSolidScreenBackground.FirstFrameNumber" /> (1), the first frame the
///         Redguard sky, the Daggerfall exterior sky and the solid clears declare, so a Maps pane that shows an Arena exterior
///         first seeds its background counter where a Redguard sky starts. The image ignores the frame. Immutable, so a live
///         view and a capture may share it.
///     </para>
/// </remarks>
internal sealed class ArenaSkyBackground : IScreenBackgroundSource
{
    /// <summary>Wraps an exterior's background.</summary>
    /// <param name="renderer">The sky.</param>
    public ArenaSkyBackground(ArenaSkyRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        Renderer = renderer;
    }

    /// <summary>The sky this background draws.</summary>
    public ArenaSkyRenderer Renderer { get; }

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

    /// <summary>Describes the camera-dependent still image; the requested animation frame intentionally has no effect.</summary>
    /// <param name="request">The view dimensions and camera supplied by Shared.</param>
    /// <returns>The renderer's validated dimensions, heading, shift and content key.</returns>
    private ArenaSkyImage Image(in ScreenBackgroundRequest request)
    {
        return Renderer.Describe(request.ViewportWidth, request.ViewportHeight, request.Camera);
    }
}
