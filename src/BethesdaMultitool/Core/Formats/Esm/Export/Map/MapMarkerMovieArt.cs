// SPDX-License-Identifier: 0BSD
using ImageMagick;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

/// <summary>Reads each installed interface movie at most once per map. A bad symbol can fall through to the next movie.</summary>
internal sealed class MapMarkerMovieArt(IReadOnlyList<string> paths, Func<string, byte[]?> read)
{
    private readonly Dictionary<string, MarkerFlashMovie?> movies = new(StringComparer.OrdinalIgnoreCase);

    internal float RegisteredHalfSpan(string symbol)
    {
        foreach (var movie in InstalledMovies())
        {
            try
            {
                var span = movie.RegisteredHalfSpan(symbol);
                if (span > 0) return span;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or OverflowException) { }
        }
        return 0;
    }

    private IEnumerable<MarkerFlashMovie> InstalledMovies()
    {
        foreach (var path in paths)
        {
            if (!movies.TryGetValue(path, out var movie))
            {
                try { movie = read(path) is { } bytes ? MarkerFlashMovie.Read(bytes) : null; }
                catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or OverflowException)
                {
                    movie = null;
                }
                movies.Add(path, movie);
            }
            if (movie is not null) yield return movie;
        }
    }

    internal byte[]? Render(string symbol, float halfSpan)
    {
        foreach (var movie in InstalledMovies())
        {
            try
            {
                if (movie.Render(symbol, halfSpan) is { } icon) return icon;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or
                OverflowException or MagickException)
            {
                // One unavailable marker does not retire the other symbols in this movie.
            }
        }
        return null;
    }
}
