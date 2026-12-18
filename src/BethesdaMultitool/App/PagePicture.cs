using System.Globalization;

namespace BethesdaMultitool;

/// <summary>
///     A developer request to draw one page into a PNG while the window stays outside the desktop (Shared's
///     WindowPicture): the layout checks against the design pictures, without taking the focus or showing a window.
/// </summary>
/// <param name="Path">The PNG to write.</param>
/// <param name="Page">The page: a rail item's tag (Data, Assets, Maps, BsaExtractor, DdxConverter, ...) or settings.</param>
/// <param name="Width">The window content's width in device-independent pixels.</param>
/// <param name="Height">The window content's height.</param>
/// <param name="Wait">How long the page may fill before the picture is taken.</param>
internal sealed record PagePicture(string Path, string Page, int Width, int Height, TimeSpan Wait)
{
    /// <summary>
    ///     Reads <c>--picture file [--page name] [--size WxH] [--wait seconds]</c> (also <c>--name=value</c>), or returns
    ///     null without <c>--picture</c>. The size defaults to the design pictures' 1280 x 891.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    /// <returns>The request, or null for an ordinary start.</returns>
    internal static PagePicture? Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        string? Value(string name)
        {
            if (Array.Find(args, a => a.StartsWith(name + "=", StringComparison.Ordinal)) is { } joined)
            {
                return joined[(name.Length + 1)..];
            }

            var at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        if (Value("--picture") is not { } path)
        {
            return null;
        }

        var (width, height) = (1280, 891);
        if (Value("--size")?.Split('x') is [var w, var h] &&
            int.TryParse(w, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wide) &&
            int.TryParse(h, NumberStyles.Integer, CultureInfo.InvariantCulture, out var high))
        {
            (width, height) = (wide, high);
        }

        var seconds = double.TryParse(Value("--wait"), NumberStyles.Float, CultureInfo.InvariantCulture, out var wait)
            ? wait
            : 6;
        return new PagePicture(System.IO.Path.GetFullPath(path), Value("--page") ?? "Data", width, height,
            TimeSpan.FromSeconds(seconds));
    }
}
