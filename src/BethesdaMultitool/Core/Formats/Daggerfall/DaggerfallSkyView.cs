using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's two 3D view sizes, which bit 0 of [[0x195BF8]] selects and the view toggle 0x438DF flips; the sky reads
///     the same bit (0x34970..0x3498F). <see cref="DaggerfallSkyViews" /> holds each view's numbers.
/// </summary>
internal enum DaggerfallSkyView
{
    /// <summary>The full view, without the interface panel: 200 rows, projection center row 100.</summary>
    Full,

    /// <summary>The reduced view above the interface panel (MAIN00I0.IMG at row 154): 154 rows, center row 77.</summary>
    Reduced
}

/// <summary>
///     The sky's numbers for each <see cref="DaggerfallSkyView" /> (read from FALL.EXE 1.07; the view toggle's
///     set_viewport (160, 100) and the start-up (160, 77), set_focal (200, 180) in both; the sky's rows S2, its eye offset
///     S6).
/// </summary>
internal static class DaggerfallSkyViews
{
    /// <summary>The rows the sky pass writes, R: 199 in the full view (the 200th is not written), 154 in the reduced.</summary>
    /// <param name="view">The view.</param>
    /// <returns>R.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The view is not defined.</exception>
    public static int Rows(DaggerfallSkyView view)
    {
        return view switch
        {
            DaggerfallSkyView.Full => 199,
            DaggerfallSkyView.Reduced => 154,
            _ => throw new ArgumentOutOfRangeException(nameof(view), view, "Not a FALL.EXE view.")
        };
    }

    /// <summary>The native 3D view's height H, whose center row is the projection center: 200 (full) or 154 (reduced).</summary>
    /// <param name="view">The view.</param>
    /// <returns>H.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The view is not defined.</exception>
    public static int ViewHeight(DaggerfallSkyView view)
    {
        return view switch
        {
            DaggerfallSkyView.Full => 200,
            DaggerfallSkyView.Reduced => 154,
            _ => throw new ArgumentOutOfRangeException(nameof(view), view, "Not a FALL.EXE view.")
        };
    }

    /// <summary>The anchor's eye offset Y: 450 (full, 0x34986) or 140 (reduced, 0x3498F).</summary>
    /// <param name="view">The view.</param>
    /// <returns>Y.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The view is not defined.</exception>
    public static int EyeOffset(DaggerfallSkyView view)
    {
        return view switch
        {
            DaggerfallSkyView.Full => 450,
            DaggerfallSkyView.Reduced => 140,
            _ => throw new ArgumentOutOfRangeException(nameof(view), view, "Not a FALL.EXE view.")
        };
    }

    /// <summary>A short description: the view, its rows and its eye offset.</summary>
    /// <param name="view">The view.</param>
    /// <returns>For example "the full view (199 rows, eye offset 450)".</returns>
    public static string Describe(DaggerfallSkyView view)
    {
        var name = view == DaggerfallSkyView.Full ? "the full view" : "the reduced view";
        return string.Create(CultureInfo.InvariantCulture,
            $"{name} ({Rows(view)} rows, eye offset {EyeOffset(view)})");
    }
}
