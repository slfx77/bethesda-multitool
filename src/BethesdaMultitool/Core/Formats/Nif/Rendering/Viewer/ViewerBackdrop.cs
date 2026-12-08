using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The Viewer background setting as stored: which of the three states, the chosen color and the chosen image. The
///     color and the image are kept while another state is chosen, so going back to them costs nothing. The live views
///     read it through the <c>BethesdaViewerPresentationPolicy.ResolveSceneClearColor</c> that takes it (with the
///     scene's canonical display transform); no tile, thumbnail or windowless capture reads it.
/// </summary>
/// <param name="Kind">The state.</param>
/// <param name="Rgb">The chosen color, 0xRRGGBB display sRGB; the navy's until one is chosen.</param>
/// <param name="ImageFileName">
///     The copy's file name in the app's folder (<see cref="ViewerBackdropImageRules.IsStoredFileName" />), or null.
/// </param>
/// <param name="ImageName">The name of the file the person chose, shown on the card only; or null.</param>
internal sealed record ViewerBackdrop(ViewerBackdropKind Kind, uint Rgb, string? ImageFileName, string? ImageName)
{
    /// <summary>The app's navy as a display color: 26, 26, 46 of 255.</summary>
    internal const uint NavyRgb = 0x1A1A2E;

    // A legacy Navy selection can retain a previously chosen custom RGB in the settings file.
    internal uint DisplayedRgb => Kind == ViewerBackdropKind.Navy ? NavyRgb : Rgb;

    /// <summary>Default viewer background when no preference has been saved.</summary>
    internal static ViewerBackdrop DefaultColor { get; } = new(ViewerBackdropKind.Color, NavyRgb, null, null);

    /// <summary>The legacy navy selection and the background used by automated captures.</summary>
    internal static ViewerBackdrop Navy { get; } = new(ViewerBackdropKind.Navy, NavyRgb, null, null);

    /// <summary>
    ///     What the live views draw: the stored setting, or the navy when any <c>FALLOUT_VIEWER_*</c> variable is set
    ///     (the rule tiles use), so an automated capture or a renderer override never sees the person's background.
    /// </summary>
    /// <param name="stored">The stored setting.</param>
    /// <param name="defaultEnvironment">
    ///     <see cref="Npc.Thumbnails.NativeActorTilePersistencePolicy.HasDefaultEnvironment()" />.
    /// </param>
    /// <returns>The setting the live views use.</returns>
    internal static ViewerBackdrop ForEnvironment(ViewerBackdrop stored, bool defaultEnvironment)
    {
        ArgumentNullException.ThrowIfNull(stored);
        return defaultEnvironment ? stored : Navy;
    }

    /// <summary>
    ///     Reads a typed or pasted color: six hexadecimal digits, with or without one leading '#', spaces around it
    ///     ignored. Three digits, eight digits (alpha), names and anything else are refused.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="rgb">0xRRGGBB when read; 0 otherwise.</param>
    /// <returns>True when read.</returns>
    internal static bool TryParseHex(string? text, out uint rgb)
    {
        rgb = 0;
        var value = text?.Trim() ?? string.Empty;
        if (value.StartsWith('#'))
        {
            value = value[1..];
        }

        if (value.Length != 6 || !value.All(Uri.IsHexDigit))
        {
            return false;
        }

        rgb = uint.Parse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>
    ///     Whether a change of the card's hex box is the person choosing a color (fix list M1). WinUI raises
    ///     TextChanged after the code that set the text has returned, so a text the card itself put into the box
    ///     arrives later as if typed: it is never a choice. Nor is the stored color typed again (who wants it as
    ///     Color picks the Color radio), nor a partial or malformed text.
    /// </summary>
    /// <param name="text">The box's text now.</param>
    /// <param name="storedRgb">The stored color.</param>
    /// <param name="lastProgrammaticText">The last text the card's own code put into the box, or null.</param>
    /// <param name="rgb">The typed color when the result is true; 0 otherwise.</param>
    /// <returns>True when the typed color is to be saved as the Color kind.</returns>
    internal static bool ShouldSaveTypedColor(string? text, uint storedRgb, string? lastProgrammaticText, out uint rgb)
    {
        rgb = 0;
        if (string.Equals(text, lastProgrammaticText, StringComparison.Ordinal) ||
            !TryParseHex(text, out var typed) ||
            typed == storedRgb)
        {
            return false;
        }

        rgb = typed;
        return true;
    }

    /// <summary>Writes a color as the card and the file show it: '#' and six upper-case digits.</summary>
    /// <param name="rgb">0xRRGGBB; the bits above 24 are ignored.</param>
    /// <returns>For example <c>#1A1A2E</c>.</returns>
    internal static string ToHex(uint rgb) =>
        "#" + (rgb & 0xFFFFFFu).ToString("X6", CultureInfo.InvariantCulture);
}
