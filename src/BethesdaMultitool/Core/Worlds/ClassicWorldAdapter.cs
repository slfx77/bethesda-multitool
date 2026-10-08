using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>One classic game's registered world adapter (<see cref="ClassicWorldAdapters" />).</summary>
internal sealed class ClassicWorldAdapter
{
    private readonly Func<string, string?> _entryForAsset;
    private readonly Func<string, long, IClassicWorldDocumentSource> _open;

    /// <summary>Registers an adapter.</summary>
    /// <param name="game">The game it serves.</param>
    /// <param name="open">Opens the adapter over an install root with a source generation.</param>
    /// <param name="entryForAsset">
    ///     The catalog entry a browsed asset path opens (a map file opening its map), or null for an asset that is no world
    ///     entry; a pure name mapping that reads nothing.
    /// </param>
    /// <exception cref="ArgumentNullException">A delegate is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The game is <see cref="BethesdaGame.Unknown" /> or undefined.</exception>
    public ClassicWorldAdapter(BethesdaGame game, Func<string, long, IClassicWorldDocumentSource> open,
        Func<string, string?> entryForAsset)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(entryForAsset);
        if (game == BethesdaGame.Unknown || !Enum.IsDefined(game))
        {
            throw new ArgumentOutOfRangeException(nameof(game));
        }

        Game = game;
        _open = open;
        _entryForAsset = entryForAsset;
    }

    /// <summary>The game this adapter serves.</summary>
    public BethesdaGame Game { get; }

    /// <summary>Opens the adapter over an install.</summary>
    /// <param name="installRoot">The install root the classic locator detected (<c>AssetBrowseSession.SourcePath</c>).</param>
    /// <param name="generation">The nonnegative source generation every catalog, entry and document of it carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="ArgumentException">The install root is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The generation is negative.</exception>
    public IClassicWorldDocumentSource Open(string installRoot, long generation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        return _open(installRoot, generation);
    }

    /// <summary>The catalog entry a browsed asset opens, or null.</summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, which the loaded catalog may or may not hold.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        return assetPath.Length == 0 ? null : _entryForAsset(assetPath);
    }
}
