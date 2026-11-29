using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     A classic world's frame clear as Shared's screen-space background (<see cref="IScreenBackgroundSource" />): one
///     opaque texel of the color the game clears its 3D view to before the world draws, which is what the view shows
///     wherever no geometry covers it (docs/formats/classic-frame-clears-20261022.md). A Battlespire level whose
///     LEVELS.TXT line turns on neither a sky sheet nor a water plane, a Daggerfall dungeon, a Shadowkey zone without
///     effects (one with effects clears to the same black as the view's ordinary clear color) and an Oblivion PSP zone
///     each declare one, with the color and the summary their game's rule gives (a Battlespire line with
///     a sky or water declares <c>BattlespireEnvironmentBackground</c>); the Brotherhood of Steel clear keeps its own source
///     (<c>BosLevelClearBackground</c>), and a Daggerfall exterior and an Arena city or wilderness window declare their
///     game's sky instead (<c>DaggerfallSkyBackground</c>, <c>ArenaSkyBackground</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Image.</b> One opaque texel, which Shared stretches over the whole viewport unfiltered
///         (<see cref="ScreenBackgroundSampling.SourceIndex" />), described the same way at any request. Its content key is
///         made from the color (<see cref="ContentKeyPrefix" /> and the red, green and blue bytes), so two clears of
///         different colors shown one after the other by one presenter never share an upload, and two of one color may.
///     </para>
///     <para>
///         <b>Clock.</b> None: zero frames a second. <see cref="FirstFrame" /> is <see cref="FirstFrameNumber" /> (1), the
///         first frame both Redguard backgrounds declare (<c>RedguardSkyClock.FirstFrame</c>; a test keeps the two equal,
///         and this generic type takes no dependency on Redguard's) and the Daggerfall and Arena exterior skies declare
///         through this constant (<c>DaggerfallSkyBackground</c>, <c>ArenaSkyBackground</c>, both without a clock), not 0:
///         Shared's world presenter seeds its background
///         counter with the first frame of the first source a shown scene declares and never resets it, and a Maps pane
///         keeps one presenter for every entry it shows (ClassicWorldMapPane), so a clear shown first in a pane seeds the
///         counter where a Redguard sky starts, and a Redguard world shown later opens on the frame RG.EXE draws first, the
///         frame <c>render classic-world</c> captures. (The Brotherhood of Steel clear declares 0 and states that side
///         effect.) The image ignores the frame.
///     </para>
///     <para>Immutable, so a live view and a capture may share one instance.</para>
/// </remarks>
internal sealed class ClassicSolidScreenBackground : IScreenBackgroundSource
{
    /// <summary>The high 40 bits of every content key, ASCII "ClSol"; the low 24 bits are red, green and blue.</summary>
    public const ulong ContentKeyPrefix = 0x436C536F6C000000UL;

    /// <summary>The Inspection panel's Background line for a scene whose document declares no screen background.</summary>
    public const string NoBackground = "none: the view's own clear color shows where nothing is drawn";

    /// <summary>The first frame every solid clear declares: 1, the Redguard sky's (see the type remarks).</summary>
    public const long FirstFrameNumber = 1;

    /// <summary>Creates a clear of one opaque color.</summary>
    /// <param name="red">The red byte.</param>
    /// <param name="green">The green byte.</param>
    /// <param name="blue">The blue byte.</param>
    /// <param name="summary">The Inspection panel's description: the color and the game rule that gives it.</param>
    /// <exception cref="ArgumentException">The summary is blank.</exception>
    public ClassicSolidScreenBackground(byte red, byte green, byte blue, string summary)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        Color = (red, green, blue);
        Summary = summary;
        ContentKey = ContentKeyPrefix | ((ulong)red << 16) | ((ulong)green << 8) | blue;
    }

    /// <summary>The clear's red, green and blue bytes.</summary>
    public (byte Red, byte Green, byte Blue) Color { get; }

    /// <summary>The Inspection panel's description of the background.</summary>
    public string Summary { get; }

    /// <summary>The image's content key: <see cref="ContentKeyPrefix" /> with the color in the low 24 bits.</summary>
    public ulong ContentKey { get; }

    /// <summary>The one texel in Shared's pixel layout: <c>ScreenBackgroundPixels.Pack</c> of the color, alpha 255.</summary>
    public uint Pixel => ScreenBackgroundPixels.Pack(Color.Red, Color.Green, Color.Blue);

    /// <inheritdoc />
    public double FramesPerSecond => 0;

    /// <inheritdoc />
    public long FirstFrame => FirstFrameNumber;

    /// <summary>
    ///     The Inspection panel's Background line for a scene document's screen background: a solid clear's
    ///     <see cref="Summary" />, <see cref="NoBackground" /> when the document declares none, else the source's type name.
    /// </summary>
    /// <param name="background">The document's screen background, or null.</param>
    /// <returns>The line.</returns>
    public static string InspectionText(IScreenBackgroundSource? background)
    {
        if (background is null)
        {
            return NoBackground;
        }

        return background is ClassicSolidScreenBackground solid ? solid.Summary : background.GetType().Name;
    }

    /// <inheritdoc />
    public ScreenBackgroundImage Describe(in ScreenBackgroundRequest request)
    {
        return new ScreenBackgroundImage(1, 1, ContentKey);
    }

    /// <inheritdoc />
    public void Fill(in ScreenBackgroundRequest request, in ScreenBackgroundImage image, ScreenBackgroundPixels pixels)
    {
        if (image.Width != 1 || image.Height != 1 || image.ContentKey != ContentKey || pixels.Width != 1 ||
            pixels.Height != 1)
        {
            throw new ArgumentException("The image was not described for this request and these rows.", nameof(image));
        }

        pixels.Row(0)[0] = Pixel;
    }
}
