using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     A Battlespire level's view beyond its geometry as Shared's screen-space background (<see cref="IScreenBackgroundSource" />):
///     GAME.EXE's frame clear with the sky sheet and the water plane its LEVELS.TXT line turns on, above or under water
///     (docs/formats/battlespire-game-exe-sky-water-20261027.md section 7), drawn by the default view behind all geometry.
///     Lines that turn on neither keep the solid clear (<see cref="ClassicSolidScreenBackground" />; owner call O-5 (a)).
/// </summary>
/// <remarks>
///     <para>
///         Each frame the view asks for the image at its own target size: <see cref="BattlespireEnvironmentRenderer" />
///         evaluates it per pixel at that size (up to 4,096 a side, a larger target getting a capped image Shared stretches),
///         from the frame's camera and the render clock the background counter stands for
///         (<see cref="BattlespireEnvironmentClock" />).
///     </para>
///     <para>
///         The clock: an environment that draws a sky or water advances at
///         <see cref="BattlespireEnvironmentClock.FramesPerSecond" /> (20, Assumed; the sky drifts and the water's frames turn),
///         and its first frame is <see cref="BattlespireEnvironmentClock.FirstFrame" /> (1, the frame every solid clear and
///         the Redguard sky declare). The image refills only when the sky steps, the water's frame turns or the camera's
///         height, orientation, lens or covered rows change. Immutable, so a live view and a capture may share it.
///     </para>
/// </remarks>
internal sealed class BattlespireEnvironmentBackground : IScreenBackgroundSource
{
    /// <summary>Wraps a level's environment.</summary>
    /// <param name="renderer">The environment.</param>
    public BattlespireEnvironmentBackground(BattlespireEnvironmentRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        Renderer = renderer;
    }

    /// <summary>The environment this background draws.</summary>
    public BattlespireEnvironmentRenderer Renderer { get; }

    /// <inheritdoc />
    public double FramesPerSecond => Renderer.IsAnimated ? BattlespireEnvironmentClock.FramesPerSecond : 0;

    /// <inheritdoc />
    public long FirstFrame => BattlespireEnvironmentClock.FirstFrame;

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

    private BattlespireEnvironmentImage Image(in ScreenBackgroundRequest request)
    {
        return Renderer.Describe(request.ViewportWidth, request.ViewportHeight, request.Camera, request.Frame);
    }
}
