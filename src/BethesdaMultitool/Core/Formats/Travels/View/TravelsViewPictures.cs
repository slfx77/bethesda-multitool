using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>
///     Every picture one game's view draws from, each checked against the game's specification: the right names, the
///     sizes the game's code fits, and pixels that are opaque or fully transparent.
/// </summary>
/// <remarks>
///     <para>
///         <b>Checks.</b> Every name of the game's picture table must be given once and no other; each picture must have
///         the size the game's code fits (TRAVELS-3D S6 2.1); no pixel may be partly transparent; a floor picture,
///         which has no transparent palette entry, may hold no transparent pixel. The games' own pictures meet all
///         four (Measured: every view picture has no partly transparent palette entry, and the three floors no
///         transparent one; TRAVELS-3D/measure/strip_rows-result.txt).
///     </para>
/// </remarks>
internal sealed class TravelsViewPictures
{
    private readonly Dictionary<string, TravelsPicture> _byName;

    /// <summary>Takes a game's pictures, checked (see the type remarks).</summary>
    /// <param name="game">The game.</param>
    /// <param name="pictures">One picture for each name of the game's picture table, in any order.</param>
    /// <exception cref="ArgumentNullException">An argument or a picture is null.</exception>
    /// <exception cref="ArgumentException">A name is foreign, given twice, or missing.</exception>
    /// <exception cref="InvalidDataException">A picture's size or pixels are not those the game draws from.</exception>
    public TravelsViewPictures(TravelsViewGame game, IReadOnlyList<TravelsPicture> pictures)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(pictures);
        foreach (var picture in pictures)
        {
            if (picture is null)
            {
                throw new ArgumentNullException(nameof(pictures));
            }
        }

        var byName = new Dictionary<string, TravelsPicture>(StringComparer.Ordinal);
        foreach (var picture in pictures)
        {
            _ = game.Spec(picture.Name);
            if (!byName.TryAdd(picture.Name, picture))
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"{picture.Name} was given twice."), nameof(pictures));
            }
        }

        foreach (var spec in game.Pictures)
        {
            if (!byName.TryGetValue(spec.Name, out var picture))
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"{game.Title}'s view needs {spec.Name}; it was not given."), nameof(pictures));
            }

            Check(game, spec, picture);
        }

        Game = game;
        _byName = byName;
    }

    /// <summary>The game.</summary>
    public TravelsViewGame Game { get; }

    /// <summary>The picture of a name (ordinal).</summary>
    /// <param name="name">The picture's name.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="KeyNotFoundException">The game's view draws from no picture of that name.</exception>
    public TravelsPicture this[string name] => _byName[name];

    /// <summary>Checks one picture's size and pixels against its specification.</summary>
    /// <param name="game">The game.</param>
    /// <param name="spec">The specification.</param>
    /// <param name="picture">The picture.</param>
    /// <exception cref="InvalidDataException">The size or the pixels are not those the game draws from.</exception>
    private static void Check(TravelsViewGame game, TravelsPictureSpec spec, TravelsPicture picture)
    {
        if (picture.Width != spec.Width || picture.Height != spec.Height)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{spec.Name} is {picture.Width} x {picture.Height} pixels; {game.Title} draws its view from a " +
                $"{spec.Width} x {spec.Height} picture."));
        }

        var rgba = picture.Rgba;
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                var alpha = rgba[4 * (y * picture.Width + x) + 3];
                if (alpha is not (0 or 255))
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"{spec.Name} has a partly transparent pixel at ({x}, {y}); {game.Title}'s view pictures " +
                        $"are opaque or fully transparent, pixel by pixel."));
                }
            }
        }

        if (spec.HasTransparency)
        {
            return;
        }

        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                if (picture.IsTransparent(x, y))
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"{spec.Name} has a transparent pixel at ({x}, {y}); {game.Title} draws its floor picture " +
                        $"opaque."));
                }
            }
        }
    }
}
